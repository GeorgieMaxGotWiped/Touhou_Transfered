using System;

namespace TouhouTransfered.Core.Display;

/// <summary>
/// 显示相关的常量表，逐条对齐源项目 src/engine/settings.py。
/// 这些数字是全项目的坐标基准（战斗区 576×670、面板 334），迁移期间不得改动。
/// </summary>
public static class DisplayOptions
{
    /// <summary>逻辑分辨率（所有绘制代码与素材尺寸都按它写死）。</summary>
    public const int LogicalWidth = 960;
    public const int LogicalHeight = 720;

    /// <summary>目标帧率：源版 clock.tick_busy_loop(FPS)，逻辑按帧步进。</summary>
    public const int Fps = 60;

    /// <summary>RESOLUTIONS：输出分辨率为逻辑尺寸的整数倍（1x~4x）。</summary>
    public static readonly (int Width, int Height)[] Resolutions =
    {
        (960, 720),
        (1920, 1440),
        (2880, 2160),
        (3840, 2880),
    };

    public static readonly string[] ResolutionLabels = { "1x", "2x", "3x", "4x" };

    /// <summary>RENDER_SCALES：分辨率无关图层（伪 3D 地面）的原生绘制倍率。</summary>
    public static readonly int[] RenderScales = { 1, 2, 3 };
    public static readonly string[] RenderScaleLabels = { "1x", "2x", "3x" };

    /// <summary>战斗区：距窗口左边 50px，576×670，垂直居中。</summary>
    public const int BattleOffsetX = 50;
    public const int BattleAreaWidth = 576;
    public const int BattleAreaHeight = 670;
    public const int BattleOffsetY = (LogicalHeight - BattleAreaHeight) / 2; // 25

    /// <summary>右侧信息面板。</summary>
    public const int PanelLeft = BattleOffsetX + BattleAreaWidth;           // 626
    public const int PanelWidth = LogicalWidth - PanelLeft;                 // 334

    /// <summary>界面切换过渡（真实时间，不受 game_speed 影响）。</summary>
    public const double ScreenFadeOut = 0.10;
    public const double ScreenFadeIn = 0.16;

    public const string GameTitle = "东方天空街 ~ Touhou Sky Street";

    public static string ScaleModeLabel(string mode) => mode switch
    {
        "integer" => "整数倍",
        "fill" => "填充",
        _ => mode,
    };

    public static double Clamp01(double v) => Math.Clamp(v, 0.0, 1.0);
}
