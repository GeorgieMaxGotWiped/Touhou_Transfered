using System;
using System.Collections.Generic;

namespace TouhouTransfered.Core.Bullets;

/// <summary>子弹容器的最小接口：分裂 / 持续发射需要往外生成新弹。</summary>
public interface IBulletSink
{
    void AddEnemyBullet(BulletEntity bullet);
}

/// <summary>分裂弹配置（源版 split_spec 的强类型版本）。</summary>
public sealed class SplitSpec
{
    public int Timer = 60;
    /// <summary>true = 朝玩家爆开；源版 `spec.get("aimed", False)`，缺省是 false。</summary>
    public bool Aimed;

    /// <summary>非自机狙时的基准角；null = 用当前飞行方向（源版 `spec.get("base_angle", atan2(vy, vx))`）。</summary>
    public double? BaseAngle;
    public int Count = 5;
    public double Spread = 0.35;
    public double Speed = 2.4;
    public BulletKind Kind = BulletKind.Rice;
    public double Radius = 2.5;
    public BulletColor Color = BulletColor.White;
    public bool Ring;

    // stream：碎裂后留下一个持续发射的核心（Balloon Barrage 那类）
    public bool Stream;
    public double CoreRadius = 6.0;
    public BulletColor CoreColor = BulletColor.White;

    // ---- stream 模式下发射器的全部可覆盖参数 ----
    // 默认值是源版 _do_split 里 stream 分支的默认值，**与 EmitSpec 的默认值不同**：
    // 4 臂、速度 1.75、child_accel 0.022、子弹活 600 帧。沿用 EmitSpec 默认会让
    // 碎片弹幕稀一半、飞得更慢，对拍一眼就看出来。
    public double StreamDuration = 60.0;
    public int EmitInterval = 3;
    public int EmitCount = 4;
    public double EmitAngleStep = 0.22;
    public bool EmitDownward;
    public double EmitSweepAmp = 0.58;
    public double EmitSweepSpeed = 0.055;
    public int EmitGroupCount = 3;
    public double EmitGroupSpread = 0.45;
    public double EmitBaseAngle;
    public double EmitSpeed = 1.75;
    public BulletKind EmitKind = BulletKind.Knife;
    public double EmitRadius = 2.3;
    public BulletColor EmitColor = BulletColor.Red;
    public double EmitChildAccel = 0.022;
    public int EmitChildLifetime = 600;
    public double EmitChildWobbleAmp;
    public double EmitChildWobbleFreq;
    public double EmitChildWobblePhase;

    /// <summary>把 stream 字段打包成发射器配置（源版 _do_split 里手写的那张大 dict）。</summary>
    public EmitSpec BuildStreamEmit(int duration) => new()
    {
        Duration = duration,
        Interval = EmitInterval,
        Count = EmitCount,
        AngleStep = EmitAngleStep,
        Downward = EmitDownward,
        SweepAmp = EmitSweepAmp,
        SweepSpeed = EmitSweepSpeed,
        GroupCount = EmitGroupCount,
        GroupSpread = EmitGroupSpread,
        BaseAngle = EmitBaseAngle,
        Speed = EmitSpeed,
        Kind = EmitKind,
        Radius = EmitRadius,
        Color = EmitColor,
        ChildAccel = EmitChildAccel,
        ChildLifetime = EmitChildLifetime,
        ChildWobbleAmp = EmitChildWobbleAmp,
        ChildWobbleFreq = EmitChildWobbleFreq,
    };
}

/// <summary>持续发射配置（源版 emit_spec 的强类型版本）。</summary>
public sealed class EmitSpec
{
    public int Duration = 60;
    public int Interval = 3;
    public int Count = 2;
    public double AngleStep;
    public bool Downward;
    public double SweepAmp = 0.58;
    public double SweepSpeed = 0.055;
    public int GroupCount = 3;
    public double GroupSpread = 0.45;
    public double BaseAngle;
    public double Speed = 1.20;
    public BulletKind Kind = BulletKind.Knife;
    public double Radius = 2.3;
    public BulletColor Color = BulletColor.Red;
    public double ChildAccel = 0.024;
    public int ChildLifetime = 200;
    public double ChildWobbleAmp;
    public double ChildWobbleFreq;

    public EmitSpec Clone() => (EmitSpec)MemberwiseClone();
}

/// <summary>
/// 敌弹的运动核心，逐行对齐源版 src/entities/bullet.py 的 Bullet.update()。
///
/// 单位是混的，这是源版本来的设计，不要"统一"：
///   • 位置与速度：像素/帧（`x += vx`，不乘 dt）
///   • 加速度 ax/ay：像素/秒²（`vx += ax * dt`）
///   • 沿速度方向的 accel、转向角、减速量：按帧
/// 因此 dt 必须逐帧原样传进来，对拍时两侧喂同一个 dt。
///
/// 分支顺序照抄源版：消弹 → 寿命 → 射线 → 分裂 → 持续发射 → 公转
/// → ax/ay → accel → 转向 → 角速度 → 减速 → 朝 x 横移 → 位移 → 蛇形 → 出界。
/// 换任何一步的顺序都会让弹道不同。
/// </summary>
public sealed class BulletEntity
{
    public int Id;
    public double X;
    public double Y;
    public double Vx;
    public double Vy;
    public double Angle;

    /// <summary>
    /// 出生时的速率（源版 `bullet.__init__` 末尾的 `base_speed = hypot(vx, vy)`）。
    /// 擦弹减速（Scarf's Studies）靠它把被压慢的弹按比例拉回来，所以它只记
    /// **构造那一刻**的速度：之后的 accel / 转向 / 减速都不改它。
    /// </summary>
    public double BaseSpeed;

    public double Ax;
    public double Ay;
    public double Accel;
    /// <summary>沿速度加速时的速率上限（&gt; 0 生效；0 = 不封顶，保持源版口径）。</summary>
    public double MaxSpeed;
    public double SteerSpeed;
    public double TurnRate;
    /// <summary>恒定角速度转向的剩余帧数（&gt; 0 时减到 0 自动拉直；0 = 持续转向）。</summary>
    public int TurnFrames;
    public double Brake;
    public int BrakeDelay;
    public double BrakeFloor;

    /// <summary>场地边界反弹次数（默认反弹左/右/顶墙，开启 <see cref="BounceBottom"/> 时含底墙）。</summary>
    public int BounceLeft;
    public bool BounceBottom;
    public double BounceMargin = 8.0;
    public double BounceSpeedScale = 1.0;

    /// <summary>每帧自定义弹道脚本钩子（在 Age 递增后、本帧位移前执行；可做定时变向/变速/变槽位/派生子弹）。</summary>
    public Action<BulletEntity, double, double, IBulletSink?>? OnUpdate;

    /// <summary>发射者 id（源版 `bullet.owner`）：守卫被击破时要清掉属于自己的弹。</summary>
    public int OwnerId = -1;
    public double AimX;
    public double AimRange;
    public double WobbleAmp;
    public double WobbleFreq;
    public double WobblePhase;
    public double WobbleOffset;
    public double RayLength;

    /// <summary>光束线长度（Kind == Beam 专用，整条线判定）。</summary>
    public double BeamLength;

    /// <summary>符卡自行绘制此弹，通用弹幕层只保留其逻辑判定。</summary>
    public bool DrawnBySpell;
    public double ShootableHp;
    public double OrbExplosionRadius;
    public bool OrbExplosionImmune;

    /// <summary>飞行激光中心线半长（Kind == Laser 专用）。</summary>
    public double LaserHalfLength;

    /// <summary>飞行激光的离场距离：累计行程到这个值就销毁（贴图整段离屏）。</summary>
    public double LaserExitDistance;
    public double LaserTravelDistance;
    internal double LaserMargin;

    /// <summary>定时实体的截止帧。普通飞行敌弹到期后继续飞出场地，再按出界规则回收。</summary>
    public int Lifetime = 600;
    public int Age;
    public int CancelTimer;
    public int CancelDelay;

    // ---- 消弹动画（源版 start_cancel）：冻结位置播白闪爆开 ----
    /// <summary>源版 BULLET_CANCEL_DURATION，实际时长还要加 rank%3 的错落。</summary>
    public const int CancelDurationBase = 20;

    /// <summary>消弹动画总时长（每个弹 ±0~2 帧，避免同帧消掉的弹整片一起闪）。</summary>
    public int CancelDuration = CancelDurationBase;
    /// <summary>全局消弹序号，决定错落相位；源版用模块级 `_cancel_fx_serial`。</summary>
    public int CancelRank;
    /// <summary>爆开原点（源的扩散方向从原点指向弹体）。</summary>
    public double CancelOriginX;
    public double CancelOriginY;
    public double CancelAngle;
    /// <summary>false = 只走逻辑不走画面（源版按视觉预算做抽帧）。</summary>
    public bool CancelRender = true;
    public BulletColor? CancelAccent;
    /// <summary>外部贴图弹没有图集占位，消弹时立刻爆，不吃 delay。</summary>
    public bool HasCustomSprite;
    public BulletColor? SpriteGlowColor;
    internal BulletColor? SpriteTint;
    internal bool ModulateAtlasWithColor;
    /// <summary>自定义贴图轮廓的发光外扩距离（逻辑像素）。</summary>
    public int SpriteGlowPadding;
    /// <summary>敌弹批渲染时叠加外发光与加法过曝高亮（不改变图集原色）。</summary>
    public bool AdditiveGlow;

    [ThreadStatic] private static int _cancelSerial;

    /// <summary>测试/对拍用：把消弹序号归零，保证两侧错落相位一致。</summary>
    public static void ResetCancelSerial() => _cancelSerial = 0;

    public bool ExplodeOnExpire;
    public bool IgnoreOffscreen;
    public bool Alive = true;

    /// <summary>
    /// 源版 `Bullet.size_scale_global`：Boss 构造时设置（末影龙 2.0，其余 1.0）。
    /// 只影响之后创建的敌弹；自机弹不受影响（源版构造自机弹时不乘它）。
    /// </summary>
    public static double GlobalSizeScale = 1.0;

    /// <summary>源版 `bullet.shock_link`：石守护者震荡冲击会拉扯这些弹（扩散/收缩）。</summary>
    public bool ShockLink;

    // ---- 视觉 / 判定 ----
    public BulletKind Kind = BulletKind.Circle;
    /// <summary>生成半径（源版构造参数 `radius`）：判定按它算，不是显示尺寸。</summary>
    public double Radius = 3.0;

    /// <summary>整体尺寸比例（源版 `size_scale_global`，某些符卡会统一放大）。</summary>
    public double SizeScale = 1.0;

    /// <summary>
    /// 源版 `Bullet.radius`（显示基准半径）：生成半径 × 永夜抄放大倍数 × 尺寸比例。
    /// 注意它与「判定半径」和「贴图显示半径」是三件不同的事：
    ///   • <see cref="Radius"/>          —— 生成半径（判定与自定义贴图尺寸的输入）
    ///   • <see cref="ScaledRadius"/>    —— 源版的 `radius`（对拍口径）
    ///   • <see cref="VisualRadius"/>    —— 源版的 `visual_radius`（爆炸尺寸 / 命中强度）
    /// 源版把三者都存在同一批字段上，很容易搞混；这里拆开，避免再次串味。
    /// </summary>
    public double ScaledRadius => Radius * Th08Scale * SizeScale;

    /// <summary>该弹实际使用的图集槽位（源版 `sprite_slot` 覆盖优先于弹种默认）。</summary>
    public string ResolvedSlot => SlotOverride ?? Assets.EnemyBulletSprites.SlotFor(Kind);

    /// <summary>
    /// 源版 `Bullet.visual_radius`：真正决定显示尺寸（以及消弹爆炸边长）的半径。
    ///
    /// 显式指定 SpriteSize 的图集弹取其一半。其余图集弹沿用 bullet.py:401-407：
    /// `min(native) / 2 × ENEMY_BULLET_SPRITE_SCALE`，与生成半径彻底解耦
    /// （16×16 小弹 → 12、32×32 中玉 → 24、64×64 大玉 → 48、256×16 激光 → 12）。
    /// 只有没有图集贴图的弹（自机弹 / 自定义贴图弹 / 未知槽位）才退回生成半径口径。
    ///
    /// 早先这里直接写 `Radius × 1.5 × SizeScale`，导致小弹的爆炸特效只有源版的 37%，
    /// 而激光的爆炸又被生成半径放大得离谱 —— 这就是「爆炸特效大小错误」的根因。
    /// </summary>
    public double VisualRadius
    {
        get
        {
            // 自机弹：源版 visual_radius = radius（不做永夜抄放大）
            if (IsPlayerBullet)
                return Radius;

            if (!HasCustomSprite)
            {
                double native = SlotNativeMinSize(ResolvedSlot);
                if (native > 0)
                    return SpriteSize > 0 ? SpriteSize * .5 : native * 0.5 * Assets.EnemyBulletSprites.Scale;
            }

            return ScaledRadius;
        }
    }

    /// <summary>图集槽位的原生短边（源版 `bullet_atlas.get_native_size`）；未知槽位返回 0。</summary>
    private static double SlotNativeMinSize(string slot) =>
        Assets.BulletAtlasLayout.Slots.TryGetValue(slot, out Assets.BulletAtlasLayout.Slot rect)
            ? Math.Min(rect.Width, rect.Height)
            : 0.0;

    /// <summary>碰撞半径。源版按类型给不同系数（圆 0.5、米弹 0.6 等），构造时算好。</summary>
    public double CollisionRadius = 1.5;
    public BulletColor Color = BulletColor.Red;
    public bool Harmless;

    // ---- 自机弹 ----
    public bool IsPlayerBullet;
    public double Damage = 10.0;
    public bool Pierce;
    public bool Homing;
    public int BounceOnHit;
    public double ClearRadiusOnHit;
    public double ExplodeDamageOnHit;
    public double ExplodeDamageRadius;
    internal bool CancelsEnemyBullets;

    // ---- 自机弹的贴图覆盖（源版 player_sprite_path / _size / _angle）----
    /// <summary>null = 用机体默认自机弹贴图（源版 player_sprite_path）。</summary>
    public string? SpritePath;
    /// <summary>覆盖贴图的渲染边长（图集取短边，0 = 用默认）。</summary>
    public int SpriteSize;
    /// <summary>覆盖贴图的转正角（度）；null = 按当前机体口径。</summary>
    public double? SpriteAngle;

    /// <summary>
    /// 敌弹的图集槽位覆盖（源版 `bullet.sprite_slot`）：null = 按弹种默认映射。
    /// 少数符卡会借别的格子（魂符的飘魂用 g01_00）。
    /// </summary>
    public string? SlotOverride;

    // ---- 分裂 / 持续发射 / 公转 ----
    public SplitSpec? Split;
    public EmitSpec? Emit;
    public int EmitTimer;

    public bool Orbiting;
    public double OrbitCenterX;
    public double OrbitCenterY;
    public double OrbitRadius;
    public double OrbitAngle;
    public double OrbitSpeed;
    public double OrbitGrow;
    public double OrbitBreak = -1;
    public double OrbitBreakSpeed;
    public bool OrbitBreakInField;

    /// <summary>穿透弹已经结算过的目标（源版按对象引用比较，这里也是引用相等）。</summary>
    public readonly List<object> HitTargets = new();

    /// <summary>是否已被擦过（源版 grazed：同一发弹只擦一次）。</summary>
    public bool Grazed;
    internal bool AuraSlowed;
    internal double AuraPreSlowSpeed;

    public bool IsRay => RayLength > 0;

    /// <summary>
    /// 源版 `try_hit(target)`：返回 false 表示本次不该结算伤害。
    /// 普通弹一命中就消失；穿透弹记下目标继续飞，同一目标只结算一次，
    /// 所以它穿过同一个敌人时不会每帧重复扣血。
    /// </summary>
    public bool TryHit(object target)
    {
        if (Pierce)
        {
            foreach (object hit in HitTargets)
            {
                if (ReferenceEquals(hit, target))
                    return false;
            }
            HitTargets.Add(target);
        }
        else
        {
            Alive = false;
        }

        return true;
    }

    /// <summary>
    /// 战斗目标碰撞专用：支持 Archer 弹射箭（BounceOnHit &gt; 0）暂留弹体以供转向下一个敌人；
    /// 机关球 / Bacte / Mania 等调用 <see cref="TryHit"/> 不受弹射影响。
    /// </summary>
    internal bool TryHitCombatTarget(object target)
    {
        if (Pierce || BounceOnHit > 0)
        {
            foreach (object hit in HitTargets)
            {
                if (ReferenceEquals(hit, target))
                    return false;
            }
            HitTargets.Add(target);
        }
        else
        {
            Alive = false;
        }

        return true;
    }

    /// <summary>射线远端坐标（源版 `ray_end()`）。</summary>
    public (double X, double Y) RayEnd()
        => (X + Math.Cos(Angle) * RayLength, Y + Math.Sin(Angle) * RayLength);

    /// <summary>不带 id 的便捷构造（演示 / 运行时生成的弹）。</summary>
    public BulletEntity(double x, double y, double vx, double vy)
        : this(-1, x, y, vx, vy)
    {
    }

    public BulletEntity(int id, double x, double y, double vx, double vy)
    {
        Id = id;
        X = x;
        Y = y;
        Vx = vx;
        Vy = vy;
        Angle = Math.Atan2(vy, vx);
        BaseSpeed = Math.Sqrt(vx * vx + vy * vy);
    }

    private bool CanFinishFlight()
    {
        // 脚本控制的收束、吸收、分裂等有自己的截止时刻。
        if (IsPlayerBullet || Harmless || IgnoreOffscreen || DrawnBySpell || IsRay ||
            Kind is BulletKind.Beam or BulletKind.Laser || Split != null || Emit != null || OnUpdate != null)
            return false;

        // 四面巨人的扩张环用极坐标位移，Vx/Vy 始终为零。
        if (Orbiting)
            return OrbitGrow > 0 && OrbitBreak < 0;

        return Vx != 0 || Vy != 0;
    }

    /// <summary>推进一帧。对应源版 `bullet.update(dt)`。</summary>
    public void Update(double dt, double playerX, double playerY,
                       double areaWidth = 576.0, double areaHeight = 670.0,
                       IBulletSink? sink = null)
    {
        // 消弹中：冻结在原地播放变白自爆动画
        if (CancelTimer > 0)
        {
            if (CancelDelay > 0)
            {
                CancelDelay--;
                return;
            }

            CancelTimer--;
            if (CancelTimer <= 0)
                Alive = false;
            return;
        }

        Age++;
        if (Age > Lifetime)
        {
            if (ExplodeOnExpire && CancelTimer <= 0)
            {
                // 源版这里是 start_cancel()：进入自爆动画而不是立刻消失
                StartCancel();
                return;
            }

            if (!CanFinishFlight())
            {
                Alive = false;
                return;
            }

            // 持续转弯或追踪的弹到期后沿当前切线离场，避免在场内无限盘旋。
            TurnRate = SteerSpeed = AimX = 0;
        }

        // 自定义多阶段弹道钩子（按 Age 定时变向 / 变速 / 变色 / 派生子弹）
        if (OnUpdate != null)
        {
            OnUpdate(this, playerX, playerY, sink);
            if (!Alive || CancelTimer > 0)
                return;
        }

        // 瞬发射线：不飞行，只按帧数淡出
        if (RayLength > 0)
            return;

        // 分裂弹：计时结束后原地爆出一圈，本体消失
        if (Split != null)
        {
            Split.Timer--;
            if (Split.Timer <= 0)
            {
                if (X >= 0 && X <= areaWidth && Y >= 0 && Y <= areaHeight)
                    DoSplit(playerX, playerY, sink);
                Alive = false;
                return;
            }
        }

        // 持续发射核心：原地不动，按间隔吐弹
        if (Emit != null)
        {
            UpdateEmitter(sink);
            return;
        }

        // 公转弹：绕中心旋转并外扩，半径超限后沿切线飞出
        if (Orbiting)
        {
            OrbitRadius += OrbitGrow;
            OrbitAngle += OrbitSpeed;
            if (OrbitBreak >= 0 && OrbitRadius >= OrbitBreak)
            {
                bool hold = false;
                if (OrbitBreakInField)
                {
                    // 用这一帧真正会落到的位置判断（半径已外扩、角度已转过）
                    double px = OrbitCenterX + Math.Cos(OrbitAngle) * OrbitRadius;
                    double py = OrbitCenterY + Math.Sin(OrbitAngle) * OrbitRadius;
                    hold = !(px >= 0 && px <= areaWidth && py >= 0 && py <= areaHeight);
                }

                if (hold)
                {
                    // 留在环上继续公转，等绕回战斗区内再沿切线切出
                    OrbitRadius = OrbitBreak;
                }
                else
                {
                    Orbiting = false;
                    double tangent = OrbitAngle + Math.PI / 2.0;
                    Vx = Math.Cos(tangent) * OrbitBreakSpeed;
                    Vy = Math.Sin(tangent) * OrbitBreakSpeed;
                    Angle = tangent;
                }
            }

            if (Orbiting)
            {
                X = OrbitCenterX + Math.Cos(OrbitAngle) * OrbitRadius;
                Y = OrbitCenterY + Math.Sin(OrbitAngle) * OrbitRadius;
                Angle = OrbitAngle + Math.PI / 2.0;
                if (Age > Lifetime)
                    CheckOffscreen(areaWidth, areaHeight);
                return;
            }
        }

        // 加速（ax/ay 是"每秒"，所以乘 dt）
        Vx += Ax * dt;
        Vy += Ay * dt;

        // 沿当前方向持续加速（配置 MaxSpeed 时自动封顶）
        if (Accel > 0)
        {
            double speed = Math.Sqrt(Vx * Vx + Vy * Vy);
            if (speed > 0.001)
            {
                if (MaxSpeed > 0)
                {
                    if (speed < MaxSpeed)
                    {
                        double nextSpeed = Math.Min(MaxSpeed, speed + Accel);
                        double scale = nextSpeed / speed;
                        Vx *= scale;
                        Vy *= scale;
                    }
                }
                else
                {
                    Vx += Vx / speed * Accel;
                    Vy += Vy / speed * Accel;
                }
            }
        }

        // 朝玩家有限角速度转向
        if (SteerSpeed > 0)
        {
            double target = Math.Atan2(playerY - Y, playerX - X);
            double current = Math.Atan2(Vy, Vx);
            double diff = (target - current + Math.PI) % (Math.PI * 2.0);
            if (diff < 0)
                diff += Math.PI * 2.0;   // Python 的 % 结果非负
            diff -= Math.PI;

            double maxTurn = SteerSpeed;
            double newAngle = Math.Abs(diff) <= maxTurn
                ? current + diff
                : current + Math.CopySign(maxTurn, diff);

            double speed = Math.Sqrt(Vx * Vx + Vy * Vy);
            Vx = Math.Cos(newAngle) * speed;
            Vy = Math.Sin(newAngle) * speed;
            Angle = newAngle;
        }

        // 恒定角速度转向（螺旋弹 / 有限帧弧线弹）
        if (TurnRate != 0)
        {
            double c = Math.Cos(TurnRate);
            double s = Math.Sin(TurnRate);
            double vx = Vx * c - Vy * s;
            double vy = Vx * s + Vy * c;
            Vx = vx;
            Vy = vy;
            Angle = Math.Atan2(vy, vx);
            if (TurnFrames > 0)
            {
                TurnFrames--;
                if (TurnFrames == 0)
                    TurnRate = 0.0;
            }
        }

        // 匀减速（可延迟起步，带下限）
        if (BrakeDelay > 0)
        {
            BrakeDelay--;
        }
        else if (Brake > 0)
        {
            double speed = Math.Sqrt(Vx * Vx + Vy * Vy);
            if (speed > 0.0001)
            {
                double newSpeed = Math.Max(BrakeFloor, speed - Brake);
                if (newSpeed > speed)
                    newSpeed = speed;
                double scale = newSpeed / speed;
                Vx *= scale;
                Vy *= scale;
            }
        }

        // 朝玩家所在 x 横移
        if (AimX > 0)
        {
            double span = AimRange > 0 ? AimRange : 40.0;
            double dx = playerX - X;
            Vx = AimX * Math.Max(-1.0, Math.Min(1.0, dx / span));
            Angle = Math.Atan2(Vy, Vx);
        }

        X += Vx;
        Y += Vy;

        // 场地边界反弹（默认左/右/顶墙，不反弹底墙以免背后偷袭）
        if (BounceLeft > 0)
        {
            bool bounced = false;
            if (X < BounceMargin && Vx < 0)
            {
                X = BounceMargin + (BounceMargin - X);
                Vx = -Vx;
                bounced = true;
            }
            else if (X > areaWidth - BounceMargin && Vx > 0)
            {
                double limit = areaWidth - BounceMargin;
                X = limit - (X - limit);
                Vx = -Vx;
                bounced = true;
            }

            if (Y < BounceMargin && Vy < 0)
            {
                Y = BounceMargin + (BounceMargin - Y);
                Vy = -Vy;
                bounced = true;
            }
            else if (BounceBottom && Y > areaHeight - BounceMargin && Vy > 0)
            {
                double limit = areaHeight - BounceMargin;
                Y = limit - (Y - limit);
                Vy = -Vy;
                bounced = true;
            }

            if (bounced)
            {
                if (BounceSpeedScale != 1.0)
                {
                    Vx *= BounceSpeedScale;
                    Vy *= BounceSpeedScale;
                }
                Angle = Math.Atan2(Vy, Vx);
                BounceLeft--;
            }
        }

        // 飞行激光从屏幕外入场，等整段贴图离开另一侧后才销毁
        if (LaserExitDistance > 0)
        {
            LaserTravelDistance += Math.Sqrt(Vx * Vx + Vy * Vy);
            if (LaserTravelDistance >= LaserExitDistance)
            {
                Alive = false;
                return;
            }
        }

        // 蛇形摆动：沿速度法线做增量式偏移，避免累积漂移
        if (WobbleAmp > 0)
        {
            double speed = Math.Sqrt(Vx * Vx + Vy * Vy);
            if (speed > 0.001)
            {
                double px = -Vy / speed;
                double py = Vx / speed;
                double target = Math.Sin(Age * WobbleFreq + WobblePhase) * WobbleAmp;
                double delta = target - WobbleOffset;
                X += px * delta;
                Y += py * delta;
                WobbleOffset = target;
            }
        }

        CheckOffscreen(areaWidth, areaHeight);
    }

    private void CheckOffscreen(double areaWidth, double areaHeight)
    {
        const double margin = 60.0;
        if (!IgnoreOffscreen &&
            (X < -margin || X > areaWidth + margin || Y < -margin || Y > areaHeight + margin))
        {
            Alive = false;
        }
    }

    /// <summary>
    /// 源版 `start_cancel()`：冻结位置、暂时免判定，播放错落的白闪爆开。
    /// 时长 = 20 + 全局序号 % 3 —— 这一条不能省，否则同帧消掉的一大片弹
    /// 会整齐地在同一帧结束，源版则是错开的。
    /// </summary>
    public void StartCancel(double? originX = null, double? originY = null,
                            int delay = 0, BulletColor? accent = null, bool render = true)
    {
        if (CancelTimer > 0)
            return;

        CancelRender = render;
        CancelRank = _cancelSerial++;
        CancelOriginX = originX ?? X;
        CancelOriginY = originY ?? Y;
        CancelAngle = Math.Atan2(Y - CancelOriginY, X - CancelOriginX);
        CancelDuration = CancelDurationBase + CancelRank % 3;
        CancelTimer = CancelDuration;
        // 外部贴图弹（巨型箭、骷髅）没有图集占位，立刻爆，不吃延迟
        CancelDelay = HasCustomSprite ? 0 : Math.Max(0, delay);
        CancelAccent = accent ?? Color;
    }

    /// <summary>源版 `_do_split()`：在当前位置爆出扇形弹（默认自机狙），本体随即消失。</summary>
    private void DoSplit(double playerX, double playerY, IBulletSink? sink)
    {
        SplitSpec spec = Split!;
        if (sink == null)
            return;

        if (spec.Stream)
        {
            int duration = Math.Max(1, (int)spec.StreamDuration);
            EmitSpec emit = spec.BuildStreamEmit(duration);
            var emitter = new BulletEntity(X, Y, 0.0, 0.0)
            {
                Kind = BulletKind.Circle,
                Radius = spec.CoreRadius,
                CollisionRadius = HitboxRadius(BulletKind.Circle, spec.CoreRadius),
                Color = spec.CoreColor,
                Lifetime = duration + 5,
                Harmless = true,
                Emit = emit,
                EmitTimer = 0,
            };
            sink.AddEnemyBullet(emitter);
            return;
        }

        double baseAngle = spec.Aimed
            ? Math.Atan2(playerY - Y, playerX - X)
            : spec.BaseAngle ?? Math.Atan2(Vy, Vx);

        if (spec.Ring)
        {
            // 整圈碎裂：均匀散向四周
            for (int i = 0; i < spec.Count; i++)
            {
                double angle = baseAngle + i * Math.PI * 2.0 / spec.Count;
                sink.AddEnemyBullet(CreateAngle(X, Y, angle, spec.Speed,
                                                spec.Kind, spec.Radius, spec.Color));
            }
            return;
        }

        for (int i = 0; i < spec.Count; i++)
        {
            double angle = baseAngle + (i - (spec.Count - 1) / 2.0) * spec.Spread;
            sink.AddEnemyBullet(CreateAngle(X, Y, angle, spec.Speed,
                                            spec.Kind, spec.Radius, spec.Color));
        }
    }

    /// <summary>源版 `_update_emitter()`：原地不动、按间隔成组吐弹。</summary>
    private void UpdateEmitter(IBulletSink? sink)
    {
        EmitSpec spec = Emit!;
        if (sink == null)
        {
            Alive = false;
            return;
        }

        int duration = Math.Max(1, spec.Duration);
        if (EmitTimer >= duration)
        {
            Alive = false;
            return;
        }

        int interval = Math.Max(1, spec.Interval);
        if (EmitTimer % interval == 0)
        {
            double baseAngle;
            int armCount;
            if (spec.Downward)
            {
                // 向下模式：发射轴只在正下方附近扫，弹全部从下半圈出发
                baseAngle = Math.PI / 2.0 + Math.Sin(EmitTimer * spec.SweepSpeed) * spec.SweepAmp;
                armCount = 1;
            }
            else
            {
                int shotsFired = EmitTimer / interval;
                baseAngle = spec.BaseAngle + shotsFired * spec.AngleStep;
                armCount = Math.Max(1, spec.Count);
            }

            int groupCount = Math.Max(1, spec.GroupCount);

            for (int arm = 0; arm < armCount; arm++)
            {
                double armBase = baseAngle + arm * Math.PI * 2.0 / armCount;
                for (int j = 0; j < groupCount; j++)
                {
                    double a = groupCount == 1
                        ? armBase
                        : armBase + (j - (groupCount - 1) / 2.0) * spec.GroupSpread;

                    BulletEntity child = CreateAngle(X, Y, a, spec.Speed,
                                                     spec.Kind, spec.Radius, spec.Color);
                    child.Accel = spec.ChildAccel;
                    child.WobbleAmp = spec.ChildWobbleAmp;
                    child.WobbleFreq = spec.ChildWobbleFreq;
                    child.Lifetime = spec.ChildLifetime;
                    sink.AddEnemyBullet(child);
                }
            }
        }

        EmitTimer++;
    }

    /// <summary>按角度与速率重置速度矢量并同步朝向角（多阶段弹道钩子常用）。</summary>
    public void SetVelocity(double angle, double speed)
    {
        Vx = Math.Cos(angle) * speed;
        Vy = Math.Sin(angle) * speed;
        Angle = angle;
    }

    /// <summary>源版 `create_bullet_angle()`：按角度创建一颗敌弹。</summary>
    public static BulletEntity CreateAngle(double x, double y, double angle, double speed,
                                           BulletKind kind = BulletKind.Circle,
                                           double radius = 3.0,
                                           BulletColor? color = null,
                                           int lifetime = 600)
    {
        var b = new BulletEntity(x, y, Math.Cos(angle) * speed, Math.Sin(angle) * speed)
        {
            Kind = kind,
            Radius = radius,
            Color = color ?? BulletColor.Red,
            Lifetime = lifetime,
            SizeScale = GlobalSizeScale,
        };
        b.CollisionRadius = HitboxRadius(kind, radius, GlobalSizeScale);
        return b;
    }

    /// <summary>源版 `create_bullet_aimed()`：朝目标点直线飞。</summary>
    public static BulletEntity CreateAimed(double x, double y, double targetX, double targetY,
                                           double speed,
                                           BulletKind kind = BulletKind.Circle,
                                           double radius = 3.0,
                                           BulletColor? color = null,
                                           int lifetime = 600)
    {
        double dx = targetX - x;
        double dy = targetY - y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double vx;
        double vy;
        if (dist < 0.001)
        {
            vx = 0.0;
            vy = speed;
        }
        else
        {
            vx = dx / dist * speed;
            vy = dy / dist * speed;
        }

        return new BulletEntity(x, y, vx, vy)
        {
            Kind = kind,
            Radius = radius,
            Color = color ?? BulletColor.Red,
            Lifetime = lifetime,
            SizeScale = GlobalSizeScale,
            CollisionRadius = HitboxRadius(kind, radius, GlobalSizeScale),
        };
    }

    /// <summary>源版 `_ray_rect_exit_distance()`：从场内一点沿单位向量走到战斗区边界的距离。</summary>
    public static double RayRectExitDistance(double x, double y, double ux, double uy,
                                             double areaWidth = 576.0, double areaHeight = 670.0)
    {
        double best = double.MaxValue;
        bool any = false;
        if (ux > 1e-9)
        {
            best = Math.Min(best, (areaWidth - x) / ux);
            any = true;
        }
        else if (ux < -1e-9)
        {
            best = Math.Min(best, -x / ux);
            any = true;
        }

        if (uy > 1e-9)
        {
            best = Math.Min(best, (areaHeight - y) / uy);
            any = true;
        }
        else if (uy < -1e-9)
        {
            best = Math.Min(best, -y / uy);
            any = true;
        }

        return any ? Math.Max(0.0, best) : 0.0;
    }

    /// <summary>激光图集槽位的原生宽度（源版 laser0 是 256×16）。</summary>
    public const double LaserSpriteNativeWidth = 256.0;

    /// <summary>中心线半长相对整段贴图的比例（源版 0.47）。</summary>
    public const double LaserHalfLengthRatio = 0.47;

    /// <summary>
    /// 源版 `create_traveling_laser()`：沿瞄准线从屏外穿到另一侧屏外。
    /// 起点先退到「整段贴图完全在战斗区外」的位置，只有贴图尾端也离开远端才销毁，
    /// 所以不会在屏幕里凭空出现或中途消失。期间不吃出界剔除。
    /// </summary>
    public static BulletEntity CreateTravelingLaser(double x, double y, double angle,
                                                    double speed = 6.0, double radius = 3.0,
                                                    BulletColor? color = null, int lifetime = 600,
                                                    double margin = 24.0,
                                                    double spriteScale = Th08Scale)
    {
        speed = Math.Max(0.01, speed);
        double ux = Math.Cos(angle);
        double uy = Math.Sin(angle);

        var laser = new BulletEntity(x, y, ux * speed, uy * speed)
        {
            Kind = BulletKind.Laser,
            LaserMargin = margin,
            Radius = radius,
            Color = color ?? BulletColor.Red,
            Lifetime = lifetime,
            CollisionRadius = HitboxRadius(BulletKind.Laser, radius),
        };

        double visualLength = LaserSpriteNativeWidth * spriteScale;
        laser.LaserHalfLength = visualLength * LaserHalfLengthRatio;

        double back = RayRectExitDistance(x, y, -ux, -uy);
        double forward = RayRectExitDistance(x, y, ux, uy);
        double startOffset = back + laser.LaserHalfLength + margin;
        laser.X = x - ux * startOffset;
        laser.Y = y - uy * startOffset;
        laser.LaserExitDistance = back + forward + 2.0 * (laser.LaserHalfLength + margin);
        laser.Lifetime = Math.Max(lifetime,
                                  (int)Math.Ceiling(laser.LaserExitDistance / speed) + 4);
        laser.IgnoreOffscreen = true;
        return laser;
    }

    /// <summary>永夜抄的显示放大倍数（源版 TH08_SCALE）。</summary>
    public const double Th08Scale = 1.5;

    /// <summary>超过这个视觉半径的敌弹改用「半径 ×0.5」的大判定（源版门槛 9.0）。</summary>
    public const double StandardHitboxMaxRadius = 9.0;

    /// <summary>
    /// 源版 `Bullet.__init__` 的碰撞半径口径（bullet.py:386-412）：
    ///   • 自机弹：半径 ×0.6
    ///   • 敌弹：默认 半径 ×0.5；但视觉半径（半径 ×1.5 × 尺寸倍率）不超过 9，
    ///     或类型是中玉/大玉时，改用「永夜抄判定边长 × 1.5 / 2」——这样横向/纵向
    ///     占屏比例和原作逐项相同。
    ///
    /// 注意 sizeScale 的位置：源版先算 `self.radius = radius×K×size_scale` 再拿它
    /// 去比 9.0，回退式才是 `radius×0.5×size_scale`；而「按弹种判定」那条分支
    /// **不再乘 size_scale**。末影龙 size_scale=2 时若在外面整体再乘一次，
    /// 小弹的判定会翻倍（4.5→9），比源版大一倍。
    /// </summary>
    public static double HitboxRadius(BulletKind kind, double radius, double sizeScale = 1.0,
                                      bool isPlayerBullet = false)
    {
        if (isPlayerBullet)
            return radius * 0.6;

        double visual = radius * Th08Scale * sizeScale;
        if (kind is BulletKind.Big or BulletKind.BigOrb || visual <= StandardHitboxMaxRadius)
            return HitboxSide(kind) * Th08Scale / 2.0;

        return radius * 0.5 * sizeScale;
    }

    /// <summary>永夜抄各弹种的判定边长（源版 ENEMY_BULLET_HITBOX_SIDE）。</summary>
    public static double HitboxSide(BulletKind kind) => kind switch
    {
        BulletKind.Circle => 6.0,
        BulletKind.Dot => 3.0,
        BulletKind.Rice or BulletKind.Scale => 4.0,
        BulletKind.Arrow => 4.0,
        BulletKind.Knife => 8.0,
        BulletKind.Big => 10.0,
        BulletKind.BigOrb => 24.0,
        BulletKind.Laser => 4.0,
        _ => 4.0,   // 光束线 / 原创特效弹按米弹一档
    };
}
