using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Enemy;

/// <summary>
/// 妖精：最基础的小怪。源版 `FairyEnemy`。
/// 从顶部（y&lt;0）出场时自动挂上「快速下潜 → 缓慢下落」的入场轨迹。
/// </summary>
public class FairyEnemy : EnemyEntity
{
    public const string SpriteSet = "stage1/fairy";
    public const double SpriteHeightValue = 42.0;

    public FairyEnemy(double x, double y, MovePattern move = MovePattern.Descend)
        : base(x, y)
    {
        Hp = 40.0;
        MaxHp = 40.0;
        Score = 500.0;
        Size = 13.0;
        Color = EnemyColors.Green;
        SpriteSetName = SpriteSet;
        SpriteHeight = SpriteHeightValue;

        Move = move;
        MoveSpeed = 1.2;
        ShootInterval = 90;
        Pattern = ShootPattern.Aimed;

        if (y < 0.0 && move == MovePattern.Descend)
            ConfigureTopDescent(96.0, 6.2, 0.58);
    }

}

/// <summary>
/// 侧入齐射妖精：从左右任一侧高速切入、减速后缓慢巡航。
///
/// 三个容易踩的点：
///   • 串首（volley_index=0）先开火，后面按 volley_stagger 帧依次跟上；
///   • sprint 阶段**不判离场**——否则一出生就被判出界；
///   • 首弹延迟 lead_in 只是让弹口离开屏幕边缘，之后按 shoot_interval 连射。
/// </summary>
public class FairyVolleyEnemy : FairyEnemy
{
    private readonly string _side;
    private readonly double _entryDirection;
    private readonly double _entryTriggerX;
    private readonly double _entrySpeed = 7.0;
    private readonly double _entryBrake = 0.105;
    private readonly double _cruiseSpeed = 0.78;
    private readonly double _entryVy = 0.52;
    private readonly double _cruiseVy = 0.12;
    private readonly double _aimedSpeed = 4.4;
    private readonly double _aimedRadius = 3.2;

    /// <summary>侧入轨迹：sprint → brake → cruise。</summary>
    public string EntryPhase = "sprint";

    public FairyVolleyEnemy(double x, double y, int volleyIndex = 0, int volleyStagger = 4,
                            int leadIn = 18, string? side = null,
                            int aimWayCount = 1, double aimSpread = 0.0,
                            int shootInterval = 30)
        : base(x, y, MovePattern.Linear)
    {
        _side = side ?? (x < AreaWidth / 2.0 ? "left" : "right");
        _entryDirection = _side == "left" ? 1.0 : -1.0;
        _entryTriggerX = _side == "left" ? 28.0 : AreaWidth - 28.0;

        Vx = _entryDirection * _entrySpeed;
        Vy = _entryVy;

        // 入场闪烁由侧入轨迹取代
        EntryDone = true;
        EntryTimer = 0;

        ShootTimer = leadIn + volleyIndex * volleyStagger;
        ShootInterval = shootInterval;
        AimedWayCount = Math.Max(1, aimWayCount);
        AimedSpread = Math.Max(0.0, aimSpread);
    }

    public override void Update(double dt, double playerX, double playerY)
    {
        Age++;
        MoveCore();

        // 只有完全进入画面并结束减速后才按正常规则退场
        if (EntryPhase == "cruise" &&
            (X < -50.0 || X > AreaWidth + 50.0 || Y > AreaHeight + 50.0))
        {
            Alive = false;
            return;
        }

        ShootTimer--;
    }

    protected override void MoveCore()
    {
        switch (EntryPhase)
        {
            case "sprint":
            {
                X += Vx;
                Y += Vy;
                bool entered = _side == "left" ? X >= _entryTriggerX : X <= _entryTriggerX;
                if (entered)
                    EntryPhase = "brake";
                return;
            }
            case "brake":
            {
                double speed = Math.Max(_cruiseSpeed, Math.Abs(Vx) - _entryBrake);
                Vx = _entryDirection * speed;
                double brakeSpan = _entrySpeed - _cruiseSpeed;
                double brakeLeft = Math.Max(0.0, speed - _cruiseSpeed);
                Vy = _cruiseVy + (_entryVy - _cruiseVy) * brakeLeft / brakeSpan;
                X += Vx;
                Y += Vy;
                if (speed <= _cruiseSpeed + 1e-6)
                {
                    Vx = _entryDirection * _cruiseSpeed;
                    Vy = _cruiseVy;
                    EntryPhase = "cruise";
                }

                return;
            }
            default:
                X += Vx;
                Y += Vy;
                return;
        }
    }

    public override bool CanShoot()
        => EntryPhase != "sprint" && base.CanShoot();

    public override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        if (Pattern != ShootPattern.Aimed)
        {
            base.Shoot(manager, playerX, playerY);
            return;
        }

        double baseAngle = Math.Atan2(playerY - Y, playerX - X);
        foreach (double offset in AimedOffsets())
        {
            manager.AddEnemyBullet(BulletEntity.CreateAngle(
                X, Y, baseAngle + offset, _aimedSpeed, BulletKind.Circle,
                _aimedRadius, BulletColor));
        }
    }
}

/// <summary>灵体：正弦漂移 + 五向散射。源版 `SpiritEnemy`。</summary>
public class SpiritEnemy : EnemyEntity
{
    public const string SpriteSet = "stage1/spirit";
    public const double SpriteHeightValue = 47.0;

    public SpiritEnemy(double x, double y, MovePattern move = MovePattern.Sin)
        : base(x, y)
    {
        Hp = 80.0;
        MaxHp = 80.0;
        Score = 800.0;
        Size = 15.0;
        Color = EnemyColors.Purple;
        SpriteSetName = SpriteSet;
        SpriteHeight = SpriteHeightValue;
        AnimSpeed = 20;

        Move = move;
        MoveSpeed = 0.8;
        MoveAmplitude = 2.0;
        Vx = SinDirection * SinDriftSpeed;
        ShootInterval = 120;
        Pattern = ShootPattern.Spread;

        if (y < 0.0)
            ConfigureTopDescent(150.0, 5.7, 0.45);
    }
}
