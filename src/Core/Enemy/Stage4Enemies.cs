using System;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;

namespace TouhouTransfered.Core.Enemy;

public enum Stage4Phase
{
    Enter,
    Active,
    Retreat,
}

public enum ThrallTrack
{
    ArcSweep,
    DiveAndUturn,
    SideRibbon,
}

public enum ThrallShot
{
    TwinAimedVolley,
    Aimed5WayTight,
    AbyssRain,
}

public enum ReaperShot
{
    SingleSniperKnife,
    TwinArcCurtain,
}

public enum NecroSoulShot
{
    OddEvenKnife78,
    SteppedBurst5,
    RingSnapDelay,
}

public enum AbyssCasterShot
{
    WallEcho5,
    CrossfireRitual,
}

public enum SovereignPattern
{
    BoneCataclysm,
    AbyssalHaloWarden,
}

public sealed class CryptWraithEnemy : SpiritEnemy
{
    public CryptWraithEnemy(double x, double y, int direction) : base(x, y)
    {
        SpriteSetName = "stage4/soul";
        SpriteHeight = 80;
        BulletColor = new(119, 0, 155);
        Vx = direction * 1.9;
        Vy = .45;
        MoveSpeed = 0;
        MoveAmplitude = 5;
        ShootInterval = 44;
        Pattern = ShootPattern.Aimed;
        Defense = 1.7;
        EntryDone = true;
    }

    protected override void MoveCore()
    {
        X += Vx;
        Y += Vy + Math.Sin(Age * .045) * MoveAmplitude;
    }
}

public sealed class BoneSniperEnemy : GuardEnemy
{
    private int _aimTimer;
    private int _ringTimer = 30;
    private double _ringAngle;

    public BoneSniperEnemy(double x, double y) : base(x, y, guardTier: 4)
    {
        Hp = MaxHp = Math.Round(Hp * .48);
        Defense = 1.5;
        ShootInterval = 30;
        EntryDone = true;
        EntryTimer = 0;
    }

    public override void Update(double dt, double playerX, double playerY)
    {
        base.Update(dt, playerX, playerY);
        if (EntryDone && Phase != DropPhase.Dive)
        {
            _aimTimer--;
            _ringTimer--;
        }
    }

    public override bool CanShoot() =>
        Alive && EntryDone && Phase != DropPhase.Dive && (_aimTimer <= 0 || _ringTimer <= 0);

    public override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        if (_aimTimer <= 0)
        {
            double aim = Math.Atan2(playerY - Y, playerX - X);
            BulletEntity arrow = BulletEntity.CreateAngle(X, Y, aim, 5.2, BulletKind.Arrow, 2.3, BulletColor);
            arrow.OwnerId = Id;
            manager.AddEnemyBullet(arrow);
            _aimTimer = ShootInterval;
        }

        if (_ringTimer <= 0)
        {
            for (int i = 0; i < 4; i++)
            {
                BulletEntity ball = BulletEntity.CreateAngle(X, Y, _ringAngle + i * Math.PI / 2,
                    2.2, BulletKind.Big, 4.6, BulletColor);
                ball.TurnRate = .004;
                ball.OwnerId = Id;
                manager.AddEnemyBullet(ball);
            }
            _ringAngle = (_ringAngle + Math.PI / 12) % Math.Tau;
            _ringTimer = 40;
        }
    }
}

public sealed class SkeletorEnemy : SpiritEnemy
{
    private bool _transformed;
    private bool _burstPending;

    public SkeletorEnemy(double x, double y, MovePattern move) : base(x, y, move)
    {
        SpriteSetName = "stage4/soul";
        SpriteHeight = 80;
        BulletColor = new(119, 0, 155);
        Defense = 1.6;
        MoveSpeed = .9;
        MoveAmplitude = 2.8;
    }

    public override bool TakeDamage(double amount, DamageSource source = DamageSource.Main)
    {
        if (_transformed)
            return base.TakeDamage(amount, source);

        Hp -= amount / Defense;
        if (Hp <= 0)
        {
            _transformed = true;
            _burstPending = true;
            Hp = MaxHp = 260;
            Defense = 2;
            SpriteSetName = "stage4/skeletor";
            SpriteHeight = 96;
            HitboxHalfWidth = HitboxHalfHeight = -1;
            Move = MovePattern.Strafe;
            MoveSpeed = .45;
            MoveAmplitude = 1.5;
            Pattern = ShootPattern.None;
            ShootInterval = 56;
            ShootTimer = 12;
            Phase = DropPhase.None;
            DropTargetY = null;
            EntryDone = false;
            EntryTimer = 60;
        }
        return false;
    }

    public override bool CanShoot() => !_burstPending && base.CanShoot();

    public void EmitTransformationBurst(BulletManager manager)
    {
        if (!_burstPending)
            return;
        _burstPending = false;
        for (int i = 0; i < 10; i++)
            manager.AddEnemyBullet(BulletEntity.CreateAngle(X, Y, i * Math.Tau / 10,
                1.6, BulletKind.Circle, 2.6, BulletColor));
        for (int i = 0; i < 16; i++)
            manager.AddEnemyBullet(BulletEntity.CreateAngle(X, Y, (i + .5) * Math.Tau / 16,
                2.4, BulletKind.Circle, 2.4, BulletColor));
    }

    public override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        if (!_transformed)
        {
            base.Shoot(manager, playerX, playerY);
            return;
        }

        BulletEntity scale = BulletEntity.CreateAngle(X, Y, Math.Atan2(playerY - Y, playerX - X),
            1.15, BulletKind.Rice, 2.4, BulletColor, 700);
        scale.SlotOverride = "g01_00";
        scale.Accel = .028;
        manager.AddEnemyBullet(scale);
    }
}

/// <summary>
/// 第四面「地下墓穴深处」东方原作风格敌机基类：
/// 统一实现 Enter → Active → Retreat 三段生命周期（零沉底漏怪）、
/// MaxShots 单发弹链、屏内安全区开火、确定性伪随机与分层消弹。
/// </summary>
public abstract class Stage4ScriptedEnemy : EnemyEntity
{
    private const double FireMinX = 18.0;
    private const double FireMaxX = AreaWidth - 18.0;
    private const double FireMinY = 14.0;
    private const double FireMaxY = 420.0;

    public Stage4Phase BehaviorPhase { get; protected set; } = Stage4Phase.Enter;

    /// <summary>最大开火轮数（0 或 int.MaxValue = 不限；1 = 单发整队弹链）。</summary>
    public int MaxShots;

    protected int ActiveTimer;
    protected bool ManualRetreat;
    protected double RetreatVx;
    protected double RetreatVy = -0.25;
    protected int ShotSerial;
    private readonly uint _seed;

    protected Stage4ScriptedEnemy(double x, double y, int seed = 0) : base(x, y)
    {
        _seed = unchecked((uint)(seed * 747796405 + (int)Math.Round(x * 13.0) * 289133645));
        EntryDone = true;
        EntryTimer = 0;
        Pattern = ShootPattern.None;
        Move = MovePattern.Static;
        DeathCancelMode = EnemyDeathCancelMode.None;
    }

    protected bool IsInsideFireBounds() =>
        X is >= FireMinX and <= FireMaxX && Y is >= FireMinY and <= FireMaxY;

    protected virtual bool UsesTimelineTrack => false;

    public override void Update(double dt, double playerX, double playerY)
    {
        Age++;
        StepBehavior();

        if (BehaviorPhase == Stage4Phase.Retreat &&
            (X < -64.0 || X > AreaWidth + 64.0 || Y < -72.0 || Y > AreaHeight + 48.0))
        {
            Alive = false;
            return;
        }

        if (BehaviorPhase == Stage4Phase.Active)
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
        if (BehaviorPhase == Stage4Phase.Retreat)
            return;
        BehaviorPhase = Stage4Phase.Retreat;
        ManualRetreat = true;
    }

    public override void TriggerRetreat()
    {
        if (BehaviorPhase == Stage4Phase.Retreat)
        {
            ManualRetreat = true;
            return;
        }

        Vx = X < AreaWidth / 2.0 ? -1.8 : 1.8;
        Vy = -4.0;
        RetreatVx = X < AreaWidth / 2.0 ? -0.06 : 0.06;
        RetreatVy = -0.20;
        BeginRetreat();
    }

    public override bool CanShoot() =>
        Alive
        && BehaviorPhase == Stage4Phase.Active
        && (MaxShots <= 0 || ShotSerial < MaxShots)
        && IsInsideFireBounds()
        && base.CanShoot();

    public sealed override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        int shot = ShotSerial++;
        OnShoot(manager, playerX, playerY, shot);
    }

    protected abstract void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex);

    protected BulletEntity EmitBullet(BulletManager manager, BulletEntity bullet)
    {
        if (DeathCancelMode is EnemyDeathCancelMode.OwnedBullets or EnemyDeathCancelMode.OwnedAndRadius)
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
/// 墓穴亡奴（四面基础杂兵，HP 42 / Def 1.8）：双粒差速单发狙链、5-way 紧凑点名速杀波、
/// 与 3 粒慢速深渊散落雨弹，击破不自动消弹（None）并掉落 1 枚 Power。
/// </summary>
public sealed class CryptThrall : Stage4ScriptedEnemy
{
    private static readonly BulletColor ThrallGreen = new(72, 232, 112);
    private static readonly BulletColor ThrallCrimson = new(236, 52, 62);

    private readonly ThrallTrack _track;
    private readonly ThrallShot _shot;
    private readonly bool _fromLeft;
    private readonly double _startX;
    private readonly double _startY;
    private readonly double _anchorY;
    private readonly int _enterFrames;
    private readonly int _sweepFrames;

    public ThrallTrack Track => _track;
    public ThrallShot ShotMode => _shot;

    public CryptThrall(double x, double y, ThrallTrack track, ThrallShot shot = ThrallShot.TwinAimedVolley,
                       double anchorY = 122.0, int stayFrames = 56,
                       int initialShootDelay = 14, bool crimson = false,
                       int maxShots = 0, int seed = 0)
        : base(x, y, seed)
    {
        _track = track;
        _shot = shot;
        _fromLeft = x < AreaWidth / 2.0;
        _startX = x;
        _startY = y;
        _anchorY = anchorY;
        _enterFrames = track == ThrallTrack.SideRibbon ? 10 : 24;
        _sweepFrames = 128;

        Hp = 42.0;
        MaxHp = 42.0;
        Defense = 1.8;
        Score = 700.0;
        Size = 14.0;
        Color = crimson ? EnemyColors.Red : EnemyColors.Green;
        BulletColor = crimson ? ThrallCrimson : ThrallGreen;
        SpriteSetName = "stage4/undead";
        SpriteHeight = 36.0;
        DeathCancelMode = EnemyDeathCancelMode.None;
        PowerDropCount = 1;
        MaxShots = maxShots;

        ActiveTimer = Math.Max(20, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = track == ThrallTrack.ArcSweep ? 36 : 28;

        if (track == ThrallTrack.SideRibbon)
            RetreatVx = (_fromLeft ? 1 : -1) * 0.06;
        else if (track == ThrallTrack.DiveAndUturn)
            RetreatVx = (_fromLeft ? -1 : 1) * 0.14;
        RetreatVy = -0.26;
    }

    protected override bool UsesTimelineTrack => _track == ThrallTrack.ArcSweep && !ManualRetreat;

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
            case ThrallTrack.ArcSweep:
            {
                double u = Age / (double)_sweepFrames;
                double endX = _fromLeft ? AreaWidth + 56.0 : -56.0;
                X = Lerp(_startX, endX, u);
                Y = _startY + Math.Sin(Math.Min(1.0, u) * Math.PI) * 92.0 - Math.Pow(u, 3.0) * (_startY + 70.0);
                if (u < 0.14)
                    BehaviorPhase = Stage4Phase.Enter;
                else if (u <= 0.78)
                    BehaviorPhase = Stage4Phase.Active;
                else
                    BehaviorPhase = Stage4Phase.Retreat;
                break;
            }
            case ThrallTrack.DiveAndUturn:
            {
                if (BehaviorPhase == Stage4Phase.Enter)
                {
                    double t = EaseOutCubic(Age / (double)_enterFrames);
                    Y = Lerp(_startY, _anchorY, t);
                    if (Age >= _enterFrames)
                    {
                        Y = _anchorY;
                        BehaviorPhase = Stage4Phase.Active;
                    }
                }
                else if (BehaviorPhase == Stage4Phase.Active)
                {
                    Y += Math.Sin(Age * 0.10) * 0.28;
                }
                break;
            }
            case ThrallTrack.SideRibbon:
            {
                double dir = _fromLeft ? 1.0 : -1.0;
                if (BehaviorPhase == Stage4Phase.Enter)
                {
                    X += dir * 4.8;
                    Y += Math.Sin(Age * 0.07) * 0.50;
                    if (Age >= _enterFrames)
                        BehaviorPhase = Stage4Phase.Active;
                }
                else if (BehaviorPhase == Stage4Phase.Active)
                {
                    X += dir * 4.6;
                    Y += Math.Sin(Age * 0.07) * 0.50;
                }
                break;
            }
        }
    }

    protected override void BeginRetreat()
    {
        if (BehaviorPhase == Stage4Phase.Retreat)
            return;
        base.BeginRetreat();
        if (_track == ThrallTrack.SideRibbon)
        {
            Vx = (_fromLeft ? 1.0 : -1.0) * 4.4;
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
            case ThrallShot.TwinAimedVolley:
                EmitBullet(manager, BulletEntity.CreateAngle(X, Y, aim, 4.45, BulletKind.Circle, 2.3, BulletColor));
                EmitBullet(manager, BulletEntity.CreateAngle(X, Y, aim, 3.80, BulletKind.Circle, 2.3, BulletColor));
                break;
            case ThrallShot.Aimed5WayTight:
                for (int i = -2; i <= 2; i++)
                    EmitBullet(manager, BulletEntity.CreateAngle(X, Y, aim + i * 0.12, 3.70, BulletKind.Circle, 2.3, BulletColor));
                break;
            case ThrallShot.AbyssRain:
                for (int i = 0; i < 3; i++)
                {
                    double angle = Math.PI / 2.0 + (NextUnit(i * 2) - 0.5) * 1.04;
                    double speed = 1.36 + NextUnit(i * 2 + 1) * 0.54;
                    EmitBullet(manager, BulletEntity.CreateAngle(X, Y, angle, speed, BulletKind.Circle, 2.3, BulletColor));
                }
                break;
        }
    }
}

/// <summary>
/// 幽陵冥镰（四面疾速侧掠兵，HP 54 / Def 1.9），92 帧弧掠切入后反弯上撤，至多开火 1 轮（MaxShots = 1）。
///   · SingleSniperKnife：单发 4.65 高速苦无狙，驱动高频精准微移；
///   · TwinArcCurtain：对称双速下弯弧鳞弹对（1.56 与 2.05），构成四面高密交叉网格。
/// </summary>
public sealed class CryptReaper : Stage4ScriptedEnemy
{
    private static readonly BulletColor ReaperCrimson = new(236, 52, 62);
    private static readonly BulletColor ReaperPurple = new(192, 92, 248);
    private const int SweepFrames = 92;

    private readonly ReaperShot _shot;
    private readonly bool _fromLeft;
    private readonly double _startX;
    private readonly double _startY;
    private readonly double _dip;

    public ReaperShot ShotMode => _shot;

    public CryptReaper(double x, double y, ReaperShot shot = ReaperShot.SingleSniperKnife,
                       double dip = 104.0, int initialShootDelay = 20)
        : base(x, y)
    {
        _shot = shot;
        _fromLeft = x < AreaWidth / 2.0;
        _startX = x;
        _startY = y;
        _dip = dip;

        Hp = 54.0;
        MaxHp = 54.0;
        Defense = 1.9;
        Score = 850.0;
        Size = 14.0;
        Color = EnemyColors.Red;
        BulletColor = shot == ReaperShot.SingleSniperKnife ? ReaperCrimson : ReaperPurple;
        SpriteSetName = "stage4/undead";
        SpriteHeight = 38.0;
        DeathCancelMode = EnemyDeathCancelMode.None;
        PowerDropCount = 1;
        MaxShots = 1;

        ShootTimer = initialShootDelay;
        ShootInterval = 24;
        RetreatVx = (_fromLeft ? 1.0 : -1.0) * 0.14;
        RetreatVy = -0.28;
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
            BehaviorPhase = Stage4Phase.Enter;
        else if (u < 0.76)
            BehaviorPhase = Stage4Phase.Active;
        else
            BehaviorPhase = Stage4Phase.Retreat;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_shot == ReaperShot.SingleSniperKnife)
        {
            double aim = Math.Atan2(playerY - Y, playerX - X);
            EmitBullet(manager, BulletEntity.CreateAngle(
                X, Y, aim, 4.65, BulletKind.Knife, 2.3, ReaperCrimson, lifetime: 520));
            return;
        }

        const double down = Math.PI / 2.0;
        double[] speeds = { 1.56, 2.05 };
        for (int s = 0; s < speeds.Length; s++)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                BulletEntity scale = BulletEntity.CreateAngle(
                    X, Y, down + side * (0.34 + s * 0.14), speeds[s], BulletKind.Scale, 2.4, ReaperPurple, lifetime: 540);
                scale.TurnRate = -side * 0.0055;
                scale.TurnFrames = 32;
                EmitBullet(manager, scale);
            }
        }
    }
}

/// <summary>
/// 墓魂死灵（四面中坚精英，HP 150 / Def 2.1），支持 7/8 奇偶飞刀扇、5 连阶梯箭弹与
/// 8 箭环绕定形锁角加速冲击（含 Bomb 消弹安全保护），击破清除自身全部敌弹（OwnedBullets）。
/// </summary>
public sealed class NecroSoul : Stage4ScriptedEnemy
{
    private static readonly BulletColor SoulPurple = new(192, 92, 248);
    private static readonly BulletColor SoulCyan = new(64, 224, 240);
    private const int EnterFrames = 36;
    private const int SnapBrakeFrames = 14;
    private const int SnapLaunchFrame = 24;

    private readonly NecroSoulShot _shot;
    private readonly double _startY;
    private readonly double _anchorY;
    private int _burstStep;
    private double _burstAim;

    public NecroSoulShot ShotMode => _shot;

    public NecroSoul(double x, double y, NecroSoulShot shot = NecroSoulShot.OddEvenKnife78,
                     double anchorY = 120.0, int stayFrames = 168, int initialShootDelay = 16)
        : base(x, y)
    {
        _shot = shot;
        _startY = y;
        _anchorY = anchorY;

        Hp = 150.0;
        MaxHp = 150.0;
        Defense = 2.1;
        Score = 1900.0;
        Size = 16.0;
        Color = EnemyColors.Purple;
        BulletColor = shot == NecroSoulShot.OddEvenKnife78 ? SoulPurple : SoulCyan;
        SpriteSetName = "stage4/soul";
        SpriteHeight = 76.0;
        AnimSpeed = 20;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 3;

        ActiveTimer = Math.Max(60, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = shot switch
        {
            NecroSoulShot.OddEvenKnife78 => 48,
            NecroSoulShot.SteppedBurst5 => 56,
            _ => 72,
        };
        RetreatVx = 0.0;
        RetreatVy = -0.25;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage4Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage4Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage4Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.05) * 0.28;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        double aim = Math.Atan2(playerY - Y, playerX - X);

        if (_shot == NecroSoulShot.OddEvenKnife78)
        {
            if (shotIndex % 2 == 0)
            {
                for (int idx = -3; idx <= 3; idx++)
                {
                    EmitBullet(manager, BulletEntity.CreateAngle(
                        X, Y, aim + idx * 0.12, 3.65, BulletKind.Knife, 2.3, SoulPurple, lifetime: 540));
                }
            }
            else
            {
                foreach (double offset in new[] { -0.42, -0.30, -0.18, -0.06, 0.06, 0.18, 0.30, 0.42 })
                {
                    EmitBullet(manager, BulletEntity.CreateAngle(
                        X, Y, aim + offset, 3.20, BulletKind.Knife, 2.3, SoulCyan, lifetime: 540));
                }
            }
            return;
        }

        if (_shot == NecroSoulShot.SteppedBurst5)
        {
            if (_burstStep == 0)
                _burstAim = aim;
            double speed = 2.60 + _burstStep * 0.45;
            for (int i = -1; i <= 1; i++)
            {
                EmitBullet(manager, BulletEntity.CreateAngle(
                    X, Y, _burstAim + i * 0.13, speed, BulletKind.Arrow, 2.2, SoulCyan, lifetime: 540));
            }
            if (_burstStep < 4)
            {
                _burstStep++;
                ShootTimer = 6;
            }
            else
            {
                _burstStep = 0;
                ShootTimer = 56;
            }
            return;
        }

        const int ringCount = 8;
        for (int i = 0; i < ringCount; i++)
        {
            double expandAngle = i * Math.Tau / ringCount + shotIndex * 0.22;
            const double expandSpeed = 1.50;
            BulletEntity arrow = BulletEntity.CreateAngle(
                X, Y, expandAngle, expandSpeed, BulletKind.Arrow, 2.2, SoulCyan, lifetime: 540);
            arrow.Brake = expandSpeed / SnapBrakeFrames;
            arrow.BrakeFloor = 0.0;
            arrow.OnUpdate = (b, px, py, _) =>
            {
                if (b.CancelTimer > 0)
                    return;
                if (b.Age == SnapBrakeFrames + 1)
                {
                    b.Vx = 0.0;
                    b.Vy = 0.0;
                    b.Brake = 0.0;
                    b.Angle = Math.Atan2(py - b.Y, px - b.X);
                }
                else if (b.Age == SnapLaunchFrame)
                {
                    double lockAim = Math.Atan2(py - b.Y, px - b.X);
                    b.SetVelocity(lockAim, 0.70);
                    b.Accel = 0.058;
                    b.MaxSpeed = 4.25;
                    b.OnUpdate = null;
                }
            };
            EmitBullet(manager, arrow);
        }
    }
}

/// <summary>
/// 骨傀变身灵（四面招牌变身精英）：
///   · 一阶段（stage4/soul，HP 110 / Def 1.9）发射 5-way 慢中速圆弹；
///   · 首次致命伤触发变身（stage4/skeletor，HP 240 / Def 2.4），不无限滞留，下一帧释放
///     12+16 双圈变身反击环，随后发射 3-way 加速鳞弹，超时仍正常上撤。
/// 击破清除自身全部敌弹（OwnedBullets），掉落 4 枚 Power。
/// </summary>
public sealed class CryptSkeletor : Stage4ScriptedEnemy
{
    private static readonly BulletColor SoulPurple = new(192, 92, 248);
    private static readonly BulletColor CrimsonScale = new(236, 52, 62);
    private const int EnterFrames = 36;

    private readonly double _startY;
    private readonly double _anchorY;
    private bool _transformed;
    private bool _transformBurstPending;

    public bool Transformed => _transformed;

    public CryptSkeletor(double x, double y, double anchorY = 122.0,
                         int stayFrames = 160, int initialShootDelay = 18)
        : base(x, y)
    {
        _startY = y;
        _anchorY = anchorY;

        Hp = 110.0;
        MaxHp = 110.0;
        Defense = 1.9;
        Score = 2600.0;
        Size = 17.0;
        Color = EnemyColors.Purple;
        BulletColor = SoulPurple;
        SpriteSetName = "stage4/soul";
        SpriteHeight = 76.0;
        AnimSpeed = 20;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 4;

        ActiveTimer = Math.Max(72, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = 52;
        RetreatVx = 0.0;
        RetreatVy = -0.24;
    }

    public override bool TakeDamage(double amount, DamageSource source = DamageSource.Main)
    {
        if (_transformed)
            return base.TakeDamage(amount, source);

        Hp -= amount / Defense;
        if (Hp <= 0.0)
        {
            _transformed = true;
            _transformBurstPending = true;
            Hp = MaxHp = 240.0;
            Defense = 2.4;
            SpriteSetName = "stage4/skeletor";
            SpriteHeight = 92.0;
            HitboxHalfWidth = HitboxHalfHeight = -1;
            if (BehaviorPhase != Stage4Phase.Retreat)
                ActiveTimer = Math.Clamp(ActiveTimer, 72, 140);
            ShootTimer = 0;
            ShootInterval = 44;
        }
        return false;
    }

    public override bool CanShoot() =>
        Alive
        && BehaviorPhase == Stage4Phase.Active
        && IsInsideFireBounds()
        && (_transformBurstPending || base.CanShoot());

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage4Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage4Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage4Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.05) * 0.25;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_transformBurstPending)
        {
            _transformBurstPending = false;
            for (int i = 0; i < 12; i++)
            {
                EmitBullet(manager, BulletEntity.CreateAngle(
                    X, Y, i * Math.Tau / 12.0, 1.85, BulletKind.Circle, 2.3, SoulPurple, lifetime: 540));
            }
            for (int i = 0; i < 16; i++)
            {
                EmitBullet(manager, BulletEntity.CreateAngle(
                    X, Y, (i + 0.5) * Math.Tau / 16.0, 2.65, BulletKind.Circle, 2.3, SoulPurple, lifetime: 540));
            }
            ShootTimer = 24;
            return;
        }

        double aim = Math.Atan2(playerY - Y, playerX - X);
        if (!_transformed)
        {
            for (int i = -2; i <= 2; i++)
            {
                EmitBullet(manager, BulletEntity.CreateAngle(
                    X, Y, aim + i * 0.16, 2.75, BulletKind.Circle, 2.3, SoulPurple, lifetime: 520));
            }
            return;
        }

        for (int i = -1; i <= 1; i++)
        {
            BulletEntity scale = BulletEntity.CreateAngle(
                X, Y, aim + i * 0.14, 1.35, BulletKind.Scale, 2.4, CrimsonScale, lifetime: 600);
            scale.Accel = 0.042;
            scale.MaxSpeed = 4.55;
            EmitBullet(manager, scale);
        }
    }
}

/// <summary>
/// 深渊唤魂师（四面强力精英，HP 190 / Def 2.2），击破清除自身全部敌弹（OwnedBullets）。
///   · WallEcho5：向邻近侧墙发射 5 连速度梯度米弹纵列并单次壁面折返（单形 Rice）；
///   · CrossfireRitual：10 粒慢速旋转仪式环（1.75）与 3-way 高速狙（3.95）按拍交替（单形 Rice）。
/// </summary>
public sealed class AbyssalCaster : Stage4ScriptedEnemy
{
    private static readonly BulletColor EchoCyan = new(64, 224, 240);
    private static readonly BulletColor RitualEmerald = new(72, 232, 112);
    private static readonly BulletColor RitualCrimson = new(236, 52, 62);
    private const int EnterFrames = 36;

    private readonly AbyssCasterShot _shot;
    private readonly double _startY;
    private readonly double _anchorY;
    private double _ringAngle;

    public AbyssCasterShot ShotMode => _shot;

    public AbyssalCaster(double x, double y, AbyssCasterShot shot = AbyssCasterShot.WallEcho5,
                         double anchorY = 128.0, int stayFrames = 172, int initialShootDelay = 16)
        : base(x, y)
    {
        _shot = shot;
        _startY = y;
        _anchorY = anchorY;

        Hp = 190.0;
        MaxHp = 190.0;
        Defense = 2.2;
        Score = 2400.0;
        Size = 16.0;
        Color = EnemyColors.Teal;
        BulletColor = shot == AbyssCasterShot.WallEcho5 ? EchoCyan : RitualEmerald;
        SpriteSetName = "stage4/caster";
        SpriteHeight = 84.0;
        AnimSpeed = 18;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 4;

        ActiveTimer = Math.Max(60, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = shot == AbyssCasterShot.WallEcho5 ? 62 : 34;
        RetreatVx = 0.0;
        RetreatVy = -0.23;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage4Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage4Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage4Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.05) * 0.25;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_shot == AbyssCasterShot.WallEcho5)
        {
            double[] speeds = { 2.10, 2.50, 2.90, 3.30, 3.70 };
            if (Math.Abs(X - AreaWidth / 2.0) < 20.0)
            {
                FireWallColumn(manager, Math.PI - 0.56, speeds);
                FireWallColumn(manager, 0.56, speeds);
                return;
            }

            double wallAngle = X < AreaWidth / 2.0 ? Math.PI - 0.60 : 0.60;
            FireWallColumn(manager, wallAngle, speeds);
            return;
        }

        if (shotIndex % 2 == 0)
        {
            const int ringCount = 10;
            for (int i = 0; i < ringCount; i++)
            {
                EmitBullet(manager, BulletEntity.CreateAngle(
                    X, Y, _ringAngle + i * Math.Tau / ringCount, 1.75,
                    BulletKind.Rice, 2.3, RitualEmerald, lifetime: 540));
            }
            _ringAngle += 0.28;
            return;
        }

        double aim = Math.Atan2(playerY - Y, playerX - X);
        for (int i = -1; i <= 1; i++)
        {
            EmitBullet(manager, BulletEntity.CreateAngle(
                X, Y, aim + i * 0.14, 3.95, BulletKind.Rice, 2.3, RitualCrimson, lifetime: 520));
        }
    }

    private void FireWallColumn(BulletManager manager, double angle, double[] speeds)
    {
        foreach (double speed in speeds)
        {
            BulletEntity rice = BulletEntity.CreateAngle(
                X, Y, angle, speed, BulletKind.Rice, 2.3, EchoCyan, lifetime: 560);
            rice.BounceLeft = 1;
            rice.BounceBottom = false;
            rice.BounceMargin = 8.0;
            EmitBullet(manager, rice);
        }
    }
}

/// <summary>
/// 墓穴领主守卫（四面大型核心，HP 560~680 / Def 2.8），限时驻留后上撤，击破清除归属全弹并附带 178px 清弹：
///   · BoneCataclysm：5 拍 14 臂正反交替柔弧鳞弹旋爆 + 46 帧清晰休止窗（单形 Scale）；
///   · AbyssalHaloWarden：12 玉双拍错格大玉环 + 50 帧休止（单形 Big，Act 6 错半拍部署）。
/// </summary>
public sealed class CatacombSovereign : Stage4ScriptedEnemy
{
    private static readonly BulletColor GoldScale = new(248, 212, 64);
    private static readonly BulletColor CrimsonScale = new(236, 52, 62);
    private static readonly BulletColor CyanOrb = new(64, 224, 240);
    private const int EnterFrames = 40;

    private readonly SovereignPattern _pattern;
    private readonly double _startY;
    private readonly double _anchorY;
    private double _phaseOffset;
    private int _burstStep;
    private int _burstGroup;

    public SovereignPattern GuardPattern => _pattern;

    public CatacombSovereign(double x, double y, SovereignPattern pattern,
                              double anchorY = 124.0, int stayFrames = 340,
                              double hp = 680.0, int initialShootDelay = 18)
        : base(x, y)
    {
        _pattern = pattern;
        _startY = y;
        _anchorY = anchorY;

        Hp = hp;
        MaxHp = hp;
        Defense = 2.8;
        Score = 5600.0;
        Size = 23.0;
        Color = EnemyColors.Orange;
        BulletColor = pattern == SovereignPattern.BoneCataclysm ? GoldScale : CrimsonScale;
        SpriteSetName = "stage4/skeleton";
        SpriteHeight = 98.0;
        AnimSpeed = 28;

        DeathClearAllOwned = true;
        DeathCancelMode = EnemyDeathCancelMode.OwnedAndRadius;
        DeathCancelRadius = 178.0;
        PowerDropCount = 7;

        ActiveTimer = Math.Max(90, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = pattern == SovereignPattern.BoneCataclysm ? 46 : 50;
        RetreatVx = 0.0;
        RetreatVy = -0.18;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage4Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage4Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage4Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.03) * 0.22;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_pattern == SovereignPattern.BoneCataclysm)
        {
            const int arms = 14;
            int dir = _burstGroup % 2 == 0 ? 1 : -1;
            BulletColor color = _burstGroup % 2 == 0 ? GoldScale : CrimsonScale;
            double speed = 1.55 + _burstStep * 0.42;
            double stepOffset = _phaseOffset + _burstStep * dir * 0.075;
            for (int arm = 0; arm < arms; arm++)
            {
                double angle = stepOffset + arm * Math.Tau / arms;
                BulletEntity scale = BulletEntity.CreateAngle(
                    X, Y, angle, speed, BulletKind.Scale, 2.4, color, lifetime: 540);
                scale.TurnRate = dir * 0.0052;
                scale.TurnFrames = 34;
                EmitBullet(manager, scale);
            }

            if (_burstStep < 4)
            {
                _burstStep++;
                ShootTimer = 5;
            }
            else
            {
                _burstStep = 0;
                _burstGroup++;
                _phaseOffset += dir * 0.24;
                ShootTimer = 46;
            }
            return;
        }

        const int orbs = 12;
        double step = Math.Tau / orbs;
        bool secondStep = _burstStep == 1;
        BulletColor orbColor = (_burstGroup + _burstStep) % 2 == 0 ? CrimsonScale : CyanOrb;
        double ringOffset = _phaseOffset + (secondStep ? step * 0.5 : 0.0);
        double ringSpeed = secondStep ? 2.05 : 1.58;
        for (int i = 0; i < orbs; i++)
        {
            EmitBullet(manager, BulletEntity.CreateAngle(
                X, Y, ringOffset + i * step, ringSpeed, BulletKind.Big, 4.2, orbColor, lifetime: 560));
        }

        if (_burstStep == 0)
        {
            _burstStep = 1;
            ShootTimer = 8;
        }
        else
        {
            _burstStep = 0;
            _burstGroup++;
            _phaseOffset += Math.Tau / 24.0;
            ShootTimer = 50;
        }
    }
}
