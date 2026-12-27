using System;

namespace TouhouTransfered.Core.Player;

/// <summary>
/// 四台自机在战斗中的原生职业/流派能力描述（选人界面与结算界面共用）。
/// </summary>
public sealed class CharacterAbilityProfile
{
    public string StatsLine { get; init; } = string.Empty;
    public string WeaponLine { get; init; } = string.Empty;
    public string PassiveLine { get; init; } = string.Empty;
    public string BombLine { get; init; } = string.Empty;
}

/// <summary>
/// 四台自机的原生职业被动与成长状态（纯 Core 逻辑，帧锁定，无 Godot 依赖）。
///
/// 按 Hypixel Skyblock 地下城流派区分：
///   · Mage（魔法使）：RCM/LCM 切换、擦弹蓄魔与 C 技能 +1 次、Wither Shield
///   · Archer（弓手）：Double Shot 双发、Bouncy Arrows 弹射、高爆箭、低速专注
///   · Tank（重装）：AOTS 叠伤、可充能石盾与 Seismic Wave、36 帧 1B 决死、Soul Whip 续盾
///   · Frozen Blaze（冰焰）：Frozen Blazing Aura 光环灼烧与减速、Bling Armor 装备放大、霜焰「Absolute Zero」
/// </summary>
public sealed class CharacterAbilityState
{
    // --- Mage ---
    public const int MageManaThreshold = 250;
    public const int MageMaxManaBombsPerStage = 2;
    public const int MageWitherShieldDuration = 45;
    public const int MageExtraCSkillCharges = 1;

    // --- Archer ---
    public const int ArcherFocusMaxFrames = 90;
    public const double ArcherFocusMaxBonusPct = 20.0;
    public const int ArcherDoubleShotDelay = 2;

    // --- Tank ---
    public const int TankAxeMaxStacks = 10;
    public const double TankAxePerStackBonus = 0.065; // 满 10 层 +65%，即 0.7 -> 1.155
    public const int TankAxeDecayDelay = 90;
    public const int TankAxeDecayStep = 18;
    public const int TankDeathWindowFrames = 36;
    public const int TankStoneShieldInvincibleFrames = 90;
    public const double TankSeismicCancelRadius = 155.0;
    public const double TankSeismicDamageRadius = 185.0;
    public const double TankSeismicDamage = 600.0;
    public const int TankCleanSpellsPerRecharge = 2;

    // --- Frozen Blaze ---
    public const double FbBlingArmorMult = 1.20;
    public const double FbFocusArrowDamageMult = 1.30;
    public const double FbAuraBaseRadius = 74.0;
    public const double FbAuraTier2Radius = 80.0;
    public const double FbAuraFocusRadius = 88.0;
    public const double FbAuraFullPowerRadius = 96.0;
    public const double FbAuraSlowPct = 12.0;
    public const double MaxCombinedSlowPct = 35.0;
    public const int FbBurnInterval = 12;
    public const double FbBurnBaseDamage = 18.0;
    public const double FbBurnMaxDamage = 36.0;

    public string Key { get; private set; }

    // Mage 状态
    public int Mana { get; private set; }
    public int ManaBombsThisStage { get; private set; }
    public int WitherShieldFrames { get; private set; }

    // Archer 状态
    public int ArcherFocusFrames { get; private set; }
    private int _archerFocusGrace;

    // Tank 状态
    public bool StoneShield { get; private set; }
    public int AxeStacks { get; private set; }
    private int _axeDecayTimer;
    private int _axeStackCooldown;
    public int TankCleanSpellProgress { get; private set; }
    public int SeismicWaveFrames { get; private set; }
    public double SeismicWaveX { get; private set; }
    public double SeismicWaveY { get; private set; }
    public double SeismicWaveRadius { get; private set; }

    // Frozen Blaze 状态
    public double AuraRadius { get; private set; }
    public int AuraBurnTimer { get; private set; }
    public int AuraAge { get; private set; }

    public CharacterAbilityState(string? key)
    {
        Key = Normalize(key);
        Reset();
    }

    public static string Normalize(string? key) => PlayerShotSpec.Normalize(key);

    public void SwitchCharacter(string? key)
    {
        Key = Normalize(key);
        Reset();
    }

    public void Reset()
    {
        Mana = 0;
        ManaBombsThisStage = 0;
        WitherShieldFrames = 0;
        ArcherFocusFrames = 0;
        _archerFocusGrace = 0;
        StoneShield = Key == "tank";
        AxeStacks = 0;
        _axeDecayTimer = 0;
        _axeStackCooldown = 0;
        TankCleanSpellProgress = 0;
        SeismicWaveFrames = 0;
        SeismicWaveRadius = 0;
        AuraRadius = Key == "frozen_blaze" ? FbAuraBaseRadius : 0.0;
        AuraBurnTimer = 0;
        AuraAge = 0;
    }

    public double ArcherFocusBonusPct =>
        Key == "archer"
            ? ArcherFocusMaxBonusPct * (ArcherFocusFrames / (double)ArcherFocusMaxFrames)
            : 0.0;

    /// <summary>Tank 的 AOTS 叠伤倍率（乘在固定斧弹上，1.0 ~ 1.60）。</summary>
    public double TankAxeBonusMult =>
        Key == "tank" ? 1.0 + AxeStacks * TankAxePerStackBonus : 1.0;

    public bool IsFrozenBlaze => Key == "frozen_blaze";

    /// <summary>
    /// 推进一帧；返回本帧需要触发的 Frozen Blaze 冰焰灼烧基础伤害（0 = 本帧不跳伤）。
    /// </summary>
    public double Tick(bool focused, int power)
    {
        if (WitherShieldFrames > 0)
            WitherShieldFrames--;

        if (SeismicWaveFrames > 0)
            SeismicWaveFrames--;

        if (Key == "archer")
        {
            if (!focused)
            {
                ArcherFocusFrames = Math.Max(0, ArcherFocusFrames - 2);
                _archerFocusGrace = 0;
            }
            else if (_archerFocusGrace > 0)
            {
                _archerFocusGrace--;
            }
            else
            {
                ArcherFocusFrames = Math.Max(0, ArcherFocusFrames - 1);
            }
        }

        if (Key == "tank")
        {
            if (_axeStackCooldown > 0)
                _axeStackCooldown--;
            if (AxeStacks > 0)
            {
                if (_axeDecayTimer > 0)
                {
                    _axeDecayTimer--;
                }
                else
                {
                    AxeStacks--;
                    _axeDecayTimer = TankAxeDecayStep;
                }
            }
        }

        if (Key == "frozen_blaze")
        {
            AuraAge++;
            double targetRadius = power >= PlayerShotEmitter.MaxPower
                ? FbAuraFullPowerRadius
                : (focused || power >= 300
                    ? FbAuraFocusRadius
                    : (power >= 200 ? FbAuraTier2Radius : FbAuraBaseRadius));
            AuraRadius = targetRadius;

            AuraBurnTimer++;
            if (AuraBurnTimer >= FbBurnInterval)
            {
                AuraBurnTimer = 0;
                double t = Math.Clamp(power / (double)PlayerShotEmitter.MaxPower, 0.0, 1.0);
                return FbBurnBaseDamage + (FbBurnMaxDamage - FbBurnBaseDamage) * t;
            }
        }

        return 0.0;
    }

    /// <summary>本帧发生自机弹命中时更新专注 / AOTS 叠层。</summary>
    public void OnPlayerBulletHit(bool focused, bool isHoming)
    {
        if (Key == "archer" && focused)
        {
            ArcherFocusFrames = Math.Min(ArcherFocusMaxFrames, ArcherFocusFrames + 4);
            _archerFocusGrace = 16;
        }
        else if (Key == "tank" && !isHoming)
        {
            _axeDecayTimer = TankAxeDecayDelay;
            if (_axeStackCooldown <= 0 && AxeStacks < TankAxeMaxStacks)
            {
                AxeStacks++;
                _axeStackCooldown = 4;
            }
        }
    }

    /// <summary>Mage 擦弹蓄魔：每满 250 魔力返还 1B（每面最多 2 次，超出部分转高额加分）。</summary>
    public (int Bombs, int OverflowCount) OnGraze(int count)
    {
        if (Key != "mage" || count <= 0)
            return (0, 0);

        Mana += count;
        int bombs = 0;
        int overflow = 0;
        while (Mana >= MageManaThreshold)
        {
            Mana -= MageManaThreshold;
            if (ManaBombsThisStage < MageMaxManaBombsPerStage)
            {
                ManaBombsThisStage++;
                bombs++;
            }
            else
            {
                overflow++;
            }
        }
        return (bombs, overflow);
    }

    /// <summary>Mage Wither Impact 结束时开启 Wither Shield。</summary>
    public void GrantWitherShield()
    {
        if (Key == "mage")
            WitherShieldFrames = MageWitherShieldDuration;
    }

    /// <summary>Tank 受击时尝试消耗石盾并起跳地震波，同时清空当前 AOTS 叠层。</summary>
    public bool TryConsumeStoneShield(double x, double y)
    {
        if (Key != "tank" || !StoneShield)
            return false;

        StoneShield = false;
        AxeStacks = 0;
        _axeDecayTimer = 0;
        TankCleanSpellProgress = 0;
        TriggerSeismicWaveFx(x, y, TankSeismicDamageRadius);
        return true;
    }

    public void TriggerSeismicWaveFx(double x, double y, double radius)
    {
        SeismicWaveX = x;
        SeismicWaveY = y;
        SeismicWaveRadius = radius;
        SeismicWaveFrames = 24;
    }

    /// <summary>Tank 无伤（no hit / no bomb / no C / no 盾）收取一张 Boss 符卡时累计充能，满 2 张重铸石盾。</summary>
    public bool OnCleanSpellCapture()
    {
        if (Key != "tank" || StoneShield)
            return false;
        TankCleanSpellProgress++;
        if (TankCleanSpellProgress >= TankCleanSpellsPerRecharge)
        {
            TankCleanSpellProgress = 0;
            StoneShield = true;
            return true;
        }
        return false;
    }

    public static CharacterAbilityProfile ProfileOf(string? key) => Normalize(key) switch
    {
        "mage" => new CharacterAbilityProfile
        {
            StatsLine = "移速 6.0 / 2.2   初始 3 命 4 B   [5 弹道穿透]",
            WeaponLine = "高速 RCM 冰镰蝙蝠铺场；低速收起双翼切 LCM 聚焦射线",
            PassiveLine = "被动：C 技能次数 +1；低速擦弹满 250 魔力 +1B（每面限 2 次）",
            BombLine = "符卡：神剑「Wither Impact」（结束后附带 45 帧护盾）",
        },
        "archer" => new CharacterAbilityProfile
        {
            StatsLine = "移速 8.0 / 2.0   初始 3 命 3 B   [5 弹道高伤]",
            WeaponLine = "Double Shot 概率连射 + 箭矢弹射 + 爆炸箭范围爆破",
            PassiveLine = "被动：低速持续命中叠狙击增伤（最高 +20%）",
            BombLine = "符卡：「Salvation」（高爆发穿透光束）",
        },
        "tank" => new CharacterAbilityProfile
        {
            StatsLine = "移速 4.5 / 1.8   初始 4 命 3 B   [穿透飞斧 + 追踪]",
            WeaponLine = "AOTS 连续命中叠伤（最高 +65%）；满火力 3 列追踪",
            PassiveLine = "被动：石盾免死反震（无伤收 2 张符卡重铸）；决死 36 帧耗 1B",
            BombLine = "符卡：「Soul Whip」（起手护身消弹，全场鞭幕清场）",
        },
        _ => new CharacterAbilityProfile
        {
            StatsLine = "移速 6.0 / 2.2   初始 3 命 3 B   [低速收束 + 追踪]",
            WeaponLine = "低速冰箭收束增伤 +30%；冰焰光环持续灼烧并减速敌弹",
            PassiveLine = "被动：Bling Armor（正篇正向装备数值词条 ×1.20）",
            BombLine = "符卡：霜焰「Absolute Zero」（冻结全屏敌弹并扩散霜焰环）",
        },
    };
}
