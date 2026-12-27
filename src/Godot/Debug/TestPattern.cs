using Godot;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Game.Debug;

/// <summary>
/// 画面自检图案（画在 960×720 逻辑视口里）：
///   • 1px 边框 / 1px 十字 / 1px 斜线 —— 放大后应该仍然是一条干净的线，
///     出现双线或半透明边就说明缩放不是最近邻或倍数不是整数；
///   • 4px 棋盘格 —— 3 倍放大后每格应恰好 12px，无模糊过渡；
///   • 视口内的小字 —— 会被整体放大（模糊），用来和窗口层的清晰文字对比，
///     这个落差就是 M1「高分辨率图层」要消除的东西。
/// </summary>
public partial class TestPattern : Control
{
    public override void _Ready()
    {
        Position = Vector2.Zero;
        Size = new Vector2(DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight);
        MouseFilter = MouseFilterEnum.Ignore;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var bg = new Color(0.07f, 0.08f, 0.11f);
        DrawRect(new Rect2(0, 0, Size.X, Size.Y), bg);

        var grid = new Color(0.16f, 0.18f, 0.24f);
        for (int x = 96; x < Size.X; x += 96)
            DrawLine(new Vector2(x, 0), new Vector2(x, Size.Y), grid, 1f);
        for (int y = 96; y < Size.Y; y += 96)
            DrawLine(new Vector2(0, y), new Vector2(Size.X, y), grid, 1f);

        // 1px 边框：贴着视口四边，放大后应严丝合缝
        var border = new Color(0.55f, 0.58f, 0.70f);
        DrawRect(new Rect2(0.5f, 0.5f, Size.X - 1, Size.Y - 1), border, false, 1f);

        // 十字准心
        var cross = new Color(0.85f, 0.80f, 0.55f);
        DrawLine(new Vector2(Size.X / 2f, Size.Y / 2f - 24), new Vector2(Size.X / 2f, Size.Y / 2f + 24), cross, 1f);
        DrawLine(new Vector2(Size.X / 2f - 24, Size.Y / 2f), new Vector2(Size.X / 2f + 24, Size.Y / 2f), cross, 1f);

        // 4px 棋盘格：检验最近邻放大（放在右上方，避开左上角的调试面板）
        var c1 = new Color(0.90f, 0.90f, 0.94f);
        var c2 = new Color(0.25f, 0.27f, 0.34f);
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++)
        {
            var color = ((x + y) & 1) == 0 ? c1 : c2;
            DrawRect(new Rect2(700 + x * 4, 60 + y * 4, 4, 4), color);
        }

        // 1px 斜线：任何非整数缩放或线性过滤都会让它变糊
        var diag = new Color(0.45f, 0.80f, 0.95f);
        for (int i = 0; i < 160; i++)
            DrawRect(new Rect2(40 + i, 200 + i, 1, 1), diag);

        // 视口内的小字：会被整体放大（M1 用高分辨率图层替换）
        var font = FontService.Ui;
        DrawString(font, new Vector2(40, 470), "960 x 720 logical viewport", HorizontalAlignment.Left, -1, 14,
                   new Color(0.75f, 0.78f, 0.86f));
        DrawString(font, new Vector2(40, 496), "东方天空街 — 视口内文字（会被放大）", HorizontalAlignment.Left, -1, 14,
                   new Color(0.75f, 0.78f, 0.86f));
    }
}
