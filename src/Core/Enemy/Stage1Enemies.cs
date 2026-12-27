using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Enemy;

public enum Stage1Phase
{
    Enter,
    Active,
    Retreat,
}

public enum DenFairyTrack
{
    ArcSweep,
    DiveAndUturn,
    SideSweep,
}

public enum DenFairyShot
{
    SingleAimed,
    Aimed3Way,
    WebRain,
}

public enum SilkSwooperShot
{
    SingleNeedle,
    GentleWebArc,
}

public enum WebSpiritShot
{
    OddEven34,
    Stepped2Burst,
    SilkBloomDelay,
}

public enum BroodPattern
{
    WebSpinner,
    SpoolWarden,
}

/// <summary>
/// 第一面「蜘蛛的巢穴」东方原作风格敌机基类：
/// 实现标准三段 ECL 生命周期（Enter → Active → Retreat，零沉底漏怪）、
/// MaxShots 单发弹链、屏内安全区开火与分层消弹。
/// </summary>
public abstract class Stage1ScriptedEnemy : EnemyEntity
{
    private const double FireMinX = 18.0;
    private const double FireMaxX = AreaWidth - 18.0;
    private const double FireMinY = 14.0;
    private const double FireMaxY = 420.0;

    public Stage1Phase BehaviorPhase { get; protected set; } = Stage1Phase.Enter;

    /// <summary>最大开火轮数（默认 <see cref="int.MaxValue"/>；1 = 单发整队弹链）。</summary>
    public int MaxShots = int.MaxValue;

    protected int ActiveTimer;
    protected bool ManualRetreat;
    protected double RetreatVx;
    protected double RetreatVy = -0.22;
    protected int ShotSerial;
    private readonly uint _seed;

    protected Stage1ScriptedEnemy(double x, double y, int seed = 0) : base(x, y)
    {
        _seed = unchecked((uint)(seed * 747796405 + (int)Math.Round(x * 13.0) * 289133645));
        EntryDone = true;
        EntryTimer = 0;
        Pattern = ShootPattern.None;
        Move = MovePattern.Static;
        DeathCancelMode = EnemyDeathCancelMode.None;
    }

    protected bool CanFireInBounds =>
        X is >= FireMinX and <= FireMaxX && Y is >= FireMinY and <= FireMaxY;

    protected virtual bool UsesTimelineTrack => false;

    public override void Update(double dt, double playerX, double playerY)
    {
        Age++;
        StepBehavior();

        if (BehaviorPhase == Stage1Phase.Retreat &&
            (X < -64.0 || X > AreaWidth + 64.0 || Y < -72.0 || Y > AreaHeight + 48.0))
        {
            Alive = false;
            return;
        }

        if (BehaviorPhase == Stage1Phase.Active)
        {
            if (ShootTimer > 0)
                ShootTimer--;
            if (ActiveTimer > 0)
                ActiveTimer--;
            if (ActiveTimer <= 0 && !UsesTimelineTrack)
                BeginRetreat();
        }
    }

    protected abstract void StepBehavior();

    protected virtual void BeginRetreat()
    {
        if (BehaviorPhase == Stage1Phase.Retreat)
            return;
        BehaviorPhase = Stage1Phase.Retreat;
        ManualRetreat = true;
    }

    public override void TriggerRetreat()
    {
        if (BehaviorPhase == Stage1Phase.Retreat)
        {
            ManualRetreat = true;
            return;
        }

        Vx = X < AreaWidth / 2.0 ? -1.8 : 1.8;
        Vy = -3.8;
        RetreatVx = X < AreaWidth / 2.0 ? -0.06 : 0.06;
        RetreatVy = -0.18;
        BeginRetreat();
    }

    public override bool CanShoot() =>
        Alive
        && BehaviorPhase == Stage1Phase.Active
        && (MaxShots <= 0 || ShotSerial < MaxShots)
        && CanFireInBounds
        && base.CanShoot();

    public sealed override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        int shot = ShotSerial++;
        OnShoot(manager, playerX, playerY, shot);
    }

    protected abstract void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex);

    protected BulletEntity EmitBullet(BulletManager manager, double x, double y, double angle, double speed,
                                      BulletKind kind, double radius, BulletColor color,
                                      bool attachOwner = false, double turnRate = 0.0, int turnFrames = 0,
                                      int lifetime = 520)
    {
        BulletEntity bullet = BulletEntity.CreateAngle(x, y, angle, speed, kind, radius, color, lifetime: lifetime);
        if (turnRate != 0.0 && turnFrames > 0)
        {
            bullet.TurnRate = turnRate;
            bullet.TurnFrames = turnFrames;
        }
        if (attachOwner)
            bullet.OwnerId = Id;
        manager.AddEnemyBullet(bullet);
        return bullet;
    }

    protected double NextUnit(int salt)
    {
        uint z = _seed ^ unchecked((uint)((ShotSerial + 1) * 1664525 + salt * 1013904223));
        z ^= z >> 16;
        z *= 0x7feb352du;
        z ^= z >> 15;
        z *= 0x846ca68bu;
        z ^= z >> 16;
        return (z & 0x00FFFFFFu) / 16777216.0;
    }

    protected static double EaseOutCubic(double t)
    {
        double inv = 1.0 - Math.Clamp(t, 0.0, 1.0);
        return 1.0 - inv * inv * inv;
    }

    protected static double Lerp(double a, double b, double t) => a + (b - a) * t;
}

/// <summary>
/// 蛛巢小妖精（一面基础杂兵）：单发自机狙弹链、温柔 3-way 点名速杀、慢速落雨散弹。
/// 击破不自动消弹（None），掉落 1 枚 Power。
/// </summary>
public sealed class DenFairy : Stage1ScriptedEnemy
{
    private static readonly BulletColor DenPurple = new(192, 92, 248);
    private static readonly BulletColor DenGreen = new(72, 232, 112);
    private static readonly BulletColor DenCyan = new(64, 224, 240);

    private readonly DenFairyTrack _track;
    private readonly DenFairyShot _shot;
    private readonly bool _fromLeft;
    private readonly double _startX;
    private readonly double _startY;
    private readonly double _anchorY;
    private readonly int _enterFrames;
    private readonly int _sweepFrames;

    public DenFairyTrack Track => _track;
    public DenFairyShot ShotMode => _shot;

    public DenFairy(double x, double y, DenFairyTrack track, DenFairyShot shot = DenFairyShot.SingleAimed,
                    double anchorY = 114.0, int stayFrames = 64,
                    int initialShootDelay = 20, bool green = false,
                    int maxShots = int.MaxValue, int seed = 0)
        : base(x, y, seed)
    {
        _track = track;
        _shot = shot;
        _fromLeft = x < AreaWidth / 2.0;
        _startX = x;
        _startY = y;
        _anchorY = anchorY;
        _enterFrames = track == DenFairyTrack.SideSweep ? 12 : 36;
        _sweepFrames = 106;

        Hp = 16.0;
        MaxHp = 16.0;
        Defense = 1.0;
        Score = 500.0;
        Size = 14.0;
        Color = green ? EnemyColors.Green : EnemyColors.Purple;
        BulletColor = green ? DenGreen : DenPurple;
        SpriteSetName = "stage1/fairy";
        SpriteHeight = 40.0;
        DeathCancelMode = EnemyDeathCancelMode.None;
        PowerDropCount = 1;
        MaxShots = maxShots > 0 ? maxShots : int.MaxValue;

        ActiveTimer = Math.Max(20, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = track == DenFairyTrack.ArcSweep ? 42 : 36;

        if (track == DenFairyTrack.SideSweep)
            RetreatVx = (_fromLeft ? 1 : -1) * 0.06;
        else if (track == DenFairyTrack.DiveAndUturn)
            RetreatVx = (_fromLeft ? -1 : 1) * 0.14;
        RetreatVy = -0.24;
    }

    protected override bool UsesTimelineTrack => _track == DenFairyTrack.ArcSweep && !ManualRetreat;

    protected override void StepBehavior()
    {
        if (ManualRetreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        switch (_track)
        {
            case DenFairyTrack.ArcSweep:
            {
                double u = Age / (double)_sweepFrames;
                double endX = _fromLeft ? AreaWidth + 56.0 : -56.0;
                X = Lerp(_startX, endX, u);
                Y = _startY + Math.Sin(Math.Min(1.0, u) * Math.PI) * 86.0 - Math.Pow(u, 3.0) * (_startY + 68.0);
                if (u < 0.14)
                    BehaviorPhase = Stage1Phase.Enter;
                else if (u <= 0.78)
                    BehaviorPhase = Stage1Phase.Active;
                else
                    BehaviorPhase = Stage1Phase.Retreat;
                break;
            }
            case DenFairyTrack.DiveAndUturn:
            {
                if (BehaviorPhase == Stage1Phase.Enter)
                {
                    double t = EaseOutCubic(Age / (double)_enterFrames);
                    Y = Lerp(_startY, _anchorY, t);
                    if (Age >= _enterFrames)
                    {
                        Y = _anchorY;
                        BehaviorPhase = Stage1Phase.Active;
                    }
                }
                else if (BehaviorPhase == Stage1Phase.Active)
                {
                    Y += Math.Sin(Age * 0.10) * 0.25;
                }
                break;
            }
            case DenFairyTrack.SideSweep:
            {
                double dir = _fromLeft ? 1.0 : -1.0;
                if (BehaviorPhase == Stage1Phase.Enter)
                {
                    X += dir * 4.2;
                    Y += Math.Sin(Age * 0.07) * 0.45;
                    if (Age >= _enterFrames)
                        BehaviorPhase = Stage1Phase.Active;
                }
                else if (BehaviorPhase == Stage1Phase.Active)
                {
                    X += dir * 4.0;
                    Y += Math.Sin(Age * 0.07) * 0.45;
                }
                break;
            }
        }
    }

    protected override void BeginRetreat()
    {
        if (BehaviorPhase == Stage1Phase.Retreat)
            return;
        base.BeginRetreat();
        if (_track == DenFairyTrack.SideSweep)
        {
            Vx = (_fromLeft ? 1.0 : -1.0) * 3.8;
            Vy = -0.6;
        }
        else
        {
            Vx = 0.0;
            Vy = -0.6;
        }
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        double aim = Math.Atan2(playerY - Y, playerX - X);
        switch (_shot)
        {
            case DenFairyShot.SingleAimed:
                EmitBullet(manager, X, Y, aim, 2.95, BulletKind.Circle, 2.3, BulletColor);
                break;
            case DenFairyShot.Aimed3Way:
                for (int i = -1; i <= 1; i++)
                    EmitBullet(manager, X, Y, aim + i * 0.16, 2.55, BulletKind.Circle, 2.3, BulletColor);
                break;
            case DenFairyShot.WebRain:
                for (int i = 0; i < 2; i++)
                {
                    double angle = Math.PI / 2.0 + (NextUnit(i * 2) - 0.5) * 0.68;
                    double speed = 1.22 + NextUnit(i * 2 + 1) * 0.36;
                    EmitBullet(manager, X, Y, angle, speed, BulletKind.Rice, 2.3, DenCyan);
                }
                break;
        }
    }
}

/// <summary>
/// 游丝掠空妖精：108 帧顺滑弧掠上场（HP 20 / Def 1.0），至多开火 1 轮（MaxShots = 1）。
///   · SingleNeedle：1 发干脆高速米弹狙（3.10），作为一面轻快微移教学；
///   · GentleWebArc：对称 2 发轻弯下弧米弹（1.42），组成温和丝网交叉潮。
/// </summary>
public sealed class SilkSwooper : Stage1ScriptedEnemy
{
    private static readonly BulletColor SilkCyan = new(64, 224, 240);
    private static readonly BulletColor SilkPurple = new(192, 92, 248);
    private const int SweepFrames = 108;

    private readonly SilkSwooperShot _shot;
    private readonly bool _fromLeft;
    private readonly double _startX;
    private readonly double _startY;
    private readonly double _dip;

    public SilkSwooperShot ShotMode => _shot;

    public SilkSwooper(double x, double y, SilkSwooperShot shot = SilkSwooperShot.SingleNeedle,
                       double dip = 92.0, int initialShootDelay = 28)
        : base(x, y)
    {
        _shot = shot;
        _fromLeft = x < AreaWidth / 2.0;
        _startX = x;
        _startY = y;
        _dip = dip;

        Hp = 20.0;
        MaxHp = 20.0;
        Defense = 1.0;
        Score = 550.0;
        Size = 14.0;
        Color = shot == SilkSwooperShot.SingleNeedle ? EnemyColors.Blue : EnemyColors.Purple;
        BulletColor = shot == SilkSwooperShot.SingleNeedle ? SilkCyan : SilkPurple;
        SpriteSetName = "stage1/fairy";
        SpriteHeight = 38.0;
        DeathCancelMode = EnemyDeathCancelMode.None;
        PowerDropCount = 1;
        MaxShots = 1;

        ShootTimer = initialShootDelay;
        ShootInterval = 30;
        RetreatVx = (_fromLeft ? 1.0 : -1.0) * 0.12;
        RetreatVy = -0.26;
    }

    protected override bool UsesTimelineTrack => !ManualRetreat;

    protected override void StepBehavior()
    {
        if (ManualRetreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        double u = Age / (double)SweepFrames;
        double endX = _fromLeft ? AreaWidth + 58.0 : -58.0;
        X = Lerp(_startX, endX, u);
        Y = _startY + Math.Sin(Math.Min(1.0, u) * Math.PI) * _dip - Math.Pow(u, 3.0) * (_startY + 72.0);

        if (u < 0.12)
            BehaviorPhase = Stage1Phase.Enter;
        else if (u < 0.76)
            BehaviorPhase = Stage1Phase.Active;
        else
            BehaviorPhase = Stage1Phase.Retreat;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_shot == SilkSwooperShot.SingleNeedle)
        {
            double aim = Math.Atan2(playerY - Y, playerX - X);
            EmitBullet(manager, X, Y, aim, 3.10, BulletKind.Rice, 2.3, SilkCyan);
            return;
        }

        const double down = Math.PI / 2.0;
        for (int side = -1; side <= 1; side += 2)
        {
            EmitBullet(manager, X, Y, down + side * 0.38, 1.42, BulletKind.Rice, 2.3, SilkPurple,
                turnRate: -side * 0.0042, turnFrames: 26, lifetime: 540);
        }
    }
}

/// <summary>
/// 织网灵体：一面中坚精英（HP 68 / Def 1.1），支持 3/4 奇偶切米弹、2 拍阶梯圆弹爆发与
/// 延迟丝环绽放；全部子弹挂载归属，击破时清除自身全部敌弹（OwnedBullets）并掉落 3 枚 Power。
/// </summary>
public sealed class WebWeaverSpirit : Stage1ScriptedEnemy
{
    private static readonly BulletColor SpiritPurple = new(192, 92, 248);
    private static readonly BulletColor SpiritCyan = new(64, 224, 240);
    private static readonly BulletColor SpiritGreen = new(72, 232, 112);
    private const int EnterFrames = 38;
    private const int BloomHoldFrames = 26;

    private readonly WebSpiritShot _shot;
    private readonly double _startY;
    private readonly double _anchorY;
    private int _burstStep;
    private double _burstAim;

    public WebSpiritShot ShotMode => _shot;

    public WebWeaverSpirit(double x, double y, WebSpiritShot shot = WebSpiritShot.OddEven34,
                           double anchorY = 120.0, int stayFrames = 172, int initialShootDelay = 20)
        : base(x, y)
    {
        _shot = shot;
        _startY = y;
        _anchorY = anchorY;

        Hp = 68.0;
        MaxHp = 68.0;
        Defense = 1.1;
        Score = 1000.0;
        Size = 17.0;
        Color = EnemyColors.Purple;
        BulletColor = shot == WebSpiritShot.SilkBloomDelay ? SpiritGreen : SpiritPurple;
        SpriteSetName = "stage1/spirit";
        SpriteHeight = 48.0;
        AnimSpeed = 20;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 3;

        ActiveTimer = Math.Max(60, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = shot switch
        {
            WebSpiritShot.OddEven34 => 58,
            WebSpiritShot.Stepped2Burst => 54,
            _ => 72,
        };
        RetreatVx = 0.0;
        RetreatVy = -0.22;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage1Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage1Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage1Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.05) * 0.25;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        double aim = Math.Atan2(playerY - Y, playerX - X);

        if (_shot == WebSpiritShot.OddEven34)
        {
            if (shotIndex % 2 == 0)
            {
                for (int idx = -1; idx <= 1; idx++)
                {
                    EmitBullet(manager, X, Y, aim + idx * 0.15, 2.65,
                        BulletKind.Rice, 2.3, SpiritPurple, attachOwner: true);
                }
            }
            else
            {
                foreach (double offset in new[] { -0.225, -0.075, 0.075, 0.225 })
                {
                    EmitBullet(manager, X, Y, aim + offset, 2.35,
                        BulletKind.Rice, 2.3, SpiritCyan, attachOwner: true);
                }
            }
            return;
        }

        if (_shot == WebSpiritShot.Stepped2Burst)
        {
            if (_burstStep == 0)
            {
                _burstAim = aim;
                EmitBullet(manager, X, Y, _burstAim, 2.30,
                    BulletKind.Circle, 2.3, SpiritPurple, attachOwner: true);
                _burstStep = 1;
                ShootTimer = 10;
            }
            else
            {
                for (int i = -1; i <= 1; i++)
                {
                    EmitBullet(manager, X, Y, _burstAim + i * 0.09, 2.90,
                        BulletKind.Circle, 2.3, SpiritPurple, attachOwner: true);
                }
                _burstStep = 0;
                ShootTimer = 54;
            }
            return;
        }

        const int petals = 6;
        double baseRingAngle = aim + shotIndex * 0.28;
        for (int i = 0; i < petals; i++)
        {
            double theta = baseRingAngle + i * Math.Tau / petals;
            double spawnX = X + Math.Cos(theta) * 24.0;
            double spawnY = Y + Math.Sin(theta) * 24.0;
            double petalAim = Math.Atan2(playerY - spawnY, playerX - spawnX);
            double diff = WrapAngle(petalAim - theta);
            double launchAngle = theta + diff * 0.35;

            BulletEntity petal = EmitBullet(manager, spawnX, spawnY, launchAngle, 0.0,
                BulletKind.Circle, 2.3, SpiritGreen, attachOwner: true, lifetime: 540);
            petal.OnUpdate = (b, _, _, _) =>
            {
                if (b.CancelTimer > 0)
                    return;
                if (b.Age >= BloomHoldFrames)
                {
                    b.SetVelocity(launchAngle, 1.85);
                    b.OnUpdate = null;
                }
            };
        }
    }

    private static double WrapAngle(double angle)
    {
        while (angle > Math.PI)
            angle -= Math.Tau;
        while (angle < -Math.PI)
            angle += Math.Tau;
        return angle;
    }
}

/// <summary>
/// 巢穴守卫（一面大妖精定位大型核心，HP 220~260 / Def 1.4）：
///   · WebSpinner：2 拍 8 臂温柔弯弧鳞弹 + 56 帧清晰休止窗（单形 Scale）；
///   · SpoolWarden：稀疏 7 玉慢速大玉环（单形 Big，后半错拍双守卫部署）。
/// 击破清除归属全弹并附带 144px 局部消弹，掉落 5 枚 Power。
/// </summary>
public sealed class BroodGuardian : Stage1ScriptedEnemy
{
    private static readonly BulletColor WebPurple = new(192, 92, 248);
    private static readonly BulletColor WebCyan = new(64, 224, 240);
    private static readonly BulletColor SpoolGreen = new(72, 232, 112);
    private const int EnterFrames = 42;

    private readonly BroodPattern _pattern;
    private readonly double _startY;
    private readonly double _anchorY;
    private double _phaseOffset;
    private int _burstStep;
    private int _burstGroup;

    public BroodPattern GuardPattern => _pattern;

    public BroodGuardian(double x, double y, BroodPattern pattern,
                         double anchorY = 132.0, int stayFrames = 320,
                         double hp = 260.0, int initialShootDelay = 22)
        : base(x, y)
    {
        _pattern = pattern;
        _startY = y;
        _anchorY = anchorY;

        Hp = hp;
        MaxHp = hp;
        Defense = 1.4;
        Score = 2400.0;
        Size = 22.0;
        Color = EnemyColors.Orange;
        BulletColor = pattern == BroodPattern.WebSpinner ? WebPurple : SpoolGreen;
        SpriteSetName = "stage1/guardian";
        SpriteHeight = 62.0;
        AnimSpeed = 28;

        DeathClearAllOwned = true;
        DeathCancelMode = EnemyDeathCancelMode.OwnedAndRadius;
        DeathCancelRadius = 144.0;
        PowerDropCount = 5;

        ActiveTimer = Math.Max(90, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = pattern == BroodPattern.WebSpinner ? 56 : 68;
        RetreatVx = 0.0;
        RetreatVy = -0.18;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage1Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage1Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage1Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.03) * 0.22;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_pattern == BroodPattern.WebSpinner)
        {
            const int arms = 8;
            int dir = _burstGroup % 2 == 0 ? 1 : -1;
            BulletColor color = _burstGroup % 2 == 0 ? WebPurple : WebCyan;
            double speed = 1.38 + _burstStep * 0.40;
            double stepOffset = _phaseOffset + _burstStep * dir * (Math.Tau / 16.0);
            for (int arm = 0; arm < arms; arm++)
            {
                double angle = stepOffset + arm * Math.Tau / arms;
                EmitBullet(manager, X, Y, angle, speed, BulletKind.Scale, 2.4, color,
                    attachOwner: true, turnRate: dir * 0.0032, turnFrames: 30, lifetime: 540);
            }

            if (_burstStep == 0)
            {
                _burstStep = 1;
                ShootTimer = 12;
            }
            else
            {
                _burstStep = 0;
                _burstGroup++;
                _phaseOffset += dir * 0.24;
                ShootTimer = 56;
            }
            return;
        }

        const int orbs = 7;
        double step = Math.Tau / orbs;
        BulletColor orbColor = shotIndex % 2 == 0 ? SpoolGreen : WebPurple;
        for (int i = 0; i < orbs; i++)
        {
            EmitBullet(manager, X, Y, _phaseOffset + i * step, 1.34,
                BulletKind.Big, 4.2, orbColor, attachOwner: true, lifetime: 560);
        }
        _phaseOffset += 0.22;
    }
}
