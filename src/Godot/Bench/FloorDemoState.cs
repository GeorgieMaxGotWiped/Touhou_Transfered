using Godot;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Rendering;

namespace TouhouTransfered.Game.Bench;

/// <summary>
/// 伪 3D 背景对拍场景：固定 scroll 渲染战斗区，配合 tools/reference_floor.py
/// 生成的参考图做像素 diff（命令行：--demo-floor &lt;scroll&gt;）。
/// </summary>
public sealed class FloorDemoState : IGameState
{
    private readonly GameRoot _root;
    private readonly double _scroll;
    private Pseudo3DBackground? _background;

    public FloorDemoState(GameRoot root, double scroll)
    {
        _root = root;
        _scroll = scroll;
    }

    public void Enter()
    {
        _background = new Pseudo3DBackground();
        _root.Presenter.Viewport.AddChild(_background);
        _background.Setup("backgrounds/stage1/floor.png", "backgrounds/stage1/wall2.png",
                          new Color(8 / 255f, 8 / 255f, 24 / 255f),
                          DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight,
                          "_generated/tiles/stage1_floor.png", "_generated/tiles/stage1_wall.png");
        _background.SetScroll(_scroll);
        _root.ExtraStatus = new[]
        {
            $"伪 3D 背景对拍：stage1 floor/wall2  scroll={_background.Scroll:0}",
            "参考图 tools/reference_floor.py <out.png> <scroll>",
        };
    }

    public void Exit()
    {
        _background?.QueueFree();
        _background = null;
    }

    public void Pause() { }
    public void Resume() { }

    public void Update(double dt) { }
}
