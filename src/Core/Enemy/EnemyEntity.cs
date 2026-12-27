using System;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;

namespace TouhouTransfered.Core.Enemy;

/// <summary>
/// 敌机基类，逐行对齐源版 `entities/enemy.py:Enemy`。
///
/// 源版每帧的更新顺序是固定的：先入场计时（未完成则**直接 return**，不移动、不射击），
/// 再移动、再判离场、最后才递减射击计时。这个顺序决定了「小怪从屏幕外走进来」的
/// 第一帧到底动不动，对拍时必须一模一样。
/// </summary>
public class EnemyEntity : ICombatTarget, TouhouTransfered.Core.Player.ISpellTarget
{
    public const double AreaWidth = 576.0;
    public const double AreaHeight = 670.0;

    public int Id = -1;
    public double X;
    public double Y;
    public double Vx;
    public double Vy;

    public double Hp;
    public double MaxHp;
    public double Score;
    public double Size;
    public double Defense = 1.0;

    public bool Alive { get; set; } = true;
    public int Age;

    /// <summary>本体填充色（源版 `Enemy.color`）；没有贴图时画六边形。</summary>
    public BulletColor Color = EnemyColors.Red;

    /// <summary>弹幕颜色（源版 `refresh_bullet_color()` 的产物）。</summary>
    public BulletColor BulletColor = BulletColor.Red;

    // ---- 贴图元数据（渲染层消费，Core 不读文件）----
    /// <summary>贴图集名（如 "stage1/fairy"），由渲染层解析成实际路径。</summary>
    public string SpriteSetName = "";

    public string[] SpritePaths = Array.Empty<string>();
    public double SpriteHeight;
    public int AnimSpeed = 15;

    /// <summary>判定盒半径注入位：源版从贴图透明像素扫出来，这里由资源层填。
    /// 负数表示没注入，回退到 `Size * 0.85` 的圆。</summary>
    public double HitboxHalfWidth = -1.0;
    public double HitboxHalfHeight = -1.0;

    // ---- 射击 ----
    public int ShootTimer;
    public int ShootInterval = 60;
    public ShootPattern Pattern = ShootPattern.Aimed;
    public int AimedWayCount = 1;
    public double AimedSpread;

    // ---- 移动 ----
    public MovePattern Move = MovePattern.Static;
    public double MoveSpeed = 1.0;
    public double MoveAmplitude;

    /// <summary>正弦漂移方向：出生在左半屏就往右飘（源版按出生点定符号）。</summary>
    public int SinDirection;
    public double SinDriftSpeed = 0.8;
    public double SinBobAmplitude = 0.24;

    // ---- 顶部入场 ----
    public double? DropTargetY;
    public double DropFastSpeed;
    public double DropSlowSpeed;
    public double DropBrakeDistance;
    public DropPhase Phase = DropPhase.None;

    public bool EntryDone;
    public int EntryTimer = 60;

    /// <summary>击破时是否清空属于自己的弹幕（守卫类用）。</summary>
    public bool DeathClearAllOwned;

    /// <summary>击破消弹模式（默认沿用 LocalRadius，向后兼容既有关卡）。</summary>
    public EnemyDeathCancelMode DeathCancelMode = EnemyDeathCancelMode.LocalRadius;

    /// <summary>当 DeathCancelMode 为 OwnedAndRadius 时附加的局部消弹半径。</summary>
    public double DeathCancelRadius = 132.0;

    /// <summary>自定义红 Power 掉落数（-1 表示沿用关卡默认 2 块）。</summary>
    public int PowerDropCount = -1;

    /// <summary>由导演层通知在场敌机提前平滑撤离。</summary>
    public virtual void TriggerRetreat() { }

    protected EnemyEntity(double x, double y)
    {
        X = x;
        Y = y;
        SinDirection = x < AreaWidth / 2.0 ? 1 : -1;
    }

    // ---------------- 每帧 ----------------

    /// <summary>推进一帧。对应源版 `Enemy.update(dt, player_x, player_y)`。</summary>
    public virtual void Update(double dt, double playerX, double playerY)
    {
        Age++;

        // 入场：计时结束前原地不动，也不递减射击计时
        if (!EntryDone)
        {
            EntryTimer--;
            if (EntryTimer <= 0)
                EntryDone = true;
            return;
        }

        MoveCore();

        // 走出战斗区自动退场，防止漏怪卡关
        if (X < -50.0 || X > AreaWidth + 50.0 || Y > AreaHeight + 50.0)
        {
            Alive = false;
            return;
        }

        ShootTimer--;
    }

    /// <summary>源版 `configure_top_descent()`：从顶部快速下潜到目标高度再缓慢下落。</summary>
    public bool ConfigureTopDescent(double targetY, double fastSpeed = 6.0,
                                   double slowSpeed = 0.55, double brakeDistance = 64.0)
    {
        double upperLimit = AreaHeight * 0.5 - Size;
        targetY = Math.Min(targetY, upperLimit);
        if (Y >= targetY - 1e-6)
            return false;

        DropTargetY = targetY;
        DropFastSpeed = Math.Max(1.0, fastSpeed);
        DropSlowSpeed = Math.Max(0.12, slowSpeed);
        DropBrakeDistance = Math.Max(24.0, brakeDistance);
        Phase = DropPhase.Dive;

        // 下潜直接替代入场闪烁
        EntryDone = true;
        EntryTimer = 0;
        return true;
    }

    /// <summary>慢速下落阶段保留各兵种的横向移动特征。</summary>
    protected virtual void MoveAfterTopDescent()
    {
        double speed = DropSlowSpeed;
        switch (Move)
        {
            case MovePattern.Linear:
                X += Vx;
                Y += speed;
                break;
            case MovePattern.Sin:
                X += SinDirection * SinDriftSpeed;
                Y += speed + Math.Sin(Age * 0.03) * SinBobAmplitude;
                break;
            case MovePattern.Strafe:
                Y += speed;
                X += Math.Sin(Age * 0.04) * MoveAmplitude;
                break;
            default:
                Y += speed;
                break;
        }
    }

    protected virtual void MoveCore()
    {
        if (Phase == DropPhase.Dive)
        {
            double remaining = Math.Max(0.0, (DropTargetY ?? Y) - Y);
            double blend = Math.Min(1.0, remaining / DropBrakeDistance);
            blend = blend * blend * (3.0 - 2.0 * blend);        // smoothstep：越接近目标越慢
            double speed = DropSlowSpeed + (DropFastSpeed - DropSlowSpeed) * blend;
            double step = Math.Min(remaining, Math.Max(DropSlowSpeed, speed));
            Y += step;
            if (remaining <= step + 1e-6)
            {
                Y = DropTargetY ?? Y;
                Phase = DropPhase.Slow;
            }

            return;
        }

        if (Phase == DropPhase.Slow)
        {
            MoveAfterTopDescent();
            return;
        }

        switch (Move)
        {
            case MovePattern.Static:
                break;
            case MovePattern.Linear:
                X += Vx;
                Y += Vy;
                break;
            case MovePattern.Sin:
                X += SinDirection * SinDriftSpeed;
                Y += MoveSpeed + Math.Sin(Age * 0.03) * SinBobAmplitude;
                break;
            case MovePattern.Strafe:
                Y += MoveSpeed;
                X += Math.Sin(Age * 0.04) * MoveAmplitude;
                break;
            case MovePattern.Descend:
                Y += MoveSpeed;
                break;
        }
    }

    // ---------------- 射击 ----------------

    public virtual bool CanShoot()
        => Phase != DropPhase.Dive && ShootTimer <= 0 && EntryDone && SpendShotTimer();

    /// <summary>重置射击计时；抽出来是为了子类（齐射类）能复用同一套节奏。</summary>
    protected bool SpendShotTimer()
    {
        ShootTimer = ShootInterval;
        return true;
    }

    /// <summary>返回本次发射的角度偏移序列（源版 `aimed_offsets()`）。</summary>
    public virtual double[] AimedOffsets()
    {
        int count = Math.Max(1, AimedWayCount);
        if (count == 1)
            return new[] { 0.0 };

        double spread = Math.Max(0.0, AimedSpread);
        var offsets = new double[count];
        for (int i = 0; i < count; i++)
            offsets[i] = -spread + 2.0 * spread * i / (count - 1);
        return offsets;
    }

    public virtual void Shoot(BulletManager manager, double playerX, double playerY)
    {
        switch (Pattern)
        {
            case ShootPattern.Aimed:
            {
                double baseAngle = Math.Atan2(playerY - Y, playerX - X);
                foreach (double offset in AimedOffsets())
                {
                    manager.AddEnemyBullet(BulletEntity.CreateAngle(
                        X, Y, baseAngle + offset, 2.5, BulletKind.Circle, 3.0, BulletColor));
                }

                break;
            }
            case ShootPattern.Spread:
            {
                double aim = Math.Atan2(playerY - Y, playerX - X);
                foreach (double offset in new[] { -0.3, -0.15, 0.0, 0.15, 0.3 })
                {
                    manager.AddEnemyBullet(BulletEntity.CreateAngle(
                        X, Y, aim + offset, 2.0, BulletKind.Rice, 2.5, BulletColor));
                }

                break;
            }
            case ShootPattern.Circle:
            {
                for (int i = 0; i < 12; i++)
                {
                    double angle = i * Math.PI * 2.0 / 12.0;
                    manager.AddEnemyBullet(BulletEntity.CreateAngle(
                        X, Y, angle, 1.5, BulletKind.Circle, 2.5, BulletColor));
                }

                break;
            }
        }
    }

    // ---------------- 受伤 / 判定 ----------------

    public virtual bool TakeDamage(double amount, DamageSource source = DamageSource.Main)
    {
        Hp -= amount / Defense;
        if (Hp <= 0.0)
        {
            Alive = false;
            return true;
        }

        return false;
    }

    bool ICombatTarget.TakeDamage(double amount, DamageSource source) => TakeDamage(amount, source);

    // --- 命中 / 击破特效（纯画面口径，源版 bullet_color / sprite_path） ---
    public Bullets.BulletColor FxColor => BulletColor;
    public string FxSpriteSet => SpriteSetName;
    public double FxSpriteHeight => SpriteHeight;

    // --- 自机 Bomb（符卡）视角：小怪只要活着就能打 ---

    double TouhouTransfered.Core.Player.ISpellTarget.X => X;

    double TouhouTransfered.Core.Player.ISpellTarget.Y => Y;

    double TouhouTransfered.Core.Player.ISpellTarget.Size => Size;

    bool TouhouTransfered.Core.Player.ISpellTarget.Attackable => Alive;

    bool TouhouTransfered.Core.Player.ISpellTarget.TakeDamage(double amount) => TakeDamage(amount);

    public Hitbox Hitbox
    {
        get
        {
            if (SpritePaths.Length > 0 && HitboxHalfWidth > 0.0 && HitboxHalfHeight > 0.0)
                return Hitbox.Ellipse(X, Y, HitboxHalfWidth, HitboxHalfHeight);
            return Hitbox.Circle(X, Y, Size * 0.85);
        }
    }

    public bool CollidesWithBullet(double bx, double by, double br) => Hitbox.HitCircle(bx, by, br);

    /// <summary>当前贴图帧号（多帧循环，源版按 age / anim_speed 取模）。</summary>
    public int SpriteFrame
        => SpritePaths.Length == 0 ? 0 : (Age / Math.Max(1, AnimSpeed)) % SpritePaths.Length;

    /// <summary>入场闪烁期间是否可见（源版 `entry_timer % 10 &lt; 5` 时不画）。</summary>
    public bool Visible => EntryDone || EntryTimer % 10 >= 5;
}
