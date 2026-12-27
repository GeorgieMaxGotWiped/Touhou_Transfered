using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Enemy;

namespace TouhouTransfered.Core.Stage;

/// <summary>关卡阶段，对齐源版 stage1.py 的 phase 字符串。</summary>
public enum StagePhase
{
    Intro,
    MidBoss,
    PostMidBoss,
    Dialogue,
    Boss,
    Cleared,
}

/// <summary>阶段机每帧给出的「要战斗层做点什么」的信号。</summary>
public enum StageSignal
{
    None,
    MidBossSpawn,
    MidBossDefeated,
    BossSpawn,
    Cleared,
}

/// <summary>
/// 关卡阶段机，逐条对齐源版 stage1.py 的 Stage.update：
///
///   intro       ── timer &gt;= 47s ──→ 出关道中 Boss
///   mid_boss    ── 道中 Boss 被击破 ──→ 记录击破帧 + 追加后段波次
///   post_midboss── timer &gt;= 82s 且后段波次全部清空 ──→ 关底（或直接通关）
///   boss        ── Boss 被击破 ──→ cleared
///
/// 计时用**帧**（源版 self.timer 每帧 +1，与游戏速度无关）。
/// 对话阶段（dialogue）留给 C6-3；目前 post_midboss 之后直接进 Boss / Cleared。
/// </summary>
public sealed class StageDirector
{
    private readonly StageTimeline _timeline;
    private readonly List<EnemyWave> _postWaves = new();
    private bool _postWavesAdded;

    public StagePhase Phase { get; private set; } = StagePhase.Intro;

    /// <summary>关卡帧（源版 self.timer）。</summary>
    public int Frame { get; private set; }

    /// <summary>道中 Boss 被击破的帧（后段波次的相对基准）。</summary>
    public int? MidBossDefeatedAt { get; private set; }

    public bool MidBossRequested { get; private set; }
    public bool BossRequested { get; private set; }
    public int EncounterIndex { get; private set; } = -1;

    public StageDirector(StageTimeline timeline, int startFrame = 0)
    {
        _timeline = timeline;
        Frame = Math.Max(0, startFrame);
    }

    public StageTimeline Timeline => _timeline;

    public int MidBossFrame => _timeline.MidBossFrame;
    public int PostWavesMinFrame => _timeline.PostMidBossMinDuration > 0
        ? Math.Max(_timeline.PostWavesMinFrame, (MidBossDefeatedAt ?? 0) + _timeline.PostMidBossMinDuration)
        : _timeline.PostWavesMinFrame;

    public IReadOnlyList<EnemyWave> PostWaves => _postWaves;

    /// <summary>开场：把道中波次挂到管理器上（源版 setup_waves）。</summary>
    public void Start(EnemyManager enemies)
    {
        _timeline.BuildIntroWaves(enemies);
    }

    /// <summary>
    /// 推进一帧。必须在敌人 / Boss 都更新完之后调用（源版也是这个顺序），
    /// 返回本帧需要战斗层执行的信号。
    /// </summary>
    public StageSignal Tick(EnemyManager enemies, bool midBossAlive, bool bossAlive,
                            bool midBossDialogue = false)
    {
        Frame++;
        if (midBossDialogue)
        {
            enemies.StageTime = Frame;
            return StageSignal.None;
        }

        switch (Phase)
        {
            case StagePhase.Intro:
                if (Frame >= MidBossFrame && (!_timeline.WaitForIntroClear || enemies.IsCleared()))
                {
                    if (_timeline.BossRush.Length > 0)
                    {
                        EncounterIndex = _timeline.FirstEncounter;
                        BossRequested = true;
                        Phase = StagePhase.Boss;
                        return StageSignal.BossSpawn;
                    }

                    if (_timeline.CreateMidBoss != null)
                    {
                        MidBossRequested = true;
                        Phase = StagePhase.MidBoss;
                        return StageSignal.MidBossSpawn;
                    }

                    // 没配道中 Boss 的一面（或用 --stage-boss 调试时）：直接进关底
                    if (_timeline.CreateBoss != null)
                    {
                        BossRequested = true;
                        Phase = StagePhase.Boss;
                        return StageSignal.BossSpawn;
                    }

                    Phase = StagePhase.Cleared;
                    return StageSignal.Cleared;
                }

                break;

            case StagePhase.MidBoss:
                if (MidBossRequested && !midBossAlive)
                {
                    MidBossDefeatedAt = Frame;
                    Phase = StagePhase.PostMidBoss;
                    return StageSignal.MidBossDefeated;
                }

                break;

            case StagePhase.PostMidBoss:
                // 源版：第一次进这个阶段时追加后段波次（相对击破帧）
                if (!_postWavesAdded)
                {
                    _postWavesAdded = true;
                    if (_timeline.AnchorPostWavesAfterDialogue)
                        MidBossDefeatedAt = Frame;
                    _postWaves.AddRange(_timeline.BuildPostWaves(enemies, MidBossDefeatedAt ?? Frame));
                }

                if (Frame >= PostWavesMinFrame && PostWavesCleared())
                {
                    if (_timeline.CreateBoss != null)
                    {
                        BossRequested = true;
                        Phase = StagePhase.Boss;
                        return StageSignal.BossSpawn;
                    }

                    Phase = StagePhase.Cleared;
                    return StageSignal.Cleared;
                }

                break;

            case StagePhase.Boss:
                if (BossRequested && !bossAlive)
                {
                    if (EncounterIndex >= 0 && EncounterIndex + 1 < _timeline.BossRush.Length)
                    {
                        EncounterIndex++;
                        return StageSignal.BossSpawn;
                    }

                    Phase = StagePhase.Cleared;
                    return StageSignal.Cleared;
                }

                break;
        }

        return StageSignal.None;
    }

    /// <summary>源版 `all(w.all_dead for w in post_waves)`：后段波次存在且全部清空。</summary>
    public bool PostWavesCleared()
    {
        if (_postWaves.Count == 0)
            return false;

        foreach (EnemyWave wave in _postWaves)
        {
            if (!wave.AllDead)
                return false;
        }

        return true;
    }
}
