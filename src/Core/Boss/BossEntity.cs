using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Enemy;

namespace TouhouTransfered.Core.Boss;

/// <summary>血环绘制参数：整圈 = 当前阶段「一个非符 + 紧随其后的符卡」的总血量。</summary>
public readonly record struct BossRingState(
    double Radius, double Thickness,
    BulletColor BaseColor, BulletColor SpellColor,
    double NonSpellSpan, double SpellSpan, double Consumed);

public enum BossPhase
{
    Entry,
    NonSpell,
    Spell,
    Reviving,
    Escaping,
    Defeated,
}

/// <summary>
/// Boss 基类，逐行对齐源版 `entities/boss.py:Boss` 的战斗状态机。
///
/// 只搬「会影响战斗的东西」：入场、开战延迟、非符/符卡切换、伤害阈值钳制、
/// 超时击破、Last Spell、复活。各 Boss 专属的视觉状态（兵马俑/面具……）
/// 与符卡特殊背景都在渲染层，这里只留 <see cref="ClearSpellEffects"/> 一个钩子。
/// </summary>
public class BossEntity : ICombatTarget, TouhouTransfered.Core.Player.ISpellTarget
{
    public const double AreaWidth = 576.0;
    public const double AreaHeight = 670.0;
    public const int SpellBannerDuration = 100;
    public const int SpellSettleMax = 240;
    public const double SpellSettleEps = 1.0;
    public const double RingEarlyEps = 0.5;

    public string Name;
    public double X;
    public double Y;
    public double TargetX;
    public double TargetY;
    public double MoveSpeed = 2.0;
    internal bool TrackSubpixelTargets { get; init; }
    public double StartX;
    public double StartY;

    public double Hp;
    public double MaxHp;
    public double Size;
    public double Score = 10000.0;
    public BulletColor Color = new(255, 48, 48);
    public bool Alive { get; set; } = true;

    /// <summary>符卡阶段的受伤倍率（源版 `spell_resistance`）。</summary>
    public double SpellResistance = 1.0;

    /// <summary>当前受到的伤害倍率：非符 1.0，符卡期间 = SpellResistance。</summary>
    public double Resistance = 1.0;

    /// <summary>只能用血量触发符卡（不吃非符计时）。</summary>
    public bool SpellByHpOnly;

    /// <summary>
    /// 符卡练习模式：结符即视为击破（源版 practice 里对 `_end_spell` 的猴补：
    /// 结符后清屏 / 淡出背景 / 清特效 / 收横幅 / phase=defeated / alive=False，
    /// 不再推进到下一张符卡）。
    /// </summary>
    public bool PracticeMode;

    // ---- 非符 ----
    public int NonSpellTimer;
    public int NonSpellDuration = 300;
    public int NonSpellMinDuration;
    public int NonSpellTimeoutFrames;
    public int NonSpellLevel;
    public NonSpellPattern? NonSpellFunc;
    public readonly Dictionary<int, NonSpellPattern> NonSpellFuncs = new();

    /// <summary>道中 Boss 超时后是否按东方原作规则撤退而非原地卡死。</summary>
    public bool MidBossEscapesOnTimeout;
    public bool Escaped { get; private set; }
    private double _escapeVx;
    private double _escapeVy;

    // ---- 符卡 ----
    public readonly List<SpellCard> SpellCards = new();
    public int CurrentSpellIndex;
    public SpellCard? CurrentSpell;
    public SpellCard? LastSpell;
    public bool LastSpellActive;
    public double LastSpellHp = 3600.0;

    // ---- 开符站稳 ----
    private bool _spellSettle;
    private int _spellSettleFrames;

    // ---- 阶段血环（纯展示，但每阶段的预算按真实血量算）----
    public double? RingFrom;
    public bool RingInNonSpell;
    public double? RingNsBudget;
    public double? RingSpBudget;

    // ---- 复活 ----
    public int? ReviveAfterSpellIndex;
    public double? ReviveHp;
    public double? ReviveMaxHp;
    public int ReviveDuration = 180;
    public int ReviveTimer;
    public bool ReviveSkipsNonSpell;

    public void UseRevivedHealth(int spellIndex)
    {
        if (ReviveAfterSpellIndex is not int index || spellIndex < index)
            return;
        MaxHp = ReviveMaxHp ?? MaxHp;
        Hp = ReviveHp ?? MaxHp;
    }

    // ---- 入场 / 开战 ----
    public bool Entering = true;
    public bool SmoothEntry;
    public int EntryTimer = 120;
    private int _entryTotalFrames;
    public BossPhase Phase = BossPhase.Entry;
    public bool CombatEnabled = true;
    public int CombatDelay;
    public bool Invincible;
    public int InvincibleTimer;

    /// <summary>符卡演出定格：&gt;0 时符卡计时不推进。</summary>
    public int SpellTimerHold;

    // ---- 符卡宣言横幅（渲染层消费）----
    public bool SpellBannerActive;
    public int SpellBannerTimer;
    public string SpellBannerName = string.Empty;

    /// <summary>符卡背景版本号：每次开符 +1，渲染层据此重建背景。</summary>
    public int SpellBgVersion;
    public string? SpellBgStyle;
    public bool SpellBgFading;

    public int HpBarInset = 30;

    /// <summary>源版 `bullet_size_scale`：Boss 构造时写进 Bullet.size_scale_global。</summary>
    public double BulletSizeScale = 1.0;

    /// <summary>源版 `bullet_density`：Boss 级非符的降频系数（末影龙 2.0）。</summary>
    public double BulletDensity = 1.0;

    // 漂浮和动作图由战斗帧推进，暂停时停在当前帧。
    internal double VisualTime { get; private set; }
    private double _gestureEndsAt;
    private bool _specialGesture;
    internal bool Gesturing => VisualTime < _gestureEndsAt;
    internal bool SpecialGesture => Gesturing && _specialGesture;

    internal void CueGesture(double seconds, bool special = false)
    {
        _gestureEndsAt = VisualTime + seconds;
        _specialGesture = special;
    }

    /// <summary>Boss 像素判定蒙板：渲染层注入；为空时退回圆形判定。</summary>
    public IBossMask? Mask;

    /// <summary>符卡用的随机源（带随机弹幕要靠它对齐）。</summary>
    public RandomSource Random = new();

    /// <summary>立绘长边的一半（渲染层注入），血环半径按它算。</summary>
    public double SpriteHalfExtent;

    private bool _entranceCleared;

    public BossEntity(string name, double hp, double? x = null, double? y = null,
                      double size = 20.0)
    {
        Name = name;
        Hp = hp;
        MaxHp = hp;
        // 源版 Boss.__init__：Bullet.size_scale_global = bullet_size_scale
        BulletEntity.GlobalSizeScale = 1.0;
        X = x ?? AreaWidth / 2.0;
        Y = y ?? 100.0;
        TargetX = X;
        TargetY = Y;
        StartX = X;
        StartY = Y;
        Size = size;
    }

    // ---------------- 注册 ----------------

    public void AddSpellCard(SpellCard card) => SpellCards.Add(card);

    public void SetLastSpell(SpellCard card) => LastSpell = card;

    public bool IsLastSpellActive()
        => LastSpell != null && LastSpellActive && Phase == BossPhase.Spell
           && ReferenceEquals(CurrentSpell, LastSpell);

    public bool IsTimeSpellActive()
        => Phase == BossPhase.Spell && CurrentSpell is { TimeSpell: true };

    /// <summary>时符剩余秒数（HUD 倒计时）；不该画时返回 null。</summary>
    public int? TimeSpellSecondsLeft()
    {
        if (!IsTimeSpellActive())
            return null;
        int? total = CurrentSpell!.AutoBreakFrames;
        if (total == null)
            return null;
        double left = total.Value - CurrentSpell.Timer;
        return Math.Max(0, Math.Min(99, (int)Math.Ceiling(left / 60.0)));
    }

    /// <summary>通用倒计时秒数（时符或带超时撤退的道中 Boss 阶段）。</summary>
    public int? CountdownSecondsLeft()
    {
        if (IsTimeSpellActive())
            return TimeSpellSecondsLeft();
        if (!MidBossEscapesOnTimeout || PracticeMode || !Alive || Entering || !CombatEnabled)
            return null;
        if (Phase == BossPhase.NonSpell && NonSpellTimeoutFrames > 0)
        {
            double left = NonSpellTimeoutFrames - NonSpellTimer;
            return Math.Max(0, Math.Min(99, (int)Math.Ceiling(left / 60.0)));
        }
        if (Phase == BossPhase.Spell && CurrentSpell?.AutoBreakFrames is int total)
        {
            double left = total - CurrentSpell.Timer;
            return Math.Max(0, Math.Min(99, (int)Math.Ceiling(left / 60.0)));
        }
        return null;
    }

    /// <summary>Last Spell 被 Miss：强制结束，Boss 视为击破（不扣残机）。</summary>
    public bool ForceEndLastSpell()
    {
        if (!IsLastSpellActive())
            return false;
        CancelScreenBullets();
        BeginSpellBgFade();
        CurrentSpell = null;
        LastSpellActive = false;
        Resistance = 1.0;
        Phase = BossPhase.Defeated;
        ClearSpellEffects();
        Alive = false;
        return true;
    }

    public virtual void MoveTo(double x, double y)
    {
        TargetX = x;
        TargetY = y;
        StartX = X;
        StartY = Y;
    }

    /// <summary>待机：在场但不攻击、不显示血条、不可受伤（对话阶段）。</summary>
    public void HoldCombat()
    {
        CombatEnabled = false;
        CombatDelay = 0;
    }

    /// <summary>延迟若干帧后开战（0 = 立即）。</summary>
    public void ArmCombat(int delayFrames)
    {
        CombatEnabled = delayFrames <= 0;
        CombatDelay = Math.Max(0, delayFrames);
    }

    // ---------------- 每帧 ----------------

    public void Update(double dt, BulletManager manager, double playerX, double playerY)
    {
        _bulletManager = manager;
        if (!Alive)
            return;

        // 登场清屏：每个实例只在第一次 update 做一次
        if (!_entranceCleared)
        {
            _entranceCleared = true;
            CancelScreenBullets(manager);
        }

        if (!CombatEnabled && CombatDelay > 0)
        {
            CombatDelay--;
            if (CombatDelay <= 0)
                CombatEnabled = true;
        }

        if (Entering)
        {
            if (SmoothEntry)
            {
                if (_entryTotalFrames <= 0)
                    _entryTotalFrames = Math.Max(1, EntryTimer);
                EntryTimer--;
                double remaining = Math.Clamp(EntryTimer / (double)_entryTotalFrames, 0.0, 1.0);
                double t = 1.0 - remaining * remaining * remaining;
                X = StartX + (TargetX - StartX) * t;
                Y = StartY + (TargetY - StartY) * t;
                if (EntryTimer <= 0)
                {
                    X = TargetX;
                    Y = TargetY;
                    Entering = false;
                    Phase = BossPhase.NonSpell;
                    NonSpellTimer = 0;
                    RingBeginNonSpell();
                }
                return;
            }

            EntryTimer--;
            if (EntryTimer <= 0)
            {
                Entering = false;
                Phase = BossPhase.NonSpell;
                NonSpellTimer = 0;
                RingBeginNonSpell();
            }

            Y += 0.5;
            return;
        }

        VisualTime += dt;

        if (Phase == BossPhase.Escaping)
        {
            _escapeVx += 0.05;
            _escapeVy -= 0.24;
            X += _escapeVx;
            Y += _escapeVy;
            if (Y < -110.0 || X < -110.0 || X > AreaWidth + 110.0)
            {
                Phase = BossPhase.Defeated;
                Alive = false;
            }
            return;
        }

        // 未开战：只做定位移动，不攻击
        if (!CombatEnabled)
        {
            MoveTowardTarget(dt);
            return;
        }

        if (InvincibleTimer > 0)
        {
            InvincibleTimer--;
            if (InvincibleTimer <= 0)
                Invincible = false;
        }

        MoveTowardTarget(dt);

        switch (Phase)
        {
            case BossPhase.NonSpell:
                NonSpellTimer++;
                NonSpellAttack(manager, playerX, playerY);

                if (CurrentSpellIndex < SpellCards.Count)
                {
                    SpellCard card = SpellCards[CurrentSpellIndex];
                    bool hpTrigger = card.HpThreshold is { } th && Hp / MaxHp <= th;
                    bool timeTrigger = !SpellByHpOnly && NonSpellTimer >= NonSpellDuration;
                    bool hardTimeout = NonSpellTimeoutFrames > 0 && NonSpellTimer >= NonSpellTimeoutFrames;
                    bool minElapsed = NonSpellTimer >= NonSpellMinDuration;
                    if (hardTimeout && card.HpThreshold is { } threshold)
                        Hp = Math.Min(Hp, MaxHp * threshold);
                    if (hardTimeout || ((hpTrigger || timeTrigger) && minElapsed))
                        StartSpell();
                }
                else if (LastSpell != null)
                {
                    // 兜底：三张通常符后若意外进入非符，短暂停顿即展开 Last Spell
                    if (NonSpellTimer >= Math.Max(30, NonSpellMinDuration))
                        StartSpell(LastSpell);
                }
                else if (MidBossEscapesOnTimeout && !PracticeMode
                         && NonSpellTimeoutFrames > 0 && NonSpellTimer >= NonSpellTimeoutFrames)
                {
                    EscapeMidBoss();
                }

                break;

            case BossPhase.Spell:
                if (CurrentSpell != null && SpellSettled())
                    CurrentSpell.Update(this, manager, dt, playerX, playerY);
                break;

            case BossPhase.Reviving:
                ReviveTimer--;
                if (ReviveTimer == 30)
                    CueGesture(.5, special: true);
                if (ReviveTimer <= 0)
                {
                    UseRevivedHealth(CurrentSpellIndex);
                    Invincible = false;
                    InvincibleTimer = 0;
                    if (ReviveSkipsNonSpell)
                    {
                        StartSpell();
                    }
                    else
                    {
                        Phase = BossPhase.NonSpell;
                        NonSpellTimer = 0;
                        NonSpellDuration = 240;
                        RingBeginNonSpell();
                    }
                }

                break;

            case BossPhase.Defeated:
                break;
        }
    }

    private void MoveTowardTarget(double dt)
    {
        double dx = TargetX - X;
        double dy = TargetY - Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        // 曲线目标每帧更新。保留亚像素步长，横移动画才会读到真实速度。
        double arrivalDistance = TrackSubpixelTargets || ExtraPattern is ExtraSpells.RiftState ? 0.0 : 0.5;
        if (dist > arrivalDistance)
        {
            double t = Math.Min(1.0, MoveSpeed / dist) * dt * 60.0;
            X += dx * t;
            Y += dy * t;
        }
    }

    /// <summary>
    /// 开符站稳：Boss 没走到符卡站位前不展开弹幕，符卡计时也一并暂停。
    /// 超时直接吸附到站位，防止站位不可达把符卡卡死。
    /// </summary>
    private bool SpellSettled()
    {
        if (!_spellSettle)
            return true;

        _spellSettleFrames++;
        double dx = TargetX - X;
        double dy = TargetY - Y;
        if (dx * dx + dy * dy <= SpellSettleEps * SpellSettleEps)
        {
            _spellSettle = false;
            return true;
        }

        if (_spellSettleFrames >= SpellSettleMax)
        {
            X = TargetX;
            Y = TargetY;
            _spellSettle = false;
            return true;
        }

        return false;
    }

    // ---------------- 非符 ----------------

    public void NonSpellAttack(BulletManager manager, double playerX, double playerY)
    {
        int timer = NonSpellTimer;
        double baseAngle = Math.Atan2(playerY - Y, playerX - X);

        // 分阶段非符：key = 下一张符卡索引
        if (NonSpellFuncs.TryGetValue(CurrentSpellIndex, out NonSpellPattern? staged))
        {
            staged(this, manager, timer, playerX, playerY);
            return;
        }

        if (NonSpellFunc != null)
        {
            NonSpellFunc(this, manager, timer, playerX, playerY);
            return;
        }

        if (NonSpellLevel == 0)
        {
            if (timer % 20 == 0)
                manager.AddEnemyBullet(BulletEntity.CreateAngle(
                    X, Y, baseAngle, 2.5, BulletKind.Circle, 3.0, EnemyColors.Red));
            return;
        }

        if (timer % 15 == 0)
        {
            foreach (double offset in new[] { -0.16, 0.0, 0.16 })
            {
                manager.AddEnemyBullet(BulletEntity.CreateAngle(
                    X, Y, baseAngle + offset, 2.6, BulletKind.Circle, 3.0, EnemyColors.Red));
            }
        }

        if (timer % 50 == 0)
        {
            for (int i = 0; i < 10; i++)
            {
                double angle = timer * 0.02 + i * Math.PI * 2.0 / 10.0;
                manager.AddEnemyBullet(BulletEntity.CreateAngle(
                    X, Y, angle, 1.7, BulletKind.Circle, 2.5, EnemyColors.Purple));
            }
        }

        if (NonSpellLevel < 2)
            return;

        // 源版非符密度来自 Boss 自己的 bullet_density（末影龙 2.0 会降频减量）；
        // 难度侧的 EnemyBulletDensity 照旧一起生效。
        double d = manager.EnemyBulletDensity * BulletDensity;
        if (timer % (int)(12 * d) == 0)
        {
            // 自机狙扇形：Boss 同步沿攻击方向位移，玩家被压向一侧时也能正面击中
            TargetX = X + Math.Cos(baseAngle) * 48.0;
            TargetY = Y + Math.Sin(baseAngle) * 48.0;
            TargetX = Math.Max(40.0, Math.Min(AreaWidth - 40.0, TargetX));
            TargetY = Math.Max(60.0, Math.Min(280.0, TargetY));
            int n = Math.Max(2, (5 + (int)d - 1) / (int)d);
            for (int i = 0; i < n; i++)
            {
                double offset = (i - (n - 1) / 2.0) * 0.13;
                manager.AddEnemyBullet(BulletEntity.CreateAngle(
                    X, Y, baseAngle + offset, 2.8, BulletKind.Rice, 2.5, EnemyColors.Red));
            }
        }

        if (timer % (int)(40 * d) == 0)
        {
            int n = Math.Max(6, (12 + (int)d - 1) / (int)d);
            for (int i = 0; i < n; i++)
            {
                double angle = timer * 0.03 + i * Math.PI * 2.0 / n;
                manager.AddEnemyBullet(BulletEntity.CreateAngle(
                    X, Y, angle, 1.8, BulletKind.Circle, 3.0, EnemyColors.Purple));
            }
        }

        if (timer % (int)(30 * d) == 0)
        {
            foreach (double offset in new[] { -0.4, 0.4 })
            {
                manager.AddEnemyBullet(BulletEntity.CreateAngle(
                    X, Y, baseAngle + offset, 3.0, BulletKind.Knife, 2.5, EnemyColors.Orange));
            }
        }
    }

    /// <summary>
    /// 推进符卡宣言横幅。源版是在 `draw()` 里推进的（不画就不走），
    /// 所以这里也不放进 Update——渲染层每帧调一次，逻辑层不依赖绘制。
    /// </summary>
    public void TickBanner()
    {
        if (!SpellBannerActive)
            return;
        SpellBannerTimer++;
        if (SpellBannerTimer > SpellBannerDuration)
            SpellBannerActive = false;
    }

    // ---------------- 符卡切换 ----------------

    /// <summary>最近一次 Update 收到的弹幕管理器（源版 `_bullet_manager`）。</summary>
    private BulletManager? _bulletManager;

    public virtual void CancelScreenBullets(BulletManager? manager = null)
    {
        BulletManager? sink = manager ?? _bulletManager;
        sink?.CancelAllEnemyBullets(X, Y, Color);
    }

    public void BeginSpellBgFade()
    {
        if (!SpellBgFading)
            SpellBgFading = true;
    }

    public void StartSpell(SpellCard? spell = null)
    {
        CancelScreenBullets();   // 源版 _start_spell：开符清屏
        ClearSpellEffects();

        if (spell == null)
        {
            if (CurrentSpellIndex >= SpellCards.Count)
                return;
            spell = SpellCards[CurrentSpellIndex];
        }

        Phase = BossPhase.Spell;
        CurrentSpell = spell;
        CurrentSpell.Start();
        Resistance = SpellResistance;
        if (spell.Pattern == ExtraSpells.RiftstalkersMania)
        {
            ExtraPattern = new ExtraSpells.ManiaState();
            MoveTo(AreaWidth / 2, ExtraSpells.ManiaState.HubY);
        }
        else if (spell.Pattern == ExtraSpells.ShensHiveMind)
        {
            ExtraPattern = new ExtraSpells.HiveMindState();
            MoveTo(AreaWidth / 2, 120);
        }
        else
        {
            MoveTo(AreaWidth / 2.0, 120.0);
        }

        // 开符站稳：到达站位前不展开弹幕（符卡计时同步暂停）
        _spellSettle = true;
        _spellSettleFrames = 0;

        Invincible = true;
        InvincibleTimer = 60;

        SpellBannerActive = true;
        SpellBannerTimer = 0;
        SpellBannerName = CurrentSpell.Name;
        CueGesture(.75);

        SpellBgVersion++;
        SpellBgStyle = CurrentSpell.BgStyle;
        SpellBgFading = false;

        LastSpellActive = ReferenceEquals(spell, LastSpell);
        if (LastSpellActive)
        {
            if (spell.TimeSpell)
                Hp = 0.0;
            else
                Hp = LastSpellHp;
        }

        if (RingInNonSpell)
        {
            (double NsTo, double SpTo)? thresholds = RingThresholds();
            if (thresholds is { } t)
                RingCloseNonSpell(t.NsTo, t.SpTo);
        }
        else
        {
            RingBeginSpellOnly();
        }
    }

    /// <summary>清空上一张符卡留下的专属视觉状态；各 Boss 覆盖。</summary>
    public virtual void ClearSpellEffects()
    {
        _gestureEndsAt = 0;
        if (ExtraPattern is ExtraSpells.RiftState rift)
            ExtraSpells.RestoreRiftCollision(rift);
        if (ExtraPattern is ExtraSpells.BacteState bacte)
            bacte.EndTelegraph();
        if (ExtraPattern is ExtraSpells.ManiaState mania)
            mania.RemoveIchor();
        if (ExtraPattern is ExtraSpells.RiftState)
        {
            SpellTimerHold = 0;
            if (_bulletManager != null)
                _bulletManager.EnemyPauseFrames = 0;
        }
        ExtraPattern = null;
        Stage6Pattern = null;
        Stage3Pattern = null;
        Stage4Pattern?.Giants?.ExtinguishBeams();
        Stage4Pattern = null;
        Stage2ProtectorPattern = null;
        if (Stage5Pattern is Stage5Spells.LividState livid)
        {
            Size = livid.OriginalSize;
            if (_bulletManager != null)
                _bulletManager.EnemyPauseFrames = 0;
        }
        else if (Stage5Pattern is Stage5Spells.AbyssalIrisState iris)
        {
            iris.ClearConstructBullets();
        }
        else if (Stage5Pattern is Stage5Spells.FrenzyState frenzy)
        {
            frenzy.ExtinguishBeams();
        }
        else if (Stage5Pattern is Stage5Spells.ZooState zoo)
        {
            zoo.ClearBowFx();
            Invincible = false;
            InvincibleTimer = 0;
        }
        Stage5Pattern = null;
        // 源版 _clear_spell_effects：「Boss 战败时清除符卡视觉残留」。
        Stage2Pattern?.Clear();
        Stage2Pattern = null;
    }

    internal Stage2Spells.CrystalResonanceState? Stage2Pattern;
    internal Stage2Spells.ProtectorState? Stage2ProtectorPattern;
    internal Stage3Spells.State? Stage3Pattern;
    internal Stage4Spells.State? Stage4Pattern;
    internal object? Stage5Pattern;
    internal object? Stage6Pattern;
    internal object? ExtraPattern;
    internal Action<double, double>? TerracottaDefeated;

    /// <summary>符卡超时自动击破：时符直接结符，道中限时 Boss 超时撤退，其余扣掉剩余血量。</summary>
    public void AutoBreakSpell()
    {
        SpellCard? spell = CurrentSpell;
        if (spell == null)
            return;

        if (spell.TimeSpell)
        {
            if (ReferenceEquals(spell, LastSpell))
                ForceEndLastSpell();
            else
                EndSpell();
            return;
        }

        if (MidBossEscapesOnTimeout && !PracticeMode
            && CurrentSpellIndex + 1 >= SpellCards.Count && LastSpell == null)
        {
            EscapeMidBoss();
            return;
        }

        if (spell.EndHpThreshold is not { } threshold)
            return;

        double floor = MaxHp * threshold;
        double remaining = Math.Max(0.0, Hp - floor);
        if (remaining <= 0.0)
        {
            EndSpell();
            return;
        }

        double resistance = Resistance;
        if (resistance > 0.0)
        {
            TakeDamage(remaining / resistance);
        }
        else
        {
            Hp = floor;
            EndSpell();
        }
    }

    private void EscapeMidBoss()
    {
        CancelScreenBullets();
        BeginSpellBgFade();
        ClearSpellEffects();
        CurrentSpell = null;
        Resistance = 1.0;
        LastSpellActive = false;
        SpellBannerActive = false;
        SpellBannerTimer = 0;
        SpellBannerName = string.Empty;
        CombatEnabled = false;
        CombatDelay = 0;
        Invincible = true;
        Escaped = true;
        _escapeVx = 1.1;
        _escapeVy = -1.2;
        Phase = BossPhase.Escaping;
    }

    public void EndSpell()
    {
        CancelScreenBullets();

        BeginSpellBgFade();
        ClearSpellEffects();

        // 练习模式：结符 = 击破（见 <see cref="PracticeMode"/> 的注释）
        if (PracticeMode)
        {
            CurrentSpellIndex = 0;
            CurrentSpell = null;
            Resistance = 1.0;
            LastSpellActive = false;
            SpellBannerActive = false;
            SpellBannerTimer = 0;
            SpellBannerName = string.Empty;
            Phase = BossPhase.Defeated;
            Alive = false;
            return;
        }

        CurrentSpellIndex++;
        CurrentSpell = null;
        Resistance = 1.0;
        LastSpellActive = false;

        if (ReviveAfterSpellIndex is { } reviveAt && CurrentSpellIndex == reviveAt)
        {
            Phase = BossPhase.Reviving;
            ReviveTimer = ReviveDuration;
            Invincible = true;
            InvincibleTimer = ReviveDuration;
            return;
        }

        if (CurrentSpellIndex > 0 && CurrentSpellIndex < SpellCards.Count
            && SpellCards[CurrentSpellIndex - 1].DirectNext)
        {
            StartSpell(SpellCards[CurrentSpellIndex]);
            return;
        }

        if (CurrentSpellIndex >= SpellCards.Count)
        {
            if (LastSpell != null)
            {
                StartSpell(LastSpell);
            }
            else
            {
                Phase = BossPhase.Defeated;
                Alive = false;
            }
        }
        else
        {
            Phase = BossPhase.NonSpell;
            NonSpellTimer = 0;
            NonSpellDuration = 240;
            RingBeginNonSpell();
        }
    }

    // ---------------- 伤害 ----------------

    public virtual bool TakeDamage(double damage, DamageSource source = DamageSource.Main)
    {
        if (Entering || Invincible || !CombatEnabled || Phase == BossPhase.Reviving)
            return false;
        if (IsTimeSpellActive())
            return false;

        double applied = damage * Resistance;
        Hp -= applied;
        if (applied > 0 && Stage5Pattern is Stage5Spells.FrenzyState frenzy)
            frenzy.OnHit();
        if (ExtraPattern is ExtraSpells.BrawlState { Cycles: 0 } brawl)
            Hp = Math.Max(Hp, MaxHp * brawl.HpFloor);
        if (ExtraPattern is ExtraSpells.QuadState { Finished: false })
            Hp = Math.Max(Hp, MaxHp * .045);
        if (ExtraPattern is ExtraSpells.ManiaState mania)
            Hp = Math.Max(Hp, MaxHp * mania.NextHpFraction);

        // 血量钳制：保证符卡按序完整演出，不会在最后一张符之前被秒
        if (CurrentSpellIndex < SpellCards.Count)
        {
            double? threshold;
            if (Phase == BossPhase.Spell && CurrentSpell != null)
            {
                int next = CurrentSpellIndex + 1;
                if (CurrentSpell.EndHpThreshold is { } endThreshold)
                    threshold = endThreshold;
                else if (next < SpellCards.Count)
                    threshold = SpellCards[next].HpThreshold;
                else
                    threshold = LastSpell?.HpThreshold;
            }
            else
            {
                threshold = SpellCards[CurrentSpellIndex].HpThreshold;
            }

            if (threshold is { } th)
            {
                double floor = MaxHp * th;
                if (Hp <= floor)
                {
                    Hp = floor;
                    if (Phase == BossPhase.Spell && CurrentSpell != null)
                        EndSpell();
                    return false;
                }
            }
        }
        else if (LastSpell != null && !LastSpellActive)
        {
            if (LastSpell.HpThreshold is { } th)
            {
                double floor = MaxHp * th;
                if (Hp <= floor)
                {
                    Hp = floor;
                    return false;
                }
            }
        }

        if (Hp <= 0.0)
        {
            CancelScreenBullets();
            BeginSpellBgFade();
            Phase = BossPhase.Defeated;
            ClearSpellEffects();
            Alive = false;
            return true;
        }

        return false;
    }

    bool ICombatTarget.TakeDamage(double amount, DamageSource source) => TakeDamage(amount, source);

    // --- 命中 / 击破特效（源版 bullet_color；Boss 的立绘由画面层给） ---
    public Bullets.BulletColor FxColor => Color;

    // --- 自机 Bomb（符卡）视角 ---
    // 源版 `_attackable_enemies`：Boss 要「正在战斗」且不无敌、不在入场 / 复活阶段。

    double TouhouTransfered.Core.Player.ISpellTarget.X => X;

    double TouhouTransfered.Core.Player.ISpellTarget.Y => Y;

    double TouhouTransfered.Core.Player.ISpellTarget.Size => Size;

    bool TouhouTransfered.Core.Player.ISpellTarget.Attackable
        => Alive && CombatEnabled && !Invincible && !Entering
           && Phase is not (BossPhase.Entry or BossPhase.Reviving);

    bool TouhouTransfered.Core.Player.ISpellTarget.TakeDamage(double amount) => TakeDamage(amount);

    // ---------------- 判定 ----------------

    public Hitbox Hitbox => Hitbox.Circle(X, Y, Size * 0.6);

    /// <summary>Boss 的粗筛范围放宽到整个战斗区（贴图 Mask 可能远大于判定圆）。</summary>
    public double BroadHalfWidth => AreaWidth;
    public double BroadHalfHeight => AreaHeight;

    public bool CollidesWithBullet(double bx, double by, double br)
        => Mask != null ? Mask.OverlapCircle(bx, by, br, X, Y) : Hitbox.HitCircle(bx, by, br);

    // ---------------- 阶段血环（供 HUD 画环用）----------------

    public SpellCard? RingCard()
    {
        if (Phase == BossPhase.Spell && CurrentSpell != null)
            return CurrentSpell;
        if (CurrentSpellIndex < SpellCards.Count)
            return SpellCards[CurrentSpellIndex];
        return LastSpell;
    }

    public (double NsTo, double SpTo)? RingThresholds()
    {
        SpellCard? card = RingCard();
        if (card == null || card.HpThreshold is not { } hpTh)
            return (0.0, 0.0);

        if (ReferenceEquals(card, LastSpell))
            return (MaxHp * hpTh, 0.0);
        if (card.TimeSpell)
            return (MaxHp * hpTh, MaxHp * hpTh);

        int idx = -1;
        for (int i = 0; i < SpellCards.Count; i++)
        {
            if (ReferenceEquals(SpellCards[i], card))
            {
                idx = i;
                break;
            }
        }

        if (idx < 0)
            return null;

        double nsTo = MaxHp * hpTh;
        double spTo;
        if (card.EndHpThreshold is { } endTh)
            spTo = MaxHp * endTh;
        else if (idx + 1 < SpellCards.Count)
            spTo = MaxHp * (SpellCards[idx + 1].HpThreshold ?? 0.0);
        else if (LastSpell != null)
            spTo = MaxHp * (LastSpell.HpThreshold ?? 0.0);
        else
            spTo = 0.0;

        return (nsTo, spTo);
    }

    public void RingBeginNonSpell()
    {
        RingFrom = Hp;
        RingInNonSpell = true;
        RingNsBudget = null;
        RingSpBudget = null;
    }

    public void RingBeginSpellOnly()
    {
        RingFrom = Hp;
        RingInNonSpell = false;
        RingNsBudget = null;
        RingSpBudget = null;
    }

    /// <summary>血环绘制参数；null 表示当前不该画（未开战 / 战败 / 时符 / 没有符卡）。</summary>
    public BossRingState? RingState()
    {
        if (!(Alive && CombatEnabled))
            return null;
        if (Phase is not (BossPhase.NonSpell or BossPhase.Spell))
            return null;
        if (IsTimeSpellActive())
            return null;

        (double NsTo, double SpTo)? thresholds = RingThresholds();
        if (thresholds is not { } t)
            return null;

        double hp = Hp;
        if (RingFrom == null)
        {
            if (Phase == BossPhase.NonSpell)
                RingBeginNonSpell();
            else
                RingBeginSpellOnly();
        }

        if (RingNsBudget == null || RingSpBudget == null)
        {
            if (RingInNonSpell && Phase == BossPhase.NonSpell)
            {
                RingNsBudget = Math.Max(0.0, (RingFrom ?? hp) - t.NsTo);
                RingSpBudget = Math.Max(0.0, t.NsTo - t.SpTo);
            }
            else
            {
                RingCloseNonSpell(t.NsTo, t.SpTo);
            }
        }

        double nsBudget = RingNsBudget ?? 0.0;
        double spBudget = RingSpBudget ?? 0.0;
        double remainingNs;
        double remainingSp;
        if (RingInNonSpell)
        {
            remainingNs = Math.Min(nsBudget, Math.Max(0.0, hp - t.NsTo));
            remainingSp = spBudget;
        }
        else
        {
            remainingNs = 0.0;
            remainingSp = Math.Min(spBudget, Math.Max(0.0, hp - t.SpTo));
        }

        double share = RingSpellShare(nsBudget, spBudget);
        double nsSpan = (1.0 - share) * 360.0;
        double spSpan = share * 360.0;
        double consumed = 0.0;
        if (nsBudget > 0.0)
            consumed += nsSpan * (1.0 - remainingNs / nsBudget);
        else
            consumed += nsSpan;
        if (spBudget > 0.0)
            consumed += spSpan * (1.0 - remainingSp / spBudget);
        consumed = Math.Min(360.0, Math.Max(0.0, consumed));

        double ratio = MaxHp > 0 ? Math.Max(0.0, hp / MaxHp) : 0.0;
        BulletColor baseColor = ratio > 0.3 ? EnemyColors.Red
            : ratio > 0.15 ? new BulletColor(255, 255, 48)
            : BulletColor.White;
        var dark = new BulletColor(
            (byte)(baseColor.R * 0.62), (byte)(baseColor.G * 0.62), (byte)(baseColor.B * 0.62));

        double half = SpriteHalfExtent > 0 ? SpriteHalfExtent : Size * 1.6;
        double radius = Math.Min(92.0, Math.Max(34.0, half * 0.95 + 8.0));
        return new BossRingState(radius, 5.0, baseColor, dark, nsSpan, spSpan, consumed);
    }

    /// <summary>符卡段在环上占的角度比例（源版 `_ring_spell_share`）。</summary>
    public static double RingSpellShare(double nonSpellHp, double spellHp)
    {
        if (nonSpellHp <= 0.0)
            return 1.0;
        if (spellHp <= 0.0)
            return 0.0;
        const double ratioRef = 1.5;
        const double shareRef = 1.0 / 6.0;
        double weight = ratioRef * (1.0 - shareRef) / shareRef;
        double ratio = spellHp / nonSpellHp;
        double share = ratio / (ratio + weight);
        return Math.Min(1.0, Math.Max(0.03, share));
    }

    public void RingCloseNonSpell(double nsTo, double spTo)
    {
        RingInNonSpell = false;
        if (Hp > nsTo + RingEarlyEps)
        {
            // 非符提前结束（时间触发 / 血量被抬回）：本阶段按「只有符卡」显示
            RingNsBudget = 0.0;
            RingSpBudget = Math.Max(0.0, Hp - spTo);
        }
        else
        {
            double start = RingFrom ?? Hp;
            RingNsBudget = Math.Max(0.0, start - nsTo);
            RingSpBudget = Math.Max(0.0, nsTo - spTo);
        }
    }
}
