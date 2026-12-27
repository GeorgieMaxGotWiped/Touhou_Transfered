using System;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Core.Player;

namespace TouhouTransfered.Core.Combat;

/// <summary>被击破目标的身份（源版 `_reward_enemy_kill` / `_target_damage_mult` 的分支依据）。</summary>
public enum KillKind
{
    /// <summary>普通小怪（含道中杂兵）。</summary>
    Minion,

    /// <summary>道中 Boss（源版 `stage.mid_boss`，或 drop_group 里点了 MidBoss 的）。</summary>
    MidBoss,

    /// <summary>关底 Boss。</summary>
    Boss,
}

/// <summary>一次击破结算的增量，由调用方写进 RunState / 背包 / 提示。</summary>
public readonly record struct KillReward(int Coins, int Lives, int Bombs, double ShadowGain);

/// <summary>
/// 装备被动效果在**一关之内**的运行时形态，逐条对齐源版 `menu.py` 里
/// `self.item_effects[...]` 的 22 个消费点（聚合本身在 <see cref="ItemEffects"/>）。
///
/// 放在 Core 的理由：这些判定（命中抵消的概率、击杀计数、关卡开始/结束加成、
/// 擦弹减速）全是纯数值与状态机，跟画面无关；渲染层只读结果。
///
/// 两处「照抄源版但结果反直觉」的地方，注释里都标了，别当 bug 改：
///   · 移速加成不改变本帧位移（源版改的是 `player.speed`，而 `vx/vy` 在
///     `handle_input` 里已经用基础速度算完了，下一帧又被重置）
///   · `graze_shield` 在源版里是预留键，从头到尾没有消费点
/// </summary>
public sealed class BattleEffects
{
    /// <summary>源版 `int(cfg.FPS * 10)`：Arack / Spider Artifact 在失机后的 10 秒窗口。</summary>
    public const int ArtifactWindowFrames = 600;

    /// <summary>Bonzo's Mask 首次被弹给的无敌帧数（源版 `cfg.FPS * 3`）。</summary>
    public const int FirstHitInvincibleFrames = 180;

    /// <summary>嗜血爆发（Sword of Bad Health）期间友方伤害加成百分点。</summary>
    public const double BadHealthDamagePct = 200.0;

    private readonly ItemEffects _eff;

    public BattleEffects(ItemEffects? effects, int stageNum = 1, bool itemFree = false)
        : this(effects, stageNum, itemFree, null)
    {
    }

    public BattleEffects(ItemEffects? effects, int stageNum, bool itemFree, string? characterKey)
    {
        _eff = effects ?? ItemEffects.Empty();
        StageNum = stageNum;
        ItemFree = itemFree;
        CharacterKey = characterKey != null ? CharacterAbilityState.Normalize(characterKey) : null;
    }

    /// <summary>没有装备（调试直开战斗、Ex 面、练习模式）时的空效果。</summary>
    public static BattleEffects None(int stageNum = 1, bool itemFree = true, string? characterKey = null) =>
        new(null, stageNum, itemFree, characterKey);

    public int StageNum { get; }

    /// <summary>当前自机键（仅用于 Frozen Blaze 的 Bling Armor 装备放大）。</summary>
    public string? CharacterKey { get; }

    /// <summary>Frozen Blaze 专属被动 Bling Armor：正篇生效，百分比装备词条 ×1.20。</summary>
    public bool BlingArmorActive => !ItemFree && CharacterKey == "frozen_blaze";

    /// <summary>源版 `stage.items_disabled`：Ex 面不吃装备、也不产生掉落。</summary>
    public bool ItemFree { get; }

    public ItemEffects Raw => _eff;

    // ---- 关卡内累积状态（源版 PlayingState 的同名字段） ----

    /// <summary>击杀累积的伤害加成（源版 `shadow_damage`，本关内不清）。</summary>
    public double ShadowDamage { get; private set; }

    /// <summary>本关击杀数（源版 `kill_counter`，Sheep 系每 50 杀发奖）。</summary>
    public int KillCounter { get; private set; }

    /// <summary>本关失去的残机数（Nel 套装 / Tarantula Helmet 判定用）。</summary>
    public int LivesLostThisStage { get; private set; }

    /// <summary>Bonzo's Mask 的「每关第一次」是否已经用掉。</summary>
    public bool FirstHitShieldUsed { get; private set; }

    /// <summary>Spider Artifact 的 10 秒窗口（失机时置 600，逐帧递减）。</summary>
    public int SpiderTimer { get; private set; }

    /// <summary>嗜血爆发剩余帧（C 技能；伤害 +200%）。</summary>
    public int BadHealthTimer { get; set; }

    /// <summary>Arack 的 10 秒窗口（失机后伤害加成生效期）。</summary>
    public int ArackTimer { get; set; }

    // ---- 取值 ----

    public static bool IsBlingScaledKey(string key) => key is
        "damage_pct" or "minion_damage_pct" or "bomb_damage_pct" or
        "speed_pct" or "high_speed_pct" or "graze_speed_pct" or
        "tracking_damage_pct" or "non_tracking_damage_pct" or "tracking_high_speed_damage_pct" or
        "midboss_damage_pct" or "wither_damage_pct" or "arack_pct" or
        "kill_small_damage_pct" or "kill_boss_damage_pct" or "fixed_double_damage_chance";

    public double Num(string key)
    {
        if (ItemFree)
            return 0.0;
        double val = _eff.Number(key);
        if (BlingArmorActive && val > 0.0 && IsBlingScaledKey(key))
            val *= CharacterAbilityState.FbBlingArmorMult;
        return val;
    }

    /// <summary>布尔项：Ex 面一律 false。</summary>
    public bool Flag(string key) => !ItemFree && _eff.Flag(key);

    /// <summary>乘算项（`hitbox_scale` 等）：Ex 面回落到中性值 1。</summary>
    private double Mult(string key) => ItemFree ? 1.0 : _eff.Number(key);

    // ---- 判定 / 移动 ----

    /// <summary>源版 `player.hitbox_radius = PLAYER_HITBOX_RADIUS * hitbox_scale`。</summary>
    public double HitboxRadius => PlayerState.DefaultHitboxRadius * Mult("hitbox_scale");

    /// <summary>装备移速倍率，在自机根据输入计算位移前应用。</summary>
    public double SpeedMultiplier(bool focused, bool nearGraze)
    {
        double mult = 1.0 + Num("speed_pct") / 100.0;
        if (!focused)
            mult += Num("high_speed_pct") / 100.0;
        if (Num("graze_speed_pct") > 0 && nearGraze)
            mult += Num("graze_speed_pct") / 100.0;
        return mult;
    }

    /// <summary>擦弹减速是否启用（源版 `graze_slow_pct &gt; 0` 才逐帧扫弹）。</summary>
    public bool GrazeSlowActive => Num("graze_slow_pct") > 0;

    /// <summary>源版 `_apply_graze_slow`：低速时擦弹范围内的敌弹压慢，离开后按 0.12 次幂拉回。</summary>
    public void ApplyGrazeSlow(BulletManager manager, double px, double py,
                               double grazeRadius, bool focused) =>
        ApplySlowAura(manager, px, py, grazeRadius, focused);

    /// <summary>
    /// 统一减速光环：兼容 Scarf's Studies 低速擦弹减速与 Frozen Blaze 冰焰光环减速（叠加封顶 35%）。
    /// </summary>
    public void ApplySlowAura(BulletManager manager, double px, double py,
                              double grazeRadius, bool focused,
                              double fbAuraRadius = 0.0, double fbSlowPct = 0.0)
    {
        double scarfSlow = focused ? Num("graze_slow_pct") : 0.0;
        if (scarfSlow <= 0.0 && fbSlowPct <= 0.0)
            return;

        double grazeR2 = grazeRadius * grazeRadius;
        double fbR2 = fbAuraRadius * fbAuraRadius;

        foreach (BulletEntity b in manager.EnemyBullets)
        {
            if (!b.Alive || b.CancelTimer > 0 || b.Harmless)
                continue;

            double baseSpeed = b.BaseSpeed;
            if (baseSpeed <= 0.0)
                continue;

            double cur = Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy);
            if (cur <= 0.01)
                continue;

            double dx = b.X - px;
            double dy = b.Y - py;
            double distSq = dx * dx + dy * dy;

            double totalSlow = 0.0;
            if (scarfSlow > 0.0 && distSq <= grazeR2)
                totalSlow += scarfSlow;
            if (fbSlowPct > 0.0 && fbAuraRadius > 0.0 && distSq <= fbR2)
                totalSlow += fbSlowPct;

            if (totalSlow > 0.0)
            {
                totalSlow = Math.Min(CharacterAbilityState.MaxCombinedSlowPct, totalSlow);
                if (!b.AuraSlowed)
                {
                    b.AuraSlowed = true;
                    b.AuraPreSlowSpeed = Math.Max(baseSpeed, cur);
                }
                double refSpeed = b.AuraPreSlowSpeed > 0.0 ? b.AuraPreSlowSpeed : baseSpeed;
                double target = refSpeed * (1.0 - totalSlow / 100.0);
                if (cur > target)
                {
                    double k = target / cur;
                    b.Vx *= k;
                    b.Vy *= k;
                }
            }
            else if (b.AuraSlowed)
            {
                double refSpeed = b.AuraPreSlowSpeed > 0.0 ? b.AuraPreSlowSpeed : baseSpeed;
                if (cur < refSpeed * 0.99)
                {
                    double ratio = refSpeed / cur;
                    double k = Math.Min(ratio, Math.Pow(ratio, 0.18));
                    b.Vx *= k;
                    b.Vy *= k;
                }
                else
                {
                    b.AuraSlowed = false;
                }
            }
        }
    }

    // ---- 自机射击 ----

    /// <summary>源版 `_weapon_damage` 里的百分比部分（不含机体整体系数）。</summary>
    public double DamagePct
    {
        get
        {
            double pct = Num("damage_pct") + ShadowDamage;
            if (BadHealthTimer > 0)
                pct += BadHealthDamagePct;
            if (ArackTimer > 0)
                pct += Num("arack_pct");
            return pct;
        }
    }

    public double TrackingDamagePct => Num("tracking_damage_pct");
    public double NonTrackingDamagePct => Num("non_tracking_damage_pct");
    public double TrackingHighSpeedDamagePct => Num("tracking_high_speed_damage_pct");

    /// <summary>Loving 前缀：固定弹条数增减。</summary>
    public int FixedBulletAdd => (int)Num("fixed_bullet_add");

    /// <summary>Loving 前缀：追踪弹列数增减。</summary>
    public int TrackingBulletAdd => (int)Num("tracking_bullet_add");

    /// <summary>Terminator 前缀：直接覆盖散射夹角（源版 4.5° 高速 / 0.5° 低速）。</summary>
    public bool Terminator => Flag("terminator");

    /// <summary>Necrotic 前缀：低速下固定弹掷双倍伤害的概率（%）。</summary>
    public double FixedDoubleDamageChance => Num("fixed_double_damage_chance");

    // ---- Bomb / 被弹 ----

    public double BombDamageMult => 1.0 + Num("bomb_damage_pct") / 100.0;

    /// <summary>Hyperion：决死 Bomb 消耗 2 张时返还 1 张。</summary>
    public bool DeathBombRefund => Num("deathbomb_refund") > 0;

    /// <summary>源版 `_on_player_hit` 第一关：Heavy Armor 概率免疫。</summary>
    public bool TryCancelHit(Random rng)
    {
        double chance = Num("hit_cancel_chance");
        return chance > 0 && rng.NextDouble() * 100.0 < chance;
    }

    /// <summary>源版 `_on_player_hit` 第二关：Bonzo's Mask 每关首次被弹给 3 秒无敌。</summary>
    public bool TryFirstHitShield()
    {
        if (!Flag("first_hit_invincible") || FirstHitShieldUsed)
            return false;

        FirstHitShieldUsed = true;
        return true;
    }

    /// <summary>源版 `_on_player_hit` 第三关：Spider Artifact 十秒内再被弹 → 改为失 1B 放 Bomb。</summary>
    public bool TrySpiderArtifact() => Flag("spider_artifact") && SpiderTimer > 0;

    // ---- 关卡开始 / 结束 ----

    /// <summary>源版 `_apply_stage_start_bonuses` 的残机 / 符卡增量。</summary>
    public (int Lives, int Bombs) StageStartBonus() =>
        ((int)Num("start_lives"), (int)Num("start_bombs"));

    /// <summary>
    /// 源版关卡结束的两条加成：
    ///   · Necromancer Lord Leggings —— 本关没失过残机 → +残机 / +Bomb
    ///   · Tarantula Helmet —— 本关失残机数 &gt; 1 → +1 Bomb
    /// </summary>
    public (int Lives, int Bombs) StageEndBonus()
    {
        int lives = 0;
        int bombs = 0;

        if (LivesLostThisStage <= 0)
        {
            lives += (int)Num("end_no_hit_lives");
            bombs += (int)Num("end_no_hit_bombs");
        }

        if (LivesLostThisStage > 1)
            bombs += (int)Num("end_lost_over1_bombs");

        return (lives, bombs);
    }

    /// <summary>源版 `_apply_stage_start_bonuses` 里被重置的那批计数。</summary>
    public void ResetForStage()
    {
        LivesLostThisStage = 0;
        FirstHitShieldUsed = false;
        KillCounter = 0;
        ShadowDamage = 0.0;
        SpiderTimer = 0;
        BadHealthTimer = 0;
        ArackTimer = 0;
    }

    /// <summary>源版 `_player_die` 里的两处窗口重置。</summary>
    public void OnMiss()
    {
        RecordLifeLoss();
        ArackTimer = ArtifactWindowFrames;
        SpiderTimer = ArtifactWindowFrames;
    }

    public void RecordLifeLoss() => LivesLostThisStage++;

    /// <summary>Spider Artifact 触发后清窗口（源版 `self.spider_timer = 0`）。</summary>
    public void ConsumeSpider() => SpiderTimer = 0;

    /// <summary>逐帧递减三个计时器（源版 `_update_c_skills` 开头那几行）。</summary>
    public void TickTimers()
    {
        if (BadHealthTimer > 0)
            BadHealthTimer--;
        if (ArackTimer > 0)
            ArackTimer--;
        if (SpiderTimer > 0)
            SpiderTimer--;
    }

    // ---- 击破结算 ----

    /// <summary>
    /// 源版 `_reward_enemy_kill` 的数值部分：击杀计数、每 50 杀的奖惩、
    /// 击杀金币、`shadow_damage` 累积。掉落掷骰与掉落物另行处理。
    /// </summary>
    public KillReward OnKill(KillKind kind, bool isWither = false)
    {
        if (ItemFree)
            return default;

        KillCounter++;

        int lives = 0;
        int bombs = 0;
        if (KillCounter % 50 == 0)
        {
            if (Num("kill50_bombs") > 0)
                bombs += 1;
            if (Num("kill50_lives") > 0)
                lives += 1;
        }

        int coins = 0;
        double shadow;
        if (kind == KillKind.Boss)
        {
            shadow = Num("kill_boss_damage_pct");
            coins += (int)Num("kill_boss_coins");
        }
        else if (kind == KillKind.MidBoss)
        {
            shadow = Num("kill_boss_damage_pct");
            coins += (int)Num("kill_midboss_coins");
        }
        else
        {
            shadow = Num("kill_small_damage_pct");
            coins += (int)Num("kill_small_coins");
        }

        ShadowDamage += shadow;
        return new KillReward(coins, lives, bombs, shadow);
    }

    /// <summary>源版 `_target_damage_mult`：按目标身份叠乘伤害。</summary>
    public double TargetDamageMult(KillKind kind, bool isWither)
    {
        double mult = 1.0;
        if (kind == KillKind.Minion)
            mult *= 1.0 + Num("minion_damage_pct") / 100.0;
        else
        {
            if (kind == KillKind.MidBoss)
                mult *= 1.0 + Num("midboss_damage_pct") / 100.0;
            if (isWither)
                mult *= 1.0 + Num("wither_damage_pct") / 100.0;
        }

        return mult;
    }

    // ---- 掉落 ----

    public double DropRateMult => ItemFree ? 0.0 : Mult("drop_rate_mult");
    public double EpicDropRateMult => ItemFree ? 0.0 : Mult("epic_drop_rate_mult");

    /// <summary>SkyBlock Coin 的金币量倍率（源版 `coin_drop_pct`）。</summary>
    public double CoinValueMult => 1.0 + Num("coin_drop_pct") / 100.0;
}
