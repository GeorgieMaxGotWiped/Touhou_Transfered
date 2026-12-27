using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Collision;

namespace TouhouTransfered.Core.Player;

/// <summary>
/// Bomb 卡（自机符卡）能打到的东西。
///
/// 源版 `player_spell.py` 直接拿 `stage.get_active_enemies()` 里的对象调
/// `take_damage()`；这里只抽出处决结算要用的几件事：位置、体型、活没活、
/// 能不能打（Boss 出场 / 无敌 / 复活阶段不能打）、掉血。
/// </summary>
public interface ISpellTarget
{
    double X { get; }
    double Y { get; }
    double Size { get; }

    bool Alive { get; }

    /// <summary>当前能不能吃到伤害（源版 `_attackable_enemies` 的过滤结果）。</summary>
    bool Attackable { get; }

    /// <summary>扣血，返回是否被击破（源版 `take_damage` 的返回值）。</summary>
    bool TakeDamage(double amount);
}

/// <summary>
/// Bomb 卡运行所需的世界：自机位置、场上目标、弹幕管理器、击破回调。
///
/// 卡片本身是纯逻辑（逐帧推进 / 结算），绘制由 Godot 层的 BombCardView 读卡片的
/// 几何数据画；这样 Bomb 也能进对拍回放，不用开窗口。
/// </summary>
public interface ISpellHost
{
    double PlayerX { get; }
    double PlayerY { get; }

    /// <summary>场上活着的目标（小怪 + Boss）。每次访问都是当前一帧的状态。</summary>
    IReadOnlyList<ISpellTarget> Targets { get; }

    BulletManager Bullets { get; }

    /// <summary>卡片打死了某个目标（源版 `on_enemy_killed` → 结算奖励 / 计分）。</summary>
    void OnSpellKill(ISpellTarget target);
}

/// <summary>
/// 自机符卡（Bomb）的基类：源版 `player_spell.py` 的三张卡共用的那套接口
/// （`name` / `update` / `done` / 横幅）。
///
/// 计时口径与源版一致：**按帧**推进，`Update()` 每次调用 = 一帧；
/// `Timer` 从 0 涨到 `TotalFrames`，到达即 `Done`（此时这一帧不再结算）。
/// </summary>
public abstract class PlayerSpellCard
{
    /// <summary>符卡名（源版 SPELL_NAME / SALVATION_SPELL_NAME / SOUL_WHIP_SPELL_NAME）。</summary>
    public string Name { get; protected set; } = string.Empty;

    /// <summary>已经过的帧数（0 = 刚放出来）。</summary>
    public int Timer { get; protected set; }

    /// <summary>卡片演完了。</summary>
    public bool Done { get; protected set; }

    /// <summary>整张卡的总帧数。</summary>
    public int TotalFrames { get; protected set; }

    /// <summary>横幅（立绘 + 符卡名）的帧数，源版三张卡都是 30。</summary>
    public int BannerFrames { get; protected set; } = 30;

    /// <summary>这一帧还要不要继续画（源版 `timer <= 0 || timer > total` 就不画）。</summary>
    public bool Visible => Timer > 0 && Timer <= TotalFrames;

    /// <summary>推进一帧。</summary>
    public abstract void Update();

    /// <summary>
    /// 这张卡的「性能」：总伤害与冲击节奏。屏幕反馈（震屏 / 泛光）按它取档位，
    /// 少写一份「观感表」——卡片的时长 / 段数 / 伤害一改，反馈自动跟着改。
    /// </summary>
    public virtual SpellImpact Impact => new(0, TotalFrames, Array.Empty<SpellPulse>());
}

/// <summary>一次冲击：落在第几帧、强度（0~1）、之前蓄力了几帧。</summary>
public readonly record struct SpellPulse(int Frame, double Strength, int Charge);

/// <summary>卡片性能：总伤害、总帧数、冲击串（持续输出型用 Sustain 一段平顶）。</summary>
public readonly record struct SpellImpact(
    double Damage,
    int Frames,
    IReadOnlyList<SpellPulse> Pulses,
    (int Start, int End, double Strength, int Charge)? Sustain = null);

/// <summary>
/// 确定性随机流：Soul Whip 的甩鞭方向 / 弧深要「同一场 Bomb 每次观感一样」，
/// 源版用 `random.Random(0x50117A)`。这里用 splitmix64 —— 不是要跟 Python 的
/// MT19937 逐位对上（Bomb 不进对拍），只要同一颗种子每局结果相同即可。
/// </summary>
internal sealed class SpellRandom
{
    private ulong _state;

    public SpellRandom(ulong seed) =>
        _state = seed != 0 ? seed : 0x9E3779B97F4A7C15UL;

    private ulong Next()
    {
        _state += 0x9E3779B97F4A7C15UL;
        ulong z = _state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public double NextDouble() => (Next() >> 11) * (1.0 / 9007199254740992.0);

    public double Uniform(double a, double b) => a + (b - a) * NextDouble();

    /// <summary>源版 `rng.choice((1.0, -1.0))`。</summary>
    public double Sign() => NextDouble() < 0.5 ? -1.0 : 1.0;
}

// ---------------------------------------------------------------------------
// 1) 神剑「Wither Impact」—— 魔法使的 Bomb：Hyperion 三连斩
// ---------------------------------------------------------------------------

/// <summary>一次 Hyperion 斩击的状态（源版 `self.strikes[i]` 那个 dict）。</summary>
public sealed class WitherStrike
{
    public double StartX;
    public double StartY;
    public double TargetX;
    public double TargetY;
    public double Angle;
    public bool Triggered;
    public int TriggeredAt;
}

/// <summary>
/// 神剑「Wither Impact」：横幅落下后召唤 Hyperion，逐把锁敌 → 瞬移 → 沿路径爆炸。
///
/// 段数与节奏分两套（源版常量）：
///   · 普通 Bomb：3 段 × 40 帧，锁定 12 帧、爆炸 26 帧、收尾 10 帧（共 130 帧）
///   · 决死 Bomb：5 段 × 32 帧，锁定 10 帧、爆炸 20 帧、收尾 8 帧（共 170 帧）
/// 每一段对路径上的敌人结算 2400 伤害，并把路径附近的敌弹清掉（消弹半径 88）。
/// </summary>
public sealed class WitherImpactCard : PlayerSpellCard
{
    public const string SpellName = "神剑「Wither Impact」";

    private const int StrikeOffset = 0;
    private const int DamagePerStrike = 540;
    private const double PathHitRadius = 88.0;

    private readonly ISpellHost _host;
    private readonly double _damageMult;

    public readonly int StrikeCount;
    public readonly int StrikeDuration;
    public readonly int AimFrames;
    public readonly int ExplosionFrames;
    public readonly int FinalFrames;
    public int ShieldFramesOnEnd => CharacterAbilityState.MageWitherShieldDuration;

    private readonly List<WitherStrike?> _strikes = new();

    public WitherImpactCard(ISpellHost host, bool deathBomb, double damageMult = 1.0)
    {
        _host = host;
        _damageMult = damageMult <= 0 ? 1.0 : damageMult;

        if (deathBomb)
        {
            StrikeCount = 5;
            StrikeDuration = 32;
            AimFrames = 10;
            ExplosionFrames = 20;
            FinalFrames = 8;
        }
        else
        {
            StrikeCount = 3;
            StrikeDuration = 40;
            AimFrames = 12;
            ExplosionFrames = 26;
            FinalFrames = 10;
        }

        Name = SpellName;
        TotalFrames = StrikeOffset + StrikeCount * StrikeDuration + FinalFrames;
    }

    public IReadOnlyList<WitherStrike?> Strikes => _strikes;

    public override SpellImpact Impact
    {
        get
        {
            var pulses = new SpellPulse[StrikeCount];
            for (int i = 0; i < StrikeCount; i++)
            {
                pulses[i] = new SpellPulse(
                    StrikeOffset + i * StrikeDuration + AimFrames + 1, 1.0, AimFrames);
            }

            return new SpellImpact(DamagePerStrike * StrikeCount * _damageMult,
                                   TotalFrames, pulses);
        }
    }

    public override void Update()
    {
        if (Done)
            return;

        Timer++;
        if (Timer >= TotalFrames)
        {
            Done = true;
            return;
        }

        if (Timer == 1)
            _host.Bullets.BurstCancelBullets(_host.PlayerX, _host.PlayerY, 72.0, BulletColor.White);

        if (Timer <= StrikeOffset)
            return;

        int combatT = Timer - StrikeOffset;
        if (combatT > StrikeCount * StrikeDuration)
            return;

        int index = (combatT - 1) / StrikeDuration;
        int local = (combatT - 1) % StrikeDuration;
        if (local == 0)
            StartStrike(index);
        else if (local == AimFrames)
            TriggerStrike(index);
    }

    /// <summary>等待中的 Hyperion 在自机身前的位置（源版 `_front_position`）。</summary>
    public (double X, double Y) FrontPosition(int index)
    {
        const double spacing = 38.0;
        double centeredIndex = index - (StrikeCount - 1) / 2.0;
        double x = Math.Clamp(_host.PlayerX + centeredIndex * spacing,
                              28.0, BulletManager.AreaWidth - 28.0);
        double y = Math.Max(46.0, _host.PlayerY - 62.0);
        return (x, y);
    }

    /// <summary>当前正在推进的那一段与段内帧号（不在斩击段时返回 (-1, -1)）。</summary>
    public (int Index, int Local) CombatProgress()
    {
        if (Timer <= StrikeOffset)
            return (-1, -1);

        int combatT = Timer - StrikeOffset;
        if (combatT > StrikeCount * StrikeDuration)
            return (-1, -1);

        int index = Math.Min(StrikeCount - 1, (combatT - 1) / StrikeDuration);
        return (index, (combatT - 1) % StrikeDuration);
    }

    /// <summary>斩击段全部走完之后过了几帧（收尾淡出用）。</summary>
    public int FinalAge => Math.Max(0, Timer - (StrikeOffset + StrikeCount * StrikeDuration));

    private (double X, double Y) ChooseTarget()
    {
        ISpellTarget? best = null;
        double bestDist = double.MaxValue;

        foreach (ISpellTarget target in _host.Targets)
        {
            if (!target.Alive || !target.Attackable)
                continue;
            double dx = target.X - _host.PlayerX;
            double dy = target.Y - _host.PlayerY;
            double d = dx * dx + dy * dy;
            if (d < bestDist)
            {
                bestDist = d;
                best = target;
            }
        }

        // 一个能打的都没有时退成「最近的活物」，再没有就朝正上方放一发
        if (best == null)
        {
            foreach (ISpellTarget target in _host.Targets)
            {
                if (!target.Alive)
                    continue;
                double dx = target.X - _host.PlayerX;
                double dy = target.Y - _host.PlayerY;
                double d = dx * dx + dy * dy;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = target;
                }
            }
        }

        if (best != null)
            return (best.X, best.Y);

        double x = Math.Clamp(_host.PlayerX, 30.0, BulletManager.AreaWidth - 30.0);
        double y = Math.Max(60.0, _host.PlayerY - 300.0);
        return (x, y);
    }

    private void StartStrike(int index)
    {
        while (_strikes.Count <= index)
            _strikes.Add(null);

        (double sx, double sy) = FrontPosition(index);
        (double tx, double ty) = ChooseTarget();
        _strikes[index] = new WitherStrike
        {
            StartX = sx,
            StartY = sy,
            TargetX = tx,
            TargetY = ty,
            Angle = Math.Atan2(ty - sy, tx - sx),
        };
    }

    private void TriggerStrike(int index)
    {
        if (index >= _strikes.Count)
            return;

        WitherStrike? strike = _strikes[index];
        if (strike == null || strike.Triggered)
            return;

        strike.Triggered = true;
        strike.TriggeredAt = Timer;
        DamagePath(strike.StartX, strike.StartY, strike.TargetX, strike.TargetY);
        CancelBulletsAlong(strike.StartX, strike.StartY, strike.TargetX, strike.TargetY);
    }

    private void DamagePath(double sx, double sy, double tx, double ty)
    {
        int damage = (int)Math.Round(DamagePerStrike * _damageMult);
        foreach (ISpellTarget target in _host.Targets)
        {
            if (!target.Alive)
                continue;

            double bodyRadius = Math.Max(10.0, target.Size * 0.85);
            double dist = CollisionMath.PointSegmentDistance(target.X, target.Y, sx, sy, tx, ty);
            if (dist > PathHitRadius + bodyRadius)
                continue;

            if (target.TakeDamage(damage))
                _host.OnSpellKill(target);
        }
    }

    private void CancelBulletsAlong(double sx, double sy, double tx, double ty)
    {
        List<BulletEntity>? targets = null;
        foreach (BulletEntity bullet in _host.Bullets.EnemyBullets)
        {
            if (!bullet.Alive || bullet.CancelTimer > 0 || bullet.Harmless)
                continue;
            if (CollisionMath.PointSegmentDistance(bullet.X, bullet.Y, sx, sy, tx, ty)
                <= PathHitRadius + bullet.CollisionRadius)
            {
                (targets ??= new List<BulletEntity>()).Add(bullet);
            }
        }

        if (targets == null || targets.Count == 0)
            return;

        int stride = Math.Max(1,
            (targets.Count + BulletManager.CancelVisualBudget - 1) / BulletManager.CancelVisualBudget);
        for (int i = 0; i < targets.Count; i++)
            targets[i].StartCancel(sx, sy, 0, null, i % stride == 0);
    }
}

// ---------------------------------------------------------------------------
// 2) 「Salvation」—— FB / Archer 的 Bomb：Terminator 向上射出一道红色射线
// ---------------------------------------------------------------------------

/// <summary>
/// 「Salvation」：Terminator 在自机身前蓄力，随后向上射出一道持续射线；
/// 射线整条道路上的敌弹全部清除、路径上的敌人每帧吃一次帧伤。
///
/// 普通 Bomb：蓄力 16 + 射线 108 + 淡出 16（帧伤 90）；
/// 决死 Bomb：蓄力 12 + 射线 150 + 淡出 14（帧伤 110）。
/// </summary>
public sealed class SalvationCard : PlayerSpellCard
{
    public const string SpellName = "「Salvation」";
    public const double BeamHalfWidth = 26.0;

    private readonly ISpellHost _host;
    private readonly double _damageMult;

    public readonly int ChargeFrames;
    public readonly int BeamFrames;
    public readonly int FadeFrames;
    public readonly int FrameDamage;

    public int BeamOffset => ChargeFrames;

    public SalvationCard(ISpellHost host, bool deathBomb, double damageMult = 1.0)
    {
        _host = host;
        _damageMult = damageMult <= 0 ? 1.0 : damageMult;

        if (deathBomb)
        {
            ChargeFrames = 9;
            BeamFrames = 150;
            FadeFrames = 12;
            FrameDamage = 20;
        }
        else
        {
            ChargeFrames = 12;
            BeamFrames = 108;
            FadeFrames = 14;
            FrameDamage = 18;
        }

        Name = SpellName;
        TotalFrames = ChargeFrames + BeamFrames + FadeFrames;
    }

    public override SpellImpact Impact => new(
        FrameDamage * BeamFrames * _damageMult,
        TotalFrames,
        Array.Empty<SpellPulse>(),
        (BeamOffset, BeamOffset + BeamFrames, 1.0, ChargeFrames));

    /// <summary>射线起点（Terminator / 枪口）：自机正前方，左右留出射线的半宽。</summary>
    public (double X, double Y) BeamOrigin()
    {
        double x = Math.Clamp(_host.PlayerX, BeamHalfWidth,
                              BulletManager.AreaWidth - BeamHalfWidth);
        double y = Math.Max(46.0, _host.PlayerY - 46.0);
        return (x, y);
    }

    public bool BeamActive => Timer >= BeamOffset && Timer < BeamOffset + BeamFrames;

    /// <summary>射线强度（0~1）：蓄力聚光（半亮）→ 射出瞬间到满功率 → 淡出。</summary>
    public double BeamIntensity
    {
        get
        {
            if (Timer < BeamOffset)
                return 0.5 * Timer / Math.Max(1, ChargeFrames);

            int age = Timer - BeamOffset;
            if (age < BeamFrames)
                return 0.85 + 0.15 * Math.Min(1.0, (age + 1) / 8.0);

            int fadeAge = age - BeamFrames;
            return Math.Max(0.0, 0.85 * (1.0 - fadeAge / (double)Math.Max(1, FadeFrames)));
        }
    }

    /// <summary>Terminator 的竖直偏移：蓄力时从自机身前升起、射出后轻微后坐并小幅浮动。</summary>
    public double TerminatorRise
    {
        get
        {
            double rise = Timer < ChargeFrames
                ? (1.0 - Timer / (double)Math.Max(1, ChargeFrames)) * 24.0
                : 0.0;
            double recoil = BeamActive ? 3.0 + Math.Abs(Math.Sin(Timer * 0.55)) * 2.0 : 0.0;
            double bob = Math.Sin(Timer * 0.12) * 2.0;
            return rise + bob + recoil;
        }
    }

    /// <summary>Terminator 的透明度（射线收束之后跟着淡出）。</summary>
    public double TerminatorAlpha
    {
        get
        {
            int beamEnd = BeamOffset + BeamFrames;
            if (Timer < beamEnd)
                return 1.0;
            return Math.Max(0.0, 1.0 - (Timer - beamEnd) / (double)Math.Max(1, FadeFrames));
        }
    }

    public override void Update()
    {
        if (Done)
            return;

        Timer++;
        if (Timer >= TotalFrames)
        {
            Done = true;
            return;
        }

        if (Timer == 1)
            _host.Bullets.BurstCancelBullets(_host.PlayerX, _host.PlayerY, 72.0, BulletColor.White);

        if (!BeamActive)
            return;

        (double x, double y) = BeamOrigin();
        CancelBulletsInBeam(x, y);
        DamageBeamLane(x, y);
    }

    private void CancelBulletsInBeam(double x, double y)
    {
        List<BulletEntity>? targets = null;
        foreach (BulletEntity bullet in _host.Bullets.EnemyBullets)
        {
            if (!bullet.Alive || bullet.CancelTimer > 0 || bullet.Harmless)
                continue;
            if (bullet.Y > y + 6)
                continue;
            if (Math.Abs(bullet.X - x) > BeamHalfWidth + bullet.CollisionRadius)
                continue;
            (targets ??= new List<BulletEntity>()).Add(bullet);
        }

        if (targets == null || targets.Count == 0)
            return;

        int stride = Math.Max(1,
            (targets.Count + BulletManager.CancelVisualBudget - 1) / BulletManager.CancelVisualBudget);
        for (int i = 0; i < targets.Count; i++)
            targets[i].StartCancel(x, y, 0, null, i % stride == 0);
    }

    private void DamageBeamLane(double x, double y)
    {
        int damage = (int)Math.Round(FrameDamage * _damageMult);
        if (damage <= 0)
            return;

        foreach (ISpellTarget target in _host.Targets)
        {
            if (!target.Alive || target.Y > y + 10)
                continue;

            double bodyRadius = Math.Max(10.0, target.Size * 0.85);
            if (Math.Abs(target.X - x) > BeamHalfWidth + bodyRadius)
                continue;

            if (target.TakeDamage(damage))
                _host.OnSpellKill(target);
        }
    }
}

// ---------------------------------------------------------------------------
// 3) 「Soul Whip」—— 重装 Tank 的 Bomb：黑鞭甩向全场敌人
// ---------------------------------------------------------------------------

/// <summary>一条魂鞭：从自机甩向目标点，鞭身是一串重叠的黑 poof。</summary>
public sealed class SoulWhipLash
{
    public int SpawnFrame;
    public double TargetX;
    public double TargetY;
    public ISpellTarget? Enemy;
    public bool Damaging;
    public double Side;
    public double Amp;
    public bool Hit;
}

/// <summary>鞭身折线上的一点：战斗区坐标、进度 s（鞭根 0 → 鞭梢 1）、切线角度（度）。</summary>
public readonly record struct WhipPoint(double X, double Y, double S, double AngleDeg);

/// <summary>
/// 「Soul Whip」：每一波给场上每个敌人各甩两条鞭，敌人少时再补几条朝空地乱甩的
/// 空鞭凑成鞭幕。鞭梢在「伸出」的 18 帧内抽到目标身上，那一刻结算一次重击；
/// 鞭身扫过的敌弹每帧清除一次。
///
/// 普通 Bomb：起手 22 帧，3 波、间隔 38，单鞭 36 帧（伸出 18 / 停留 10 / 收回 8），单次 1200；
/// 决死 Bomb：起手 18 帧，5 波、间隔 34，单鞭 40 帧（18 / 14 / 8），单次 1650。
/// </summary>
public sealed class SoulWhipCard : PlayerSpellCard
{
    public const string SpellName = "「Soul Whip」";

    private const int LashDamagePerEnemy = 2;      // SOUL_WHIP_LASHES_PER_ENEMY
    private const int MinLashes = 6;
    private const int MaxLashes = 8;
    private const double HitRadius = 26.0;
    private const double TouchRadius = 20.0;
    private const double WildMinReach = 280.0;
    private const double CrackFlashRadius = 40.0;
    private const double SpineStep = 14.0;
    private const double BowAmp = 18.0;
    private const int FinalFrames = 8;
    private const int BannerFramesConst = 30;

    private readonly ISpellHost _host;
    private readonly double _damageMult;
    private readonly SpellRandom _rng = new(0x50117A);
    private readonly List<SoulWhipLash> _lashes = new();

    public readonly int WaveCount;
    public readonly int WaveInterval;
    public readonly int FirstWave;
    public readonly int LashFrames;
    public readonly int ExtendFrames;
    public readonly int HoldFrames;
    public readonly int RetractFrames;
    public readonly int Damage;

    private int _spawnedWaves;
    private bool _killedAny;

    public int EnemyHits { get; private set; }
    public bool ShouldRechargeShield => EnemyHits >= 4 || _killedAny;

    public SoulWhipCard(ISpellHost host, bool deathBomb, double damageMult = 1.0)
    {
        _host = host;
        _damageMult = damageMult <= 0 ? 1.0 : damageMult;

        if (deathBomb)
        {
            WaveCount = 5;
            WaveInterval = 34;
            FirstWave = 18;
            LashFrames = 40;
            ExtendFrames = 18;
            HoldFrames = 14;
            Damage = 260;
        }
        else
        {
            WaveCount = 3;
            WaveInterval = 38;
            FirstWave = 22;
            LashFrames = 36;
            ExtendFrames = 18;
            HoldFrames = 10;
            Damage = 240;
        }

        RetractFrames = Math.Max(1, LashFrames - ExtendFrames - HoldFrames);
        Name = SpellName;
        BannerFrames = BannerFramesConst;
        TotalFrames = FirstWave + (WaveCount - 1) * WaveInterval + LashFrames + FinalFrames;
    }

    public IReadOnlyList<SoulWhipLash> Lashes => _lashes;

    public override SpellImpact Impact
    {
        get
        {
            var pulses = new SpellPulse[WaveCount];
            for (int i = 0; i < WaveCount; i++)
            {
                pulses[i] = new SpellPulse(
                    FirstWave + i * WaveInterval + ExtendFrames, 1.0, ExtendFrames);
            }

            return new SpellImpact(Damage * LashDamagePerEnemy * WaveCount * _damageMult,
                                   TotalFrames, pulses);
        }
    }

    public override void Update()
    {
        if (Done)
            return;

        Timer++;
        if (Timer >= TotalFrames)
        {
            Done = true;
            return;
        }

        if (Timer == 1)
            _host.Bullets.BurstCancelBullets(_host.PlayerX, _host.PlayerY, 72.0, BulletColor.White);

        // 目标还活着就跟住它：鞭梢始终朝敌人「现在」的站位抽下去
        foreach (SoulWhipLash lash in _lashes)
        {
            if (lash.Enemy is { Alive: true } enemy)
            {
                lash.TargetX = enemy.X;
                lash.TargetY = enemy.Y;
            }
        }

        while (_spawnedWaves < WaveCount
               && Timer >= FirstWave + _spawnedWaves * WaveInterval)
        {
            SpawnWave();
            _spawnedWaves++;
        }

        // 只留还活着的鞭（源版逐个 age 判断后重建列表）
        for (int i = _lashes.Count - 1; i >= 0; i--)
        {
            SoulWhipLash lash = _lashes[i];
            int age = Timer - lash.SpawnFrame;
            if (age < 0 || age >= LashFrames)
            {
                _lashes.RemoveAt(i);
                continue;
            }

            TickLash(lash, age);
        }
    }

    private void TickLash(SoulWhipLash lash, int age)
    {
        if (lash.Damaging && !lash.Hit && age >= ExtendFrames)
        {
            lash.Hit = true;
            Crack(lash, age);
        }

        CancelBulletsNearLash(lash, age);
    }

    private void SpawnWave()
    {
        var lashes = new List<SoulWhipLash>();
        for (int n = 0; n < LashDamagePerEnemy; n++)
        {
            foreach (ISpellTarget target in _host.Targets)
            {
                if (!target.Alive)
                    continue;
                lashes.Add(MakeEnemyLash(target));
            }
        }

        while (lashes.Count < MinLashes)
            lashes.Add(MakeWildLash());

        int count = Math.Min(lashes.Count, MaxLashes);
        for (int i = 0; i < count; i++)
            _lashes.Add(lashes[i]);
    }

    private SoulWhipLash MakeEnemyLash(ISpellTarget target) => new()
    {
        SpawnFrame = Timer,
        TargetX = target.X,
        TargetY = target.Y,
        Enemy = target,
        Damaging = true,
        Side = _rng.Sign(),
        Amp = _rng.Uniform(BowAmp * 0.7, BowAmp * 1.25),
    };

    private SoulWhipLash MakeWildLash()
    {
        double ox = _host.PlayerX;
        double oy = _host.PlayerY;
        double tx = _rng.Uniform(BulletManager.AreaWidth * 0.1,
                                 BulletManager.AreaWidth * 0.9);
        double ty = _rng.Uniform(30.0, BulletManager.AreaHeight - 40.0);
        double dx = tx - ox;
        double dy = ty - oy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist < WildMinReach)
        {
            if (dist < 1e-3)
            {
                dx = 0.0;
                dy = -1.0;
                dist = 1.0;
            }

            double k = WildMinReach / dist;
            tx = ox + dx * k;
            ty = oy + dy * k;
        }

        return new SoulWhipLash
        {
            SpawnFrame = Timer,
            TargetX = tx,
            TargetY = ty,
            Damaging = false,
            Side = _rng.Sign(),
            Amp = _rng.Uniform(BowAmp * 0.8, BowAmp * 1.3),
        };
    }

    /// <summary>鞭根（自机现在的站位）、单位方向、到目标的距离。</summary>
    private (double Ox, double Oy, double Ux, double Uy, double Dist) LashAim(SoulWhipLash lash)
    {
        double ox = _host.PlayerX;
        double oy = _host.PlayerY;
        double dx = lash.TargetX - ox;
        double dy = lash.TargetY - oy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist < 1e-3)
            return (ox, oy, 0.0, -1.0, 0.0);
        return (ox, oy, dx / dist, dy / dist, dist);
    }

    /// <summary>鞭梢在瞄准线上的位置比例：0 = 还在手心，1 = 已经抽在目标身上。</summary>
    public double LashProgress(int age)
    {
        if (age <= 0)
            return 0.0;
        if (age < ExtendFrames)
            return Math.Pow(age / (double)ExtendFrames, 1.4);
        if (age < ExtendFrames + HoldFrames)
            return 1.0;
        double q = Math.Min(1.0, (age - ExtendFrames - HoldFrames) / (double)RetractFrames);
        return Math.Pow(1.0 - q, 1.5);
    }

    /// <summary>弧深倍数：抽击那几帧整条鞭绷得更弯。</summary>
    private double LashFlail(int age)
    {
        if (age < ExtendFrames)
            return 1.0;
        if (age < ExtendFrames + HoldFrames)
            return 1.45;
        return 0.7;
    }

    /// <summary>鞭梢坐标（只在瞄准线上走）。</summary>
    public (double X, double Y) LashTip(SoulWhipLash lash, int age)
    {
        (double ox, double oy, double ux, double uy, double dist) = LashAim(lash);
        double travel = dist * LashProgress(age);
        return (ox + ux * travel, oy + uy * travel);
    }

    /// <summary>
    /// 鞭身折线：s 从鞭根 0 到鞭梢 1。整条鞭是一道干净的弧，弧深按 sin(π·s) 收在两端
    /// —— 鞭根贴着自机、鞭梢正好落在瞄准点上，中间绷出去的那道弧最鼓。
    /// </summary>
    public List<WhipPoint> LashSpine(SoulWhipLash lash, int age)
    {
        var spine = new List<WhipPoint>();
        (double ox, double oy, double ux, double uy, double dist) = LashAim(lash);
        double length = dist * LashProgress(age);
        if (length <= 1.0)
            return spine;

        int count = Math.Max(2, (int)(length / SpineStep) + 1);
        double amp = lash.Amp * LashFlail(age);

        var pts = new (double X, double Y)[count + 1];
        for (int i = 0; i <= count; i++)
        {
            double s = i / (double)count;
            double off = amp * lash.Side * Math.Sin(Math.PI * s);
            pts[i] = (ox + ux * length * s - uy * off,
                      oy + uy * length * s + ux * off);
        }

        for (int i = 0; i <= count; i++)
        {
            double s = i / (double)count;
            (double ax, double ay) = i + 1 <= count ? pts[i] : pts[i - 1];
            (double bx, double by) = i + 1 <= count ? pts[i + 1] : pts[i];
            double angle = Math.Atan2(by - ay, bx - ax) * 180.0 / Math.PI;
            spine.Add(new WhipPoint(pts[i].X, pts[i].Y, s, angle));
        }

        return spine;
    }

    /// <summary>鞭梢的白高光要不要画（伸出后的那一小段才出现，收回时淡掉）。</summary>
    public double LashTipFlash(int age)
    {
        if (age < ExtendFrames - 2)
            return 0.0;

        int holdEnd = ExtendFrames + HoldFrames;
        if (age < holdEnd)
            return 1.0;

        return Math.Max(0.0, 1.0 - (age - holdEnd) / (double)RetractFrames);
    }

    private void Crack(SoulWhipLash lash, int age)
    {
        (double tipX, double tipY) = LashTip(lash, age);
        ISpellTarget? enemy = lash.Enemy;
        if (enemy is { Alive: true })
        {
            double bodyRadius = Math.Max(10.0, enemy.Size * 0.85);
            double gap = Math.Sqrt(Math.Pow(enemy.X - tipX, 2) + Math.Pow(enemy.Y - tipY, 2));
            if (gap <= HitRadius + bodyRadius)
            {
                EnemyHits++;
                int damage = (int)Math.Round(Damage * _damageMult);
                if (damage > 0 && enemy.TakeDamage(damage))
                {
                    _killedAny = true;
                    _host.OnSpellKill(enemy);
                }
            }
        }

        _host.Bullets.BurstCancelBullets(tipX, tipY, CrackFlashRadius, BulletColor.White);
    }

    private void CancelBulletsNearLash(SoulWhipLash lash, int age)
    {
        (double ox, double oy, double ux, double uy, double dist) = LashAim(lash);
        double travel = dist * LashProgress(age);
        if (travel <= 1.0)
            return;

        double tx = ox + ux * travel;
        double ty = oy + uy * travel;
        double tol = TouchRadius + lash.Amp;
        double minX = Math.Min(ox, tx) - tol;
        double maxX = Math.Max(ox, tx) + tol;
        double minY = Math.Min(oy, ty) - tol;
        double maxY = Math.Max(oy, ty) + tol;

        List<BulletEntity>? targets = null;
        foreach (BulletEntity bullet in _host.Bullets.EnemyBullets)
        {
            if (!bullet.Alive || bullet.CancelTimer > 0 || bullet.Harmless)
                continue;
            if (bullet.X < minX || bullet.X > maxX || bullet.Y < minY || bullet.Y > maxY)
                continue;
            if (CollisionMath.PointSegmentDistance(bullet.X, bullet.Y, ox, oy, tx, ty)
                <= tol + bullet.CollisionRadius)
            {
                (targets ??= new List<BulletEntity>()).Add(bullet);
            }
        }

        if (targets == null || targets.Count == 0)
            return;

        int stride = Math.Max(1,
            (targets.Count + BulletManager.CancelVisualBudget - 1) / BulletManager.CancelVisualBudget);
        for (int i = 0; i < targets.Count; i++)
            targets[i].StartCancel(tx, ty, 0, null, i % stride == 0);
    }
}

// ---------------------------------------------------------------------------
// 4) 霜焰「Absolute Zero」—— Frozen Blaze 的 Bomb：全场冻结 + 霜焰扩散环
// ---------------------------------------------------------------------------

public sealed class FrostWave
{
    public int SpawnFrame;
    public double MaxRadius;
    public double CurrentRadius;
    public readonly HashSet<ISpellTarget> HitTargets = new(ReferenceEqualityComparer.Instance);
}

/// <summary>
/// 霜焰「Absolute Zero」：释放瞬间冻结全场敌弹并爆发初段寒潮，随后从释放中心
/// 扩散多波霜焰冲击环，扫过之处粉碎敌弹并造成高额范围伤害。
/// </summary>
public sealed class AbsoluteZeroCard : PlayerSpellCard
{
    public const string SpellName = "霜焰「Absolute Zero」";

    private static readonly BulletColor FrostAccent = new(144, 210, 255);
    private const double InitialClearRadius = 100.0;
    private const int FinalFrames = 16;
    private const int BannerFramesConst = 30;

    private readonly ISpellHost _host;
    private readonly double _damageMult;
    private readonly List<FrostWave> _waves = new();
    private int _spawnedWaves;

    public readonly int FreezeFrames;
    public readonly int WaveCount;
    public readonly int WaveInterval;
    public readonly int WaveDuration;
    public readonly int PulseDamage;

    public double OriginX { get; private set; }
    public double OriginY { get; private set; }
    public IReadOnlyList<FrostWave> Waves => _waves;
    public bool FreezeActive => !Done && Timer > 0 && Timer <= FreezeFrames;

    public AbsoluteZeroCard(ISpellHost host, bool deathBomb, double damageMult = 1.0)
    {
        _host = host;
        _damageMult = damageMult <= 0 ? 1.0 : damageMult;

        if (deathBomb)
        {
            FreezeFrames = 54;
            WaveCount = 4;
            WaveInterval = 22;
            WaveDuration = 28;
            PulseDamage = 660;
        }
        else
        {
            FreezeFrames = 45;
            WaveCount = 3;
            WaveInterval = 24;
            WaveDuration = 28;
            PulseDamage = 580;
        }

        OriginX = host.PlayerX;
        OriginY = host.PlayerY;
        Name = SpellName;
        BannerFrames = BannerFramesConst;
        TotalFrames = FreezeFrames + (WaveCount - 1) * WaveInterval + WaveDuration + FinalFrames;
    }

    public override SpellImpact Impact
    {
        get
        {
            var pulses = new SpellPulse[WaveCount + 1];
            pulses[0] = new SpellPulse(1, 0.85, 0);
            for (int i = 0; i < WaveCount; i++)
                pulses[i + 1] = new SpellPulse(FreezeFrames + i * WaveInterval, 1.0, 8);
            return new SpellImpact(PulseDamage * WaveCount * _damageMult, TotalFrames, pulses);
        }
    }

    public override void Update()
    {
        if (Done)
            return;

        Timer++;
        if (Timer >= TotalFrames)
        {
            Done = true;
            return;
        }

        if (Timer == 1)
        {
            OriginX = _host.PlayerX;
            OriginY = _host.PlayerY;
            _host.Bullets.BurstCancelBullets(OriginX, OriginY, InitialClearRadius, FrostAccent);
        }

        if (Timer <= FreezeFrames)
            _host.Bullets.EnemyFreezeFrames = Math.Max(_host.Bullets.EnemyFreezeFrames, 2);

        while (_spawnedWaves < WaveCount && Timer >= FreezeFrames + _spawnedWaves * WaveInterval)
        {
            double maxRadius = _spawnedWaves == WaveCount - 1
                ? 760.0
                : 520.0 + _spawnedWaves * 110.0;
            _waves.Add(new FrostWave
            {
                SpawnFrame = Timer,
                MaxRadius = maxRadius,
            });
            _spawnedWaves++;
        }

        for (int i = _waves.Count - 1; i >= 0; i--)
        {
            FrostWave wave = _waves[i];
            int age = Timer - wave.SpawnFrame;
            if (age < 0 || age > WaveDuration)
            {
                _waves.RemoveAt(i);
                continue;
            }

            double t = age / (double)WaveDuration;
            double eased = 1.0 - Math.Pow(1.0 - t, 2.2);
            wave.CurrentRadius = wave.MaxRadius * eased;
            CancelBulletsInRadius(OriginX, OriginY, wave.CurrentRadius);
            DamageInRadius(OriginX, OriginY, wave.CurrentRadius, wave.HitTargets);
        }
    }

    private void DamageInRadius(double cx, double cy, double radius, HashSet<ISpellTarget>? hitSet)
    {
        int damage = (int)Math.Round(PulseDamage * _damageMult);
        if (damage <= 0)
            return;

        foreach (ISpellTarget target in _host.Targets)
        {
            if (!target.Alive)
                continue;
            if (hitSet != null && hitSet.Contains(target))
                continue;

            double bodyRadius = Math.Max(10.0, target.Size * 0.85);
            double dx = target.X - cx;
            double dy = target.Y - cy;
            double reach = radius + bodyRadius;
            if (dx * dx + dy * dy > reach * reach)
                continue;

            hitSet?.Add(target);
            if (target.TakeDamage(damage))
                _host.OnSpellKill(target);
        }
    }

    private void CancelBulletsInRadius(double cx, double cy, double radius)
    {
        List<BulletEntity>? targets = null;
        foreach (BulletEntity bullet in _host.Bullets.EnemyBullets)
        {
            if (!bullet.Alive || bullet.CancelTimer > 0 || bullet.Harmless)
                continue;
            double dx = bullet.X - cx;
            double dy = bullet.Y - cy;
            double reach = radius + bullet.CollisionRadius;
            if (dx * dx + dy * dy <= reach * reach)
                (targets ??= new List<BulletEntity>()).Add(bullet);
        }

        if (targets == null || targets.Count == 0)
            return;

        int stride = Math.Max(1,
            (targets.Count + BulletManager.CancelVisualBudget - 1) / BulletManager.CancelVisualBudget);
        for (int i = 0; i < targets.Count; i++)
            targets[i].StartCancel(cx, cy, 0, FrostAccent, i % stride == 0);
    }
}
