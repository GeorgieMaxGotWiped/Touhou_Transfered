using System;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Enemy;

namespace TouhouTransfered.Core.Stage;

public sealed record BossEncounter(
    string Name, Func<BossEntity> CreateBoss, string Sprite, double SpriteHeight,
    string PreDialogue, string? PostDialogue, bool MidBoss, bool OpenWithSpell,
    Items.PickupKind[] BonusDrops);

/// <summary>
/// 一面的编排数据，对齐源版 src/stages/stage1.py 的 Stage 子类：
/// 道中波次（帧时间轴）、道中 Boss 出场时刻、击破后追加的后段波次、关底 Boss。
///
/// 这里只放**数据与工厂**，阶段推进由 <see cref="StageDirector"/> 负责，
/// 这样整关的时间轴可以在无渲染的进程里跑，后面做整关对拍时直接复用。
/// </summary>
public sealed class StageTimeline
{
    public string Name = "Stage 1";
    public string Subtitle = string.Empty;

    /// <summary>面号（源版 `stage.stage_num`）：Ancient 前缀与掉落表 key 都按它取。</summary>
    public int StageNum = 1;

    /// <summary>曲名（源版 music_name / boss_music_name，HUD 用）。</summary>
    public string MusicName = string.Empty;
    public string BossMusicName = string.Empty;

    /// <summary>道中曲（源版 STAGE1_MUSIC）。</summary>
    public string Bgm = "sounds/musics/1_1.wav";
    public string? BgmLoop;

    /// <summary>Boss 战开场曲 / 循环曲（源版 STAGE1_BOSS_MUSIC_START / LOOP）。</summary>
    public string BossBgmStart = "sounds/musics/1_2_start.wav";
    public string BossBgmLoop = "sounds/musics/1_2_loop.wav";

    /// <summary>道中 Boss 出场时间（秒，源版 MID_BOSS_APPEAR_TIME = 47s）。</summary>
    public double MidBossTime = 47.0;

    /// <summary>后段小怪清空后最早可进对话/关底的时间（源版 DIALOGUE_TIME = 82s）。</summary>
    public int PostWavesMinFrame = 82 * 60;

    public int PostMidBossMinDuration;

    /// <summary>达到出场帧后，仍等所有道中波次结束再出 Boss。</summary>
    public bool WaitForIntroClear;

    /// <summary>Boss 出场时是否瞬间清掉残留小怪；false 则通知在场小怪平滑撤离并取消未刷波次。</summary>
    public bool DismissEnemiesOnBossSpawn = true;

    /// <summary>为 true 时在道中 Boss 战后对话结束（首次进入 PostMidBoss）后再锚定后段波次起算帧。</summary>
    public bool AnchorPostWavesAfterDialogue;

    /// <summary>为 true 时跳过道中 Boss 的战前/战后对话框，实现东方原作式无缝空降开战。</summary>
    public bool SkipMidBossDialogue;

    /// <summary>挂道中波次（帧时间由实现方决定）。</summary>
    public Action<EnemyManager> BuildIntroWaves = _ => { };

    /// <summary>道中 Boss 击破后追加后段波次，返回新加的波次（用于判断清空）。</summary>
    public Func<EnemyManager, int, EnemyWave[]> BuildPostWaves = (_, _) => Array.Empty<EnemyWave>();

    public Func<BossEntity>? CreateMidBoss;

    /// <summary>
    /// 道中 Boss 的奖励掉落（源版 `mid_boss.bonus_drops`）。
    /// 一面是 `["overflux_power_orb"]`（stage1.py 第 569 行）。
    /// </summary>
    public Items.PickupKind[] BonusDrops = System.Array.Empty<Items.PickupKind>();
    public Func<BossEntity>? CreateBoss;
    public BossEncounter[] BossRush = [];
    public int FirstEncounter;

    public string MidBossSprite = "sprites/bosses/new/Arachne.png";
    public string BossSprite = "sprites/bosses/new/Arachne.png";

    /// <summary>源版 size(22) * 2 * sprite_scale(2.2)。</summary>
    public double MidBossSpriteHeight = 22.0 * 2.0 * 2.2;
    public double BossSpriteHeight = 22.0 * 2.0 * 2.2;

    public int MidBossFrame => (int)Math.Round(MidBossTime * 60.0);
}
