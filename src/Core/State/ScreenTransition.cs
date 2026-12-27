using System;

namespace TouhouTransfered.Core.State;

/// <summary>
/// 界面切换的黑场过渡，逐行对齐源版 ScreenTransition：
/// 先把画面压到全黑（out_time），在最黑那一帧才真正换界面，再淡回来（in_time）。
///
/// cover 是覆盖度 0~1，dir=+1 压黑、dir=-1 揭开。过渡途中再次请求切换时只换掉
/// 待执行的动作、从当前覆盖度继续压黑，所以连按两下不会「黑一下又亮回来」。
/// </summary>
public sealed class ScreenTransition
{
    private Action? _action;

    public ScreenTransition(Action action, double outTime, double inTime)
    {
        _action = action;
        OutTime = Math.Max(1e-3, outTime);
        InTime = Math.Max(1e-3, inTime);
    }

    public double OutTime { get; }
    public double InTime { get; }
    public double Cover { get; private set; }
    public int Direction { get; private set; } = 1;
    public bool Done { get; private set; }

    public void Request(Action action)
    {
        _action = action;
        Direction = 1;
    }

    public void Update(double dt)
    {
        double span = Direction > 0 ? OutTime : InTime;
        Cover += Direction * dt / span;

        if (Direction > 0)
        {
            if (Cover >= 1.0)
            {
                Cover = 1.0;
                Action? action = _action;
                _action = null;
                action?.Invoke();
                Direction = -1;
            }
        }
        else if (Cover <= 0.0)
        {
            Cover = 0.0;
            Done = true;
        }
    }

    /// <summary>遮罩不透明度 0~255：smoothstep 缓动，进出都没有生硬的起停。</summary>
    public int Alpha()
    {
        double k = Cover * Cover * (3.0 - 2.0 * Cover);
        return (int)Math.Round(255 * k, MidpointRounding.ToEven);
    }
}
