using Godot;

namespace TouhouTransfered.Game;

/// <summary>
/// 字体：复刻源版 FallbackFont 的思路——font1.ttf 缺中文字形时回退到 font2.otf。
/// Godot 的 FontFile 自带 fallbacks 链，比源版手写回退更省事，字形度量仍来自同一批文件。
/// </summary>
public static class FontService
{
    private static Font? _ui;

    public static Font Ui => _ui ??= LoadUi();

    private static Font LoadUi()
    {
        var primary = ResourceLoader.Load<FontFile>("res://resources/fonts/font1.ttf");
        var fallback = ResourceLoader.Load<FontFile>("res://resources/fonts/font2.otf");

        if (primary != null && fallback != null)
        {
            var chain = new Godot.Collections.Array<Font> { fallback };
            primary.Fallbacks = chain;
        }

        Font? font = primary ?? (Font?)fallback;
        if (font == null)
        {
            GD.PushWarning("[Font] resources/fonts 未就绪，回退到引擎默认字体");
            return ThemeDB.FallbackFont;
        }

        return font;
    }
}
