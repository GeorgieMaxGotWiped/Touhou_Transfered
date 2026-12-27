using TouhouTransfered.Core.Stage;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Rendering;
using System;
using System.IO;
using System.Text.Json;

namespace TouhouTransfered.Game.Battle;

/// <summary>
/// 一面在「战斗层」这一侧的装配单：时间轴（Core/Stage）+ 渲染用的背景层。
///
/// 时间轴与波次全部在 Core（<see cref="StageCatalog"/>），这里只补 Godot 侧才有的东西
/// ——四层竖向滚动背景的贴图与参数。这样整关的时间轴能在无渲染进程里跑对拍。
/// </summary>
public sealed class StagePlan
{
    public StageTimeline Timeline { get; init; } = StageCatalog.Stage1();

    public Layered2DBackground.LayerSpec[] Layers { get; init; } = Stage1Layers();

    /// <summary>
    /// 第二套背景（源版 SceneBlend2DBackground 的后半段）：用于二面龙巢和四面兵马俑大厅。
    /// </summary>
    public Layered2DBackground.LayerSpec[]? Layers2 { get; init; }

    /// <summary>背景压暗（0-255，源版 Stage.background_darkness）。画在背景之上、实体之下。</summary>
    public int BackgroundDarkness { get; init; }

    /// <summary>直接进入关底场景的练习和调试入口。</summary>
    public bool StartOnSecondBackground { get; private set; }

    public int Stage6TimeOffset { get; private init; }

    public string Name => Timeline.Name;
    public string Subtitle => Timeline.Subtitle;

    /// <summary>一面「蜘蛛的巢穴」。shiftFrames 是调试用的时间平移（见 StageCatalog）。</summary>
    public static StagePlan Stage1(int shiftFrames = 0) => new()
    {
        Timeline = StageCatalog.Stage1(shiftFrames),
    };

    /// <summary>二面「末地最底层」。使用真体素 3D The End → Dragon's Nest 背景。</summary>
    public static StagePlan Stage2(int shiftFrames = 0) => new()
    {
        Timeline = StageCatalog2.Stage2(shiftFrames),
        Layers = Stage2Layers(),
        Layers2 = null,
        BackgroundDarkness = 0,
    };

    public static StagePlan Stage3(int shiftFrames = 0) => new()
    {
        Timeline = StageCatalog3.Stage3(shiftFrames),
        Layers = new[]
        {
            new Layered2DBackground.LayerSpec("backgrounds/stage3/bg1_.png", 11f, 2f, 0.07f, 0f, 255),
            new Layered2DBackground.LayerSpec("backgrounds/stage3/bg2_.png", 29f, 4f, 0.10f, 1.8f, 255),
            new Layered2DBackground.LayerSpec("backgrounds/stage3/bg3_.png", 54f, 6f, 0.12f, 3.4f, 255),
            new Layered2DBackground.LayerSpec("backgrounds/stage3/bg4_.png", 16f, 3f, 0.08f, 5.1f, 190),
        },
        BackgroundDarkness = 0,
    };

    public static StagePlan Stage4(int shiftFrames = 0) => new()
    {
        Timeline = StageCatalog4.Stage4(shiftFrames),
        Layers = Stage4Layers("stage4_crypt.png", backdropSpeed: -26f, foregroundSpeed: -49f),
        Layers2 = null,
        BackgroundDarkness = 0,
    };

    private static Layered2DBackground.LayerSpec[] Stage4Layers(
        string backdrop, float backdropSpeed, float foregroundSpeed) =>
    [
        new($"_generated/backgrounds/{backdrop}", backdropSpeed, 0f, 0f, 0f, 255, MirrorHorizontalWrap: true),
        new("_generated/backgrounds/stage4_foreground.png", foregroundSpeed, 0f, 0f, 0f, 255),
    ];

    public static StagePlan Stage5() => new()
    {
        Timeline = StageCatalog5.Stage5(),
        Layers =
        [
            new("_generated/backgrounds/stage5_wither_hall.png", -16f, 0f, 0f, 0f, 255,
                MirrorHorizontalWrap: true),
        ],
        BackgroundDarkness = 0,
    };

    public static StagePlan Stage6(int shiftFrames = 0) => new()
    {
        Timeline = StageCatalog6.Stage6(shiftFrames),
        Stage6TimeOffset = shiftFrames,
        BackgroundDarkness = 0,
    };

    public static bool Available(int stageNum) => stageNum is >= 1 and <= 6;

    internal static StagePlan DebugRange() => new()
    {
        Timeline = new StageTimeline { Name = "测试战斗区", StageNum = 0 },
    };

    public static StagePlan Extra() => new()
    {
        Timeline = StageCatalogEx.Extra(),
        BackgroundDarkness = 38,
    };

    /// <summary>按面号取装配单；未移植的面回落到一面（调用方应先查 Available）。</summary>
    public static StagePlan ForStage(int stageNum, int shiftFrames = 0)
    {
        StagePlan plan = BuiltIn(stageNum, shiftFrames);
        if (!StageWavePlan.Supports(stageNum))
            return plan;

        const string waves = "stage_waves.json";
        const string legacyWaves = "data/stage4_waves.json";
        try
        {
            if (AssetLibrary.Exists(waves))
                StageWavePlan.Read(File.ReadAllText(AssetLibrary.Path(waves)), stageNum)?.Apply(plan.Timeline, shiftFrames);
            else if (stageNum == 4 && AssetLibrary.Exists(legacyWaves))
                StageWavePlan.Read(File.ReadAllText(AssetLibrary.Path(legacyWaves)), stageNum, legacy: true)?.Apply(plan.Timeline, shiftFrames);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                                   FormatException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException)
        {
            Godot.GD.PushWarning($"[Stage {stageNum}] 波次表读取失败，使用默认波次。{ex.Message}");
        }
        return plan;
    }

    private static StagePlan BuiltIn(int stageNum, int shiftFrames = 0) => stageNum switch
    {
        2 => Stage2(shiftFrames),
        3 => Stage3(shiftFrames),
        4 => Stage4(shiftFrames),
        5 => Stage5(),
        6 => Stage6(shiftFrames),
        StageCatalogEx.Number => Extra(),
        _ => Stage1(shiftFrames),
    };

    /// <summary>符卡练习：按练习上下文选用对应面的时间轴与背景。</summary>
    public static StagePlan ForPractice(Core.Session.PracticeInfo info)
    {
        StagePlan plan = BuiltIn(info.StageNum);
        StageTimeline timeline = plan.Timeline;
        StageCatalog.ConfigurePractice(timeline, info);
        plan.StartOnSecondBackground = info.StageNum is 1 or 2 or 3 or 4 or 6
            ? !info.MidBoss
            : plan.Layers2 != null && (info.StageNum != 4 || !info.MidBoss);
        return plan;
    }

    /// <summary>调试用：只有关底 Boss 的一面（直接验证三张符卡）。</summary>
    public static StagePlan BossOnly() => new()
    {
        Timeline = StageCatalog.BossOnly(),
        StartOnSecondBackground = true,
    };

    /// <summary>调试用：指定面的「只有关底 Boss」装配单。</summary>
    public static StagePlan BossOnly(int stageNum)
    {
        if (stageNum == StageCatalogEx.Number)
        {
            StagePlan extra = Extra();
            extra.Timeline.FirstEncounter = 1;
            return extra;
        }
        if (stageNum == 1 || !Available(stageNum))
            return BossOnly();
        StagePlan plan = BuiltIn(stageNum);
        StageTimeline timeline = plan.Timeline;
        if (timeline.BossRush.Length > 0)
            timeline.FirstEncounter = Array.FindIndex(timeline.BossRush, encounter => encounter.Name == "Maxor");
        timeline.MidBossTime = 0;
        timeline.WaitForIntroClear = false;
        timeline.BuildIntroWaves = _ => { };
        timeline.CreateMidBoss = null;
        timeline.BuildPostWaves = (_, _) => System.Array.Empty<Core.Enemy.EnemyWave>();
        plan.StartOnSecondBackground = stageNum is 2 or 3 or 4 or 6 || plan.Layers2 != null;
        return plan;
    }

    /// <summary>
    /// 一面的四层竖向滚动背景（C1 已与源版对拍：14/34/66/22 px/s，
    /// 摆幅 2/4/6/3，第四层 alpha 84）。
    /// </summary>
    public static Layered2DBackground.LayerSpec[] Stage1Layers() => new[]
    {
        new Layered2DBackground.LayerSpec("backgrounds/stage1/bg1.png", 14f, 2f, 0.08f, 0f, 255),
        new Layered2DBackground.LayerSpec("backgrounds/stage1/bg2.png", 34f, 4f, 0.11f, 1.4f, 255),
        new Layered2DBackground.LayerSpec("backgrounds/stage1/bg3.png", 66f, 6f, 0.13f, 3.0f, 255),
        new Layered2DBackground.LayerSpec("backgrounds/stage1/bg4.png", 22f, 3f, 0.07f, 4.6f, 84),
    };

    /// <summary>
    /// 二面的两层视差（源版 route_background：bg1_ 速度 −12 / bg3_ 速度 −42、alpha 220）。
    /// </summary>
    public static Layered2DBackground.LayerSpec[] Stage2Layers() => new[]
    {
        new Layered2DBackground.LayerSpec("backgrounds/stage2/bg1_.png", -12f, 2f, 0.07f, 0f, 255),
        new Layered2DBackground.LayerSpec("backgrounds/stage2/bg3_.png", -42f, 4f, 0.11f, 2.2f, 220),
    };

    /// <summary>
    /// 二面的「龙巢」（源版 nest_background）：单层 bg2_，速度 −2 / 摆幅 1.5 / 0.05。
    /// 战前对话时与道中背景交叉淡入 1.8s，之后一直停在龙巢。
    /// </summary>
    public static Layered2DBackground.LayerSpec[] Stage2NestLayers() => new[]
    {
        new Layered2DBackground.LayerSpec("backgrounds/stage2/bg2_.png", -2f, 1.5f, 0.05f, 0f, 255),
    };
}
