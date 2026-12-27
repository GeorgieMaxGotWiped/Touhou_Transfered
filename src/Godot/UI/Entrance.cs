using System;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 进场动效，逐行对齐源版 src/ui/anim.py：
/// 第 index 项在 delay + index*stagger 秒后开始，用 duration 秒淡入，
/// 同时从上方 rise 像素处滑到位。动画结束后固定返回 (255, 0)，
/// 稳态与「没有这套动效」逐像素一致。
/// </summary>
public sealed class Entrance
{
    public double Duration = 0.22;
    public double Stagger = 0.055;
    public double Delay = 0.05;
    public double Rise = 12.0;

    private double _time;
    private bool _settled;

    public void Reset()
    {
        _time = 0.0;
        _settled = false;
    }

    public void Skip() => _settled = true;

    public void Update(double dt) => _time += dt;

    public (int Alpha, float Dy) Item(double index)
    {
        if (_settled || Duration <= 0.0)
            return (255, 0f);

        double t = (_time - Delay - index * Stagger) / Duration;
        if (t <= 0.0)
            return (0, (float)Math.Round(Rise));
        if (t >= 1.0)
            return (255, 0f);

        double k = 1.0 - Math.Pow(1.0 - t, 3.0);
        return ((int)Math.Round(255 * k), (float)Math.Round(Rise * (1.0 - k)));
    }
}
