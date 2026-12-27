using Godot;
using System;
using System.Globalization;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Game.Debug;

/// <summary>
/// 调试信息层（画在**窗口坐标系**，原生分辨率）。
///
/// 它故意不放在 960×720 视口里：一是文字不会被放大糊掉，二是这正好验证了
/// 源版 hires.py 的架构——「1x 画面整体放大 + 文字/立绘按窗口分辨率原生绘制」。
/// </summary>
public partial class DebugOverlay : Control
{
    private GameRoot? _root;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        QueueRedraw();
    }

    public void Bind(GameRoot root)
    {
        _root = root;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_root == null)
            return;

        var cfg = _root.Config;
        PresentRect rect = _root.Presenter.Rect;
        Vector2I window = DisplayServer.WindowGetSize();
        var font = FontService.Ui;

        // 调试层在窗口坐标系里画，但所有尺寸都按呈现倍数放大，
        // 这样 4K 下看起来的比例和 1x 时一致（等价于源版「1x 画布整体放大」的观感）。
        float s = (float)Math.Max(1.0, rect.Scale);
        float x = rect.X + 14 * s;
        float y = rect.Y + 14 * s;
        float panelWidth = 470 * s;
        float lineHeight = 20 * s;

        string[] lines =
        {
            $"逻辑画面 {DisplayOptions.LogicalWidth}×{DisplayOptions.LogicalHeight}    窗口 {window.X}×{window.Y}",
            $"画面 {rect.Width}×{rect.Height}（{rect.Scale.ToString("0.00", CultureInfo.InvariantCulture)}×，{DisplayOptions.ScaleModeLabel(cfg.ScaleMode)}）    偏移 ({rect.X}, {rect.Y})",
            $"分辨率 {DisplayOptions.ResolutionLabels[cfg.ResolutionIndex]}    地面渲染倍率 {DisplayOptions.RenderScaleLabels[cfg.RenderScaleIndex]}    全屏 {(cfg.Fullscreen ? "开" : "关")}",
            $"FPS {Engine.GetFramesPerSecond()}    流速 {_root.Speed.Speed.ToString("0.00", CultureInfo.InvariantCulture)}x    本帧逻辑步 {_root.Speed.LastSteps}",
            $"状态 {_root.Machine.Current?.GetType().Name ?? "（空）"}    过渡 {(_root.Machine.Transition != null ? _root.Machine.Transition.Cover.ToString("0.00", CultureInfo.InvariantCulture) : "—")}",
        };

        string[] extra = _root.ExtraStatus ?? Array.Empty<string>();

        float panelHeight = (34 + (lines.Length + extra.Length) * 20 + 10) * s;
        DrawRect(new Rect2(x - 8 * s, y - 8 * s, panelWidth, panelHeight), new Color(0.05f, 0.06f, 0.09f, 0.82f));
        DrawRect(new Rect2(x - 8 * s, y - 8 * s, panelWidth, panelHeight), new Color(0.35f, 0.38f, 0.48f, 0.9f), false, s);

        DrawString(font, new Vector2(x, y + 14 * s), "东方天空街 ~ Touhou Sky Street  [M0]", HorizontalAlignment.Left, -1, (int)MathF.Round(17 * s),
                   new Color(0.95f, 0.86f, 0.55f));

        float ly = y + 40 * s;
        foreach (string line in lines)
        {
            DrawString(font, new Vector2(x, ly), line, HorizontalAlignment.Left, -1, (int)MathF.Round(13 * s),
                       new Color(0.80f, 0.83f, 0.90f));
            ly += lineHeight;
        }

        foreach (string line in extra)
        {
            DrawString(font, new Vector2(x, ly), line, HorizontalAlignment.Left, -1, (int)MathF.Round(13 * s),
                       new Color(0.68f, 0.93f, 0.78f));
            ly += lineHeight;
        }

        // 底部操作提示
        float hintY = rect.Y + rect.Height - 14 * s;
        DrawRect(new Rect2(rect.X, hintY - 22 * s, rect.Width, 22 * s), new Color(0f, 0f, 0f, 0.55f));
        DrawString(font, new Vector2(rect.X + 14 * s, hintY - 5 * s),
                   "F11 全屏    F8/F9 减速/加速    F10 恢复 1x    F1 叠一层状态    Esc 返回",
                   HorizontalAlignment.Left, -1, (int)MathF.Round(13 * s), new Color(0.62f, 0.66f, 0.76f));

        // 流速提示（源版 1.5s 后消失）
        if (_root.NoticeText.Length > 0)
        {
            DrawString(font, new Vector2(rect.X + rect.Width - 200 * s, rect.Y + 34 * s), _root.NoticeText,
                       HorizontalAlignment.Left, -1, (int)MathF.Round(16 * s), new Color(1.0f, 0.92f, 0.62f));
        }
    }
}
