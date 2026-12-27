using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Enemy;

public enum Stage2Phase
{
    Enter,
    Active,
    Retreat,
}

public enum MothTrack
{
    ArcSweep,
    DiveAndUturn,
    SideRibbon,
}

public enum MothShot
{
    SingleAimed,
    Aimed3Way,
    DoubleStream,
    RainScatter,
    FixedFanDown,
}

public enum SwooperShot
{
    SingleChainAimed,
    FixedArcCurtain,
}

public enum SpiritShot
{
    OddEvenSwitch,
    AimedBurst3Step,
    ChevronBurst,
}

public enum AnchorPattern
{
    ObsidianSpinner,
    EndRingWarden,
}

/// <summary>
/// 第二面东方原作风格敌机基类：
/// 统一实现「平滑入场 → 驻留/巡航开火 → 主动加速撤离」三段 ECL 生命周期，
/// 支持发弹次数上限（单发弹链）、屏内安全区开火、确定性伪随机扰动与分层消弹。
/// </summary>
public abstract class Stage2ScriptedEnemy : EnemyEntity
{
    private const double FireMinX = 18.0;
    private const double FireMaxX = AreaWidth - 18.0;
    private const double FireMinY = 14.0;
    private const double FireMaxY = 420.0;

    public Stage2Phase BehaviorPhase { get; protected set; } = Stage2Phase.Enter;

    /// <summary>最大开火轮数（0 = 不限；1 = 单发整队弹链）。</summary>
    public int MaxShots;

    protected int ActiveTimer;
    protected bool ManualRetreat;
    protected double RetreatVx;
    protected double RetreatVy = -0.22;
    protected int ShotSerial;
    private readonly uint _seed;

    protected Stage2ScriptedEnemy(double x, double y, int seed = 0) : base(x, y)
    {
        _seed = unchecked((uint)(seed * 747796405 + (int)Math.Round(x * 13.0) * 289133645));
        EntryDone = true;
        EntryTimer = 0;
        Pattern = ShootPattern.None;
        Move = MovePattern.Static;
        DeathCancelMode = EnemyDeathCancelMode.None;
    }

    public override void Update(double dt, double playerX, double playerY)
    {
        Age++;
        StepBehavior();

        if (BehaviorPhase == Stage2Phase.Retreat &&
            (X < -64.0 || X > AreaWidth + 64.0 || Y < -64.0 || Y > AreaHeight + 64.0))
        {
            Alive = false;
            return;
        }

        if (BehaviorPhase == Stage2Phase.Active)
        {
            if (ShootTimer > 0)
                ShootTimer--;
            if (ActiveTimer > 0)
                ActiveTimer--;
            if (ActiveTimer <= 0 && !UsesTimelineTrack)
                BeginRetreat();
        }
    }

    protected virtual bool UsesTimelineTrack => false;

    protected abstract void StepBehavior();

    protected virtual void BeginRetreat()
    {
        if (BehaviorPhase == Stage2Phase.Retreat)
            return;
        BehaviorPhase = Stage2Phase.Retreat;
        ManualRetreat = true;
    }

    public override void TriggerRetreat()
    {
        if (BehaviorPhase == Stage2Phase.Retreat)
        {
            ManualRetreat = true;
            return;
        }

        Vx = 0.0;
        Vy = Math.Min(Vy, -0.8);
        BeginRetreat();
    }

    protected bool IsInsideFireBounds() =>
        X is >= FireMinX and <= FireMaxX && Y is >= FireMinY and <= FireMaxY;

    public override bool CanShoot() =>
        Alive
        && BehaviorPhase == Stage2Phase.Active
        && (MaxShots <= 0 || ShotSerial < MaxShots)
        && IsInsideFireBounds()
        && base.CanShoot();

    public sealed override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        int shot = ShotSerial++;
        OnShoot(manager, playerX, playerY, shot);
    }

    protected abstract void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex);

    protected void EmitBullet(BulletManager manager, BulletEntity bullet)
    {
        if (DeathCancelMode is EnemyDeathCancelMode.OwnedBullets or EnemyDeathCancelMode.OwnedAndRadius)
            bullet.OwnerId = Id;
        manager.AddEnemyBullet(bullet);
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
/// 末影扑翼妖精：东方原作道中杂兵妖精，支持单发弹链、点名速杀 3-way、
/// 慢速微随机落雨散弹与固定下扫米弹，击破不自动消弹。
/// </summary>
public sealed class EndMothFairy : Stage2ScriptedEnemy
{
    private static readonly BulletColor MothPurple = new(192, 92, 248);
    private static readonly BulletColor MothCyan = new(64, 224, 240);

    private readonly MothTrack _track;
    private readonly MothShot _shot;
    private readonly bool _fromLeft;
    private readonly double _startX;
    private readonly double _startY;
    private readonly double _anchorY;
    private readonly int _enterFrames;
    private readonly int _sweepFrames;

    public MothTrack Track => _track;
    public MothShot ShotMode => _shot;

    public EndMothFairy(double x, double y, MothTrack track, MothShot shot = MothShot.SingleAimed,
                        double anchorY = 128.0, int stayFrames = 56,
                        int initialShootDelay = 16, bool cyan = false,
                        int maxShots = 0, int seed = 0)
        : base(x, y, seed)
    {
        _track = track;
        _shot = shot;
        _fromLeft = x < AreaWidth / 2.0;
        _startX = x;
        _startY = y;
        _anchorY = anchorY;
        _enterFrames = track == MothTrack.SideRibbon ? 12 : 26;
        _sweepFrames = 144;

        Hp = 22.0;
        MaxHp = 22.0;
        Defense = 1.0;
        Score = 500.0;
        Size = 13.0;
        Color = EnemyColors.Purple;
        BulletColor = cyan ? MothCyan : MothPurple;
        SpriteSetName = "stage2/fairy";
        SpriteHeight = 34.0;
        DeathCancelMode = EnemyDeathCancelMode.None;
        PowerDropCount = 1;
        MaxShots = maxShots;

        ActiveTimer = Math.Max(20, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = track == MothTrack.ArcSweep ? 40 : 32;

        if (track == MothTrack.SideRibbon)
            RetreatVx = (_fromLeft ? 1 : -1) * 0.06;
        else if (track == MothTrack.DiveAndUturn)
            RetreatVx = (_fromLeft ? -1 : 1) * 0.14;
        RetreatVy = -0.24;
    }

    protected override bool UsesTimelineTrack => _track == MothTrack.ArcSweep && !ManualRetreat;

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
            case MothTrack.ArcSweep:
            {
                double u = Age / (double)_sweepFrames;
                double endX = _fromLeft ? AreaWidth + 56.0 : -56.0;
                X = Lerp(_startX, endX, u);
                Y = _startY + Math.Sin(Math.Min(1.0, u) * Math.PI) * 92.0;
                if (u < 0.14)
                    BehaviorPhase = Stage2Phase.Enter;
                else if (u <= 0.80)
                    BehaviorPhase = Stage2Phase.Active;
                else
                    BehaviorPhase = Stage2Phase.Retreat;
                break;
            }
            case MothTrack.DiveAndUturn:
            {
                if (BehaviorPhase == Stage2Phase.Enter)
                {
                    double t = EaseOutCubic(Age / (double)_enterFrames);
                    Y = Lerp(_startY, _anchorY, t);
                    if (Age >= _enterFrames)
                    {
                        Y = _anchorY;
                        BehaviorPhase = Stage2Phase.Active;
                    }
                }
                else if (BehaviorPhase == Stage2Phase.Active)
                {
                    Y += Math.Sin(Age * 0.10) * 0.28;
                }
                break;
            }
            case MothTrack.SideRibbon:
            {
                double dir = _fromLeft ? 1.0 : -1.0;
                if (BehaviorPhase == Stage2Phase.Enter)
                {
                    X += dir * 4.4;
                    Y += Math.Sin(Age * 0.07) * 0.50;
                    if (Age >= _enterFrames)
                        BehaviorPhase = Stage2Phase.Active;
                }
                else if (BehaviorPhase == Stage2Phase.Active)
                {
                    X += dir * 4.2;
                    Y += Math.Sin(Age * 0.07) * 0.50;
                }
                break;
            }
        }
    }

    protected override void BeginRetreat()
    {
        base.BeginRetreat();
        if (_track == MothTrack.SideRibbon)
        {
            Vx = (_fromLeft ? 1.0 : -1.0) * 4.0;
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
            case MothShot.SingleAimed:
                EmitBullet(manager, BulletEntity.CreateAngle(X, Y, aim, 3.65, BulletKind.Circle, 2.3, BulletColor));
                break;
            case MothShot.Aimed3Way:
                for (int i = -1; i <= 1; i++)
                    EmitBullet(manager, BulletEntity.CreateAngle(X, Y, aim + i * 0.18, 3.20, BulletKind.Circle, 2.3, BulletColor));
                break;
            case MothShot.DoubleStream:
                EmitBullet(manager, BulletEntity.CreateAngle(X, Y, aim, 3.80, BulletKind.Circle, 2.3, BulletColor));
                EmitBullet(manager, BulletEntity.CreateAngle(X, Y, aim, 3.10, BulletKind.Circle, 2.3, BulletColor));
                break;
            case MothShot.RainScatter:
                for (int i = 0; i < 2; i++)
                {
                    double angle = Math.PI / 2.0 + (NextUnit(i * 2) - 0.5) * 0.92;
                    double speed = 1.38 + NextUnit(i * 2 + 1) * 0.54;
                    EmitBullet(manager, BulletEntity.CreateAngle(X, Y, angle, speed, BulletKind.Circle, 2.3, BulletColor));
                }
                break;
            case MothShot.FixedFanDown:
                for (int i = -1; i <= 1; i++)
                    EmitBullet(manager, BulletEntity.CreateAngle(X, Y, Math.PI / 2.0 + i * 0.28, 1.65, BulletKind.Rice, 2.3, BulletColor));
                break;
        }
    }
}

/// <summary>
/// 末影掠翼妖精：经典侧入丝带队列，沿弧线掠过中上屏后反弯上撤。
///   · SingleChainAimed：仅在顶点单发 1 颗高速狙鳞弹，整队串成斜线弹链；
///   · FixedArcCurtain：发射一对慢速固定下弯弧鳞弹，用于双侧交叉网而不封死自机走位。
/// </summary>
public sealed class EndWingSwooper : Stage2ScriptedEnemy
{
    private static readonly BulletColor IndigoScale = new(156, 108, 252);
    private const int SweepFrames = 104;

    private readonly SwooperShot _shot;
    private readonly bool _fromLeft;
    private readonly double _startX;
    private readonly double _startY;
    private readonly double _dip;

    public SwooperShot ShotMode => _shot;

    public EndWingSwooper(double x, double y, SwooperShot shot = SwooperShot.SingleChainAimed,
                          double dip = 100.0, int initialShootDelay = 24)
        : base(x, y)
    {
        _shot = shot;
        _fromLeft = x < AreaWidth / 2.0;
        _startX = x;
        _startY = y;
        _dip = dip;

        Hp = 28.0;
        MaxHp = 28.0;
        Defense = 1.1;
        Score = 650.0;
        Size = 14.0;
        Color = EnemyColors.Blue;
        BulletColor = IndigoScale;
        SpriteSetName = "stage2/fairy";
        SpriteHeight = 38.0;
        DeathCancelMode = EnemyDeathCancelMode.None;
        PowerDropCount = 1;
        MaxShots = 1;

        ShootTimer = initialShootDelay;
        ShootInterval = 28;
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
            BehaviorPhase = Stage2Phase.Enter;
        else if (u < 0.76)
            BehaviorPhase = Stage2Phase.Active;
        else
            BehaviorPhase = Stage2Phase.Retreat;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_shot == SwooperShot.SingleChainAimed)
        {
            double aim = Math.Atan2(playerY - Y, playerX - X);
            EmitBullet(manager, BulletEntity.CreateAngle(
                X, Y, aim, 3.75, BulletKind.Scale, 2.3, BulletColor, lifetime: 520));
            return;
        }

        const double down = Math.PI / 2.0;
        for (int side = -1; side <= 1; side += 2)
        {
            BulletEntity scale = BulletEntity.CreateAngle(
                X, Y, down + side * 0.42, 1.58, BulletKind.Scale, 2.3, BulletColor, lifetime: 540);
            scale.TurnRate = -side * 0.005;
            scale.TurnFrames = 30;
            EmitBullet(manager, scale);
        }
    }
}

/// <summary>
/// 虚空晶弓灵：道中中坚精英（单形 Arrow），支持奇偶扇交替、3 连阶梯爆发与先摆形后运动 V 形簇，
/// 击破清除归属于自己的全部敌弹（OwnedBullets）。
/// </summary>
public sealed class VoidSniperSpirit : Stage2ScriptedEnemy
{
    private static readonly BulletColor ArrowCyan = new(64, 224, 240);
    private const int EnterFrames = 36;
    private const int BrakeFrames = 16;
    private const int LaunchFrame = 28;

    private readonly SpiritShot _shot;
    private readonly double _startY;
    private readonly double _anchorY;
    private int _burstStep;
    private double _burstAim;

    public SpiritShot ShotMode => _shot;

    public VoidSniperSpirit(double x, double y, SpiritShot shot = SpiritShot.OddEvenSwitch,
                            double anchorY = 124.0, int stayFrames = 168, int initialShootDelay = 18)
        : base(x, y)
    {
        _shot = shot;
        _startY = y;
        _anchorY = anchorY;

        Hp = 95.0;
        MaxHp = 95.0;
        Defense = 1.3;
        Score = 1500.0;
        Size = 16.0;
        Color = EnemyColors.Teal;
        BulletColor = ArrowCyan;
        SpriteSetName = "stage2/spirit";
        SpriteHeight = 90.0;
        AnimSpeed = 20;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 3;

        ActiveTimer = Math.Max(60, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = shot switch
        {
            SpiritShot.OddEvenSwitch => 52,
            SpiritShot.AimedBurst3Step => 62,
            _ => 80,
        };
        RetreatVx = 0.0;
        RetreatVy = -0.22;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage2Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage2Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage2Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.05) * 0.28;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        double aim = Math.Atan2(playerY - Y, playerX - X);

        if (_shot == SpiritShot.OddEvenSwitch)
        {
            if (shotIndex % 2 == 0)
            {
                for (int idx = -2; idx <= 2; idx++)
                {
                    EmitBullet(manager, BulletEntity.CreateAngle(
                        X, Y, aim + idx * 0.16, 3.15, BulletKind.Arrow, 2.2, ArrowCyan, lifetime: 540));
                }
            }
            else
            {
                foreach (double offset in new[] { -0.27, -0.09, 0.09, 0.27 })
                {
                    EmitBullet(manager, BulletEntity.CreateAngle(
                        X, Y, aim + offset, 2.70, BulletKind.Arrow, 2.2, ArrowCyan, lifetime: 540));
                }
            }
            return;
        }

        if (_shot == SpiritShot.AimedBurst3Step)
        {
            if (_burstStep == 0)
                _burstAim = aim;
            double speed = 2.55 + _burstStep * 0.60;
            for (int i = -1; i <= 1; i++)
            {
                EmitBullet(manager, BulletEntity.CreateAngle(
                    X, Y, _burstAim + i * 0.15, speed, BulletKind.Arrow, 2.2, ArrowCyan, lifetime: 540));
            }
            if (_burstStep < 2)
            {
                _burstStep++;
                ShootTimer = 7;
            }
            else
            {
                _burstStep = 0;
                ShootTimer = 62;
            }
            return;
        }

        for (int idx = -2; idx <= 2; idx++)
        {
            int rank = Math.Abs(idx);
            double spreadAngle = aim + idx * 0.16;
            double speed = 1.70 - rank * 0.16;
            double spawnX = X + Math.Cos(spreadAngle) * 8.0;
            double spawnY = Y + Math.Sin(spreadAngle) * 8.0;
            BulletEntity arrow = BulletEntity.CreateAngle(
                spawnX, spawnY, spreadAngle, speed, BulletKind.Arrow, 2.2, ArrowCyan, lifetime: 540);
            arrow.Brake = speed / BrakeFrames;
            arrow.BrakeFloor = 0.0;
            arrow.OnUpdate = (b, _, _, _) =>
            {
                if (b.CancelTimer > 0)
                    return;
                if (b.Age == BrakeFrames + 1)
                {
                    b.Vx = 0.0;
                    b.Vy = 0.0;
                    b.Brake = 0.0;
                    b.Angle = aim;
                }
                else if (b.Age == LaunchFrame)
                {
                    b.SetVelocity(aim, 0.55);
                    b.Accel = 0.048;
                    b.MaxSpeed = 3.35 - rank * 0.12;
                    b.OnUpdate = null;
                }
            };
            EmitBullet(manager, arrow);
        }
    }
}

/// <summary>
/// 黑曜石镇界守卫：东方大妖精定位的道中大型核心，具备限时驻留撤离与大范围消弹奖励。
///   · ObsidianSpinner：3 连阶梯柔弧鳞弹爆发 + 48 帧长休止（单形 Scale）；
///   · EndRingWarden：8 玉慢速高对比环（单形 Big，错拍部署保证走位视野通透）。
/// </summary>
public sealed class ObsidianAnchorGuard : Stage2ScriptedEnemy
{
    private static readonly BulletColor GoldScale = new(248, 212, 64);
    private static readonly BulletColor AmethystScale = new(192, 92, 248);
    private static readonly BulletColor CrimsonOrb = new(236, 52, 62);
    private static readonly BulletColor CyanOrb = new(64, 224, 240);
    private const int EnterFrames = 42;

    private readonly AnchorPattern _pattern;
    private readonly double _startY;
    private readonly double _anchorY;
    private double _phaseOffset;
    private int _burstStep;
    private int _burstIndex;

    public AnchorPattern GuardPattern => _pattern;

    public ObsidianAnchorGuard(double x, double y, AnchorPattern pattern,
                               double anchorY = 128.0, int stayFrames = 340,
                               double hp = 380.0, int initialShootDelay = 18)
        : base(x, y)
    {
        _pattern = pattern;
        _startY = y;
        _anchorY = anchorY;

        Hp = hp;
        MaxHp = hp;
        Defense = 1.8;
        Score = 4000.0;
        Size = 22.0;
        Color = EnemyColors.Orange;
        BulletColor = pattern == AnchorPattern.ObsidianSpinner ? GoldScale : CrimsonOrb;
        SpriteSetName = "stage2/guardian";
        SpriteHeight = 108.0;
        AnimSpeed = 28;

        DeathClearAllOwned = true;
        DeathCancelMode = EnemyDeathCancelMode.OwnedAndRadius;
        DeathCancelRadius = 156.0;
        PowerDropCount = 6;

        ActiveTimer = Math.Max(90, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = pattern == AnchorPattern.ObsidianSpinner ? 48 : 56;
        RetreatVx = 0.0;
        RetreatVy = -0.18;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage2Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage2Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage2Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.03) * 0.22;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_pattern == AnchorPattern.ObsidianSpinner)
        {
            const int arms = 10;
            int dir = _burstIndex % 2 == 0 ? 1 : -1;
            BulletColor color = _burstIndex % 2 == 0 ? GoldScale : AmethystScale;
            double speed = 1.55 + _burstStep * 0.50;
            double stepOffset = _phaseOffset + _burstStep * dir * 0.09;
            for (int arm = 0; arm < arms; arm++)
            {
                double angle = stepOffset + arm * Math.Tau / arms;
                BulletEntity scale = BulletEntity.CreateAngle(
                    X, Y, angle, speed, BulletKind.Scale, 2.4, color, lifetime: 540);
                scale.TurnRate = dir * 0.0045;
                scale.TurnFrames = 32;
                EmitBullet(manager, scale);
            }

            if (_burstStep < 2)
            {
                _burstStep++;
                ShootTimer = 7;
            }
            else
            {
                _burstStep = 0;
                _burstIndex++;
                _phaseOffset += dir * 0.26;
                ShootTimer = 48;
            }
            return;
        }

        const int orbs = 8;
        double step = Math.Tau / orbs;
        BulletColor orbColor = shotIndex % 2 == 0 ? CrimsonOrb : CyanOrb;
        for (int i = 0; i < orbs; i++)
        {
            EmitBullet(manager, BulletEntity.CreateAngle(
                X, Y, _phaseOffset + i * step, 1.52, BulletKind.Big, 4.2, orbColor, lifetime: 560));
        }
        _phaseOffset += Math.Tau / 16.0;
    }
}

/// <summary>
/// 龙巢晶核灵：后半道中专属，向邻近侧墙发射速度梯度三连米弹并单次壁面反弹，
/// 提前呼应末影龙的晶阵反弹主题；击破清除自身全部敌弹。
/// </summary>
public sealed class EndCrystalWisp : Stage2ScriptedEnemy
{
    private static readonly BulletColor CrystalMagenta = new(244, 68, 212);
    private const int EnterFrames = 32;

    private readonly double _startX;
    private readonly double _startY;
    private readonly double _anchorX;
    private readonly double _anchorY;

    public EndCrystalWisp(double anchorX, double anchorY, int stayFrames = 148, int initialShootDelay = 16)
        : base(anchorX < AreaWidth / 2.0 ? -28.0 : (anchorX > AreaWidth / 2.0 ? AreaWidth + 28.0 : anchorX),
               anchorX == AreaWidth / 2.0 ? -32.0 : Math.Max(16.0, anchorY - 56.0))
    {
        _startX = X;
        _startY = Y;
        _anchorX = anchorX;
        _anchorY = anchorY;

        Hp = 68.0;
        MaxHp = 68.0;
        Defense = 1.2;
        Score = 1200.0;
        Size = 15.0;
        Color = EnemyColors.Purple;
        BulletColor = CrystalMagenta;
        SpriteSetName = "stage2/spirit";
        SpriteHeight = 76.0;
        AnimSpeed = 18;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 2;

        ActiveTimer = Math.Max(48, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = 74;

        double side = anchorX < AreaWidth / 2.0 ? -1.0 : (anchorX > AreaWidth / 2.0 ? 1.0 : 0.0);
        RetreatVx = side * 0.10;
        RetreatVy = -0.22;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage2Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage2Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            X = Lerp(_startX, _anchorX, t);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                X = _anchorX;
                Y = _anchorY;
                BehaviorPhase = Stage2Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.06) * 0.25;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        double[] speeds = { 2.10, 2.55, 3.00 };
        if (Math.Abs(_anchorX - AreaWidth / 2.0) < 20.0)
        {
            FireWallColumn(manager, Math.PI - 0.58, speeds);
            FireWallColumn(manager, 0.58, speeds);
            return;
        }

        double angle = _anchorX < AreaWidth / 2.0 ? Math.PI - 0.62 : 0.62;
        FireWallColumn(manager, angle, speeds);
    }

    private void FireWallColumn(BulletManager manager, double angle, double[] speeds)
    {
        foreach (double speed in speeds)
        {
            BulletEntity rice = BulletEntity.CreateAngle(
                X, Y, angle, speed, BulletKind.Rice, 2.3, CrystalMagenta, lifetime: 540);
            rice.BounceLeft = 1;
            rice.BounceBottom = false;
            rice.BounceMargin = 8.0;
            EmitBullet(manager, rice);
        }
    }
}
