using Godot;
using TouhouTransfered.Core.State;

namespace TouhouTransfered.Game.Debug;

/// <summary>M0 的启动界面：只负责把引擎自检信息摆出来，并演示状态栈。</summary>
public sealed class DebugState : IGameState
{
    private readonly GameRoot _root;

    public DebugState(GameRoot root) => _root = root;

    public void Enter() => GD.Print("[State] DebugState.Enter");
    public void Exit() => GD.Print("[State] DebugState.Exit");
    public void Pause() => GD.Print("[State] DebugState.Pause");
    public void Resume() => GD.Print("[State] DebugState.Resume");

    public void Update(double dt)
    {
        if (_root.Input.IsJustPressed(Key.F1))
            _root.PushPanelState();
    }
}

/// <summary>
/// 演示用第二层状态：压入时走黑场过渡，证明状态栈 + 过渡 + 输入吞噬三件事都通了。
/// </summary>
public sealed class PanelState : IGameState
{
    private readonly GameRoot _root;
    private PanelCanvas? _ui;

    public PanelState(GameRoot root) => _root = root;

    public void Enter()
    {
        GD.Print("[State] PanelState.Enter");
        _ui = new PanelCanvas();
        _root.Presenter.Viewport.AddChild(_ui);
    }

    public void Exit()
    {
        GD.Print("[State] PanelState.Exit");
        _ui?.QueueFree();
        _ui = null;
    }

    public void Pause() { }
    public void Resume() { }

    public void Update(double dt)
    {
        if (_root.Input.IsJustPressed(Key.Escape))
            _root.Machine.Pop();
    }
}
