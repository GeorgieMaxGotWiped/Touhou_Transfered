using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Time;

namespace TouhouTransfered.Core.State;

/// <summary>
/// 状态栈 + 主循环推进，对齐源版 Game 的 push_state / pop_state / switch_state 与
/// _update()。所有界面切换都挂在黑场过渡上，真正换界面发生在全黑那一帧。
/// </summary>
public sealed class StateMachine
{
    private readonly List<IGameState> _stack = new();

    public IGameState? Current { get; private set; }
    public ScreenTransition? Transition { get; private set; }

    /// <summary>主循环是否已开始。未开始时的状态变更立即生效（对齐源版冒烟工具的行为）。</summary>
    public bool LoopStarted { get; set; }

    public event Action? StateChanged;

    public void Push(IGameState state) => RequestStateChange(() => PushNow(state));

    public void Pop() => RequestStateChange(PopNow);

    public void Switch(IGameState state) => RequestStateChange(() => SwitchNow(state));

    private void PushNow(IGameState state)
    {
        if (Current != null)
        {
            Current.Pause();
            _stack.Add(Current);
        }

        Current = state;
        state.Enter();
        StateChanged?.Invoke();
    }

    private void PopNow()
    {
        Current?.Exit();
        if (_stack.Count > 0)
        {
            Current = _stack[^1];
            _stack.RemoveAt(_stack.Count - 1);
            Current.Resume();
        }
        else
        {
            Current = null;
        }

        StateChanged?.Invoke();
    }

    private void SwitchNow(IGameState state)
    {
        Current?.Exit();
        Current = state;
        state.Enter();
        StateChanged?.Invoke();
    }

    private void RequestStateChange(Action action)
    {
        if (!LoopStarted)
        {
            action();
            return;
        }

        // 上一段过渡已经走完、只是还没被主循环收走：留着它会把这次请求吞掉
        if (Transition is { Done: true })
            Transition = null;

        if (Transition != null)
            Transition.Request(action);
        else
            Transition = new ScreenTransition(action, DisplayOptions.ScreenFadeOut, DisplayOptions.ScreenFadeIn);
    }

    /// <summary>
    /// 每渲染帧推进一次。dt 为本帧真实耗时；流速只决定这一帧跑几个逻辑步。
    /// clearOneShot 用于清空「本帧按下」类输入（源版 keys_just_pressed）。
    /// </summary>
    public void Tick(double dt, SpeedAccumulator speed, Action clearOneShot)
    {
        if (Transition != null)
        {
            bool fadingOut = Transition.Direction > 0;
            Transition.Update(dt);
            if (Transition.Done)
                Transition = null;

            if (fadingOut)
            {
                // 压黑阶段：冻住当前界面，并吞掉这几帧的输入
                clearOneShot();
                return;
            }
        }

        if (Current == null)
        {
            clearOneShot();
            return;
        }

        int steps = speed.Advance();
        if (steps <= 0)
            return;

        for (int i = 0; i < steps; i++)
        {
            IGameState state = Current;
            ScreenTransition? transition = Transition;

            state.Update(dt);

            if (!ReferenceEquals(Current, state) || !ReferenceEquals(Transition, transition))
            {
                // 逻辑步内发生状态切换：立即停止剩余子步
                speed.ResetAccumulator();
                break;
            }

            if (i < steps - 1)
                clearOneShot();
        }

        clearOneShot();
    }
}
