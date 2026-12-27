using Godot;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Game.Bench;

/// <summary>基准场景的底：战斗区边框 + 暗底，方便肉眼确认子弹确实画在战斗区里。</summary>
public partial class BenchBackdrop : Control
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
        DrawRect(new Rect2(0, 0, Size.X, Size.Y), new Color(0.06f, 0.065f, 0.09f));
        DrawRect(new Rect2(DisplayOptions.BattleOffsetX, DisplayOptions.BattleOffsetY,
                          DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight),
                 new Color(0.10f, 0.11f, 0.15f));
        DrawRect(new Rect2(DisplayOptions.BattleOffsetX, DisplayOptions.BattleOffsetY,
                          DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight),
                 new Color(0.30f, 0.34f, 0.44f), false, 1f);
    }
}
