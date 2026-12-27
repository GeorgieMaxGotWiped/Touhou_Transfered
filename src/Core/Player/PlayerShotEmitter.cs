using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Player;

/// <summary>开火时的自机状态（源版 _player_shoot 里读的那几个值）。</summary>
public struct PlayerShotContext
{
    public double PlayerX;
    public double PlayerY;

    /// <summary>火力值 0~400（源版 self.power，条数按 power//100 算）。</summary>
    public int Power;

    public bool Focused;

    /// <summary>追踪领域（Spirit Bow）：固定弹转追踪、伤害走追踪那一档。</summary>
    public bool SpiritActive;

    /// <summary>
    /// 伤害百分比加成（源版 item_effects["damage_pct"] + shadow_damage + 触发性加成）。
    /// 物品系统属于 M3，这里留一个口子，默认 0。
    /// </summary>
    public double DamagePct;

    /// <summary>追踪弹伤害加成（%），源版 tracking_damage_pct。</summary>
    public double TrackingDamagePct;

    /// <summary>高速（非低速）状态下追踪弹的额外伤害加成（%）。</summary>
    public double TrackingHighSpeedDamagePct;

    /// <summary>非追踪弹伤害加成（%）。</summary>
    public double NonTrackingDamagePct;

    /// <summary>Loving 前缀：固定弹条数增减（源版 `fixed_bullet_add`）。</summary>
    public int FixedBulletAdd;

    /// <summary>Loving 前缀：追踪弹列数增减（源版 `tracking_bullet_add`）。</summary>
    public int TrackingBulletAdd;

    /// <summary>Terminator 前缀：散射夹角被直接覆盖。</summary>
    public bool Terminator;

    /// <summary>Necrotic 前缀：低速下固定弹掷双倍伤害的概率（%）。</summary>
    public double FixedDoubleDamageChance;

    /// <summary>正式战斗开关：启用四台自机的 Hypixel Skyblock 职业能力差分（对拍保持 false）。</summary>
    public bool UseCharacterAbilities;

    /// <summary>Archer 低速专注狙击额外伤害加成（%）。</summary>
    public double ArcherFocusBonusPct;

    /// <summary>Tank AOTS 连续命中叠伤倍率（1.0 ~ 1.60）。</summary>
    public double TankAxeBonusMult;
}

/// <summary>
/// 自机射击，逐行对齐源版 `menu._player_shoot()`（不含物品系统）。
///
/// 开火顺序固定：固定弹 → 瞬发烟花射线 → 追踪弹。三类各自有独立的帧节流，
/// 而且节流按**真实帧数**推进（TickCadence 每帧调一次），不按开火次数——
/// 开火间隔会随火力变化，按枪数算节奏就会跟着火力漂。
/// </summary>
public sealed class PlayerShotEmitter
{
    public const int MaxPower = 400;

    /// <summary>追踪弹从这一档火力开始出现（源版 self.power >= 15，仅对拍路径使用）。</summary>
    public const int TrackingMinPower = 15;

    /// <summary>正式战斗追踪子机解锁档位（1.00）。</summary>
    public const int CombatTrackingMinPower = 100;

    /// <summary>当前火力所属整档（0~4）。</summary>
    public static int PowerTier(int power) => Math.Clamp(power / 100, 0, 4);

    /// <summary>固定弹轨道数（PlayerShotEmitter 与 PlayerOptionLayout 共用，确保子机与弹道一致）。</summary>
    public static int FixedLineCount(PlayerShotSpec spec, int power, int fixedBulletAdd, bool useCharacterAbilities)
    {
        if (!useCharacterAbilities)
            return spec.Count(power / 100, fixedBulletAdd);

        int tier = PowerTier(power);
        int baseLines = spec.Key is "tank" or "frozen_blaze"
            ? tier switch { 0 => 1, 1 or 2 => 2, _ => 3 }
            : 1 + tier;
        return Math.Clamp(baseLines + fixedBulletAdd, 1, spec.LineMax);
    }

    /// <summary>自机弹基础伤害（源版 cfg.BULLET_PLAYER_DAMAGE）。</summary>
    public const double BulletPlayerDamage = 10.0;

    /// <summary>自机弹飞行速度（源版 cfg.BULLET_PLAYER_SPEED）。</summary>
    public const double BulletPlayerSpeed = 12.0;

    /// <summary>自机弹半径（源版 create_player_bullet 里写死 2.0，判定再 ×0.6）。</summary>
    public const double PlayerBulletRadius = 2.0;

    /// <summary>自机弹寿命（源版 create_player_bullet 里写死 60）。</summary>
    public const int PlayerBulletLifetime = 60;

    public PlayerShotSpec Spec { get; set; }

    /// <summary>Necrotic 的掷骰源（源版用全局 `random`；对拍里 chance=0 不会消耗它）。</summary>
    public Random Rng { get; set; } = new();

    private int _explosiveTimer;
    private int _rayTimer;
    private bool _homingSkip;
    private int _doubleShotDelay;
    private PlayerShotContext _doubleShotCtx;
    private double _doubleShotDamage;

    public int ExplosiveCooldownFrames => _explosiveTimer;

    public int ExplosiveCooldownMax(int power)
    {
        if (Spec.Key != "archer")
            return Spec.Center?.Interval ?? 0;
        return PowerTier(power) switch
        {
            >= 4 => 90,
            3 => 100,
            2 => 110,
            _ => 120,
        };
    }

    public PlayerShotEmitter(PlayerShotSpec? spec = null)
    {
        Spec = spec ?? PlayerShotSpec.Get(null);
    }

    /// <summary>源版 `_tick_shot_cadence()`：爆炸箭与烟花射线的帧节流，每帧一次。</summary>
    public void TickCadence()
    {
        if (_explosiveTimer > 0)
            _explosiveTimer--;
        if (_rayTimer > 0)
            _rayTimer--;
    }

    /// <summary>Mage 擦弹蓄魔：缩短烟花射线剩余冷却。</summary>
    public void ShaveRayCooldown(int frames)
    {
        if (frames > 0 && _rayTimer > 0)
            _rayTimer = Math.Max(0, _rayTimer - frames);
    }

    /// <summary>Archer Double Shot 延迟追击箭发射（每帧在 TickCadence 之后调用）。</summary>
    public int TickPending(BulletManager manager, double playerX, double playerY)
    {
        if (_doubleShotDelay <= 0)
            return 0;

        _doubleShotDelay--;
        if (_doubleShotDelay > 0)
            return 0;

        return FireDoubleShotFollowup(manager, playerX, playerY);
    }

    /// <summary>换机体时重置节流，免得新机体的第一发被上一台的计时压住。</summary>
    public void ResetCadence()
    {
        _explosiveTimer = 0;
        _rayTimer = 0;
        _homingSkip = false;
        _doubleShotDelay = 0;
    }

    /// <summary>开一次火（源版 can_shoot() 返回 true 的那一帧调用）。返回生成的弹数。</summary>
    public int Fire(BulletManager manager, in PlayerShotContext ctx)
    {
        PlayerShotSpec spec = Spec;

        if (ctx.UseCharacterAbilities)
            spec = ApplyCharacterAbilities(spec, ctx);

        // Terminator：夹角整套顶掉（源版在这里把 spec 替换成一份改过的 dict）
        if (ctx.Terminator)
            spec = spec.WithoutTiltVariation(ctx.Focused);

        int created = 0;

        double px = ctx.PlayerX;
        double py = ctx.PlayerY - 8.0;

        // 条数随火力阶段提升，Loving 再 ±1 条
        int lines = FixedLineCount(spec, ctx.Power, ctx.FixedBulletAdd, ctx.UseCharacterAbilities);
        double damageBase = BulletDamage(ctx, ctx.SpiritActive);

        if (ctx.UseCharacterAbilities)
        {
            if (spec.Key == "archer" && ctx.ArcherFocusBonusPct > 0.0)
                damageBase *= 1.0 + ctx.ArcherFocusBonusPct / 100.0;
            else if (spec.Key == "tank" && ctx.TankAxeBonusMult > 1.0)
                damageBase *= ctx.TankAxeBonusMult;
            else if (spec.Key == "frozen_blaze" && ctx.Focused)
                damageBase *= CharacterAbilityState.FbFocusArrowDamageMult;
        }

        // Necrotic：低速状态下每颗固定弹有概率双倍（源版 `random.random() * 100 < chance`）
        double doubleChance = ctx.Focused ? ctx.FixedDoubleDamageChance : 0.0;

        // 中间那条换专属弹（弓手的爆炸箭）：按帧数节流，只有走完的那一轮才换
        int centerIdx = -1;
        if (spec.Center != null)
        {
            int interval = spec.Center.Interval;
            if (ctx.UseCharacterAbilities && spec.Key == "archer")
                interval = ExplosiveCooldownMax(ctx.Power);

            if (interval <= 0 || _explosiveTimer <= 0)
            {
                centerIdx = spec.CenterIndex(lines, ctx.Focused);
                if (interval > 0)
                    _explosiveTimer = interval;
            }
        }

        (double Dx, double Dy)[] spawn = ctx.UseCharacterAbilities
            ? PlayerOptionLayout.FixedSpawnOffsets(spec, lines, ctx.Focused, true)
            : spec.SpawnOffsets(lines, ctx.Focused);
        (double Dx, double TiltDeg)[] lineInfo = spec.Lines(lines, ctx.Focused);

        bool mageLcmSuppressSide = ctx.UseCharacterAbilities && ctx.Focused && spec.Key == "mage" && lines >= 3;

        for (int idx = 0; idx < lines; idx++)
        {
            // 每条的专属弹：魔法使两翼换大一圈的冰弹、中间三条换蝙蝠（蝙蝠朝自机 x 收）
            ShotLineStyle? style = spec.LineStyleOf(idx, lines);
            // Mage 低速切换 LCM：收起两翼清杂冰镰，把火力集中到中轴蝙蝠与聚焦射线上
            if (mageLcmSuppressSide && ReferenceEquals(style, spec.Side))
                continue;

            double bx = px + spawn[idx].Dx;
            double by = py + spawn[idx].Dy;
            double tilt = lineInfo[idx].TiltDeg;

            BulletEntity b;
            if (Math.Abs(tilt) < 1e-6)
            {
                b = CreatePlayerBullet(bx, by, 0.0, -BulletPlayerSpeed);
            }
            else
            {
                (double vx, double vy) = PlayerShotSpec.Velocity(tilt);
                b = CreatePlayerBullet(bx, by, vx, vy);
            }

            if (style != null)
            {
                if (!string.IsNullOrEmpty(style.Sprite))
                {
                    b.SpritePath = style.Sprite;
                    b.SpriteAngle = style.Angle;
                }

                b.SpriteSize = style.Size;
                b.AimX = style.AimX;
                b.AimRange = style.AimRange;
            }

            b.Damage = damageBase;

            if (idx == centerIdx)
            {
                b.SpritePath = spec.Center!.Sprite;
                b.SpriteAngle = spec.Center.Angle;
                if (ctx.UseCharacterAbilities && spec.Key == "archer")
                {
                    b.ClearRadiusOnHit = 56.0;
                    b.Damage = damageBase * 1.8;
                    b.ExplodeDamageOnHit = damageBase * 2.5;
                    b.ExplodeDamageRadius = 72.0;
                }
                else
                {
                    b.ClearRadiusOnHit = spec.Center.ClearRadius;
                }
            }
            else if (ctx.UseCharacterAbilities && spec.Key == "archer")
            {
                b.BounceOnHit = 1;
            }

            if (doubleChance > 0.0 && Rng.NextDouble() * 100.0 < doubleChance)
                b.Damage *= 2.0;
            b.Homing = ctx.SpiritActive;
            b.Pierce = spec.Pierce;
            manager.AddPlayerBullet(b);
            created++;
        }

        // Archer 职业被动 Double Shot：概率在 2 帧后追加一轮双发追击箭
        if (ctx.UseCharacterAbilities && spec.Key == "archer" && _doubleShotDelay <= 0)
        {
            double chance = PowerTier(ctx.Power) switch
            {
                >= 4 => 0.45,
                3 => 0.36,
                2 => 0.28,
                _ => 0.20,
            };
            if (Rng.NextDouble() < chance)
            {
                _doubleShotDelay = CharacterAbilityState.ArcherDoubleShotDelay;
                _doubleShotCtx = ctx;
                _doubleShotDamage = damageBase * 0.75;
            }
        }

        // 瞬发烟花射线（魔法使）：活几帧就淡出，所以按帧数节流而不是每枪都放
        if (spec.Ray != null && _rayTimer <= 0)
        {
            created += SpawnRays(manager, ctx, spec, px, py, doubleChance);
            _rayTimer = spec.Ray.Interval;
        }

        // 追踪弹（冰焰 / 重装）：
        // · 正式战斗（UseCharacterAbilities）：1.00 起解锁，始终全速发射（无 _homingSkip 跳崖），靠列数 1/2/3 与比例平滑成长
        // · 对拍模式（!UseCharacterAbilities）：严格保留源版 TrackingMinPower=15 与半速跳帧
        if (spec.Tracking)
        {
            if (ctx.UseCharacterAbilities)
            {
                if (ctx.Power >= CombatTrackingMinPower && spec.TrackingColumns > 0)
                {
                    int trackCount = Math.Max(1, spec.TrackingColumns + ctx.TrackingBulletAdd);
                    double baseDmg = BulletDamage(ctx, true);
                    double t = Math.Clamp((ctx.Power - CombatTrackingMinPower) / (double)(MaxPower - CombatTrackingMinPower), 0.0, 1.0);
                    double ratio = 0.45 + (2.0 / 3.0 - 0.45) * t;
                    double damageMult = spec.TrackingDamageMult;
                    (double Dx, double Dy)[] trackPts = PlayerOptionLayout.TrackingSpawnOffsets(
                        trackCount, ctx.Focused, true);
                    for (int index = 0; index < trackPts.Length; index++)
                    {
                        (double vx, double vy) = spec.TrackingVelocity(index, trackCount);
                        BulletEntity hb = CreatePlayerBullet(px + trackPts[index].Dx, py + trackPts[index].Dy, vx, vy);
                        hb.Homing = true;
                        hb.Damage = baseDmg * ratio * damageMult;
                        manager.AddPlayerBullet(hb);
                        created++;
                    }
                }
            }
            else if (ctx.Power >= TrackingMinPower)
            {
                int trackCount = Math.Max(1, spec.TrackingColumns + ctx.TrackingBulletAdd);
                bool fullPower = ctx.Power >= MaxPower;
                if (fullPower || !_homingSkip)
                {
                    double baseDmg = BulletDamage(ctx, true);
                    double ratio = 1.0 / 3.0
                                   + (1.0 / 3.0) * (ctx.Power - TrackingMinPower)
                                   / (double)(MaxPower - TrackingMinPower);
                    double damageMult = spec.TrackingDamageMult;
                    double[] offsets = spec.TrackingOffsets(trackCount);
                    for (int index = 0; index < offsets.Length; index++)
                    {
                        (double vx, double vy) = spec.TrackingVelocity(index, trackCount);
                        BulletEntity hb = CreatePlayerBullet(px + offsets[index], py - 4.0, vx, vy);
                        hb.Homing = true;
                        hb.Damage = baseDmg * ratio * damageMult;
                        manager.AddPlayerBullet(hb);
                        created++;
                    }
                }

                if (!fullPower)
                    _homingSkip = !_homingSkip;
            }
        }

        return created;
    }

    internal static PlayerShotSpec ApplyCharacterAbilities(PlayerShotSpec source, in PlayerShotContext ctx)
    {
        PlayerShotSpec spec = source.Clone();
        int tier = PowerTier(ctx.Power);
        switch (spec.Key)
        {
            case "mage":
                spec.FocusTiltMult = 0.45;
                if (spec.Ray != null)
                {
                    spec.Ray = spec.Ray.Clone();
                    if (ctx.Focused)
                    {
                        spec.Ray.Tilt = 1.5;
                        spec.Ray.Interval = tier >= 4 ? 10 : (tier >= 3 ? 11 : 12);
                        spec.Ray.DamageMult *= 1.12;
                    }
                    else if (tier >= 3)
                    {
                        spec.Ray.Interval = 11;
                    }

                    if (tier >= 4)
                        spec.Ray.DamageMult *= 1.10;
                }
                break;

            case "archer":
                if (tier >= 3)
                    spec.FocusTiltMult = 0.38;
                break;

            case "tank":
                spec.TrackingColumns = tier switch
                {
                    0 => 0,
                    1 => 1,
                    2 or 3 => 2,
                    _ => 3,
                };
                spec.TrackingDamageMult = tier >= 3 ? 0.65 : (tier == 2 ? 0.58 : 0.50);
                break;

            case "frozen_blaze":
                spec.FocusTiltMult = 0.35;
                spec.TrackingColumns = tier switch
                {
                    0 => 0,
                    1 => 1,
                    2 or 3 => 2,
                    _ => 3,
                };
                spec.TrackingDamageMult = tier >= 3 ? 0.80 : (tier == 2 ? 0.65 : 0.50);
                break;
        }
        return spec;
    }

    private int FireDoubleShotFollowup(BulletManager manager, double px, double py)
    {
        PlayerShotSpec spec = ApplyCharacterAbilities(Spec, _doubleShotCtx);
        if (_doubleShotCtx.Terminator)
            spec = spec.WithoutTiltVariation(_doubleShotCtx.Focused);

        int lines = Math.Min(3, FixedLineCount(spec, _doubleShotCtx.Power, _doubleShotCtx.FixedBulletAdd, _doubleShotCtx.UseCharacterAbilities));
        (double Dx, double TiltDeg)[] lineInfo = spec.Lines(lines, _doubleShotCtx.Focused);
        double doubleChance = _doubleShotCtx.Focused ? _doubleShotCtx.FixedDoubleDamageChance : 0.0;

        int created = 0;
        for (int i = 0; i < lines; i++)
        {
            double tilt = lineInfo[i].TiltDeg * 0.55;
            double dx = lineInfo[i].Dx;
            (double vx, double vy) = PlayerShotSpec.Velocity(tilt);
            BulletEntity b = CreatePlayerBullet(px + dx, py - 28.0, vx, vy);
            b.Damage = _doubleShotDamage;
            if (doubleChance > 0.0 && Rng.NextDouble() * 100.0 < doubleChance)
                b.Damage *= 2.0;
            b.Homing = _doubleShotCtx.SpiritActive;
            b.BounceOnHit = 1;
            b.SpriteSize = 24;
            manager.AddPlayerBullet(b);
            created++;
        }
        return created;
    }

    /// <summary>源版 `_spawn_mage_rays()`：圆弧两端 + 正上方各一条整列射线。</summary>
    private int SpawnRays(BulletManager manager, in PlayerShotContext ctx,
                          PlayerShotSpec spec, double px, double py, double doubleChance)
    {
        ShotRaySpec ray = spec.Ray!;
        int lines = FixedLineCount(spec, ctx.Power, ctx.FixedBulletAdd, ctx.UseCharacterAbilities);
        (double Dx, double Dy)[] points = spec.RayOffsets(lines, ctx.Focused);
        double damage = BulletDamage(ctx, false) * ray.DamageMult;
        bool converge = ctx.UseCharacterAbilities && ctx.Focused && spec.Key == "mage";

        foreach ((double dx, double dy) in points)
        {
            double actualDx = converge ? dx * 0.45 : dx;
            double heading = spec.RayHeading(actualDx);
            BulletEntity b = CreatePlayerBullet(px + actualDx, py + dy,
                                                Math.Cos(heading) * BulletPlayerSpeed,
                                                Math.Sin(heading) * BulletPlayerSpeed);
            b.RayLength = ray.Length;
            b.SpritePath = ray.Sprite;
            b.SpriteSize = ray.Size;
            b.Lifetime = ray.Frames;
            // 源版 `_spawn_mage_rays` 同样吃 Necrotic 的双倍掷骰
            b.Damage = doubleChance > 0.0 && Rng.NextDouble() * 100.0 < doubleChance
                ? damage * 2.0
                : damage;
            b.Pierce = spec.Pierce;
            manager.AddPlayerBullet(b);
        }

        return points.Length;
    }

    /// <summary>源版 `_bullet_damage()`：机体系数已含在 DamageMult 里，物品加成从 ctx 进来。</summary>
    public double BulletDamage(in PlayerShotContext ctx, bool homing)
    {
        double baseDamage = BulletPlayerDamage * (1.0 + ctx.DamagePct / 100.0) * Spec.DamageMult;

        if (homing)
        {
            double mult = 1.0 + ctx.TrackingDamagePct / 100.0;
            if (!ctx.Focused)
                mult += ctx.TrackingHighSpeedDamagePct / 100.0;
            return baseDamage * mult;
        }

        return baseDamage * (1.0 + ctx.NonTrackingDamagePct / 100.0);
    }

    /// <summary>源版 `create_player_bullet()`：米弹贴图、蓝、半径 2、活 60 帧。</summary>
    public static BulletEntity CreatePlayerBullet(double x, double y, double vx, double vy,
                                                  bool homing = false)
    {
        var b = new BulletEntity(x, y, vx, vy)
        {
            Kind = BulletKind.Rice,
            Radius = PlayerBulletRadius,
            Color = BulletColor.Blue,
            Damage = BulletPlayerDamage,
            Lifetime = PlayerBulletLifetime,
            IsPlayerBullet = true,
            Homing = homing,
        };
        b.CollisionRadius = BulletEntity.HitboxRadius(BulletKind.Rice, PlayerBulletRadius, 1.0, true);
        return b;
    }
}
