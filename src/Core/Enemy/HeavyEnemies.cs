using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Enemy;

/// <summary>守卫按面数分档的弹幕配置（源版 `_GUARD_TIER_CONFIGS`）。</summary>
public sealed record GuardTierConfig(
    double Hp,
    int Interval,
    int RingCount,
    int WideCount,
    double RingSpeed,
    int SpiralArms,
    double SpiralSpeed,
    double SpiralStep,
    double SpiralTurn,
    double AimSpeed,
    double AimSpeedStep,
    double ColumnGap,
    double RowSpacing,
    string[] Cycle);

/// <summary>
/// 守卫：一面起逐级解锁螺旋与圆弹的精英小怪。源版 `GuardEnemy`。
///
/// 它的射击是「按周期表轮换」的状态机：每射一次就推进一格，
/// `pause` 那一格只跳过不发射——所以实际射速比 shoot_interval 慢。
/// </summary>
public class GuardEnemy : EnemyEntity
{
    public const string SpriteSet = "stage1/guardian";
    public const double SpriteHeightValue = 57.0;

    public static readonly GuardTierConfig[] TierConfigs =
    {
        new(700, 46, 18, 22, 1.90, 0, 0.00, 0.00, 0.0000, 3.60, 0.20, 24.0, 8.0,
            new[] { "double_ring", "wide_ring", "pause" }),
        new(480, 34, 20, 26, 2.10, 6, 2.08, 0.26, 0.0018, 4.05, 0.22, 28.0, 8.0,
            new[] { "double_ring", "spiral", "wide_ring", "pause" }),
        new(760, 26, 24, 30, 2.35, 10, 2.40, 0.33, 0.0022, 4.45, 0.25, 32.0, 9.0,
            new[] { "spiral", "double_ring", "spiral_ring", "wide_ring", "pause" }),
        new(330, 24, 28, 36, 2.65, 18, 2.75, 0.42, 0.0028, 5.00, 0.30, 38.0, 10.0,
            new[] { "spiral", "double_ring", "spiral_ring", "pause", "spiral", "wide_ring" }),
    };

    private readonly GuardTierConfig _spec;

    public int GuardTier;
    public int ShotIndex;
    public double SpiralAngle;
    public int AimedRows = 5;
    public int AimedColumns = 2;
    public int AimedVolleys = 1;
    public bool AimedEnabled = true;
    public double AimAngleSpread;

    public GuardEnemy(double x, double y, int guardTier = 1)
        : base(x, y)
    {
        GuardTier = Math.Max(1, Math.Min(4, guardTier));
        _spec = TierConfigs[GuardTier - 1];
        Hp = _spec.Hp;
        MaxHp = _spec.Hp;
        Score = 2000.0 + 600.0 * (GuardTier - 1);
        Size = 19.0;
        Color = EnemyColors.Orange;
        SpriteSetName = SpriteSet;
        SpriteHeight = SpriteHeightValue;
        AnimSpeed = 30;

        Move = MovePattern.Static;
        DeathClearAllOwned = true;
        ShootInterval = _spec.Interval;
        Pattern = ShootPattern.None;

        if (y < 0.0)
            ConfigureTopDescent(88.0, 4.9, 0.38);
    }

    public void ShootRing(BulletManager manager, bool doubled = false)
    {
        int rings = doubled ? 2 : 1;
        int count = doubled ? _spec.RingCount : _spec.WideCount;
        for (int ring = 0; ring < rings; ring++)
        {
            double step = Math.Tau / count;
            double offset = Age * 0.022 + ShotIndex * 0.11 + ring * step * 0.5;
            double speed = _spec.RingSpeed - ring * 0.24;
            for (int i = 0; i < count; i++)
            {
                BulletEntity bullet = BulletEntity.CreateAngle(
                    X, Y, offset + i * step, speed, BulletKind.Circle, 2.6, BulletColor);
                bullet.OwnerId = Id;
                manager.AddEnemyBullet(bullet);
            }
        }
    }

    public void ShootSpiral(BulletManager manager)
    {
        if (_spec.SpiralArms <= 0)
            return;

        double baseAngle = SpiralAngle + Age * 0.012;
        double step = Math.Tau / _spec.SpiralArms;
        for (int arm = 0; arm < _spec.SpiralArms; arm++)
        {
            double speed = _spec.SpiralSpeed + (arm % 3) * 0.09;
            BulletEntity bullet = BulletEntity.CreateAngle(
                X, Y, baseAngle + arm * step, speed, BulletKind.Circle, 2.5, BulletColor);
            bullet.TurnRate = _spec.SpiralTurn;
            bullet.OwnerId = Id;
            manager.AddEnemyBullet(bullet);
        }

        SpiralAngle += _spec.SpiralStep;
    }

    public void ShootAimedColumns(BulletManager manager, double playerX, double playerY)
    {
        if (!AimedEnabled)
            return;

        double baseAngle = Math.Atan2(playerY - Y, playerX - X);
        double fx = Math.Cos(baseAngle);
        double fy = Math.Sin(baseAngle);
        double px = -fy;
        double py = fx;

        int columns = Math.Max(1, AimedColumns);
        double[] columnOffsets;
        if (columns == 1)
        {
            columnOffsets = new[] { 0.0 };
        }
        else
        {
            columnOffsets = new double[columns];
            for (int i = 0; i < columns; i++)
                columnOffsets[i] = -0.5 + i / (double)(columns - 1);
        }

        int volleys = Math.Max(1, AimedVolleys);
        double middleRow = (AimedRows - 1) * 0.5;
        double volleyGap = _spec.RowSpacing * AimedRows * 0.45;

        for (int volley = 0; volley < volleys; volley++)
        {
            for (int row = 0; row < AimedRows; row++)
            {
                double forward = row * _spec.RowSpacing + volley * volleyGap;
                double speed = _spec.AimSpeed
                               + (middleRow - row) * _spec.AimSpeedStep
                               + volley * _spec.AimSpeedStep * 0.5;
                for (int col = 0; col < columnOffsets.Length; col++)
                {
                    double side = columnOffsets[col];
                    double lateral = side * _spec.ColumnGap;
                    double angle = baseAngle + side * AimAngleSpread;
                    BulletEntity bullet = BulletEntity.CreateAngle(
                        X + fx * forward + px * lateral,
                        Y + fy * forward + py * lateral,
                        angle, speed, BulletKind.Rice, 2.65, BulletColor);
                    bullet.OwnerId = Id;
                    manager.AddEnemyBullet(bullet);
                }
            }
        }
    }

    public override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        ShotIndex++;
        string pattern = _spec.Cycle[(ShotIndex - 1) % _spec.Cycle.Length];
        switch (pattern)
        {
            case "double_ring":
                ShootRing(manager, doubled: true);
                break;
            case "wide_ring":
                ShootRing(manager);
                break;
            case "spiral":
                ShootSpiral(manager);
                break;
            case "spiral_ring":
                ShootSpiral(manager);
                ShootRing(manager);
                break;
            case "pause":
                break;
        }
    }
}

/// <summary>
/// 墓穴唤魂者（三面小怪）：下坠到部署位后连发 5 环，环间 9 帧，组间停 110 帧。
/// 环弹每帧匀减速，但有下限保证斜角也能飞出屏幕。
/// </summary>
public class GraveCasterEnemy : EnemyEntity
{
    public const string SpriteSet = "stage3/caster";
    public const double SpriteHeightValue = 88.0;

    public double DeployY;
    public int RingCount;
    public double DiveSpeed = 7.0;
    public string Phase2 = "dive";

    public int VolleyShot;
    public int VolleyRingCount = 5;
    public int VolleyTimer;
    public int VolleyInterval = 9;
    public int PauseTimer;
    public int PauseFrames = 110;

    public double RingSpeed = 2.8;
    public double RingBrake = 0.015;
    public double RingBrakeFloor = 2.2;
    public int RingLifetime = 400;

    public GraveCasterEnemy(double x, double y, double deployY = 165.0, int ringCount = 14)
        : base(x, y)
    {
        Hp = 120.0;
        MaxHp = 120.0;
        Score = 1500.0;
        Size = 15.0;
        Color = EnemyColors.Teal;
        SpriteSetName = SpriteSet;
        SpriteHeight = SpriteHeightValue;
        AnimSpeed = 18;

        DeployY = Math.Min(deployY, 150.0);     // 部署位压在上半屏
        RingCount = ringCount;
        MoveSpeed = 0.8;
        Defense = 2.0;

        EntryDone = true;                       // 入场动画由 dive 阶段承担
        EntryTimer = 0;
        ConfigureTopDescent(DeployY, DiveSpeed, MoveSpeed);
        Phase2 = "dive";
        Pattern = ShootPattern.None;
    }

    public override void Update(double dt, double playerX, double playerY)
    {
        Age++;
        MoveCore();

        // 入场：快速下坠并在部署位前平滑减速
        if (Phase == DropPhase.Dive)
            return;

        Phase2 = "descend";
        if (X < -50.0 || X > AreaWidth + 50.0 || Y > AreaHeight + 50.0)
        {
            Alive = false;
            return;
        }

        // 5 连发 → 组间停顿 → 循环
        if (VolleyShot >= VolleyRingCount)
        {
            PauseTimer++;
            if (PauseTimer >= PauseFrames)
            {
                VolleyShot = 0;
                VolleyTimer = 0;
                PauseTimer = 0;
            }
        }
        else
        {
            VolleyTimer--;
        }
    }

    public override bool CanShoot()
        => Phase2 == "descend" && VolleyShot < VolleyRingCount && VolleyTimer <= 0;

    public override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        if (VolleyShot >= VolleyRingCount)
            return;

        VolleyShot++;
        VolleyTimer = VolleyInterval;

        // 五环方向保持一致（不逐环旋转错开）
        for (int i = 0; i < RingCount; i++)
        {
            double angle = i * Math.Tau / RingCount;
            BulletEntity b = BulletEntity.CreateAngle(
                X, Y, angle, RingSpeed, BulletKind.Circle, 2.5, BulletColor,
                RingLifetime);
            b.Brake = RingBrake;
            b.BrakeFloor = RingBrakeFloor;
            manager.AddEnemyBullet(b);
        }
    }
}
