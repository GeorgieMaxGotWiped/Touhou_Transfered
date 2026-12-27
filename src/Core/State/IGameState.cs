namespace TouhouTransfered.Core.State;

/// <summary>
/// 游戏状态（界面 / 关卡）的纯逻辑契约。
/// 只允许出现 Core 层的类型：绘制在 Godot 侧的呈现层完成，逻辑与渲染彻底分开
/// （需求 D3：纯 C# 逻辑核心 + 薄节点层）。
/// </summary>
public interface IGameState
{
    /// <summary>入栈并成为当前状态（源版 GameState.enter）。</summary>
    void Enter();

    /// <summary>被弹出或替换（源版 exit）。</summary>
    void Exit();

    /// <summary>被新状态压在下面（源版 pause）。</summary>
    void Pause();

    /// <summary>上面那层弹出后重新成为当前状态（源版 resume）。</summary>
    void Resume();

    /// <summary>逻辑步。dt 为本帧真实耗时（秒），不是固定 1/60。</summary>
    void Update(double dt);
}
