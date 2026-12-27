using Godot;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 左下角常显帧率，对齐源版 `engine/game.py::_draw_fps`：
///
///   主循环启动后**所有界面**都画（不是调试浮层的一部分），位置
///   `(8, 屏高 − 字高 − 5)`，字号 font_small（16），黑底 alpha 150、四周各留 5/2 px 边；
///   ≥55 绿、≥40 黄、否则红。
///
/// 和 DebugOverlay 一样画在窗口坐标系（不受 SubViewport 缩放影响），
/// 字号按呈现倍率放大，4K 下的视觉比例与 1x 一致。
/// </summary>
public partial class FpsOverlay : Control
{
    private const int FontSize = 16;
    private const float InsetX = 8f;
    private const float InsetBottom = 5f;

    private GameRoot? _root;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Name = "FpsOverlay";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public void Bind(GameRoot root)
    {
        _root = root;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_root == null || !_root.Machine.LoopStarted)
            return;

        PresentRect rect = _root.Presenter.Rect;
        float s = Mathf.Max(1f, (float)rect.Scale);
        Font font = FontService.Ui;

        int fps = Mathf.Max(0, Mathf.RoundToInt(Engine.GetFramesPerSecond()));
        Color color = fps >= 55 ? UiDraw.Green
            : fps >= 40 ? UiDraw.Yellow
            : new Color(1f, 0.188f, 0.188f);

        int px = Mathf.Max(1, Mathf.RoundToInt(FontSize * s));
        string text = $"FPS {fps}";
        Vector2 size = font.GetStringSize(text, HorizontalAlignment.Left, -1, px);
        float height = font.GetHeight(px);

        float x = rect.X + InsetX * s;
        float y = rect.Y + rect.Height - height - InsetBottom * s;

        DrawRect(new Rect2(x - 5f * s, y - 2f * s, size.X + 10f * s, height + 4f * s),
                 new Color(0f, 0f, 0f, 150f / 255f));
        DrawString(font, new Vector2(x, y + font.GetAscent(px)), text,
                   HorizontalAlignment.Left, -1, px, color);
    }
}
