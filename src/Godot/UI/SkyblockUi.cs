using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Game.UI;

public enum McButtonStyle
{
    Normal,
    Tab,
    Primary,
    Danger,
    Chip,
}

/// <summary>
/// 原版 Minecraft 1.8.9 + Hypixel SkyBlock GUI 绘制工具：
///   · 居中 3× 缩放的原版双箱容器（176×222 → 528×666）：顶部 9×6 箱子 + Inventory 标签 + 9×3 背包 + 9×1 快捷栏
///   · 零间距 54×54 连续槽位（#8B8B8B 底 + 3px #373737 左上阴影 + 3px #FFFFFF 右下高光）
///   · 槽内染色玻璃板（pane_black / pane_red / pane_lime / pane_lightgray / pane_purple）
///   · 右侧经典半透明黑底 Hypixel SkyBlock 计分板（Scoreboard）
///   · 深紫黑 #100010 悬浮提示框（#5000FF → #28007F 紫框 + 自动折行）
/// </summary>
public static class SkyblockUi
{
    // --- 原版 Minecraft 1.8.9 配色 ---
    public static readonly Color McBg = C(198, 198, 198);           // #C6C6C6
    public static readonly Color McLight = C(255, 255, 255);        // #FFFFFF
    public static readonly Color McShadow = C(85, 85, 85);          // #555555
    public static readonly Color McDark = C(55, 55, 55);            // #373737
    public static readonly Color McSlotBg = C(139, 139, 139);       // #8B8B8B
    public static readonly Color McSlotHover = C(255, 255, 255, 0.38f);
    public static readonly Color McTitle = C(64, 64, 64);           // #404040
    public static readonly Color McSubTitle = C(96, 96, 96);      // #606060
    public static readonly Color McTextYellow = C(255, 255, 85);    // #FFFF55
    public static readonly Color McTextGray = C(170, 170, 170);     // #AAAAAA
    public static readonly Color McTextDarkGray = C(105, 105, 105); // #696969
    public static readonly Color McTextGreen = C(85, 255, 85);      // #55FF55
    public static readonly Color McTextAqua = C(85, 255, 255);      // #55FFFF
    public static readonly Color McTextRed = C(255, 85, 85);        // #FF5555

    // --- 兼容保留色（BossRewardState / StageHud 引用） ---
    public static readonly Color MenuBg = McBg;
    public static readonly Color MenuHeader = McBg;
    public static readonly Color MenuMid = McSlotBg;
    public static readonly Color SlotInner = McSlotBg;
    public static readonly Color SlotDark = McDark;
    public static readonly Color SlotLight = McLight;
    public static readonly Color Edge = C(0, 0, 0);
    public static readonly Color EdgeDark = McShadow;
    public static readonly Color Timber = McTitle;
    public static readonly Color SelectColor = C(255, 206, 0);
    public static readonly Color Orange = C(255, 170, 0);
    public static readonly Color CoinGold = C(255, 215, 0);
    public static readonly Color TextShadow = C(20, 20, 20);

    // --- 深色提示框 / 局部暗板 ---
    public static readonly Color PanelBg = C(62, 62, 62);
    public static readonly Color PanelBgDark = C(46, 46, 46);
    public static readonly Color PanelText = C(240, 240, 240);
    public static readonly Color PanelTextDim = C(170, 170, 170);

    public static readonly Color InspectorBg = C(16, 0, 16, 0.94f);
    public static readonly Color InspectorBorderTop = C(80, 0, 255);
    public static readonly Color InspectorBorderBot = C(40, 0, 127);

    public static readonly Color TooltipBg = C(16, 0, 16, 0.95f);
    public static readonly Color TooltipBorder = C(80, 0, 255);
    public static readonly Color TooltipBorderDark = C(40, 0, 127);

    // --- SkyBlock 属性专用色 ---
    public static readonly Color StatHealth = C(255, 85, 85);
    public static readonly Color StatDefense = C(85, 255, 85);
    public static readonly Color StatIntel = C(85, 255, 255);
    public static readonly Color StatSpeed = C(255, 255, 255);
    public static readonly Color StatCrit = C(85, 85, 255);
    public static readonly Color StatGold = C(255, 170, 0);

    // --- 原版 MC 3× 双箱几何常量（176×222 @ 3× = 528×666，居中于 960×720） ---
    public const float ChestX = 216f;
    public const float ChestY = 27f;
    public const float ChestW = 528f;
    public const float ChestH = 666f;
    public const float ChestSlotSize = 54f;
    public const float ChestGridX = ChestX + 21f;       // 237
    public const float ChestTopGridY = ChestY + 51f;    // 78
    public const float ChestInvLabelY = ChestY + 383f;  // 410
    public const float ChestInvGridY = ChestY + 414f;   // 441
    public const float ChestHotbarY = ChestY + 588f;    // 615

    public const float ScoreboardX = 754f;
    public const float ScoreboardW = 200f;

    public const int GridCols = 9;
    public const int SlotSize = 54;
    public const int SlotGap = 0;

    public static Color C(int r, int g, int b, float a = 1f) =>
        new(r / 255f, g / 255f, b / 255f, a);

    public static Color Blend(Color a, Color b, double t)
    {
        float k = (float)Math.Clamp(t, 0.0, 1.0);
        return new Color(a.R + (b.R - a.R) * k, a.G + (b.G - a.G) * k,
                         a.B + (b.B - a.B) * k, a.A + (b.A - a.A) * k);
    }

    /// <summary>
    /// 取居中双箱内第 row 行（0..5=顶部箱子，6..8=Inventory 3行，9=底部热键栏）第 col 列（0..8）的 54×54 零间距槽位矩形。
    /// </summary>
    public static Rect2 ChestSlotRect(int row, int col)
    {
        float x = ChestGridX + col * ChestSlotSize;
        float y = row switch
        {
            <= 5 => ChestTopGridY + row * ChestSlotSize,
            <= 8 => ChestInvGridY + (row - 6) * ChestSlotSize,
            _ => ChestHotbarY,
        };
        return new Rect2(x, y, ChestSlotSize, ChestSlotSize);
    }

    /// <summary>在自定义位置的 MC 箱子窗体内计算 54×54 零间距槽位。</summary>
    public static Rect2 LocalChestSlotRect(float originX, float gridTopY, int row, int col) =>
        new(originX + col * ChestSlotSize, gridTopY + row * ChestSlotSize, ChestSlotSize, ChestSlotSize);

    // ---- 基础图元 ----

    public static void Fill(Control c, PresentRect r, float x, float y, float w, float h, Color color)
    {
        if (w <= 0f || h <= 0f)
            return;
        c.DrawRect(UiDraw.Rect(r, x, y, w, h), color);
    }

    public static void Frame(Control c, PresentRect r, float x, float y, float w, float h,
                             Color color, float width = 1f)
    {
        if (w <= 0f || h <= 0f)
            return;
        c.DrawRect(UiDraw.Rect(r, x, y, w, h), color, false,
                   Mathf.Max(1f, width * (float)r.Scale));
    }

    public static void Line(Control c, PresentRect r, float x1, float y1, float x2, float y2,
                            Color color, float width = 1f)
    {
        c.DrawLine(UiDraw.P(r, x1, y1), UiDraw.P(r, x2, y2), color,
                   Mathf.Max(1f, width * (float)r.Scale));
    }

    public static void Circle(Control c, PresentRect r, float cx, float cy, float radius, Color color)
    {
        c.DrawCircle(UiDraw.P(r, cx, cy), Mathf.Max(1f, radius * (float)r.Scale), color);
    }

    // ---- 文本绘制与排版度量 ----

    public static float TextWidth(string text, int size, float scale = 1f) =>
        UiDraw.Measure(text, size, scale);

    public static float TextHeight(int size, float scale = 1f)
    {
        int px = Mathf.Max(1, Mathf.RoundToInt(size * scale));
        return FontService.Ui.GetHeight(px) / Math.Max(0.01f, scale);
    }

    public static float Text(Control c, PresentRect r, string text, float x, float y,
                             int size, Color color, bool shadow = true, string align = "left")
    {
        Font font = FontService.Ui;
        float s = (float)r.Scale;
        int px = Mathf.Max(1, Mathf.RoundToInt(size * s));

        float width = font.GetStringSize(text, HorizontalAlignment.Left, -1, px).X / Math.Max(0.01f, s);
        float left = align switch
        {
            "center" => x - width / 2f,
            "right" => x - width,
            _ => x,
        };

        float ascent = font.GetAscent(px);
        Vector2 origin = new(r.X + left * s, r.Y + y * s + ascent);
        if (shadow)
        {
            float off = Math.Max(1.2f, 1.5f * s);
            c.DrawString(font, origin + new Vector2(off, off), text,
                         HorizontalAlignment.Left, -1, px,
                         new Color(TextShadow.R, TextShadow.G, TextShadow.B, color.A * 0.94f));
        }
        c.DrawString(font, origin, text, HorizontalAlignment.Left, -1, px, color);

        return y + font.GetHeight(px) / Math.Max(0.01f, s);
    }

    public static void TextCenteredInBox(Control c, PresentRect r, Rect2 box, string text,
                                         int size, Color color, bool shadow = true)
    {
        float s = (float)r.Scale;
        float h = TextHeight(size, s);
        float y = box.Position.Y + (box.Size.Y - h) / 2f;
        Text(c, r, text, box.Position.X + box.Size.X / 2f, y, size, color, shadow, "center");
    }

    public static string FitText(string text, int size, float maxWidth, float scale = 1f)
    {
        if (maxWidth <= 8f || string.IsNullOrEmpty(text))
            return text;
        if (TextWidth(text, size, scale) <= maxWidth)
            return text;
        string result = text;
        while (result.Length > 0 && TextWidth(result + "...", size, scale) > maxWidth)
            result = result[..^1];
        return result.Length == 0 ? "..." : result + "...";
    }

    public static List<string> WrapText(string text, int size, float maxWidth, float scale = 1f)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text) || maxWidth <= 12f)
        {
            if (!string.IsNullOrEmpty(text))
                lines.Add(text);
            return lines;
        }

        foreach (string paragraph in text.Split('\n'))
        {
            if (paragraph.Length == 0)
            {
                lines.Add(string.Empty);
                continue;
            }

            string current = string.Empty;
            int idx = 0;
            while (idx < paragraph.Length)
            {
                int start = idx;
                if (paragraph[idx] == ' ')
                {
                    idx++;
                    if (current.Length > 0)
                    {
                        string trialSpace = current + " ";
                        if (TextWidth(trialSpace, size, scale) <= maxWidth)
                            current = trialSpace;
                        else
                        {
                            lines.Add(current);
                            current = string.Empty;
                        }
                    }
                    continue;
                }

                if (IsAsciiWordChar(paragraph[idx]))
                {
                    while (idx < paragraph.Length && IsAsciiWordChar(paragraph[idx]))
                        idx++;
                }
                else
                {
                    idx++;
                }

                string token = paragraph[start..idx];
                string trial = current + token;
                if (TextWidth(trial, size, scale) <= maxWidth)
                {
                    current = trial;
                }
                else
                {
                    if (current.Length > 0)
                    {
                        lines.Add(current.TrimEnd());
                        current = string.Empty;
                    }

                    if (TextWidth(token, size, scale) <= maxWidth)
                    {
                        current = token;
                    }
                    else
                    {
                        foreach (char ch in token)
                        {
                            string t2 = current + ch;
                            if (TextWidth(t2, size, scale) > maxWidth && current.Length > 0)
                            {
                                lines.Add(current);
                                current = ch.ToString();
                            }
                            else
                            {
                                current = t2;
                            }
                        }
                    }
                }
            }

            if (current.Length > 0)
                lines.Add(current.TrimEnd());
        }

        return lines;
    }

    private static bool IsAsciiWordChar(char ch) =>
        (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') ||
        (ch >= '0' && ch <= '9') || ch is '_' or '\'' or '-' or '+' or '%' or '.';

    // ---- SkyBlock 稀有度配色 ----

    public static Color RarityBg(string rarity) => rarity switch
    {
        "UNCOMMON" => C(85, 255, 85),
        "RARE" => C(85, 85, 255),
        "EPIC" => C(196, 68, 255),
        "LEGENDARY" => C(255, 170, 0),
        "MYTHIC" => C(255, 85, 255),
        "DIVINE" => C(85, 255, 255),
        "SPECIAL" or "VERY_SPECIAL" => C(255, 85, 85),
        _ => C(255, 255, 255),
    };

    // ---- 原版 Minecraft 容器 / 双箱 / 槽位 / 计分板 ----

    /// <summary>Minecraft 打开背包时的暗色渐变遮罩背景（让中间 #C6C6C6 箱子与右侧计分板自然跳出）。</summary>
    public static void DrawBackdrop(Control c, PresentRect r)
    {
        const int W = DisplayOptions.LogicalWidth;
        const int H = DisplayOptions.LogicalHeight;
        Texture2D bg = BakedPanel.Get($"mc_gui_dim|{W}|{H}", W, H, (data, width, height) =>
        {
            for (int y = 0; y < height; y++)
            {
                float t = y / (float)Math.Max(1, height - 1);
                int v = (int)(22 - 10 * t);
                BakedPanel.Rect(data, width, 0, y, width, 1, v, v, v + 4, 255);
            }
        });
        c.DrawTextureRect(bg, UiDraw.Rect(r, 0, 0, W, H), false);
    }

    /// <summary>原版 3× 缩放 Minecraft 容器外框（3px 切角黑边 + 6px #FFFFFF/#555555 斜边 + #C6C6C6 填充）。</summary>
    public static void DrawWindow(Control c, PresentRect r, Rect2 box, float alpha = 1f)
    {
        int w = Mathf.RoundToInt(box.Size.X);
        int h = Mathf.RoundToInt(box.Size.Y);
        if (w < 24 || h < 24)
            return;

        Texture2D tex = BakedPanel.Get($"mc_win3x|{w}|{h}", w, h, (data, width, height) =>
        {
            // 主体 #C6C6C6
            BakedPanel.Rect(data, width, 3, 3, width - 6, height - 6, 198, 198, 198);

            // 上/左 6px 白高光 (#FFFFFF)
            BakedPanel.Rect(data, width, 6, 3, width - 12, 6, 255, 255, 255);
            BakedPanel.Rect(data, width, 3, 6, 6, height - 12, 255, 255, 255);

            // 下/右 6px 深灰阴影 (#555555)
            BakedPanel.Rect(data, width, 6, height - 9, width - 12, 6, 85, 85, 85);
            BakedPanel.Rect(data, width, width - 9, 6, 6, height - 12, 85, 85, 85);

            // 右上与左下斜角过渡（#C6C6C6）
            BakedPanel.Rect(data, width, width - 9, 3, 6, 6, 198, 198, 198);
            BakedPanel.Rect(data, width, 3, height - 9, 6, 6, 198, 198, 198);

            // 3px 切角黑框
            BakedPanel.Rect(data, width, 6, 0, width - 12, 3, 0, 0, 0);
            BakedPanel.Rect(data, width, 6, height - 3, width - 12, 3, 0, 0, 0);
            BakedPanel.Rect(data, width, 0, 6, 3, height - 12, 0, 0, 0);
            BakedPanel.Rect(data, width, width - 3, 6, 3, height - 12, 0, 0, 0);

            // 切角阶梯（3×3 像素块）
            BakedPanel.Rect(data, width, 3, 3, 3, 3, 0, 0, 0);
            BakedPanel.Rect(data, width, width - 6, 3, 3, 3, 0, 0, 0);
            BakedPanel.Rect(data, width, 3, height - 6, 3, 3, 0, 0, 0);
            BakedPanel.Rect(data, width, width - 6, height - 6, 3, 3, 0, 0, 0);
        });

        c.DrawTextureRect(tex, UiDraw.Rect(r, box.Position.X, box.Position.Y, w, h),
                          false, new Color(1f, 1f, 1f, alpha));
    }

    /// <summary>
    /// 原版 Minecraft 54×54 (18×18 @ 3×) 槽位：
    /// 3px #373737 左上阴影 + 3px #FFFFFF 右下高光 + #8B8B8B 内底。
    /// </summary>
    public static void DrawChestSlot(Control c, PresentRect r, Rect2 box,
                                     bool hover = false, bool selected = false,
                                     bool activeTab = false, string? pane = null,
                                     Color? rarityUnderline = null, bool equipped = false,
                                     bool reforged = false, int carriedCount = 0,
                                     bool dimmed = false, bool placed = false,
                                     string? hotkeyTag = null, bool unaffordableDot = false)
    {
        float x = box.Position.X;
        float y = box.Position.Y;
        float w = box.Size.X;
        float h = box.Size.Y;
        const float b = 3f; // 1 MC pixel @ 3x

        // 左上 #373737、右下 #FFFFFF、右上与左下角点 #8B8B8B
        Fill(c, r, x, y, w - b, b, McDark);
        Fill(c, r, x, y, b, h - b, McDark);
        Fill(c, r, x + b, y + h - b, w - b, b, McLight);
        Fill(c, r, x + w - b, y + b, b, h - b, McLight);
        Fill(c, r, x + w - b, y, b, b, McSlotBg);
        Fill(c, r, x, y + h - b, b, b, McSlotBg);

        // 内底 48×48
        Fill(c, r, x + b, y + b, w - b * 2f, h - b * 2f, McSlotBg);

        if (pane != null)
            McPixelIcons.Draw(c, r, pane, box, b);

        if (activeTab)
        {
            Fill(c, r, x + b, y + b, w - b * 2f, h - b * 2f, C(255, 215, 0, 0.24f));
            Frame(c, r, x + b + 1f, y + b + 1f, w - b * 2f - 2f, h - b * 2f - 2f, SelectColor, 2f);
        }

        if (placed)
            Frame(c, r, x + b + 1f, y + b + 1f, w - b * 2f - 2f, h - b * 2f - 2f, McTextGreen, 2f);

        if (rarityUnderline.HasValue)
        {
            Color rc = rarityUnderline.Value;
            Fill(c, r, x + b + 1f, y + h - b - 3f, w - (b + 1f) * 2f, 2f,
                 new Color(rc.R, rc.G, rc.B, dimmed ? 0.45f : 0.88f));
        }

        if (dimmed)
            Fill(c, r, x + b, y + b, w - b * 2f, h - b * 2f, C(0, 0, 0, 0.30f));

        if (equipped)
        {
            Fill(c, r, x + w - 10f, y + 4f, 6f, 6f, C(12, 36, 16));
            Fill(c, r, x + w - 9f, y + 5f, 4f, 4f, McTextGreen);
        }

        if (reforged && carriedCount <= 0)
        {
            Fill(c, r, x + 4f, y + 4f, 5f, 5f, C(40, 26, 4));
            Fill(c, r, x + 5f, y + 5f, 3f, 3f, Orange);
        }

        if (unaffordableDot && carriedCount <= 0)
        {
            Fill(c, r, x + 4f, y + 4f, 6f, 6f, C(48, 10, 10));
            Fill(c, r, x + 5f, y + 5f, 4f, 4f, C(235, 72, 72));
        }

        if (carriedCount > 0)
        {
            string tag = $"+{carriedCount}";
            float tw = Math.Max(18f, TextWidth(tag, 12, (float)r.Scale) + 6f);
            Fill(c, r, x + 3f, y + 3f, tw, 14f, C(16, 54, 22));
            Frame(c, r, x + 3f, y + 3f, tw, 14f, McTextGreen, 1f);
            Text(c, r, tag, x + 3f + tw / 2f, y + 2f, 12, C(128, 255, 144), shadow: false, align: "center");
        }

        if (hover)
            Fill(c, r, x + b, y + b, w - b * 2f, h - b * 2f, McSlotHover);

        if (selected)
            Frame(c, r, x + b + 1f, y + b + 1f, w - b * 2f - 2f, h - b * 2f - 2f, McTextYellow, 2f);

        if (!string.IsNullOrEmpty(hotkeyTag))
            DrawSlotHotkey(c, r, box, hotkeyTag);
    }

    /// <summary>在槽位右下角绘制快捷键微标（如 1~4 / N / B / Esc / X / R），保证压在图标之上清晰可读。</summary>
    public static void DrawSlotHotkey(Control c, PresentRect r, Rect2 box, string tag)
    {
        if (string.IsNullOrEmpty(tag))
            return;
        Text(c, r, tag, box.Position.X + box.Size.X - 4f,
             box.Position.Y + box.Size.Y - TextHeight(11, (float)r.Scale) - 2f,
             11, McTextYellow, shadow: true, align: "right");
    }

    /// <summary>经典 Hypixel SkyBlock 右侧多段彩色计分板（Scoreboard）。</summary>
    public static void DrawScoreboardRich(Control c, PresentRect r, string title,
                                          IReadOnlyList<(string Text, Color Color)[]> lines,
                                          float topY = 78f)
    {
        const float x = ScoreboardX;
        const float w = ScoreboardW;
        const float headerH = 26f;
        const float rowH = 19f;
        const float padY = 6f;

        float bodyH = padY * 2f;
        foreach (var row in lines)
            bodyH += row.Length == 0 || (row.Length == 1 && string.IsNullOrEmpty(row[0].Text)) ? 8f : rowH;
        bodyH += rowH; // footer "touhou.skyblock"

        Fill(c, r, x, topY, w, headerH, C(0, 0, 0, 0.58f));
        Text(c, r, title, x + w / 2f, topY + 4f, 15, McTextYellow, shadow: true, align: "center");

        float by = topY + headerH;
        Fill(c, r, x, by, w, bodyH, C(0, 0, 0, 0.45f));

        float scale = (float)r.Scale;
        float ty = by + padY;
        float maxRowW = w - 14f;
        foreach (var row in lines)
        {
            if (row.Length == 0 || (row.Length == 1 && string.IsNullOrEmpty(row[0].Text)))
            {
                ty += 8f;
                continue;
            }
            float curX = x + 7f;
            float rightLimit = x + 7f + maxRowW;
            foreach ((string segText, Color segCol) in row)
            {
                if (string.IsNullOrEmpty(segText)) continue;
                float avail = rightLimit - curX;
                if (avail <= 8f) break;
                string shown = FitText(segText, 13, avail, scale);
                Text(c, r, shown, curX, ty, 13, segCol, shadow: true);
                curX += TextWidth(shown, 13, scale);
            }
            ty += rowH;
        }

        Text(c, r, "touhou.skyblock", x + 7f, ty, 13, McTextYellow, shadow: true);
    }

    public static void DrawScoreboard(Control c, PresentRect r, string title,
                                      IReadOnlyList<(string Text, Color Color)> lines,
                                      float topY = 78f)
    {
        var rich = new List<(string, Color)[]>(lines.Count);
        foreach ((string txt, Color col) in lines)
            rich.Add(string.IsNullOrEmpty(txt) ? Array.Empty<(string, Color)>() : new[] { (txt, col) });
        DrawScoreboardRich(c, r, title, rich, topY);
    }

    // ---- 提示框（自动折行 + 原版 MC #100010 紫框） ----

    public static void DrawDarkPanel(Control c, PresentRect r, Rect2 box,
                                     Color? borderTop = null, Color? borderBot = null,
                                     float alpha = 1f)
    {
        float x = box.Position.X;
        float y = box.Position.Y;
        float w = box.Size.X;
        float h = box.Size.Y;
        if (w < 8f || h < 8f)
            return;

        Color topB = borderTop ?? InspectorBorderTop;
        Color botB = borderBot ?? InspectorBorderBot;
        Color bg = InspectorBg;
        bg.A *= alpha;
        topB.A *= alpha;
        botB.A *= alpha;
        Color outer = C(8, 0, 8, 0.96f * alpha);

        Fill(c, r, x + 1f, y, w - 2f, h, outer);
        Fill(c, r, x, y + 1f, w, h - 2f, outer);

        Fill(c, r, x + 1f, y + 1f, w - 2f, 2f, topB);
        Fill(c, r, x + 1f, y + h - 3f, w - 2f, 2f, botB);
        Color midB = Blend(topB, botB, 0.5);
        Fill(c, r, x + 1f, y + 3f, 2f, h - 6f, midB);
        Fill(c, r, x + w - 3f, y + 3f, 2f, h - 6f, midB);

        Fill(c, r, x + 3f, y + 3f, w - 6f, h - 6f, bg);
    }

    public static void TooltipBox(Control c, PresentRect r, Rect2 box)
    {
        DrawDarkPanel(c, r, box, TooltipBorder, TooltipBorderDark, alpha: 0.98f);
    }

    public static void ItemTooltip(Control c, PresentRect r, Vector2 anchor,
                                   IReadOnlyList<(string Text, Color Color)> lines,
                                   int fontSize = 15, float pad = 8f, float lineHeight = 18f,
                                   float maxWidth = 320f)
    {
        if (lines.Count == 0)
            return;

        float scale = (float)r.Scale;
        var wrapped = new List<(string Text, Color Color)>();
        foreach ((string text, Color color) in lines)
        {
            if (string.IsNullOrEmpty(text))
            {
                wrapped.Add((string.Empty, color));
                continue;
            }
            foreach (string wline in WrapText(text, fontSize, maxWidth, scale))
                wrapped.Add((wline, color));
        }

        float maxW = 0f;
        foreach ((string text, Color _) in wrapped)
        {
            if (text.Length > 0)
                maxW = Math.Max(maxW, TextWidth(text, fontSize, scale));
        }

        float actualLineH = Math.Max(lineHeight, TextHeight(fontSize, scale) + 2f);
        float boxW = maxW + pad * 2f + 4f;
        float boxH = 0f;
        foreach ((string text, Color _) in wrapped)
            boxH += text.Length == 0 ? actualLineH * 0.45f : actualLineH;
        boxH += pad * 2f;

        float x = anchor.X + 16f;
        float y = anchor.Y - 12f;
        if (x + boxW > DisplayOptions.LogicalWidth - 6f)
            x = anchor.X - boxW - 14f;
        if (x < 6f)
            x = 6f;
        if (y + boxH > DisplayOptions.LogicalHeight - 6f)
            y = DisplayOptions.LogicalHeight - boxH - 6f;
        if (y < 6f)
            y = 6f;

        TooltipBox(c, r, new Rect2(x, y, boxW, boxH));

        float ty = y + pad;
        foreach ((string text, Color color) in wrapped)
        {
            if (text.Length == 0)
            {
                ty += actualLineH * 0.45f;
                continue;
            }
            Text(c, r, text, x + pad + 1f, ty, fontSize, color, shadow: true);
            ty += actualLineH;
        }
    }

    public static void CountBadge(Control c, PresentRect r, Rect2 box, int count, int fontSize = 15)
    {
        if (count <= 1)
            return;
        string text = count.ToString();
        float x = box.Position.X + box.Size.X - 4f;
        float y = box.Position.Y + box.Size.Y - TextHeight(fontSize, (float)r.Scale) - 1f;
        Text(c, r, text, x, y, fontSize, McLight, shadow: true, align: "right");
    }

    // ---- 石质微按钮（仅 Loadout 金币微调条等少量位置使用） ----

    public static void DrawMcButton(Control c, PresentRect r, Rect2 box, string text, int fontSize,
                                    McButtonStyle style = McButtonStyle.Normal, bool enabled = true,
                                    bool selected = false, bool hover = false,
                                    string? icon = null, float alpha = 1f)
    {
        int w = Mathf.RoundToInt(box.Size.X);
        int h = Mathf.RoundToInt(box.Size.Y);
        if (w < 6 || h < 6)
            return;

        string stateKey = !enabled ? "dis"
            : selected ? "sel"
            : hover ? "hov"
            : "nor";

        Texture2D tex = BakedPanel.Get($"mc_btn|{w}|{h}|{style}|{stateKey}", w, h, (data, width, height) =>
        {
            (int br, int bg, int bb, int hr, int hg, int hb, int sr, int sg, int sb) =
                !enabled ? (76, 76, 80, 96, 96, 100, 48, 48, 52)
                : selected ? (96, 86, 52, 184, 168, 104, 48, 42, 24)
                : hover ? (116, 126, 174, 174, 184, 228, 64, 70, 100)
                : (106, 106, 108, 158, 158, 160, 58, 58, 60);

            BakedPanel.Rect(data, width, 1, 1, width - 2, height - 2, br, bg, bb);
            int bevel = height >= 28 ? 2 : 1;
            BakedPanel.Rect(data, width, 1, 1, width - 2, bevel, hr, hg, hb);
            BakedPanel.Rect(data, width, 1, 1, bevel, height - 2, hr, hg, hb);
            BakedPanel.Rect(data, width, 1, height - 1 - bevel, width - 2, bevel, sr, sg, sb);
            BakedPanel.Rect(data, width, width - 1 - bevel, 1, bevel, height - 2, sr, sg, sb);
            BakedPanel.FrameRect(data, width, 0, 0, width, height, 0, 0, 0);
            if (selected && enabled)
                BakedPanel.FrameRect(data, width, 1, 1, width - 2, height - 2, 255, 206, 0);
        });

        c.DrawTextureRect(tex, UiDraw.Rect(r, box.Position.X, box.Position.Y, w, h),
                          false, new Color(1f, 1f, 1f, alpha));

        Color txtColor = !enabled ? C(160, 160, 160, alpha)
            : (selected || hover) ? new Color(McTextYellow.R, McTextYellow.G, McTextYellow.B, alpha)
            : new Color(1f, 1f, 1f, alpha);

        float scale = (float)r.Scale;
        float textH = TextHeight(fontSize, scale);
        float textY = box.Position.Y + (box.Size.Y - textH) / 2f;
        Text(c, r, text, box.Position.X + box.Size.X / 2f, textY, fontSize,
             txtColor, shadow: true, align: "center");
    }

    // ---- 保留兼容旧方法（供 BossRewardState / StageHud 调用） ----

    public static void DrawGroove(Control c, PresentRect r, float x, float y, float w)
    {
        Fill(c, r, x, y, w, 1f, McShadow);
        Fill(c, r, x, y + 1f, w, 1f, McLight);
    }

    public static void Container(Control c, PresentRect r, Rect2 box,
                                 Color? fill = null, int bevel = 3, float alpha = 1f)
    {
        if (fill == null)
        {
            DrawWindow(c, r, box, alpha);
            return;
        }
        Color body = fill.Value;
        body.A *= alpha;
        Fill(c, r, box.Position.X, box.Position.Y, box.Size.X, box.Size.Y, Edge);
        Fill(c, r, box.Position.X, box.Position.Y, box.Size.X, bevel, McLight);
        Fill(c, r, box.Position.X, box.Position.Y, bevel, box.Size.Y, McLight);
        Fill(c, r, box.Position.X, box.Position.Y + box.Size.Y - bevel, box.Size.X, bevel, McShadow);
        Fill(c, r, box.Position.X + box.Size.X - bevel, box.Position.Y, bevel, box.Size.Y, McShadow);
        Fill(c, r, box.Position.X + bevel, box.Position.Y + bevel,
             box.Size.X - 2 * bevel, box.Size.Y - 2 * bevel, body);
    }

    public static void Section(Control c, PresentRect r, Rect2 box,
                               Color? fill = null, int bevel = 2, float alpha = 1f)
    {
        Color body = fill ?? McBg;
        body.A *= alpha;
        Fill(c, r, box.Position.X, box.Position.Y, box.Size.X, box.Size.Y, body);
        Fill(c, r, box.Position.X, box.Position.Y, box.Size.X, bevel, McShadow);
        Fill(c, r, box.Position.X, box.Position.Y, bevel, box.Size.Y, McShadow);
        Fill(c, r, box.Position.X, box.Position.Y + box.Size.Y - bevel, box.Size.X, bevel, McLight);
        Fill(c, r, box.Position.X + box.Size.X - bevel, box.Position.Y, bevel, box.Size.Y, McLight);
    }

    public static void Slot(Control c, PresentRect r, Rect2 box, bool selected = false,
                            bool hover = false, Color? fill = null, int bevel = 2,
                            double pulse = 0.0, float alpha = 1f)
    {
        DrawChestSlot(c, r, box, hover: hover, selected: selected);
    }

    public static void Button(Control c, PresentRect r, Rect2 box, string text, int fontSize,
                              bool enabled = true, bool selected = false, bool hover = false,
                              Color? textColor = null, Color? accent = null,
                              double pulse = 0.0, float alpha = 1f)
    {
        DrawMcButton(c, r, box, text, fontSize, McButtonStyle.Normal, enabled, selected, hover, alpha: alpha);
    }

    public static List<Rect2> Grid(float x0, float y0, int cols, int rows,
                                   float slotSize = SlotSize, float gap = SlotGap)
    {
        var rects = new List<Rect2>();
        for (int row = 0; row < rows; row++)
        {
            for (int col = 0; col < cols; col++)
            {
                rects.Add(new Rect2(x0 + col * (slotSize + gap),
                                    y0 + row * (slotSize + gap),
                                    slotSize, slotSize));
            }
        }
        return rects;
    }

    public static void RowFrame(Control c, PresentRect r, Rect2 box,
                                bool selected = false, bool hover = false, double pulse = 0.0)
    {
        Fill(c, r, box.Position.X, box.Position.Y, box.Size.X, box.Size.Y, C(32, 28, 38, 0.9f));
        Frame(c, r, box.Position.X, box.Position.Y, box.Size.X, box.Size.Y,
              selected ? SelectColor : hover ? McLight : McShadow, selected ? 2f : 1f);
    }

    public static Rect2 MenuFrame(Control c, PresentRect r, string? title = null,
                                  string? subtitle = null, int? coins = null,
                                  int titleSize = 24, int smallSize = 14,
                                  bool refresh = false, Rect2? refreshRect = null,
                                  double timeS = 0.0, double coinPulse = 0.0)
    {
        DrawBackdrop(c, r);
        var win = new Rect2(ChestX, ChestY, ChestW, ChestH);
        DrawWindow(c, r, win);
        if (title != null)
            Text(c, r, title, ChestGridX, ChestY + 18f, 20, McTitle, shadow: false);
        return new Rect2(ChestGridX, ChestTopGridY, ChestSlotSize * 9f, ChestSlotSize * 6f);
    }

    public static void RefreshIcon(Control c, PresentRect r, Rect2 box, Color? color = null) =>
        McPixelIcons.Draw(c, r, "nether_star", box, 4f, color);
}
