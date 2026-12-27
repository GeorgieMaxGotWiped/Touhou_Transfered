using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 符卡练习选择界面，逐函数对齐源版 `ui/practice.py::PracticeSelectState`：
///
///   · 左列 Boss（含分组表头「—— 第X面 ——」）、右列该 Boss 的符卡（含 Last Spell）
///   · ↑↓ 选择、←→ 切列表、Enter/Z/Space 开始、Esc/X/Backspace 返回
///   · 鼠标：悬停切选中、点击行选中、点击「▶ 开始练习」启动
///   · 两个半透明面板（黑 alpha 120）+ 选中行底色（60,60,22）
///   · 进场动效按「标题 → 左列 → 右列 → 摘要 → 按钮」分级（源版 Entrance 索引）
///
/// 条目表见 <see cref="PracticeCatalog"/>。
/// </summary>
public partial class PracticeSelectState : Control, IGameState
{
    private const int RowH = 30;
    private const int HeaderH = 26;
    private const int PaneY = 150;
    private const int PaneH = 440;

    private const int FontLarge = 36;
    private const int FontMedium = 24;
    private const int FontSmall = 16;

    private readonly GameRoot _root;
    private readonly List<PracticeEntry> _entries = PracticeCatalog.Entries;
    private readonly List<(string Kind, string Label, int Index)> _bossRows = new();
    private readonly Dictionary<int, int> _bossRowPos = new();

    private int _bossIndex;
    private int _cardIndex;
    private int _pane;          // 0=左侧 Boss 列表，1=右侧符卡列表
    private int _bossScroll;
    private int _cardScroll;
    private Vector2 _lastMouse = new(-1, -1);
    private readonly Entrance _intro = new();
    private Texture2D? _background;

    public PracticeSelectState(GameRoot root)
    {
        _root = root;
        BuildBossRows();
    }

    private void BuildBossRows()
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (i == 0 || _entries[i].Group != _entries[i - 1].Group)
                _bossRows.Add(("group", _entries[i].Group, -1));
            _bossRows.Add(("boss", _entries[i].BossName, i));
            _bossRowPos[i] = _bossRows.Count - 1;
        }
    }

    public void Enter()
    {
        _root.UiLayer.AddChild(this);
        _root.Audio.StopMusic();
        _background = AssetLibrary.LoadTexture("backgrounds/bg_0.png");
        _intro.Reset();
    }

    public void Exit() => QueueFree();
    public void Pause() { }
    public void Resume() { }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    private PresentRect R => _root.Presenter.Rect;

    private static Color C(int r, int g, int b, float a = 1f) =>
        new(r / 255f, g / 255f, b / 255f, a);

    // ---- 布局（源版 _boss_visible_rows / _card_visible_rows） ----

    private int VisibleRows => PaneH / RowH;

    private List<(int RowIdx, float Y, float H)> BossVisibleRows()
    {
        var rows = new List<(int, float, float)>();
        float rowY = PaneY;
        int end = Math.Min(_bossRows.Count, _bossScroll + VisibleRows + 1);
        for (int i = _bossScroll; i < end; i++)
        {
            if (rowY > PaneY + PaneH - RowH)
                break;
            (string kind, _, _) = _bossRows[i];
            float h = kind == "group" ? HeaderH : RowH;
            rows.Add((i, rowY, h));
            rowY += h;
        }
        return rows;
    }

    private List<(int CardIdx, float Y, float H)> CardVisibleRows()
    {
        var rows = new List<(int, float, float)>();
        float rowY = PaneY;
        List<(string Name, bool Last)> cards = _entries[_bossIndex].Cards;
        int end = Math.Min(cards.Count, _cardScroll + VisibleRows + 1);
        for (int ci = _cardScroll; ci < end; ci++)
        {
            if (rowY > PaneY + PaneH - RowH)
                break;
            rows.Add((ci, rowY, RowH));
            rowY += RowH;
        }
        return rows;
    }

    private static Rect2 PracticeStartRect() =>
        new(DisplayOptions.LogicalWidth / 2f - 90f, 684f, 180f, 36f);

    private static readonly Rect2 RecordRect = new(86, 684, 238, 36);
    private static readonly Rect2 FolderRect = new(636, 684, 304, 36);

    private void OpenRecords()
    {
        try
        {
            var folder = System.IO.Directory.CreateDirectory(_root.PracticeLog.Folder);
            if (OS.ShellOpen(folder.FullName) != Error.Ok)
                _root.ShowNotice("请在游戏目录打开 practice-records 文件夹");
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            _root.ShowNotice("无法打开 practice-records 文件夹");
        }
    }

    private static int ClampScroll(int scroll, int index, int visible)
    {
        if (index < scroll)
            return index;
        if (index >= scroll + visible)
            return index - visible + 1;
        return scroll;
    }

    private static string Elide(string text, int size, float maxWidth)
    {
        if (UiDraw.Measure(text, size) <= maxWidth)
            return text;
        string result = text;
        while (result.Length > 0 && UiDraw.Measure(result + "…", size) > maxWidth)
            result = result[..^1];
        return result + "…";
    }

    // ---- 更新（源版 update） ----

    public void Update(double dt)
    {
        _intro.Update(dt);
        InputService input = _root.Input;
        Vector2 mp = input.LogicalMouse;
        bool clicked = input.MouseClicked();

        if (input.IsJustPressed(Key.F6) || (clicked && RecordRect.HasPoint(mp)))
        {
            var log = _root.PracticeLog;
            log.Enabled = !log.Enabled;
            _root.ShowNotice(log.Enabled ? "已开启本地练习记录 · 自动保存到 practice-records" : "练习记录已关闭");
            QueueRedraw();
            return;
        }
        if (input.IsJustPressed(Key.F7) || (clicked && FolderRect.HasPoint(mp)))
        {
            OpenRecords();
            return;
        }

        if (input.IsJustPressed(Key.Escape) || input.IsJustPressed(Key.X) ||
            input.IsJustPressed(Key.Backspace))
        {
            _root.Audio.PlaySfx("cancel_menu");
            _root.Machine.Switch(new MainMenuState(_root));
            return;
        }

        PracticeEntry entry = _entries[_bossIndex];
        int cardCount = entry.Cards.Count;

        if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A))
            _pane = 0;
        if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D))
            _pane = 1;

        if (_pane == 0)
        {
            if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
            {
                _bossIndex = (_bossIndex - 1 + _entries.Count) % _entries.Count;
                _cardIndex = Math.Min(_cardIndex, _entries[_bossIndex].Cards.Count - 1);
            }
            else if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
            {
                _bossIndex = (_bossIndex + 1) % _entries.Count;
                _cardIndex = Math.Min(_cardIndex, _entries[_bossIndex].Cards.Count - 1);
            }
        }
        else
        {
            if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
                _cardIndex = (_cardIndex - 1 + cardCount) % cardCount;
            else if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
                _cardIndex = (_cardIndex + 1) % cardCount;
        }

        _bossScroll = ClampScroll(_bossScroll, _bossRowPos[_bossIndex], VisibleRows);
        _cardScroll = ClampScroll(_cardScroll, _cardIndex, VisibleRows);

        if (input.IsJustPressed(Key.Enter) || input.IsJustPressed(Key.Z) ||
            input.IsJustPressed(Key.Space))
        {
            Launch();
            return;
        }

        // 鼠标：悬停选择，点击列表行选中，点击「开始练习」启动
        bool moved = mp != _lastMouse;
        if (moved)
            _lastMouse = mp;
        if (moved)
        {
            foreach ((int rowIdx, float y, float h) in BossVisibleRows())
            {
                (string kind, _, int idx) = _bossRows[rowIdx];
                if (kind != "boss")
                    continue;
                if (!new Rect2(96f, y, 420f, h).HasPoint(mp))
                    continue;
                if (_bossIndex != idx)
                {
                    _bossIndex = idx;
                    _cardIndex = Math.Min(_cardIndex, _entries[idx].Cards.Count - 1);
                }
                _pane = 0;
                _bossScroll = ClampScroll(_bossScroll, _bossRowPos[idx], VisibleRows);
                break;
            }
            foreach ((int ci, float y, float h) in CardVisibleRows())
            {
                if (!new Rect2(540f, y, 390f, h).HasPoint(mp))
                    continue;
                _cardIndex = ci;
                _pane = 1;
                _cardScroll = ClampScroll(_cardScroll, ci, VisibleRows);
                break;
            }
        }
        if (clicked && PracticeStartRect().HasPoint(mp))
        {
            Launch();
            return;
        }

        QueueRedraw();
    }

    private void Launch()
    {
        PracticeEntry entry = _entries[_bossIndex];
        _root.Audio.PlaySfx("ok");
        _root.StartPractice(PracticeCatalog.MakeInfo(entry, _cardIndex, _bossIndex));
    }

    // ---- 绘制（源版 draw） ----

    public override void _Draw()
    {
        PresentRect rect = R;
        if (rect.Scale <= 0.0)
            return;

        const float W = DisplayOptions.LogicalWidth;
        const float H = DisplayOptions.LogicalHeight;
        Vector2 mouse = _root.Input.LogicalMouse;

        if (_background != null)
            DrawTextureRect(_background, UiDraw.Rect(rect, 0f, 0f, W, H), false);
        else
            UiDraw.FillRect(this, rect, 0f, 0f, W, H, C(4, 4, 16));

        // 标题
        (int alpha, float dy) = _intro.Item(0);
        UiDraw.TextCentered(this, rect, "符卡练习 Spell Practice", W / 2f, 52f - dy,
                            FontLarge, UiDraw.Yellow, alpha / 255f);

        PracticeEntry entry = _entries[_bossIndex];

        // ---- 左侧：Boss 列表 ----
        (alpha, dy) = _intro.Item(1.0);
        if (alpha <= 0)
            return;
        const float bx = 96f;
        const float bw = 420f;
        float panelY = PaneY - 40 - dy;
        FillAlpha(rect, bx - 10, panelY, bw + 20, PaneH + 56, 0f, 0f, 0f, 120 / 255f * (alpha / 255f));
        UiDraw.Text(this, rect, "选择 Boss", bx, PaneY - 34 - dy, FontMedium, UiDraw.White,
                    alpha / 255f);
        float rowY = PaneY - dy;
        foreach ((int rowIdx, float y, float h) in BossVisibleRows())
        {
            (string kind, string label, int idx) = _bossRows[rowIdx];
            if (y > PaneY + PaneH - RowH - dy)
                break;
            if (kind == "group")
            {
                UiDraw.Text(this, rect, "—— " + label + " ——", bx + 6, y, FontSmall,
                            UiDraw.Gray, alpha / 255f);
                rowY += HeaderH;
                continue;
            }

            bool selected = idx == _bossIndex;
            var rowRect = new Rect2(bx, y, bw, RowH);
            if (selected || rowRect.HasPoint(mouse))
                FillAlpha(rect, rowRect.Position.X, rowRect.Position.Y, rowRect.Size.X,
                          rowRect.Size.Y, 60 / 255f, 60 / 255f, 22 / 255f, alpha / 255f);
            UiDraw.Text(this, rect, label, bx + 26, y, FontMedium,
                        selected ? UiDraw.Yellow : UiDraw.White, alpha / 255f);
            if (selected)
                UiDraw.Text(this, rect, "> ", bx + 2, y, FontMedium, UiDraw.Yellow, alpha / 255f);
            rowY += RowH;
        }

        // ---- 右侧：符卡列表 ----
        (alpha, dy) = _intro.Item(1.6);
        const float cx = 540f;
        const float cw = 390f;
        FillAlpha(rect, cx - 10, PaneY - 40 - dy, cw + 20, PaneH + 56,
                  0f, 0f, 0f, 120 / 255f * (alpha / 255f));
        UiDraw.Text(this, rect, "选择符卡", cx, PaneY - 34 - dy, FontMedium, UiDraw.White,
                    alpha / 255f);
        rowY = PaneY - dy;
        List<(string Name, bool Last)> cards = entry.Cards;
        float maxTextW = cw - 26;
        foreach ((int ci, float y, float h) in CardVisibleRows())
        {
            if (y > PaneY + PaneH - RowH - dy)
                break;
            (string name, bool last) = cards[ci];
            bool selected = ci == _cardIndex;
            string label = last ? name + "（Last）" : name;
            var rowRect = new Rect2(cx, y, cw, RowH);
            if (selected || rowRect.HasPoint(mouse))
                FillAlpha(rect, rowRect.Position.X, rowRect.Position.Y, rowRect.Size.X,
                          rowRect.Size.Y, 60 / 255f, 60 / 255f, 22 / 255f, alpha / 255f);
            UiDraw.Text(this, rect, Elide(label, FontSmall, maxTextW), cx + 20, y + 6,
                        FontSmall, selected ? UiDraw.Yellow : UiDraw.White, alpha / 255f);
            if (selected)
                UiDraw.Text(this, rect, "> ", cx + 2, y + 6, FontSmall, UiDraw.Yellow,
                            alpha / 255f);
            rowY += RowH;
        }

        // ---- 底部信息 ----
        (alpha, dy) = _intro.Item(2.4);
        (string selName, bool selLast) = cards[_cardIndex];
        string selLabel = selName + (selLast ? "（Last Spell）" : string.Empty);
        string summary = Elide($"{entry.StageLabel} · {entry.BossName} · {selLabel}",
                               FontMedium, W - 120);
        UiDraw.TextCentered(this, rect, summary, W / 2f, 616f - dy, FontMedium, UiDraw.Green,
                            alpha / 255f);
        UiDraw.TextCentered(this, rect, "↑↓ 选择    ←→ 切换列表    Enter/Z 开始练习    Esc 返回",
                            W / 2f, 652f - dy, FontSmall, UiDraw.Gray, alpha / 255f);

        // 开始练习按钮
        (alpha, dy) = _intro.Item(2.9);
        if (alpha <= 0)
            return;
        Rect2 baseRect = PracticeStartRect();
        var startRect = new Rect2(baseRect.Position.X, baseRect.Position.Y - dy,
                                  baseRect.Size.X, baseRect.Size.Y);
        bool hover = baseRect.HasPoint(mouse);
        FillAlpha(rect, startRect.Position.X, startRect.Position.Y, startRect.Size.X,
                  startRect.Size.Y, 10 / 255f, 14 / 255f, 26 / 255f, alpha / 255f);
        UiDraw.OutlineRect(this, rect, startRect.Position.X, startRect.Position.Y,
                           startRect.Size.X, startRect.Size.Y,
                           WithAlpha(hover ? UiDraw.Yellow : UiDraw.Gray, alpha / 255f),
                           hover ? 2f : 1f);
        string btn = "▶ 开始练习";
        float textW = UiDraw.Measure(btn, FontMedium);
        UiDraw.Text(this, rect, btn, startRect.Position.X + (startRect.Size.X - textW) / 2f,
                    startRect.Position.Y + (startRect.Size.Y - FontMedium) / 2f, FontMedium,
                    WithAlpha(hover ? UiDraw.Yellow : UiDraw.White, alpha / 255f));

        var log = _root.PracticeLog;
        void DrawAction(Rect2 box, string label, Color ink)
        {
            bool active = box.HasPoint(mouse);
            FillAlpha(rect, box.Position.X, box.Position.Y - dy, box.Size.X, box.Size.Y,
                      .04f, .055f, .10f, .85f * alpha / 255f);
            UiDraw.TextCentered(this, rect, label, box.GetCenter().X, box.Position.Y + 8 - dy,
                                FontSmall, active ? UiDraw.Yellow : ink, alpha / 255f);
        }
        DrawAction(RecordRect, log.Enabled ? "[F6]  本地练习记录 · 开" : "[F6]  本地练习记录 · 关",
                   log.Enabled ? UiDraw.Green : UiDraw.White);
        DrawAction(FolderRect, $"[F7]  打开目录 · {log.Status}", UiDraw.White);
    }

    private void FillAlpha(PresentRect rect, float x, float y, float w, float h,
                           float r, float g, float b, float a) =>
        UiDraw.FillRect(this, rect, x, y, w, h, new Color(r, g, b, a));

    private static Color WithAlpha(Color color, float alpha) =>
        new(color.R, color.G, color.B, alpha);
}
