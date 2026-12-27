using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Collision;
using TouhouTransfered.Core.Player;

namespace TouhouTransfered.Core.Combat;

public enum CollisionEventKind
{
    /// <summary>自机弹命中目标（穿透弹每穿过一个新目标记一次）。</summary>
    BulletHit,
    EnemyDamaged,
    EnemyKilled,
    /// <summary>敌弹打中自机（本次只记第一发，源版命中即 break）。</summary>
    PlayerHit,
    /// <summary>擦弹。</summary>
    Graze,
}

/// <summary>
/// 一条碰撞事件。对拍就是比这个序列：越靠前的字段越重要——
/// 先比 (帧, 类型, 谁的 id)，再比数值（伤害/擦弹计数）。
/// </summary>
public readonly struct CollisionEvent
{
    public CollisionEvent(int frame, CollisionEventKind kind, int bulletId, int targetIndex, double value)
    {
        Frame = frame;
        Kind = kind;
        BulletId = bulletId;
        TargetIndex = targetIndex;
        Value = value;
    }

    public int Frame { get; }
    public CollisionEventKind Kind { get; }
    public int BulletId { get; }
    public int TargetIndex { get; }
    public double Value { get; }
}

/// <summary>
/// 碰撞结算，逐行对齐源版 `_check_collisions()` 里与 C3 有关的三段：
///   1. 自机弹 vs 敌人（含整数 y 分桶、瞬发射线按整条线、穿透弹只结算一次）
///   2. 敌弹 vs 自机（消弹中的弹和非伤害弹跳过，命中即停）
///   3. 擦弹（**只在低速时判定**——这条最容易漏，源版就是这样）
///
/// 顺序不能改：源版先打敌人再判自机受伤，同一帧里「打爆敌人」与「被打中」
/// 同时发生时，玩家的死亡结算会看到刚被击破的目标。
///
/// 未纳入本层（属关卡 / 道具系统，M3 之后再接）：召唤物抵消敌弹、凋零护盾、
/// 气球爆炸、可击破大玉、Boss 专属机关的强制命中。
/// </summary>
public sealed class CollisionSystem
{
    /// <summary>瞬发射线的取样步长（源版 RAY_HIT_SAMPLE_STEP = 5.0）。</summary>
    public const double RayHitSampleStep = 5.0;

    /// <summary>y 方向分桶的格子高度（源版 collision_cell = 64.0）。</summary>
    public const double CollisionCell = 64.0;

    public readonly List<CollisionEvent> Events = new();

    /// <summary>本帧命中的视觉事件（源版 queue_hit_fx）；画面层每帧取走后自行清空。</summary>
    public readonly List<HitFxEvent> HitFx = new();

    public int Frame { get; set; }

    public void ClearEvents()
    {
        Events.Clear();
        HitFx.Clear();
    }

    /// <summary>
    /// 瞬发射线（魔法使的烟花）vs 目标：沿整条线取样，任一点命中即算命中。
    ///
    /// 先用目标包围盒把取样区间夹到这条线上的一小段，再按 5px 步长逐点判定——
    /// 一条 600px 的射线打在单个目标身上只查它那几十像素。
    /// 判定本身仍交给目标自己的 CollidesWithBullet（Boss 会走贴图 Mask）。
    /// </summary>
    public static bool RayHits(BulletEntity ray, ICombatTarget target)
    {
        if (ray.RayLength <= 0)
            return false;

        double radius = ray.CollisionRadius;
        double ux = Math.Cos(ray.Angle);
        double uy = Math.Sin(ray.Angle);
        Hitbox box = target.Hitbox;

        double t0 = 0.0;
        double t1 = ray.RayLength;

        if (!Slab(ray.X, ux, box.X, target.BroadHalfWidth + radius, ref t0, ref t1))
            return false;
        if (!Slab(ray.Y, uy, box.Y, target.BroadHalfHeight + radius, ref t0, ref t1))
            return false;

        int steps = (int)((t1 - t0) / RayHitSampleStep) + 1;
        for (int i = 0; i <= steps; i++)
        {
            double t = Math.Min(t1, t0 + i * RayHitSampleStep);
            if (target.CollidesWithBullet(ray.X + ux * t, ray.Y + uy * t, radius))
                return true;
        }

        return false;
    }

    /// <summary>线段的单轴区间求交（源版 ray_hits 里那两个 for 循环体）。</summary>
    private static bool Slab(double origin, double unit, double center, double half,
                             ref double t0, ref double t1)
    {
        if (Math.Abs(unit) < 1e-9)
            return center - half <= origin && origin <= center + half;

        double near = (center - half - origin) / unit;
        double far = (center + half - origin) / unit;
        if (near > far)
            (near, far) = (far, near);

        t0 = Math.Max(t0, near);
        t1 = Math.Min(t1, far);
        return t0 <= t1;
    }

    /// <summary>
    /// 自机弹 vs 敌人。
    ///
    /// 满火力时这层每帧要跑几万对，所以照抄源版的两级裁剪：先按 y 分桶
    /// （桶高 64，桶范围按「目标半高 + 本帧最大弹半径」展开），桶内再做一次
    /// 廉价 AABB，最后才进椭圆 16 点采样。
    /// </summary>
    public void ResolvePlayerBullets(BulletManager manager,
                                     IReadOnlyList<ICombatTarget> targets,
                                     Func<ICombatTarget, double>? damageMultiplier = null,
                                     Action<ICombatTarget>? onKill = null,
                                     Action<BulletEntity, ICombatTarget>? onHit = null)
    {
        if (targets.Count == 0 || manager.PlayerBullets.Count == 0)
            return;

        // 每帧不变的东西只取一次：目标快照 + 非射线弹的最大半径（决定分桶高度）
        var live = new List<ICombatTarget>(targets.Count);
        var indexOf = new Dictionary<ICombatTarget, int>(targets.Count,
            ReferenceEqualityComparer.Instance);
        double maxBulletRadius = 0.0;
        foreach (BulletEntity b in manager.PlayerBullets)
        {
            if (!b.IsRay)
                maxBulletRadius = Math.Max(maxBulletRadius, b.CollisionRadius);
        }

        // 事件里的目标下标用**完整列表**的位置（含已死的），这样对拍时下标稳定，
        // 不会因为前面的目标被击破而整体错位。
        for (int i = 0; i < targets.Count; i++)
        {
            ICombatTarget target = targets[i];
            indexOf[target] = i;
            if (target.Alive)
                live.Add(target);
        }

        Dictionary<int, List<ICombatTarget>> bins = BuildBins(live, maxBulletRadius);

        // 射线弹会写这条列表，普通弹直接遍历；用同一个签名省得两遍代码
        foreach (BulletEntity pb in manager.PlayerBullets)
        {
            if (!pb.Alive)
                continue;

            IReadOnlyList<ICombatTarget> candidates = pb.IsRay
                ? live
                : (bins.TryGetValue((int)Math.Floor(pb.Y / CollisionCell), out List<ICombatTarget>? bin)
                    ? bin
                    : Array.Empty<ICombatTarget>());

            foreach (ICombatTarget target in candidates)
            {
                if (!target.Alive)
                    continue;

                bool hit;
                if (pb.IsRay)
                {
                    hit = RayHits(pb, target);
                }
                else
                {
                    Hitbox box = target.Hitbox;
                    double reach = pb.CollisionRadius;
                    if (Math.Abs(pb.X - box.X) > target.BroadHalfWidth + reach ||
                        Math.Abs(pb.Y - box.Y) > target.BroadHalfHeight + reach)
                        continue;
                    hit = target.CollidesWithBullet(pb.X, pb.Y, reach);
                }

                if (!hit)
                    continue;

                // 穿透弹与弹射箭命中后暂不销毁，同一目标只结算一次
                if (!pb.TryHitCombatTarget(target))
                    continue;

                // 源版 try_hit 里紧跟着 queue_hit_fx：命中火花 + 目标白闪。
                // 只登记视觉事件，结算顺序与数值一概不动。
                QueueHitFx(pb, target);

                // 爆炸箭：命中点周围清一小圈敌弹（源版 try_hit → _explode_on_hit）。
                // 放在这里而不是弹体内部，是因为清弹要动 BulletManager。
                if (pb.ClearRadiusOnHit > 0)
                {
                    BulletColor? blastColor = pb.ExplodeDamageOnHit > 0
                        ? new BulletColor(255, 130, 60)
                        : null;
                    int cleared = manager.BurstCancelBullets(pb.X, pb.Y, pb.ClearRadiusOnHit, blastColor);
                    if (cleared == 0 && pb.ExplodeDamageOnHit > 0)
                        manager.QueueBlastFx(pb.X, pb.Y, pb.ClearRadiusOnHit, blastColor!.Value);
                }

                double damage = pb.Damage * (damageMultiplier?.Invoke(target) ?? 1.0);
                int targetIndex = indexOf[target];
                Events.Add(new CollisionEvent(Frame, CollisionEventKind.BulletHit, pb.Id,
                                              targetIndex, damage));
                onHit?.Invoke(pb, target);

                bool killed = target.TakeDamage(damage,
                    pb.Homing ? DamageSource.Homing : DamageSource.Main);
                Events.Add(killed
                    ? new CollisionEvent(Frame, CollisionEventKind.EnemyKilled, pb.Id,
                                         targetIndex, damage)
                    : new CollisionEvent(Frame, CollisionEventKind.EnemyDamaged, pb.Id,
                                         targetIndex, damage));

                if (killed)
                    onKill?.Invoke(target);

                if (pb.ExplodeDamageOnHit > 0 && pb.ExplodeDamageRadius > 0)
                    ApplyExplodeSplash(pb, target, live, indexOf, damageMultiplier, onKill);

                if (pb.Pierce)
                    continue;

                if (pb.BounceOnHit > 0 && TryBounceArrow(pb, live))
                    break;

                pb.Alive = false;
                break;
            }
        }
    }

    private void ApplyExplodeSplash(BulletEntity pb, ICombatTarget primary, List<ICombatTarget> live,
                                    Dictionary<ICombatTarget, int> indexOf,
                                    Func<ICombatTarget, double>? damageMultiplier,
                                    Action<ICombatTarget>? onKill)
    {
        double r = pb.ExplodeDamageRadius;
        foreach (ICombatTarget other in live)
        {
            if (ReferenceEquals(other, primary) || !other.Alive)
                continue;
            if (!other.Hitbox.HitCircle(pb.X, pb.Y, r))
                continue;

            double splash = pb.ExplodeDamageOnHit * (damageMultiplier?.Invoke(other) ?? 1.0);
            int idx = indexOf[other];
            bool killed = other.TakeDamage(splash, DamageSource.Main);
            Events.Add(killed
                ? new CollisionEvent(Frame, CollisionEventKind.EnemyKilled, pb.Id, idx, splash)
                : new CollisionEvent(Frame, CollisionEventKind.EnemyDamaged, pb.Id, idx, splash));
            if (killed)
                onKill?.Invoke(other);
        }
    }

    private static bool TryBounceArrow(BulletEntity pb, List<ICombatTarget> live)
    {
        const double maxBounceRangeSq = 180.0 * 180.0;
        ICombatTarget? next = null;
        double bestDistSq = maxBounceRangeSq;

        foreach (ICombatTarget candidate in live)
        {
            if (!candidate.Alive || AlreadyHit(pb, candidate))
                continue;
            Hitbox box = candidate.Hitbox;
            double dx = box.X - pb.X;
            double dy = box.Y - pb.Y;
            double distSq = dx * dx + dy * dy;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                next = candidate;
            }
        }

        if (next == null)
            return false;

        pb.BounceOnHit--;
        Hitbox targetBox = next.Hitbox;
        double vx = targetBox.X - pb.X;
        double vy = targetBox.Y - pb.Y;
        double len = Math.Sqrt(vx * vx + vy * vy);
        if (len > 1e-4)
        {
            double speed = Math.Sqrt(pb.Vx * pb.Vx + pb.Vy * pb.Vy);
            if (speed < 1.0)
                speed = PlayerShotEmitter.BulletPlayerSpeed;
            pb.Vx = vx / len * speed;
            pb.Vy = vy / len * speed;
            pb.Angle = Math.Atan2(pb.Vy, pb.Vx);
        }
        return true;

        static bool AlreadyHit(BulletEntity bullet, ICombatTarget candidate)
        {
            foreach (object hit in bullet.HitTargets)
                if (ReferenceEquals(hit, candidate))
                    return true;
            return false;
        }
    }

    /// <summary>
    /// 登记一次命中的视觉事件，口径逐行对齐源版 `BulletManager.queue_hit_fx`：
    /// 位置取弹体（射线取目标判定盒中心）、方向取弹速、颜色取目标弹色、
    /// 强度 = clamp(0.78 + 伤害/34 + 显示半径/18, 0.75, 2.2)；
    /// 同一目标 11px 内的多次命中合并成一条（越打越密）。
    /// </summary>
    private void QueueHitFx(BulletEntity bullet, ICombatTarget target)
    {
        double x, y;
        if (bullet.IsRay)
        {
            Hitbox box = target.Hitbox;
            x = box.X;
            y = box.Y;
        }
        else
        {
            x = bullet.X;
            y = bullet.Y;
        }

        double angle = Math.Atan2(bullet.Vy, bullet.Vx);
        BulletColor color = target.FxColor;
        double damage = Math.Max(1.0, bullet.Damage);
        double radius = Math.Max(1.0, bullet.VisualRadius);
        double strength = Math.Clamp(0.78 + damage / 34.0 + radius / 18.0, 0.75, 2.2);

        for (int i = HitFx.Count - 1; i >= 0; i--)
        {
            HitFxEvent e = HitFx[i];
            if (!ReferenceEquals(e.Target, target))
                continue;
            if (Math.Abs(e.X - x) >= 11.0 || Math.Abs(e.Y - y) >= 11.0)
                continue;

            HitFx[i] = new HitFxEvent(x, y, e.Angle, Math.Max(e.Damage, damage),
                                      Math.Max(e.Radius, radius),
                                      Math.Min(2.4, e.Strength + strength * 0.18),
                                      e.R, e.G, e.B, target);
            return;
        }

        if (HitFx.Count >= 96)
            HitFx.RemoveAt(0);

        HitFx.Add(new HitFxEvent(x, y, angle, damage, radius, strength,
                                 color.R, color.G, color.B, target));
    }

    /// <summary>源版按 y 建桶：桶键是 floor(y / 64)，一个目标横跨几桶就进几桶。</summary>
    private static Dictionary<int, List<ICombatTarget>> BuildBins(List<ICombatTarget> targets,
                                                                  double maxBulletRadius)
    {
        var bins = new Dictionary<int, List<ICombatTarget>>();
        if (targets.Count == 0)
            return bins;

        foreach (ICombatTarget target in targets)
        {
            double top = target.Hitbox.Y - target.BroadHalfHeight - maxBulletRadius;
            double bottom = target.Hitbox.Y + target.BroadHalfHeight + maxBulletRadius;
            int first = (int)Math.Floor(top / CollisionCell);
            int last = (int)Math.Floor(bottom / CollisionCell);
            for (int cell = first; cell <= last; cell++)
            {
                if (!bins.TryGetValue(cell, out List<ICombatTarget>? list))
                {
                    list = new List<ICombatTarget>(2);
                    bins[cell] = list;
                }
                list.Add(target);
            }
        }

        return bins;
    }

    /// <summary>
    /// 敌弹 vs 自机。命中返回那一发（源版命中就 break），没命中返回 null。
    /// 消弹动画中的弹（cancel_timer &gt; 0）和无害弹（分裂核心、光效）不参与。
    /// </summary>
    public bool ResolveShootableOrbs(BulletManager manager, PlayerState player)
    {
        bool playerInBlast = false;
        int enemyCount = manager.EnemyBullets.Count;
        for (int i = 0; i < enemyCount; i++)
        {
            BulletEntity orb = manager.EnemyBullets[i];
            if (!orb.Alive || orb.CancelTimer > 0 || orb.ShootableHp <= 0)
                continue;

            foreach (BulletEntity shot in manager.PlayerBullets)
            {
                if (!shot.Alive || shot.CancelTimer > 0 || !TouchesOrb(shot, orb) || !shot.TryHit(orb))
                    continue;

                orb.ShootableHp -= shot.Damage;
                if (orb.ShootableHp > 0)
                    continue;

                orb.StartCancel();
                orb.Harmless = true;
                double radius = orb.OrbExplosionRadius;
                manager.BurstCancelBullets(orb.X, orb.Y, radius, new BulletColor(210, 170, 255),
                    orbExplosion: true);
                foreach ((double scale, BulletColor color, int frames) in new (double, BulletColor, int)[]
                         { (0.5, new(210, 240, 255), 6), (0.3, new(150, 70, 210), 10) })
                {
                    BulletEntity flash = BulletEntity.CreateAngle(orb.X, orb.Y, 0, 0,
                        BulletKind.Circle, radius * scale, color, frames);
                    flash.Harmless = true;
                    manager.AddEnemyBullet(flash);
                }
                playerInBlast |= CollisionMath.CircleCircle(orb.X, orb.Y, radius,
                    player.X, player.Y, player.HitboxRadius);
                break;
            }
        }
        return playerInBlast;
    }

    internal static bool TouchesOrb(BulletEntity shot, BulletEntity orb, double? targetRadius = null)
    {
        double radius = targetRadius ?? orb.CollisionRadius;
        if (!shot.IsRay)
            return CollisionMath.CircleCircle(shot.X, shot.Y, shot.CollisionRadius,
                orb.X, orb.Y, radius);

        (double x, double y) = shot.RayEnd();
        return CollisionMath.PointSegmentDistance(orb.X, orb.Y, shot.X, shot.Y, x, y)
            <= radius + shot.CollisionRadius;
    }

    public BulletEntity? ResolvePlayerHit(BulletManager manager, PlayerState player)
    {
        if (!player.CanBeHit())
            return null;

        foreach (BulletEntity b in manager.EnemyBullets)
        {
            if (b.CancelTimer > 0 || b.Harmless || !b.Alive)
                continue;
            if (!BulletManager.HitsPlayer(b, player.X, player.Y, player.HitboxRadius))
                continue;

            Events.Add(new CollisionEvent(Frame, CollisionEventKind.PlayerHit, b.Id, -1, 0.0));
            return b;
        }

        return null;
    }

    /// <summary>
    /// 擦弹。**只在低速时判定**（源版 `if self.player.focused`）——
    /// 高速穿弹不擦，这是手感设定不是遗漏。判定环是
    /// `hitbox + 弹半径 &lt; d &lt; graze + 弹半径`，每发弹只擦一次。
    /// 返回本帧新增的擦弹数（源版每擦一次 +1 graze、+100 分）。
    /// </summary>
    public int ResolveGraze(BulletManager manager, PlayerState player)
    {
        if (!player.Focused)
            return 0;

        int gained = 0;
        foreach (BulletEntity b in manager.EnemyBullets)
        {
            if (b.Grazed || b.CancelTimer > 0 || b.Harmless || !b.Alive)
                continue;

            double dx = b.X - player.X;
            double dy = b.Y - player.Y;
            double distSq = dx * dx + dy * dy;
            double outer = PlayerState.GrazeRadius + b.CollisionRadius;
            double inner = player.HitboxRadius + b.CollisionRadius;
            if (distSq < outer * outer && distSq > inner * inner)
            {
                b.Grazed = true;
                gained++;
                Events.Add(new CollisionEvent(Frame, CollisionEventKind.Graze, b.Id, -1, 0.0));
            }
        }

        if (gained > 0)
            player.AddGraze(gained);

        return gained;
    }
}
