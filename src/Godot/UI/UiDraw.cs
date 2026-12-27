using Godot;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 界面绘制的公共工具：**窗口坐标系 + 逻辑坐标 × 呈现倍数**。
///
/// 对齐源版 fallback_font.py 的口径：
///   「按『逻辑字号 × 渲染倍率』渲染，真实像素是逻辑尺寸的倍率倍，
///     但度量接口一律回报逻辑尺寸」
/// 也就是**字号按倍率放大**（2x 就把 24px 画成 48px），而排版用的宽度按逻辑值算，
/// 这样居中、底板、换行都不必改。这里的 Measure() 正是「按渲染字号量、再除掉倍数」。
/// </summary>
public static class UiDraw
{
    public static readonly Color Yellow = new(1.0f, 1.0f, 0.188f);
    public static readonly Color White = new(1f, 1f, 1f);
    public static readonly Color Green = new(0.188f, 1f, 0.502f);
    public static readonly Color Gray = new(0.502f, 0.502f, 0.502f);
    public static readonly Color DarkGray = new(0.188f, 0.188f, 0.188f);
    public static readonly Color Black = new(0f, 0f, 0f);

    public static Vector2 P(PresentRect rect, float x, float y) =>
        new(rect.X + x * (float)rect.Scale, rect.Y + y * (float)rect.Scale);

    public static Rect2 Rect(PresentRect rect, float x, float y, float w, float h) =>
        new(rect.X + x * (float)rect.Scale, rect.Y + y * (float)rect.Scale,
            w * (float)rect.Scale, h * (float)rect.Scale);

    /// <summary>
    /// 逻辑尺寸下的文字宽度。
    /// 必须按**实际渲染字号**量再除掉倍数：字号放大后字形度量不是线性倍数
    /// （16px 宽 100 的词，32px 往往不是 200），直接用 1x 宽度排版会让底板比字窄。
    /// </summary>
    public static float Measure(string text, int size, float scale = 1f)
    {
        int px = Mathf.Max(1, Mathf.RoundToInt(size * scale));
        return FontService.Ui.GetStringSize(text, HorizontalAlignment.Left, -1, px).X / Mathf.Max(0.01f, scale);
    }

    /// <summary>以逻辑坐标为「文字左上角」画一行字，可选投影（源版菜单项有 2,3 的偏移阴影）。
    /// width &gt; 0 时超出部分直接裁掉（源版没有这个需求，选人界面的底部说明用）。</summary>
    public static void Text(Control canvas, PresentRect rect, string text, float x, float y,
                            int size, Color color, float alpha = 1f, bool shadow = false,
                            float width = 0f)
    {
        Font font = FontService.Ui;
        float s = (float)rect.Scale;
        int px = Mathf.Max(1, Mathf.RoundToInt(size * s));
        float ascent = font.GetAscent(px);
        Vector2 origin = new(rect.X + x * s, rect.Y + y * s + ascent);
        float clip = width > 0 ? width * s : -1;

        if (shadow)
        {
            var shadowColor = new Color(0f, 0f, 0f, alpha);
            canvas.DrawString(font, origin + new Vector2(2 * s, 3 * s), text,
                              HorizontalAlignment.Left, clip, px, shadowColor);
        }

        canvas.DrawString(font, origin, text, HorizontalAlignment.Left, clip, px,
                          new Color(color.R, color.G, color.B, alpha));
    }

    /// <summary>居中画一行字（x 是逻辑中心）。</summary>
    public static void TextCentered(Control canvas, PresentRect rect, string text, float centerX, float y,
                                    int size, Color color, float alpha = 1f)
    {
        float w = Measure(text, size);
        Text(canvas, rect, text, centerX - w / 2f, y, size, color, alpha);
    }

    public static void FillRect(Control canvas, PresentRect rect, float x, float y, float w, float h, Color color) =>
        canvas.DrawRect(Rect(rect, x, y, w, h), color);

    public static void OutlineRect(Control canvas, PresentRect rect, float x, float y, float w, float h,
                                   Color color, float width = 1f) =>
        canvas.DrawRect(Rect(rect, x, y, w, h), color, false, Mathf.Max(1f, width * (float)rect.Scale));
}
