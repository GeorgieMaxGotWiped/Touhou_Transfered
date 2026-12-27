using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 关底 Boss 击破后的「3 件选 1 件」奖励界面，逐函数对齐源版 `ui/boss_reward.py`：
///
///   · 从本面 BOSS_REWARD_POOLS 随机抽 3 件，三张竖卡横排（250 宽 / 22 间距 / y=150）
///   · 卡片内容：48px 图标 → 名称（24 号，放不下换 16 号）→「稀有度 · 类型」→
///     槽位行（可装备时）→ 买/卖价（黄）→ 属性（绿）→ lore 前三行（白，按 226 宽折行；
///     最多 9 行）；卡片高度按文字行数撑开（最低 250）
///   · 选中卡片：稀有度描边加粗到 3px + 左侧「>」+ 底部「按 Enter 确认领取」
///   · 鼠标悬停自动切选中（仅鼠标移动时）；点击已选中卡片 / 「确认领取」开确认框
///   · 确认框：确定 / 返回（←→ 选择、Enter 确认、Esc/X 取消）
///   · 确定后把物品加入本局背包 → 写回 RunState → 进休整界面（源版同一条链）
/// </summary>
public partial class BossRewardState : Control, IGameState
{
    private const float CardW = 250f;
    private const float CardGap = 22f;
    private const float CardY = 150f;
    private const float CardPad = 12f;
    private const int FontLarge = 36;
    private const int FontMedium = 24;
    private const int FontSmall = 16;

    private sealed class CardLayout
    {
        public int Index;
        public ItemDef Item = null!;
        public float X;
        public Rect2 Rect;
        public int NameSize;
        public float NameY;
        public float RarityY;
        public float ContentY;
        public float HintY;
        public float LineH;
        public List<(Color Color, string Text)> Lines = new();
    }

    private readonly GameRoot _root;
    private readonly RunState _run;
    private readonly int _stageNum;
    private readonly ItemInventory _inventory;
    private readonly List<ItemDef> _offer = new();

    private int _selected;
    private bool _confirming;
    private int _confirmChoice;
    private Vector2 _lastMouse = new(-1, -1);

    public BossRewardState(GameRoot root, RunState run, int stageNum, IReadOnlyList<string> pool)
    {
        _root = root;
        _run = run;
        _stageNum = stageNum;
        _inventory = run.Inventory ?? new ItemInventory(ItemData.Catalog);

        // 源版 random.sample(valid, min(3, len(valid)))
        List<ItemDef> valid = pool
            .Select(id => ItemData.Catalog.Get(id))
            .Where(item => item != null)
            .Select(item => item!)
            .ToList();
        int take = Math.Min(3, valid.Count);
        for (int i = 0; i < take; i++)
        {
            int pick = Random.Shared.Next(valid.Count);
            _offer.Add(valid[pick]);
            valid.RemoveAt(pick);
        }
    }

    public void Enter()
    {
        _root.UiLayer.AddChild(this);
        _root.Audio.StopMusic();
        _selected = 0;
        _confirming = false;
        _confirmChoice = 0;
    }

    public void Exit()
    {
        SaveInventory();
        QueueFree();
    }

    public void Pause() { }
    public void Resume() { }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    private void SaveInventory() => _run.SetInventory(_inventory, Math.Max(1, _stageNum));

    private PresentRect R => _root.Presenter.Rect;

    private float UiScale => (float)R.Scale;

    /// <summary>逻辑字号下的行高（源版 font.get_height()）。</summary>
    private float TextHeight(int size) =>
        FontService.Ui.GetHeight(Mathf.Max(1, Mathf.RoundToInt(size * UiScale))) / UiScale;

    private static Color C(int r, int g, int b, float a = 1f) => SkyblockUi.C(r, g, b, a);

    private static bool ConfirmPressed(InputService keys) =>
        keys.IsJustPressed(Key.Enter) || keys.IsJustPressed(Key.Z) || keys.IsJustPressed(Key.Space);

    // ---- 更新（源版 update / _update_confirm） ----

    public void Update(double dt)
    {
        InputService input = _root.Input;
        Vector2 mp = input.LogicalMouse;
        bool clicked = input.MouseClicked();

        if (_confirming)
        {
            UpdateConfirm(input, mp, clicked);
            QueueRedraw();
            return;
        }

        if (_offer.Count == 0)
        {
            // 池子为空（异常存档）：直接进休整，别卡死在空白页
            GoIntermission();
            return;
        }

        if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A))
            _selected = (_selected - 1 + _offer.Count) % _offer.Count;
        if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D))
            _selected = (_selected + 1) % _offer.Count;
        if (ConfirmPressed(input))
        {
            _confirming = true;
            _confirmChoice = 0;
            QueueRedraw();
            return;
        }

        // 鼠标：悬停选中卡片；单击已选中卡片或「确认领取」打开确认框
        bool moved = mp != _lastMouse;
        if (moved)
            _lastMouse = mp;
        if (!clicked && moved)
        {
            foreach (CardLayout lay in CardLayouts())
            {
                if (lay.Rect.HasPoint(mp))
                {
                    if (_selected != lay.Index)
                        _selected = lay.Index;
                    break;
                }
            }
        }
        if (clicked)
        {
            foreach (CardLayout lay in CardLayouts())
            {
                if (!lay.Rect.HasPoint(mp))
                    continue;
                if (_selected != lay.Index)
                {
                    _selected = lay.Index;
                }
                else
                {
                    _confirming = true;
                    _confirmChoice = 0;
                }
                break;
            }
            if (_confirming)
            {
                QueueRedraw();
                return;
            }
            if (ConfirmClaimRect().HasPoint(mp))
            {
                _confirming = true;
                _confirmChoice = 0;
            }
        }

        QueueRedraw();
    }

    private void UpdateConfirm(InputService input, Vector2 mp, bool clicked)
    {
        if (clicked)
        {
            List<Rect2> buttons = ConfirmButtonRects();
            for (int i = 0; i < buttons.Count; i++)
            {
                if (!buttons[i].HasPoint(mp))
                    continue;
                _confirmChoice = i;
                if (i == 0)
                    Claim();
                else
                    _confirming = false;
                return;
            }
            return;
        }

        if (input.IsJustPressed(Key.Escape) || input.IsJustPressed(Key.X))
        {
            _confirming = false;
            return;
        }
        if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A))
            _confirmChoice = (_confirmChoice - 1 + 2) % 2;
        if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D))
            _confirmChoice = (_confirmChoice + 1) % 2;
        if (ConfirmPressed(input))
        {
            if (_confirmChoice == 0)
                Claim();
            else
                _confirming = false;
        }
    }

    /// <summary>确定领取：入背包 → 写回本局 → 进休整。</summary>
    private void Claim()
    {
        ItemDef item = _offer[_selected];
        _inventory.AddItem(item.Id, 1);
        SaveInventory();
        GoIntermission();
    }

    private void GoIntermission()
    {
        _root.Machine.Switch(new IntermissionState(_root, _run, _stageNum, preStart: false));
    }

    // ---- 布局（源版 _card_layouts，命中区域与绘制共用） ----

    private List<CardLayout> CardLayouts()
    {
        var layouts = new List<CardLayout>();
        const float textW = CardW - CardPad * 2;
        float lineH = TextHeight(FontSmall) + 4f;

        for (int idx = 0; idx < _offer.Count; idx++)
        {
            ItemDef item = _offer[idx];
            float x = (DisplayOptions.LogicalWidth - (CardW * 3 + CardGap * 2)) / 2f + idx * (CardW + CardGap);

            float nameW = SkyblockUi.TextWidth(item.Name, FontMedium);
            int nameSize = nameW > textW ? FontSmall : FontMedium;
            float nameH = TextHeight(nameSize);

            var rawLines = new List<(Color Color, string Text)>();
            string priceText = PriceText(item);
            if (priceText.Length > 0)
                rawLines.Add((C(255, 255, 48), priceText));
            if (item.StatText.Length > 0)
                rawLines.Add((C(48, 255, 128), item.StatText));
            foreach (string lore in item.Lore.Take(3))
                rawLines.Add((C(255, 255, 255), lore));

            var textLines = new List<(Color Color, string Text)>();
            foreach ((Color color, string text) in rawLines)
            {
                foreach (string line in WrapText(text, textW))
                    textLines.Add((color, line));
            }
            List<(Color Color, string Text)> shown = textLines.Take(9).ToList();

            float rarityY = CardY + 78 + nameH + 4;
            float contentY = rarityY + TextHeight(FontSmall) + 4;
            if (item.Slot != null)
                contentY += TextHeight(FontSmall) + 4;

            // 行数要含 slot 那一行（绘制时先为 slot 前进一次）
            int lineCount = shown.Count + (item.Slot != null ? 1 : 0);
            float hintY = contentY + lineCount * lineH + 10f;
            float cardH = Math.Max(250f, hintY - CardY + 34f);

            layouts.Add(new CardLayout
            {
                Index = idx,
                Item = item,
                X = x,
                Rect = new Rect2(x, CardY, CardW, cardH),
                NameSize = nameSize,
                NameY = CardY + 78,
                RarityY = rarityY,
                ContentY = contentY,
                HintY = hintY,
                LineH = lineH,
                Lines = shown,
            });
        }
        return layouts;
    }

    private static Rect2 ConfirmClaimRect() =>
        new(DisplayOptions.LogicalWidth / 2f - 90f, 585f, 180f, 40f);

    private static Rect2 ConfirmBoxRect()
    {
        const float boxW = 620f;
        const float boxH = 220f;
        return new Rect2((DisplayOptions.LogicalWidth - boxW) / 2f, 280f, boxW, boxH);
    }

    private List<Rect2> ConfirmButtonRects()
    {
        string[] labels = { "确定", "返回" };
        const float gap = 48f;
        Rect2 box = ConfirmBoxRect();
        float totalW = labels.Sum(l => SkyblockUi.TextWidth(l, FontMedium) + 44f) + gap;
        float x = (DisplayOptions.LogicalWidth - totalW) / 2f;
        float y = box.Position.Y + box.Size.Y - 60f;
        var rects = new List<Rect2>();
        foreach (string label in labels)
        {
            float w = SkyblockUi.TextWidth(label, FontMedium) + 44f;
            rects.Add(new Rect2(x, y, w, 38f));
            x += w + gap;
        }
        return rects;
    }

    // ---- 文案工具（源版 _fmt_price / _price_text / _wrap_text） ----

    private static string FmtPrice(int value)
    {
        if (value <= 0)
            return "—";
        if (value >= 1000000000)
            return $"{Compact(value / 1000000000.0)}B";
        if (value >= 1000000)
            return $"{Compact(value / 1000000.0)}M";
        if (value >= 1000)
            return $"{Compact(value / 1000.0)}k";
        return value.ToString();
    }

    /// <summary>源版 "%g" 口径：整数不带小数，否则一位小数。</summary>
    private static string Compact(double v) =>
        Math.Abs(v - Math.Round(v)) < 1e-9 ? ((long)Math.Round(v)).ToString() : v.ToString("0.#");

    private static string PriceText(ItemDef item)
    {
        string buy = item.BuyPrice > 0 ? FmtPrice(item.BuyPrice) : "—";
        string sell = item.SellPrice > 0 ? FmtPrice(item.SellPrice) : "—";
        return $"买入 {buy}   卖出 {sell}";
    }

    /// <summary>源版 _wrap_text：按空格断词，超长单词逐字切。</summary>
    private static List<string> WrapText(string text, float maxWidth)
    {
        var lines = new List<string>();
        string cur = string.Empty;
        foreach (string rawWord in text.Split(' '))
        {
            string word = rawWord;
            if (word.Length == 0)
                continue;
            while (word.Length > 0)
            {
                string trial = (cur.Length > 0 ? cur + " " : string.Empty) + word;
                if (SkyblockUi.TextWidth(trial, FontSmall) <= maxWidth)
                {
                    cur = trial;
                    word = string.Empty;
                }
                else if (cur.Length > 0)
                {
                    lines.Add(cur);
                    cur = string.Empty;
                }
                else
                {
                    int cut = 1;
                    while (cut < word.Length &&
                           SkyblockUi.TextWidth(word[..(cut + 1)], FontSmall) <= maxWidth)
                        cut++;
                    lines.Add(word[..cut]);
                    word = word[cut..];
                }
            }
        }
        if (cur.Length > 0)
            lines.Add(cur);
        return lines;
    }

    // ---- 绘制（源版 draw / _draw_confirm） ----

    public override void _Draw()
    {
        PresentRect rect = R;
        if (rect.Scale <= 0.0)
            return;

        const float W = DisplayOptions.LogicalWidth;
        const float H = DisplayOptions.LogicalHeight;
        Vector2 mouse = _root.Input.LogicalMouse;

        SkyblockUi.Fill(this, rect, 0f, 0f, W, H, C(7, 10, 25));

        SkyblockUi.Text(this, rect, "Boss 奖励", W / 2f, 40f, FontLarge, C(255, 255, 48),
                        align: "center");
        SkyblockUi.Text(this, rect,
                        $"第 {_stageNum} 面关底 Boss 已被击破：从 3 件战利品中选择 1 件",
                        W / 2f, 90f, FontMedium, C(255, 255, 255), align: "center");

        foreach (CardLayout lay in CardLayouts())
        {
            ItemDef item = lay.Item;
            Rect2 panel = lay.Rect;
            bool selected = lay.Index == _selected;
            bool hover = panel.HasPoint(mouse) && !selected;
            Color rarity = SkyblockUi.RarityBg(item.Rarity);

            // 卡片底 / 稀有度外框（选中更粗）/ 悬停黄框
            SkyblockUi.Fill(this, rect, panel.Position.X, panel.Position.Y,
                            panel.Size.X, panel.Size.Y, C(10, 14, 26));
            SkyblockUi.Frame(this, rect, panel.Position.X, panel.Position.Y,
                             panel.Size.X, panel.Size.Y, rarity, selected ? 3f : 1f);
            if (hover)
                SkyblockUi.Frame(this, rect, panel.Position.X, panel.Position.Y,
                                 panel.Size.X, panel.Size.Y, C(255, 255, 48), 1f);

            if (selected)
                SkyblockUi.Text(this, rect, ">", lay.X - 24f,
                                panel.Position.Y + panel.Size.Y / 2f - 16f, FontLarge,
                                C(255, 255, 48));

            ItemIconCache.Draw(this, rect, item.Id,
                               new Rect2(lay.X + (CardW - 48f) / 2f, panel.Position.Y + 24f, 48f, 48f));

            SkyblockUi.Text(this, rect, item.Name, lay.X + CardW / 2f, lay.NameY,
                            lay.NameSize, rarity, align: "center");

            string typeLabel = ItemData.Catalog.ItemTypeLabels.GetValueOrDefault(item.ItemType, item.ItemType);
            SkyblockUi.Text(this, rect, $"{item.Rarity} · {typeLabel}",
                            lay.X + CardW / 2f, lay.RarityY, FontSmall, C(128, 128, 128),
                            align: "center");

            float ty = lay.ContentY;
            if (item.Slot != null)
            {
                SkyblockUi.Text(this, rect,
                                ItemData.Catalog.SlotLabels.GetValueOrDefault(item.Slot, item.Slot),
                                lay.X + CardW / 2f, ty, FontSmall, C(128, 128, 128),
                                align: "center");
                ty += TextHeight(FontSmall) + 4f;
            }
            foreach ((Color color, string line) in lay.Lines)
            {
                SkyblockUi.Text(this, rect, line, lay.X + CardW / 2f, ty, FontSmall, color,
                                align: "center");
                ty += lay.LineH;
            }

            if (selected)
                SkyblockUi.Text(this, rect, "按 Enter 确认领取", lay.X + CardW / 2f, lay.HintY,
                                FontMedium, C(255, 255, 48), align: "center");
        }

        Rect2 claim = ConfirmClaimRect();
        bool claimHover = claim.HasPoint(mouse);
        SkyblockUi.Fill(this, rect, claim.Position.X, claim.Position.Y, claim.Size.X, claim.Size.Y,
                        C(10, 14, 26));
        SkyblockUi.Frame(this, rect, claim.Position.X, claim.Position.Y, claim.Size.X, claim.Size.Y,
                         claimHover ? C(255, 255, 48) : C(128, 128, 128), claimHover ? 2f : 1f);
        SkyblockUi.Text(this, rect, "确认领取", claim.Position.X + claim.Size.X / 2f,
                        claim.Position.Y + (claim.Size.Y - FontMedium) / 2f, FontMedium,
                        claimHover ? C(255, 255, 48) : C(255, 255, 255), align: "center");

        SkyblockUi.Text(this, rect, "← → / A D：选择     Enter / Z / Space：确认领取",
                        W / 2f, H - 70f, FontSmall, C(48, 48, 48), align: "center");

        if (_confirming)
            DrawConfirm(rect);
    }

    private void DrawConfirm(PresentRect rect)
    {
        ItemDef item = _offer[_selected];
        const float W = DisplayOptions.LogicalWidth;

        // 半透明遮罩（源版走 hires 图层压在卡片之上）
        SkyblockUi.Fill(this, rect, 0f, 0f, W, DisplayOptions.LogicalHeight,
                        C(0, 0, 0, 150f / 255f));

        Rect2 box = ConfirmBoxRect();
        Color rarity = SkyblockUi.RarityBg(item.Rarity);
        SkyblockUi.Fill(this, rect, box.Position.X, box.Position.Y, box.Size.X, box.Size.Y,
                        C(10, 14, 26));
        SkyblockUi.Frame(this, rect, box.Position.X, box.Position.Y, box.Size.X, box.Size.Y,
                         rarity, 2f);

        SkyblockUi.Text(this, rect, "确定领取这件战利品吗？", W / 2f, box.Position.Y + 30f,
                        FontMedium, C(255, 255, 255), align: "center");
        SkyblockUi.Text(this, rect, item.Name, W / 2f, box.Position.Y + 72f, FontMedium,
                        rarity, align: "center");

        string[] labels = { "确定", "返回" };
        List<Rect2> buttons = ConfirmButtonRects();
        for (int i = 0; i < labels.Length; i++)
        {
            Rect2 button = buttons[i];
            bool selected = i == _confirmChoice;
            SkyblockUi.Frame(this, rect, button.Position.X, button.Position.Y,
                             button.Size.X, button.Size.Y,
                             selected ? C(255, 255, 48) : C(48, 48, 48), selected ? 2f : 1f);
            SkyblockUi.Text(this, rect, labels[i], button.Position.X + button.Size.X / 2f,
                            button.Position.Y + (38f - FontMedium) / 2f, FontMedium,
                            selected ? C(255, 255, 48) : C(128, 128, 128), align: "center");
        }

        SkyblockUi.Text(this, rect, "← → 选择　Enter / Z / Space：确认　Esc / X：取消",
                        W / 2f, box.Position.Y + box.Size.Y + 10f, FontSmall, C(48, 48, 48),
                        align: "center");
    }
}
