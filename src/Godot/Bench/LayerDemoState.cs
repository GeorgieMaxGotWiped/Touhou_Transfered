using Godot;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Rendering;

namespace TouhouTransfered.Game.Bench;

/// <summary>
/// 多层滚动背景对拍场景：把时间摆到固定时刻渲染一面背景，
/// 配合 tools/reference_layered.py 的参考图做像素 diff（--demo-layer &lt;秒&gt;）。
/// </summary>
public sealed class LayerDemoState : IGameState
{
    private readonly GameRoot _root;
    private readonly double _elapsed;
    private Layered2DBackground? _background;

    public LayerDemoState(GameRoot root, double elapsed)
    {
        _root = root;
        _elapsed = elapsed;
    }

    public void Enter()
    {
        _background = new Layered2DBackground { Name = "LayeredBg" };
        _root.Presenter.Viewport.AddChild(_background);
        _background.Position = new Vector2(DisplayOptions.BattleOffsetX, DisplayOptions.BattleOffsetY);
        _background.Setup(new[]
        {
            new Layered2DBackground.LayerSpec("backgrounds/stage1/bg1.png", 14f, 2f, 0.08f, 0f, 255),
            new Layered2DBackground.LayerSpec("backgrounds/stage1/bg2.png", 34f, 4f, 0.11f, 1.4f, 255),
            new Layered2DBackground.LayerSpec("backgrounds/stage1/bg3.png", 66f, 6f, 0.13f, 3.0f, 255),
            new Layered2DBackground.LayerSpec("backgrounds/stage1/bg4.png", 22f, 3f, 0.07f, 4.6f, 84),
        }, DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight);

        _background.SetTime(_elapsed);

        _root.ExtraStatus = new[]
        {
            $"分层背景对拍：stage1 四层  elapsed={_elapsed:0.##}s",
            "参考图 tools/reference_layered.py <out.png> <elapsed>",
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
