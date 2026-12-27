using Godot;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Game.Debug;

/// <summary>
/// 第二层状态的画面（画在 960×720 视口里）。
/// 与 DebugOverlay 对比着看：这里在视口内，3 倍放大后会明显发软，
/// 左上角窗口层的调试信息却依然锐利——这正是 M1 高分辨率图层要解决的问题。
/// </summary>
public partial class PanelCanvas : Control
{
    public override void _Ready()
    {
        Position = Vector2.Zero;
        Size = new Vector2(DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight);
        MouseFilter = MouseFilterEnum.Ignore;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(0, 0, Size.X, Size.Y), new Color(0f, 0f, 0f, 0.72f));
        DrawRect(new Rect2(180, 210, 600, 260), new Color(0.10f, 0.11f, 0.16f, 0.96f));
        DrawRect(new Rect2(180, 210, 600, 260), new Color(0.55f, 0.58f, 0.70f), false, 2f);

        var font = FontService.Ui;
        DrawString(font, new Vector2(220, 270), "第二层状态（PanelState）", HorizontalAlignment.Left, -1, 26,
                   new Color(0.95f, 0.86f, 0.55f));
        DrawString(font, new Vector2(220, 320), "压入时走了 0.10s 压黑 + 0.16s 揭开，", HorizontalAlignment.Left, -1, 16,
                   new Color(0.82f, 0.85f, 0.92f));
        DrawString(font, new Vector2(220, 348), "Esc 返回上一层，会把 DebugState 唤醒（Resume）。", HorizontalAlignment.Left, -1, 16,
                   new Color(0.82f, 0.85f, 0.92f));
        DrawString(font, new Vector2(220, 396), "这层文字在 960×720 视口里，放大后偏软；", HorizontalAlignment.Left, -1, 16,
                   new Color(0.62f, 0.66f, 0.76f));
        DrawString(font, new Vector2(220, 424), "左上角的调试信息在窗口层，所以清晰。", HorizontalAlignment.Left, -1, 16,
                   new Color(0.62f, 0.66f, 0.76f));
    }
}
