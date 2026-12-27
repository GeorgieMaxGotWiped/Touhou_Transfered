using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

/// <summary>
/// 符卡弹幕函数，对齐源版 `pattern_func(boss, bullet_manager, timer, dt, player_x, player_y)`。
/// `timer` 是符卡自己的帧计数（受定格影响，见 <see cref="SpellCard.Update"/>）。
/// </summary>
public delegate void SpellPattern(BossEntity boss, BulletManager manager, int timer,
                                   double dt, double playerX, double playerY);

/// <summary>
/// 一张符卡（一个攻击阶段），对齐源版 `entities/boss.py:SpellCard`。
///
/// 三个字段容易搞混：
///   • `HpThreshold` —— 进入这张符卡的血量比例（从非符打到这里就开符）
///   • `EndHpThreshold` —— 结符的血量比例（不填就用下一张符的阈值）
///   • `AutoBreakFrames` —— 超时击破帧数；时符拿它当「存活时长」
/// </summary>
public sealed class SpellCard
{
    public SpellCard(string name, SpellPattern pattern, double? hpThreshold = null,
                     double? endHpThreshold = null, string? bgStyle = null,
                     bool directNext = false, bool timeSpell = false,
                     int? autoBreakFrames = null)
    {
        Name = name;
        Pattern = pattern;
        HpThreshold = hpThreshold;
        EndHpThreshold = endHpThreshold;
        BgStyle = bgStyle;
        DirectNext = directNext;
        TimeSpell = timeSpell;
        AutoBreakFrames = autoBreakFrames;
    }

    public string Name { get; }
    public SpellPattern Pattern { get; }
    public double? HpThreshold { get; }
    public double? EndHpThreshold { get; }
    public string? BgStyle { get; }

    /// <summary>True 时结符后不插非符，直接开下一张。</summary>
    public bool DirectNext { get; }

    /// <summary>时符：没有 Boss 血量，玩家攻击不会提前结束。</summary>
    public bool TimeSpell { get; }

    public int? AutoBreakFrames { get; }

    public int Timer;
    public bool Active;
    public bool Completed;

    public void Start()
    {
        Active = true;
        Timer = 0;
        Completed = false;
    }

    public void Update(BossEntity boss, BulletManager manager, double dt,
                       double playerX, double playerY)
    {
        if (!Active)
            return;

        // 演出定格时，时符表停走，弹幕函数照常推进
        if (boss.SpellTimerHold > 0)
            boss.SpellTimerHold--;
        else
            Timer++;

        Pattern(boss, manager, Timer, dt, playerX, playerY);

        if (ReferenceEquals(boss.CurrentSpell, this)
            && AutoBreakFrames is { } limit
            && Timer >= limit)
        {
            boss.AutoBreakSpell();
        }
    }

    public void Reset()
    {
        Active = false;
        Timer = 0;
        Completed = false;
    }
}
