using System;

namespace TouhouTransfered.Core.Items;

/// <summary>掉落的种类（源版 `pickup.py` 的三个类：PowerPickup / Overflux / Revive）。</summary>
public enum PickupKind
{
    /// <summary>小 P 方块：+5 火力（+0.05）。</summary>
    Power,

    /// <summary>大 P 方块：+25 火力（+0.25，等同 5 块小 P）。</summary>
    PowerBig,

    /// <summary>满火力后替代 Power 掉落的金币。</summary>
    Coin,

    /// <summary>Overflux Power Orb：+1 符卡（满火力也掉、也不会被清）。</summary>
    OverfluxOrb,

    /// <summary>Revive Stone：+1 残机。</summary>
    ReviveStone,

    /// <summary>装备 / 材料掉落（掉落表掷出的 <see cref="ItemDef"/>）：自机碰到才入背包。</summary>
    Equipment,
}

/// <summary>
/// 一件掉落物（现代东方正作口径 + 兼容源版抛物下落）：
///
///   · 出生时以 −3.0 向上弹一下（`thrown`），重力 0.08 拉到 2.0 后匀速下落；左右撞边会软反弹，避免飞出视野
///   · 掉出战斗区下沿 +40 或活过 900 帧就消失（锁定收点线吸取中不会中途超时）
///   · POC 收点线吸取：一旦触发即锁定（`AutoCollect`），高速直线飞向自机直至拾取，不因松开 Shift 或回撤中断
///   · 低速近身磁吸：未锁定时由战斗循环按 `FocusMagnetRadius` / `FocusMagnetSpeed` 拉近
/// </summary>
public sealed class Pickup
{
    // --- 掉落物常量 ---
    public const double LaunchSpeed = -3.0;
    public const double Gravity = 0.08;
    public const double FallSpeed = 2.0;
    public const int MaxAge = 900;

    public const int SmallPowerValue = 5;
    public const int BigPowerValue = 25;
    public const int SmallCoinValue = 10_000;
    public const int BigCoinValue = 50_000;

    public const double PocCollectSpeed = 12.5;
    public const double FocusMagnetRadius = 88.0;
    public const double FocusMagnetSpeed = 5.5;
    public const double SmallPowerSize = 14.0;
    public const double BigPowerSize = 20.0;

    public PickupKind Kind { get; private set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double SpawnY { get; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public bool Thrown { get; private set; } = true;
    public int Value { get; private set; }

    /// <summary>仅 <see cref="PickupKind.Equipment"/>：掉落的物品定义。</summary>
    public ItemDef? Item { get; }
    public bool Alive { get; set; } = true;
    public int Age { get; private set; }

    /// <summary>是否已锁定自动回收（触发收点线或满火转化后不再中断）。</summary>
    public bool AutoCollect { get; private set; }

    /// <summary>是否由收点线/满火回收锁定（金币结算享额外收点奖励）。</summary>
    public bool CollectedByPoc { get; private set; }

    public bool Sucking { get; private set; }
    public int SuckFrames { get; private set; }

    /// <summary>
    /// 绘制边长（小 P 14 / 大 P 20 / 残机与 Bomb 奖励 34 / 装备 28）。
    /// </summary>
    public double Size { get; private set; }

    /// <summary>拾取半径（小 P 20 / 大 P 24 / 小金币 20 / 大金币 22 / 奖励 28 / 装备 24）。</summary>
    public double PickupRadius { get; private set; }

    public const double BonusSize = 34;
    public const double EquipmentSize = 28;

    public Pickup(PickupKind kind, double x, double y, double vx = 0.0, int value = 0,
                  ItemDef? item = null, double vy = LaunchSpeed)
    {
        Kind = kind;
        X = x;
        Y = y;
        SpawnY = y;
        Vx = vx;
        Vy = vy;
        Value = value;
        Item = item;

        switch (kind)
        {
            case PickupKind.Power:
                Size = SmallPowerSize;
                PickupRadius = 20;
                break;
            case PickupKind.PowerBig:
                Size = BigPowerSize;
                PickupRadius = 24;
                break;
            case PickupKind.Coin:
                Size = value >= BigCoinValue ? 18 : SmallPowerSize;
                PickupRadius = value >= BigCoinValue ? 22 : 20;
                break;
            case PickupKind.Equipment:
                Size = EquipmentSize;
                PickupRadius = 24;
                break;
            default:
                Size = BonusSize;
                PickupRadius = 28;
                break;
        }
    }

    /// <summary>小 P 方块（默认 +5）。</summary>
    public static Pickup Power(double x, double y, double vx = 0.0, int value = SmallPowerValue,
                               double vy = LaunchSpeed) =>
        new(PickupKind.Power, x, y, vx, value, vy: vy);

    /// <summary>大 P 方块（默认 +25）。</summary>
    public static Pickup BigPower(double x, double y, double vx = 0.0, double vy = LaunchSpeed,
                                  int value = BigPowerValue) =>
        new(PickupKind.PowerBig, x, y, vx, value, vy: vy);

    /// <summary>满火力后替代 Power 掉落的金币（默认 10,000 Coins）。</summary>
    public static Pickup Coin(double x, double y, double vx = 0.0, int value = SmallCoinValue,
                              double vy = LaunchSpeed) =>
        new(PickupKind.Coin, x, y, vx, value, vy: vy);

    /// <summary>道中 Boss / 关底 Boss 的奖励掉落（源版 bonus_drops）。</summary>
    public static Pickup Bonus(PickupKind kind, double x, double y, double vx = 0.0) =>
        new(kind, x, y, vx, 0);

    /// <summary>掉落表掷出的物品：以实体形式落下，自机碰到才入背包。</summary>
    public static Pickup Equipment(ItemDef item, double x, double y, double vx = 0.0) =>
        new(PickupKind.Equipment, x, y, vx, 0, item);

    /// <summary>满火瞬间将场上未拾取的 P 点原地转为对应价值的金币。</summary>
    public void ConvertToCoin(int coinValue)
    {
        Kind = PickupKind.Coin;
        Value = coinValue;
        Size = coinValue >= BigCoinValue ? 18 : SmallPowerSize;
        PickupRadius = coinValue >= BigCoinValue ? 22 : 20;
    }

    /// <summary>锁定自动收点吸取；一旦锁定不因松开 Shift 或退出顶部区域而中断。</summary>
    public void LatchAutoCollect(bool fromPoc = true)
    {
        AutoCollect = true;
        Thrown = false;
        if (fromPoc)
            CollectedByPoc = true;
    }

    /// <summary>以恒定速度向自机移动（用于 POC 锁定回收和低速近身磁吸）。</summary>
    public void MoveToward(double px, double py, double speed)
    {
        Age++;
        Thrown = false;

        double dx = px - X;
        double dy = py - Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist <= speed || dist <= 1e-9)
        {
            X = px;
            Y = py;
            return;
        }

        X += dx / dist * speed;
        Y += dy / dist * speed;
    }

    /// <summary>每帧推进下落物理与边界反弹。</summary>
    public void Update(double battleHeight, double battleWidth = 576.0)
    {
        Age++;
        X += Vx;

        double rightBound = battleWidth - 16.0;
        if (X < 16.0)
        {
            X = 16.0;
            Vx = -Vx * 0.5;
        }
        else if (X > rightBound)
        {
            X = rightBound;
            Vx = -Vx * 0.5;
        }

        if (Thrown)
        {
            Vy += Gravity;
            Y += Vy;
            Vx *= 0.985;

            if (Y < 16.0)
            {
                Y = 16.0;
                Vy = Math.Max(0.0, Vy);
            }

            if (Vy >= FallSpeed)
            {
                Thrown = false;
                Vy = FallSpeed;
            }
        }
        else
        {
            Y += Vy;
            Vx *= 0.92;
        }

        if (!AutoCollect && (Y > battleHeight + 40 || Age > MaxAge))
            Alive = false;
    }

    public void StartSuck(int frames)
    {
        if (Sucking)
            return;
        Sucking = true;
        SuckFrames = frames;
    }

    public void EndSuck()
    {
        Sucking = false;
        SuckFrames = 0;
    }

    /// <summary>等时逼近自机：每帧走「剩余距离 ÷ 剩余帧数」。</summary>
    public void SuckToward(double px, double py)
    {
        if (!Sucking)
            return;

        double dx = px - X;
        double dy = py - Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);

        if (SuckFrames <= 1)
        {
            X = px;
            Y = py;
            SuckFrames = 0;
            Sucking = false;
            return;
        }

        if (dist > 0)
        {
            double step = dist / SuckFrames;
            X += dx / dist * step;
            Y += dy / dist * step;
        }

        SuckFrames--;
    }

    /// <summary>与指定圆心距离是否小于 radius（平方距离比较）。</summary>
    public bool WithinRadius(double px, double py, double radius)
    {
        double dx = X - px;
        double dy = Y - py;
        return dx * dx + dy * dy < radius * radius;
    }

    /// <summary>与自机判定球的命中（源版用平方距离比 PICKUP_RADIUS²）。</summary>
    public bool WithinPickup(double px, double py) => WithinRadius(px, py, PickupRadius);
}
