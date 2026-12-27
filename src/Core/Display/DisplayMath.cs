using System;
using TouhouTransfered.Core.Config;

namespace TouhouTransfered.Core.Display;

/// <summary>画面在窗口中的目标矩形（物理像素）与缩放倍数。</summary>
public readonly record struct PresentRect(int X, int Y, int Width, int Height, double Scale)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;
}

/// <summary>
/// 呈现几何计算，逐行对齐源项目 src/engine/display.py 的 fit_scale() / present_rect()。
///
/// 必须照抄而不是「用引擎自带的 stretch」，原因有两个：
///   1) 源版整数倍缩放带 2% 容差（桌面 3839×2159 时要按 4 倍算，不是 3 倍），
///      Godot 的 integer stretch 只做向下取整，会凭空多出两条大黑边；
///   2) 高分辨率图层（文字 / 立绘）要求画面与窗口两套坐标系并存，引擎 stretch
///      会把两者绑死。
/// </summary>
public static class DisplayMath
{
    /// <summary>
    /// 可用区域 → 画面缩放倍数。
    /// integer 模式只按整数倍放大（可能留更大黑边）；fit 低于 1 时不取整。
    /// </summary>
    public static double FitScale(double availWidth, double availHeight,
                                  double logicalWidth, double logicalHeight, StretchMode mode)
    {
        if (availWidth <= 0 || availHeight <= 0 || logicalWidth <= 0 || logicalHeight <= 0)
            return 1.0;

        double fit = Math.Min(availWidth / logicalWidth, availHeight / logicalHeight);
        if (mode == StretchMode.Integer && fit >= 1.0)
        {
            // 源版用的是 Python round()（银行家舍入），这里保持同一舍入规则
            int nearest = (int)Math.Round(fit, MidpointRounding.ToEven);
            // 容差：桌面尺寸带零头时（如 3839×2159）仍按最近的整数倍处理
            if (nearest >= 1 && Math.Abs(fit - nearest) <= 0.02)
                return nearest;
            return Math.Floor(fit);
        }

        return fit;
    }

    /// <summary>计算画面在窗口中的目标矩形：等比缩放后居中，四周填黑边。</summary>
    public static PresentRect Compute(int windowWidth, int windowHeight,
                                      int logicalWidth, int logicalHeight, StretchMode mode)
    {
        int winW = Math.Max(1, windowWidth);
        int winH = Math.Max(1, windowHeight);
        double scale = FitScale(winW, winH, logicalWidth, logicalHeight, mode);
        int w = Math.Max(1, (int)Math.Round(logicalWidth * scale, MidpointRounding.ToEven));
        int h = Math.Max(1, (int)Math.Round(logicalHeight * scale, MidpointRounding.ToEven));
        return new PresentRect((winW - w) / 2, (winH - h) / 2, w, h, scale);
    }

    /// <summary>窗口坐标 → 960×720 逻辑坐标（画面居中且可能带黑边）。</summary>
    public static (double X, double Y) WindowToLogical(double windowX, double windowY, PresentRect rect)
    {
        double scale = rect.Scale <= 0 ? 1.0 : rect.Scale;
        return ((windowX - rect.X) / scale, (windowY - rect.Y) / scale);
    }

    /// <summary>逻辑坐标 → 窗口坐标（高分辨率图层定位用）。</summary>
    public static (double X, double Y) LogicalToWindow(double logicalX, double logicalY, PresentRect rect)
    {
        return (rect.X + logicalX * rect.Scale, rect.Y + logicalY * rect.Scale);
    }
}
