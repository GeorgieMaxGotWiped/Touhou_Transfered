using Godot;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 关卡战斗之外的全局提示条，使用 `GameRoot.NoticeText`（源版 `game.notice`）。
///
/// 位置：底部居中、`屏高 − 88`（避开左下角的 FPS 与版本号行），字号 16、黄字，黑底 alpha 170、
/// 四周留 8/4 px。
/// </summary>
public partial class NoticeOverlay : Control
{
    private const int FontSize = 16;
    private const float BottomY = DisplayOptions.LogicalHeight - 88f;

    private GameRoot? _root;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Name = "NoticeOverlay";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public void Bind(GameRoot root) => _root = root;

    public override void _Draw()
    {
        if (_root == null || _root.NoticeText.Length == 0 || _root.Machine.Current is Battle.StageState)
            return;

        PresentRect rect = _root.Presenter.Rect;
        float s = Mathf.Max(1f, (float)rect.Scale);
        string text = _root.NoticeText;

        float width = UiDraw.Measure(text, FontSize, s);
        const float centerX = DisplayOptions.LogicalWidth / 2f;
        float x = centerX - width / 2f;

        UiDraw.FillRect(this, rect, x - 8, BottomY - 4, width + 16, FontSize + 8,
                        new Color(0f, 0f, 0f, 170f / 255f));
        UiDraw.Text(this, rect, text, x, BottomY, FontSize, UiDraw.Yellow);
    }
}
