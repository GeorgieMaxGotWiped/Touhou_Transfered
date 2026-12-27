using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Combat;

namespace TouhouTransfered.Core.Bullets;

/// <summary>
/// 弹幕管理器，对齐源版 src/entities/bullet.py 的 BulletManager。
///
/// 一条关键行为：**更新期间新生成的弹（分裂 / 发射器 / 自机射击）不参与本帧推进**，
/// 要到下一帧才动。源版是 `count = len(bullets)` 固定本轮数量实现的，这里照抄——
/// 少了这一条，分裂弹会比源版早一帧出现，对拍立刻能看出来。
/// </summary>
public sealed class BulletManager : IBulletSink
{
    public const double AreaWidth = 576.0;
    public const double AreaHeight = 670.0;

    public readonly List<BulletEntity> EnemyBullets = new();
    public readonly List<BulletEntity> PlayerBullets = new();

    public double PlayerX;
    public double PlayerY;

    /// <summary>敌弹密度（难度使用，1.0 = 全放）。源版按 1/density 抽帧丢弹。</summary>
    public double EnemyBulletDensity = 1.0;

    /// <summary>四面按源版在下一帧弹幕更新前清屏，覆盖结符当帧追加的子弹。</summary>
    public bool DeferScreenCancel;
    public int EnemyPauseFrames;
    /// <summary>自机冰霜冻结帧数：停住正常敌弹运动，但仍推进消弹动画（不让消弹残影卡死）。</summary>
    public int EnemyFreezeFrames;
    private (double X, double Y, BulletColor? Accent)? _pendingScreenCancel;

    /// <summary>消弹视觉预算：同屏最多这么多发真的播动画，其余只走逻辑（源版 96）。</summary>
    public const int CancelVisualBudget = 96;

    /// <summary>本帧要画的清弹涟漪（源版 queue_clear_fx）；画面层取走后清空。</summary>
    public readonly List<ClearFxEvent> ClearFx = new();

    private int _nextId;
    private int _enemyCounter;

    public int EnemyAlive
    {
        get
        {
            int n = 0;
            foreach (BulletEntity b in EnemyBullets)
            {
                if (b.Alive && !b.Harmless)
                    n++;
            }
            return n;
        }
    }

    public int PlayerAlive
    {
        get
        {
            int n = 0;
            foreach (BulletEntity b in PlayerBullets)
            {
                if (b.Alive)
                    n++;
            }
            return n;
        }
    }

    public void AddEnemyBullet(BulletEntity bullet)
    {
        if (bullet.Id < 0)
            bullet.Id = _nextId++;
        // 难度降密度：非无害弹按 1/density 抽帧丢弃（源版 add_enemy_bullet）
        if (EnemyBulletDensity < 1.0 && !bullet.Harmless)
        {
            _enemyCounter++;
            int keepEvery = Math.Max(1, (int)Math.Round(1.0 / EnemyBulletDensity));
            if (_enemyCounter % keepEvery != 0)
                return;
        }

        EnemyBullets.Add(bullet);
    }

    public void AddPlayerBullet(BulletEntity bullet)
    {
        if (bullet.Id < 0)
            bullet.Id = _nextId++;
        bullet.IsPlayerBullet = true;
        PlayerBullets.Add(bullet);
    }

    /// <summary>推进一帧。对应源版 `bullet_manager.update(dt, px, py)`。</summary>
    public void Update(double dt, double playerX, double playerY)
    {
        PlayerX = playerX;
        PlayerY = playerY;
        if (_pendingScreenCancel is { } cancel)
        {
            _pendingScreenCancel = null;
            ApplyScreenCancel(cancel.X, cancel.Y, cancel.Accent);
        }

        int enemyCount = EnemyPauseFrames > 0 ? 0 : EnemyBullets.Count;
        if (EnemyPauseFrames > 0)
            EnemyPauseFrames--;
        bool frozen = EnemyFreezeFrames > 0;
        if (frozen)
            EnemyFreezeFrames--;
        for (int i = 0; i < enemyCount; i++)
        {
            BulletEntity b = EnemyBullets[i];
            if (!b.Alive)
                continue;
            if (frozen && b.CancelTimer <= 0 && !b.Harmless)
                continue;
            b.Update(dt, playerX, playerY, AreaWidth, AreaHeight, this);
        }

        int playerCount = PlayerBullets.Count;
        for (int i = 0; i < playerCount; i++)
        {
            BulletEntity b = PlayerBullets[i];
            if (b.Alive)
                b.Update(dt, playerX, playerY, AreaWidth, AreaHeight, this);
        }
    }

    /// <summary>移除已失效的弹（源版靠 _sync_battle_fx 里的列表推导做）。</summary>
    public void Compact()
    {
        EnemyBullets.RemoveAll(static b => !b.Alive);
        PlayerBullets.RemoveAll(static b => !b.Alive);
    }

    public void ClearEnemyBullets()
    {
        _pendingScreenCancel = null;
        foreach (BulletEntity b in EnemyBullets)
            b.Alive = false;
        EnemyBullets.Clear();
    }

    /// <summary>源版 `hits_player`：光束 / 飞行激光按线段判定，其余按圆。</summary>
    public static bool HitsPlayer(BulletEntity b, double px, double py, double pr)
    {
        if (b.Kind == BulletKind.Beam || b.Kind == BulletKind.Laser && b.LaserHalfLength > 0)
        {
            var span = LaserMotion.Segment(b);
            double ex = span.X + Math.Cos(b.Angle) * span.Length;
            double ey = span.Y + Math.Sin(b.Angle) * span.Length;
            return span.Length > 0 && Collision.CollisionMath.PointSegmentDistance(
                px, py, span.X, span.Y, ex, ey) <= pr + span.Radius;
        }

        return Collision.CollisionMath.CircleCircle(b.X, b.Y, b.CollisionRadius, px, py, pr);
    }

    /// <summary>
    /// 源版 `burst_cancel_bullets`：爆炸清弹。半径内的敌弹进消弹动画，
    /// 视觉按预算抽帧（每 stride 发只播一个），延迟按距离给 0~5 帧。
    ///
    /// 注意这里**不**生成无害光效弹——源版注释专门说过，往 enemy_bullets 里
    /// 塞占位弹会在爆心留下一个静止数帧的假玉。
    /// </summary>
    public int BurstCancelBullets(double x, double y, double radius, BulletColor? accent = null,
                                  bool orbExplosion = false)
    {
        var cancelled = new List<BulletEntity>();
        foreach (BulletEntity b in EnemyBullets)
        {
            if (b.Harmless || b.CancelTimer > 0 || !b.Alive || (orbExplosion && b.OrbExplosionImmune))
                continue;
            if (Collision.CollisionMath.CircleCircle(x, y, radius, b.X, b.Y, 0.0))
                cancelled.Add(b);
        }

        int count = cancelled.Count;
        if (count == 0)
            return 0;

        int stride = Math.Max(1, (count + CancelVisualBudget - 1) / CancelVisualBudget);
        for (int i = 0; i < count; i++)
        {
            BulletEntity b = cancelled[i];
            double dx = b.X - x;
            double dy = b.Y - y;
            int delay = Math.Min(5, (int)(Math.Sqrt(dx * dx + dy * dy) / 42.0));
            b.StartCancel(x, y, delay, accent, i % stride == 0);
        }

        // 源版 queue_clear_fx：一圈向外的涟漪（延迟 0.04s，跟弹体爆开错开）
        AddClearFx(x, y, radius, count, 0.04, accent);
        return count;
    }

    /// <summary>把一次清弹登记成视觉事件（源版 queue_clear_fx，最多攒 32 条）。</summary>
    private void AddClearFx(double x, double y, double radius, int count, double delay,
                            BulletColor? color)
    {
        if (count <= 0)
            return;
        if (ClearFx.Count > 32)
            ClearFx.Clear();

        BulletColor c = color ?? BulletColor.White;
        ClearFx.Add(new ClearFxEvent(x, y, Math.Max(32.0, radius), count,
                                     Math.Max(0.0, delay), c.R, c.G, c.B));
    }

    /// <summary>自机爆炸箭等技能在命中点播一圈冲击涟漪（即使周围没有敌弹）。</summary>
    public void QueueBlastFx(double x, double y, double radius, BulletColor color) =>
        AddClearFx(x, y, radius, 1, 0.0, color);

    /// <summary>
    /// 源版 `cancel_all_enemy_bullets` / `queue_clear_fx` 的落地：场上敌弹进消弹动画。
    /// 按视觉预算抽帧（每 stride 个才真的播画面），并按离原点距离给 0~6 帧延迟。
    /// </summary>
    public void CancelAllEnemyBullets(double? originX = null, double? originY = null,
                                      BulletColor? accent = null)
    {
        var targets = new List<BulletEntity>(EnemyBullets.Count);
        foreach (BulletEntity b in EnemyBullets)
        {
            if (!b.Alive || b.Harmless || b.CancelTimer > 0)
                continue;
            targets.Add(b);
        }

        if (targets.Count == 0)
            return;

        // 源版：没给原点就用「所有敌弹的质心」，涟漪半径 = 最远距离 + 48
        double ox = originX ?? 0.0;
        double oy = originY ?? 0.0;
        if (originX == null || originY == null)
        {
            double sx = 0, sy = 0;
            foreach (BulletEntity b in targets)
            {
                sx += b.X;
                sy += b.Y;
            }
            ox = sx / targets.Count;
            oy = sy / targets.Count;
        }

        double radius = 0.0;
        foreach (BulletEntity b in targets)
        {
            double dx = b.X - ox;
            double dy = b.Y - oy;
            radius = Math.Max(radius, Math.Sqrt(dx * dx + dy * dy));
        }
        radius += 48.0;

        AddClearFx(ox, oy, radius, targets.Count, 0.04, accent);
        if (DeferScreenCancel)
        {
            _pendingScreenCancel = (ox, oy, accent);
            return;
        }

        ApplyScreenCancel(ox, oy, accent, targets);
    }

    private void ApplyScreenCancel(double x, double y, BulletColor? accent, List<BulletEntity>? targets = null)
    {
        targets ??= EnemyBullets.FindAll(static bullet => bullet.Alive && !bullet.Harmless && bullet.CancelTimer == 0);
        int stride = Math.Max(1, (targets.Count + CancelVisualBudget - 1) / CancelVisualBudget);
        for (int i = 0; i < targets.Count; i++)
        {
            BulletEntity b = targets[i];
            double dx = b.X - x;
            double dy = b.Y - y;
            int delay = Math.Min(6, (int)(Math.Sqrt(dx * dx + dy * dy) / 56.0));
            b.StartCancel(x, y, delay, accent, i % stride == 0);
        }
    }
}
