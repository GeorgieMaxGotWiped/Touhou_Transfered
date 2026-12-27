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
/// 仓库出征准备（居中 528×666 原版 Minecraft 双箱 + 右侧 Hypixel SkyBlock 计分板）：
///   · 顶部 9×5 仓库格 + Row 5 控制栏（翻页 / 筛选 / 排序 / 金币 / 返回 Esc / 清空 / 出发 N）
///   · 下方 9×4 出征行囊（36 格）
///   · 右侧多段彩色 SkyBlock 计分板 + 紧凑携带金币滑条与微调按钮（±1k / ±10k，Shift ×100）
/// </summary>
public partial class LoadoutState : Control, IGameState
{
    private const int GridCols = 9;
    private const int WarehouseRows = 5;
    private const int WarehousePageCap = GridCols * WarehouseRows; // 45
    private const int BagCap = GridCols * 4;                      // 36
    private const int CoinStep = 1000;
    private const int CoinShiftStep = 100000;

    private sealed class CarryStack
    {
        public string Id = string.Empty;
        public string? Prefix;
        public int Count;
    }

    private readonly GameRoot _root;
    private ItemInventory _warehouse = null!;
    private List<ItemStackEntry> _rawEntries = new();
    private List<ItemStackEntry> _filtered = new();
    private readonly List<CarryStack> _carried = new();

    private int _categoryIdx;
    private ItemSortMode _sortMode = ItemSortMode.RarityDesc;
    private int _page;
    private int _bagPage;
    private int _selected;
    private int _carriedCoins;
    private string _message = string.Empty;
    private int _messageTimer;
    private bool _coinDragging;
    private bool _keyboardTooltipActive;
    private Vector2 _lastMouse = new(-1, -1);
    private string _difficultyKey = Difficulties.DefaultKey;

    public LoadoutState(GameRoot root) => _root = root;

    public LoadoutState WithDifficulty(string key)
    {
        _difficultyKey = key;
        return this;
    }

    public void Enter()
    {
        _root.UiLayer.AddChild(this);
        _root.Audio.StopMusic();
        _warehouse = Warehouse.Load(ItemData.Catalog, ConfigPaths.WarehouseFile);
        _rawEntries = _warehouse.GetInventoryEntries();
        _categoryIdx = 0;
        _sortMode = ItemSortMode.RarityDesc;
        _page = 0;
        _bagPage = 0;
        _selected = 0;
        _coinDragging = false;
        _keyboardTooltipActive = false;
        _carriedCoins = 0;
        _carried.Clear();
        _message = string.Empty;
        _messageTimer = 0;
        RebuildFiltered();
    }

    public void Exit() => QueueFree();
    public void Pause() { }
    public void Resume() { }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    private void RebuildFiltered()
    {
        string cat = SkyblockLore.Categories[_categoryIdx].Key;
        _filtered = SkyblockLore.FilterAndSort(_rawEntries, cat, _sortMode);
        int totalPages = TotalPages();
        _page = Math.Clamp(_page, 0, Math.Max(0, totalPages - 1));
        _selected = _filtered.Count == 0 ? 0 : Math.Clamp(_selected, 0, _filtered.Count - 1);
    }

    private int TotalPages() => Math.Max(1, (_filtered.Count + WarehousePageCap - 1) / WarehousePageCap);
    private int BagPages() => Math.Max(1, (_carried.Count + BagCap - 1) / BagCap);

    // ---- 右侧金币调节面板几何（x = 754, w = 200） ----

    private static Rect2 CoinPanelRect() => new(SkyblockUi.ScoreboardX, 326f, SkyblockUi.ScoreboardW, 122f);
    private static Rect2 CoinTrackRect() => new(SkyblockUi.ScoreboardX + 10f, 364f, SkyblockUi.ScoreboardW - 20f, 10f);

    private Rect2 CoinHandleRect()
    {
        Rect2 track = CoinTrackRect();
        double ratio = _warehouse.Coins <= 0
            ? 0.0
            : Math.Clamp(_carriedCoins / (double)_warehouse.Coins, 0.0, 1.0);
        float hx = track.Position.X + (float)Math.Round(ratio * track.Size.X) - 6f;
        return new Rect2(hx, track.Position.Y - 4f, 12f, 18f);
    }

    private static (string Label, double Fraction, Rect2 Rect)[] CoinPresetDefs()
    {
        const float startX = SkyblockUi.ScoreboardX + 10f;
        const float y = 384f;
        const float w = 42f;
        const float h = 22f;
        const float gap = 4f;
        return new[]
        {
            ("0", 0.0, new Rect2(startX, y, w, h)),
            ("10%", 0.1, new Rect2(startX + (w + gap), y, w, h)),
            ("50%", 0.5, new Rect2(startX + (w + gap) * 2, y, w, h)),
            ("全部", 1.0, new Rect2(startX + (w + gap) * 3, y, w, h)),
        };
    }

    private static (string Label, int Delta, Rect2 Rect)[] CoinFineTuneDefs()
    {
        const float startX = SkyblockUi.ScoreboardX + 10f;
        const float y = 412f;
        const float w = 42f;
        const float h = 22f;
        const float gap = 4f;
        return new[]
        {
            ("-10k", -10000, new Rect2(startX, y, w, h)),
            ("-1k", -1000, new Rect2(startX + (w + gap), y, w, h)),
            ("+1k", 1000, new Rect2(startX + (w + gap) * 2, y, w, h)),
            ("+10k", 10000, new Rect2(startX + (w + gap) * 3, y, w, h)),
        };
    }

    private void SetCoinsFromMouseX(float mouseX)
    {
        if (_warehouse.Coins <= 0)
        {
            _carriedCoins = 0;
            return;
        }
        Rect2 track = CoinTrackRect();
        double ratio = Math.Clamp((mouseX - track.Position.X) / track.Size.X, 0.0, 1.0);
        _carriedCoins = (int)Math.Round(ratio * _warehouse.Coins);
    }

    // ---- 更新 ----

    public void Update(double dt)
    {
        InputService input = _root.Input;
        Vector2 mp = input.LogicalMouse;
        if (mp.DistanceTo(_lastMouse) > 1.5f)
        {
            _lastMouse = mp;
            _keyboardTooltipActive = false;
        }

        if (_messageTimer > 0)
        {
            _messageTimer--;
            if (_messageTimer <= 0)
                _message = string.Empty;
        }

        if (input.IsJustPressed(Key.Escape))
        {
            _root.Audio.PlaySfx("cancel_menu");
            _root.Machine.Switch(new MainMenuState(_root));
            return;
        }

        if (input.IsJustPressed(Key.N))
        {
            StartRun();
            return;
        }

        if (_filtered.Count > 0)
        {
            int nextSel = _selected;
            if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A))
                nextSel = (_selected - 1 + _filtered.Count) % _filtered.Count;
            if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D))
                nextSel = (_selected + 1) % _filtered.Count;
            if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
                nextSel = _selected - GridCols >= 0 ? _selected - GridCols : _selected;
            if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
                nextSel = _selected + GridCols < _filtered.Count ? _selected + GridCols : _selected;

            if (input.IsJustPressed(Key.Pageup) || input.WheelDirection < 0)
            {
                if (TotalPages() > 1)
                {
                    _page = (_page - 1 + TotalPages()) % TotalPages();
                    nextSel = Math.Min(_filtered.Count - 1, _page * WarehousePageCap);
                }
                else
                {
                    nextSel = (_selected - 1 + _filtered.Count) % _filtered.Count;
                }
            }
            if (input.IsJustPressed(Key.Pagedown) || input.WheelDirection > 0)
            {
                if (TotalPages() > 1)
                {
                    _page = (_page + 1) % TotalPages();
                    nextSel = Math.Min(_filtered.Count - 1, _page * WarehousePageCap);
                }
                else
                {
                    nextSel = (_selected + 1) % _filtered.Count;
                }
            }

            if (nextSel != _selected)
            {
                _selected = nextSel;
                _page = _selected / WarehousePageCap;
                _keyboardTooltipActive = true;
            }

            ItemStackEntry entry = _filtered[_selected];
            bool shift = input.IsDown(Key.Shift);
            bool confirm = input.IsJustPressed(Key.Enter) || input.IsJustPressed(Key.Z) ||
                           input.IsJustPressed(Key.Space);
            if (confirm)
            {
                if (shift) CarryAll(entry.Id, entry.Prefix);
                else CarryOne(entry.Id, entry.Prefix);
            }

            if (input.IsJustPressed(Key.X) || input.IsJustPressed(Key.C))
            {
                if (shift) UnloadAll(entry.Id, entry.Prefix);
                else UnloadOne(entry.Id, entry.Prefix);
            }
        }
        else if (input.IsJustPressed(Key.Enter) || input.IsJustPressed(Key.Z) ||
                 input.IsJustPressed(Key.Space))
        {
            SetMessage(_rawEntries.Count == 0 ? "仓库为空，可直接出发（N）" : "当前分类没有物品");
        }

        int step = input.IsDown(Key.Shift) ? CoinShiftStep : CoinStep;
        if (input.IsJustPressed(Key.Minus) || input.IsJustPressed(Key.KpSubtract))
            _carriedCoins = Math.Max(0, _carriedCoins - step);
        if (input.IsJustPressed(Key.Equal) || input.IsJustPressed(Key.KpAdd))
            _carriedCoins = Math.Min(_warehouse.Coins, _carriedCoins + step);

        HandleMouse();
        QueueRedraw();
    }

    private void HandleMouse()
    {
        InputService input = _root.Input;
        Vector2 mp = input.LogicalMouse;
        bool leftClick = input.MouseClicked(MouseButton.Left);
        bool rightClick = input.MouseClicked(MouseButton.Right);
        bool shift = input.IsDown(Key.Shift);

        if (_coinDragging)
        {
            if (input.MouseDown(MouseButton.Left))
                SetCoinsFromMouseX(mp.X);
            else
                _coinDragging = false;
            return;
        }

        if (!leftClick && !rightClick)
            return;

        // 1. 右侧金币滑条、预设与微调按钮
        if (leftClick)
        {
            if (CoinTrackRect().HasPoint(mp) || CoinHandleRect().HasPoint(mp))
            {
                SetCoinsFromMouseX(mp.X);
                _coinDragging = true;
                return;
            }

            foreach ((string _, double frac, Rect2 rect) in CoinPresetDefs())
            {
                if (!rect.HasPoint(mp)) continue;
                _carriedCoins = (int)Math.Round(_warehouse.Coins * frac);
                _root.Audio.PlaySfx("cursor", 0.5);
                return;
            }

            foreach ((string _, int delta, Rect2 rect) in CoinFineTuneDefs())
            {
                if (!rect.HasPoint(mp)) continue;
                int mult = shift ? 100 : 1;
                _carriedCoins = Math.Clamp(_carriedCoins + delta * mult, 0, _warehouse.Coins);
                _root.Audio.PlaySfx("cursor", 0.5);
                return;
            }
        }

        // 2. 顶部 9×5 仓库物品槽
        int start = _page * WarehousePageCap;
        int visCount = Math.Min(WarehousePageCap, Math.Max(0, _filtered.Count - start));
        for (int i = 0; i < visCount; i++)
        {
            Rect2 slotRect = SkyblockUi.ChestSlotRect(i / GridCols, i % GridCols);
            if (!slotRect.HasPoint(mp)) continue;

            _selected = start + i;
            ItemStackEntry entry = _filtered[_selected];
            if (leftClick)
            {
                if (shift) CarryAll(entry.Id, entry.Prefix);
                else CarryOne(entry.Id, entry.Prefix);
            }
            else if (rightClick)
            {
                if (shift) UnloadAll(entry.Id, entry.Prefix);
                else UnloadOne(entry.Id, entry.Prefix);
            }
            return;
        }

        // 3. Row 5 控制栏（0上一页 / 1筛选 / 2排序 / 3金币 / 4返回 / 5清空 / 7出发 / 8下一页）
        for (int col = 0; col < GridCols; col++)
        {
            Rect2 ctrlRect = SkyblockUi.ChestSlotRect(5, col);
            if (!ctrlRect.HasPoint(mp)) continue;

            switch (col)
            {
                case 0 when _page > 0:
                    _page--;
                    _selected = _page * WarehousePageCap;
                    _root.Audio.PlaySfx("cursor", 0.45);
                    break;
                case 1:
                    int delta = rightClick ? -1 : 1;
                    _categoryIdx = (_categoryIdx + delta + SkyblockLore.Categories.Length) % SkyblockLore.Categories.Length;
                    _page = 0;
                    _selected = 0;
                    RebuildFiltered();
                    _root.Audio.PlaySfx("cursor", 0.5);
                    break;
                case 2:
                    _sortMode = SkyblockLore.NextSort(_sortMode);
                    _page = 0;
                    _selected = 0;
                    RebuildFiltered();
                    _root.Audio.PlaySfx("cursor", 0.5);
                    break;
                case 3:
                    if (shift)
                        _carriedCoins = leftClick ? _warehouse.Coins : 0;
                    else
                    {
                        int step = Math.Max(1000, _warehouse.Coins / 10);
                        _carriedCoins = leftClick
                            ? Math.Min(_warehouse.Coins, _carriedCoins + step)
                            : Math.Max(0, _carriedCoins - step);
                    }
                    _root.Audio.PlaySfx("cursor", 0.5);
                    break;
                case 4:
                    _root.Audio.PlaySfx("cancel_menu");
                    _root.Machine.Switch(new MainMenuState(_root));
                    break;
                case 5:
                    if (_carried.Count > 0)
                    {
                        _carried.Clear();
                        _bagPage = 0;
                        _root.Audio.PlaySfx("cursor", 0.5);
                        SetMessage("已清空携带物品");
                    }
                    break;
                case 7:
                    StartRun();
                    break;
                case 8 when _page + 1 < TotalPages():
                    _page++;
                    _selected = _page * WarehousePageCap;
                    _root.Audio.PlaySfx("cursor", 0.45);
                    break;
            }
            return;
        }

        // 4. 下方 9×4 出征行囊槽位（Rows 6..9）
        int bStart = _bagPage * BagCap;
        int bVis = Math.Min(BagCap, Math.Max(0, _carried.Count - bStart));
        for (int i = 0; i < bVis; i++)
        {
            Rect2 slotRect = SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols);
            if (!slotRect.HasPoint(mp)) continue;

            CarryStack stack = _carried[bStart + i];
            if (rightClick || shift) UnloadAll(stack.Id, stack.Prefix);
            else UnloadOne(stack.Id, stack.Prefix);
            return;
        }
    }

    private CarryStack? FindCarry(string itemId, string? prefix) =>
        _carried.FirstOrDefault(s => s.Id == itemId && s.Prefix == prefix);

    private void CarryOne(string itemId, string? prefix)
    {
        ItemStackEntry? entry = _rawEntries.FirstOrDefault(e => e.Id == itemId && e.Prefix == prefix);
        if (entry == null)
        {
            SetMessage("仓库中没有该物品");
            return;
        }

        CarryStack? stack = FindCarry(itemId, prefix);
        if (stack == null)
        {
            _carried.Add(new CarryStack { Id = itemId, Prefix = prefix, Count = 1 });
            _bagPage = Math.Max(0, BagPages() - 1);
            _root.Audio.PlaySfx("cursor", 0.5);
            return;
        }

        if (stack.Count < entry.Count)
        {
            stack.Count++;
            _root.Audio.PlaySfx("cursor", 0.5);
        }
        else
        {
            SetMessage("仓库中没有更多该物品");
        }
    }

    private void CarryAll(string itemId, string? prefix)
    {
        ItemStackEntry? entry = _rawEntries.FirstOrDefault(e => e.Id == itemId && e.Prefix == prefix);
        if (entry == null) return;

        CarryStack? stack = FindCarry(itemId, prefix);
        if (stack == null)
        {
            _carried.Add(new CarryStack { Id = itemId, Prefix = prefix, Count = entry.Count });
            _bagPage = Math.Max(0, BagPages() - 1);
            _root.Audio.PlaySfx("cursor", 0.5);
        }
        else if (stack.Count < entry.Count)
        {
            stack.Count = entry.Count;
            _root.Audio.PlaySfx("cursor", 0.5);
        }
    }

    private void UnloadOne(string itemId, string? prefix)
    {
        CarryStack? stack = FindCarry(itemId, prefix);
        if (stack == null)
        {
            SetMessage("未携带该物品");
            return;
        }
        stack.Count--;
        if (stack.Count <= 0)
        {
            _carried.Remove(stack);
            _bagPage = Math.Clamp(_bagPage, 0, Math.Max(0, BagPages() - 1));
        }
        _root.Audio.PlaySfx("cursor", 0.5);
    }

    private void UnloadAll(string itemId, string? prefix)
    {
        CarryStack? stack = FindCarry(itemId, prefix);
        if (stack == null) return;
        _carried.Remove(stack);
        _bagPage = Math.Clamp(_bagPage, 0, Math.Max(0, BagPages() - 1));
        _root.Audio.PlaySfx("cursor", 0.5);
    }

    private void SetMessage(string text, int frames = 90)
    {
        _message = text;
        _messageTimer = frames;
    }

    private void StartRun()
    {
        foreach (CarryStack stack in _carried)
        {
            if (stack.Count > 0)
                _warehouse.RemoveItem(stack.Id, stack.Count, stack.Prefix);
        }
        _warehouse.Coins = Math.Max(0, _warehouse.Coins - _carriedCoins);
        Warehouse.Save(_warehouse, ConfigPaths.WarehouseFile);

        var runInventory = new ItemInventory(ItemData.Catalog);
        foreach (CarryStack stack in _carried)
        {
            if (stack.Count > 0)
                runInventory.AddItem(stack.Id, stack.Count, stack.Prefix);
        }
        runInventory.Coins = _carriedCoins;

        RunState run = RunState.Create(_root.Config.PlayerCharacter, _difficultyKey);
        run.SetInventory(runInventory);

        _root.Audio.PlaySfx("ok");
        _root.Machine.Switch(new IntermissionState(_root, run, 0, preStart: true));
    }

    // ---- 绘制 ----

    public override void _Draw()
    {
        PresentRect rect = _root.Presenter.Rect;
        if (rect.Scale <= 0.0)
            return;

        const float H = DisplayOptions.LogicalHeight;
        Vector2 mouse = _root.Input.LogicalMouse;

        // 1. 暗色 MC 遮罩背景 + 居中 528×666 原版双箱窗体
        SkyblockUi.DrawBackdrop(this, rect);
        var chestBox = new Rect2(SkyblockUi.ChestX, SkyblockUi.ChestY, SkyblockUi.ChestW, SkyblockUi.ChestH);
        SkyblockUi.DrawWindow(this, rect, chestBox);

        string catLabel = SkyblockLore.Categories[_categoryIdx].Label;
        string title = _categoryIdx == 0 ? "Warehouse · 仓库出征" : $"Warehouse · {catLabel}";
        SkyblockUi.Text(this, rect, title, SkyblockUi.ChestGridX + 2f, SkyblockUi.ChestY + 18f,
                        20, SkyblockUi.McTitle, shadow: false);
        if (TotalPages() > 1)
        {
            SkyblockUi.Text(this, rect, $"第 {_page + 1}/{TotalPages()} 页",
                            SkyblockUi.ChestGridX + SkyblockUi.ChestSlotSize * 9f - 2f,
                            SkyblockUi.ChestY + 23f, 13, SkyblockUi.McSubTitle, shadow: false, align: "right");
        }

        // 2. 顶部 9×5 仓库格
        int start = _page * WarehousePageCap;
        int visCount = Math.Min(WarehousePageCap, Math.Max(0, _filtered.Count - start));
        ItemStackEntry? hoveredEntry = null;

        for (int row = 0; row < WarehouseRows; row++)
        {
            for (int col = 0; col < GridCols; col++)
            {
                int i = row * GridCols + col;
                Rect2 box = SkyblockUi.ChestSlotRect(row, col);
                if (i >= visCount)
                {
                    SkyblockUi.DrawChestSlot(this, rect, box);
                    continue;
                }

                ItemStackEntry entry = _filtered[start + i];
                int carried = FindCarry(entry.Id, entry.Prefix)?.Count ?? 0;
                int remain = Math.Max(0, entry.Count - carried);
                bool hover = box.HasPoint(mouse);
                if (hover) hoveredEntry = entry;

                SkyblockUi.DrawChestSlot(this, rect, box,
                    hover: hover,
                    selected: _keyboardTooltipActive && start + i == _selected,
                    rarityUnderline: SkyblockUi.RarityBg(entry.Item.Rarity),
                    reforged: entry.Prefix != null,
                    carriedCount: carried,
                    dimmed: remain <= 0);
                ItemIconCache.Draw(this, rect, entry.Id, box, 5f);
                SkyblockUi.CountBadge(this, rect, box, remain, 14);
            }
        }

        // 3. Row 5 控制栏
        int hoveredCtrlCol = -1;
        for (int col = 0; col < GridCols; col++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(5, col);
            bool hover = box.HasPoint(mouse);
            (string? icon, string? tag) = col switch
            {
                0 when _page > 0 => ("arrow_left", null),
                1 => ("hopper", null),
                2 => ("book", null),
                3 => ("gold_ingot", null),
                4 => ("barrier", "Esc"),
                5 => ("bag", null),
                7 => ("nether_star", "N"),
                8 when _page + 1 < TotalPages() => ("arrow_right", null),
                _ => ((string?)null, (string?)null),
            };

            if (icon == null)
            {
                SkyblockUi.DrawChestSlot(this, rect, box, pane: "pane_black");
                continue;
            }

            if (hover) hoveredCtrlCol = col;
            SkyblockUi.DrawChestSlot(this, rect, box,
                hover: hover,
                activeTab: col == 1 && _categoryIdx > 0,
                dimmed: col == 5 && _carried.Count == 0);
            McPixelIcons.Draw(this, rect, icon, box, 6f);
            if (tag != null)
                SkyblockUi.DrawSlotHotkey(this, rect, box, tag);
        }

        // 4. 中间 "出征行囊" 标签 + 统计
        int totalCarried = _carried.Sum(s => s.Count);
        SkyblockUi.Text(this, rect, "出征行囊", SkyblockUi.ChestGridX + 2f, SkyblockUi.ChestInvLabelY,
                        18, SkyblockUi.McTitle, shadow: false);
        SkyblockUi.Text(this, rect, $"已携带 {_carried.Count} 类 · {totalCarried} 件",
                        SkyblockUi.ChestGridX + SkyblockUi.ChestSlotSize * 9f - 2f,
                        SkyblockUi.ChestInvLabelY + 4f, 13, SkyblockUi.McSubTitle, shadow: false, align: "right");

        // 5. 下方 9×3 + 9×1 出征行囊
        int bStart = _bagPage * BagCap;
        int bVis = Math.Min(BagCap, Math.Max(0, _carried.Count - bStart));
        CarryStack? hoveredCarry = null;

        for (int i = 0; i < BagCap; i++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols);
            if (i >= bVis)
            {
                SkyblockUi.DrawChestSlot(this, rect, box);
                continue;
            }

            CarryStack stack = _carried[bStart + i];
            ItemDef? item = ItemData.Catalog.Get(stack.Id);
            bool hover = box.HasPoint(mouse);
            if (hover) hoveredCarry = stack;

            SkyblockUi.DrawChestSlot(this, rect, box,
                hover: hover,
                rarityUnderline: item != null ? SkyblockUi.RarityBg(item.Rarity) : null,
                reforged: stack.Prefix != null);
            ItemIconCache.Draw(this, rect, stack.Id, box, 5f);
            SkyblockUi.CountBadge(this, rect, box, stack.Count, 14);
        }

        // 6. 右侧多段彩色 SkyBlock 计分板 + 紧凑金币调节板
        DrawScoreboardAndCoinBar(rect, mouse, totalCarried);

        // 7. 底部按键提示
        SkyblockUi.Text(this, rect,
                        "左键携带 · 右键卸下 · Shift整组 · -/=调整金币 · N进入休整 · Esc返回",
                        SkyblockUi.ChestX + SkyblockUi.ChestW / 2f, H - 22f,
                        12, SkyblockUi.C(150, 150, 165), shadow: true, align: "center");

        // 8. 提示条
        if (_message.Length > 0)
        {
            float mw = Math.Min(480f, SkyblockUi.TextWidth(_message, 14, (float)rect.Scale) + 32f);
            var msgBox = new Rect2(SkyblockUi.ChestX + (SkyblockUi.ChestW - mw) / 2f, H - 56f, mw, 28f);
            SkyblockUi.DrawDarkPanel(this, rect, msgBox, SkyblockUi.McTextGreen, SkyblockUi.C(24, 96, 36));
            SkyblockUi.TextCenteredInBox(this, rect, msgBox, _message, 14, SkyblockUi.McTextGreen);
        }

        // 9. 悬浮 Tooltip
        if (hoveredEntry != null)
        {
            int cCount = FindCarry(hoveredEntry.Id, hoveredEntry.Prefix)?.Count ?? 0;
            int rem = Math.Max(0, hoveredEntry.Count - cCount);
            SkyblockUi.ItemTooltip(this, rect, mouse,
                SkyblockLore.BuildTooltipLines(_warehouse, hoveredEntry.Item, hoveredEntry.Prefix,
                    count: rem, carried: cCount,
                    actionHint: "左键携带 +1 · 右键卸下 -1 · Shift整组!"));
        }
        else if (hoveredCarry != null)
        {
            ItemDef? item = ItemData.Catalog.Get(hoveredCarry.Id);
            if (item != null)
            {
                SkyblockUi.ItemTooltip(this, rect, mouse,
                    SkyblockLore.BuildTooltipLines(_warehouse, item, hoveredCarry.Prefix,
                        carried: hoveredCarry.Count,
                        actionHint: "左键卸下 -1 · 右键/Shift整组卸下!"));
            }
        }
        else if (hoveredCtrlCol >= 0)
        {
            DrawControlTooltip(rect, mouse, hoveredCtrlCol);
        }
        else if (_keyboardTooltipActive && _filtered.Count > 0 && _selected < _filtered.Count)
        {
            ItemStackEntry sel = _filtered[_selected];
            int idxInPage = _selected - start;
            if (idxInPage >= 0 && idxInPage < WarehousePageCap)
            {
                Rect2 slotBox = SkyblockUi.ChestSlotRect(idxInPage / GridCols, idxInPage % GridCols);
                int cCount = FindCarry(sel.Id, sel.Prefix)?.Count ?? 0;
                SkyblockUi.ItemTooltip(this, rect,
                    new Vector2(slotBox.Position.X + slotBox.Size.X, slotBox.Position.Y + 12f),
                    SkyblockLore.BuildTooltipLines(_warehouse, sel.Item, sel.Prefix,
                        count: Math.Max(0, sel.Count - cCount), carried: cCount,
                        actionHint: "Enter携带 · X卸下 · Shift整组!"));
            }
        }
    }

    private void DrawControlTooltip(PresentRect rect, Vector2 mouse, int col)
    {
        List<(string, Color)> lines = col switch
        {
            0 => SkyblockLore.BuildMenuButtonTooltip("上一页", SkyblockUi.McTextGreen,
                new[] { ($"前往第 {_page} 页", SkyblockUi.McTextGray) }, "左键翻页!"),
            1 => SkyblockLore.BuildMenuButtonTooltip($"分类筛选：{SkyblockLore.Categories[_categoryIdx].Label}",
                SkyblockUi.McTextGreen,
                new[]
                {
                    ("过滤仓库内显示的物品类型", SkyblockUi.McTextGray),
                    ($"当前匹配：{_filtered.Count} 类", SkyblockUi.McTextAqua),
                }, "左键/右键切换分类!"),
            2 => SkyblockLore.BuildMenuButtonTooltip($"排序方式：{SkyblockLore.SortLabel(_sortMode)}",
                SkyblockUi.McTextAqua,
                new[] { ("在 稀有度 / 名称 / 数量 之间切换排序", SkyblockUi.McTextGray) }, "点击切换排序!"),
            3 => SkyblockLore.BuildMenuButtonTooltip("携带金币", SkyblockUi.CoinGold,
                new[]
                {
                    ($"本次携带：{_carriedCoins:N0} Coins", SkyblockUi.CoinGold),
                    ($"仓库余额：{_warehouse.Coins - _carriedCoins:N0} Coins", SkyblockUi.McTextGray),
                }, "左键 +10% · 右键 -10% · Shift全带/清零!"),
            4 => SkyblockLore.BuildMenuButtonTooltip("返回主菜单 (Esc)", SkyblockUi.McTextRed,
                new[] { ("放弃本次出征准备并返回主菜单", SkyblockUi.McTextGray) }, "点击或按 Esc 返回!"),
            5 => SkyblockLore.BuildMenuButtonTooltip("清空行囊", SkyblockUi.McTextRed,
                new[] { ("将已选携带的物资全部退回仓库", SkyblockUi.McTextGray) },
                _carried.Count > 0 ? "点击清空!" : "当前未携带物品"),
            7 => SkyblockLore.BuildMenuButtonTooltip("出发 · 进入休整 (N)", SkyblockUi.McTextGreen,
                new[]
                {
                    ("扣减所选物资与金币进入出发前休整", SkyblockUi.McTextGray),
                    ("未携带的物品将继续留在仓库中", SkyblockUi.McTextGray),
                }, "点击或按 N 进入休整!"),
            8 => SkyblockLore.BuildMenuButtonTooltip("下一页", SkyblockUi.McTextGreen,
                new[] { ($"前往第 {_page + 2} 页", SkyblockUi.McTextGray) }, "左键翻页!"),
            _ => new List<(string, Color)>(),
        };

        if (lines.Count > 0)
            SkyblockUi.ItemTooltip(this, rect, mouse, lines);
    }

    private void DrawScoreboardAndCoinBar(PresentRect rect, Vector2 mouse, int totalCarried)
    {
        PlayerCharacterInfo chara = PlayerCharacters.Get(_root.Config.PlayerCharacter);
        Color charaCol = new(chara.ColorR / 255f, chara.ColorG / 255f, chara.ColorB / 255f);
        DifficultyInfo diff = Difficulties.All.FirstOrDefault(d => d.Key == _difficultyKey) ?? Difficulties.All[0];

        var sbLines = new List<(string Text, Color Color)[]>
        {
            new[] { ("出征准备 · 仓库", SkyblockUi.McTextGray) },
            new[] { ("⏣ 星街仓库", SkyblockUi.McTextAqua) },
            Array.Empty<(string, Color)>(),
            new[] { ("Purse: ", Colors.White), ($"{_warehouse.Coins - _carriedCoins:N0}", SkyblockUi.CoinGold) },
            new[] { ("携带: ", Colors.White), ($"{_carriedCoins:N0}", _carriedCoins > 0 ? SkyblockUi.McTextGreen : SkyblockUi.McTextGray) },
            Array.Empty<(string, Color)>(),
            new[] { ("自机: ", SkyblockUi.McTextGray), (chara.Label, charaCol) },
            new[] { ("难度: ", SkyblockUi.McTextGray), (diff.Label, SkyblockUi.McTextGreen) },
            new[] { ("行囊: ", SkyblockUi.McTextGray), ($"{_carried.Count}类 / {totalCarried}件", Colors.White) },
        };
        SkyblockUi.DrawScoreboardRich(this, rect, "SKYBLOCK", sbLines, topY: 78f);

        // 金币快捷调节小面板
        Rect2 panel = CoinPanelRect();
        SkyblockUi.Fill(this, rect, panel.Position.X, panel.Position.Y, panel.Size.X, panel.Size.Y,
                        SkyblockUi.C(0, 0, 0, 0.50f));
        SkyblockUi.Frame(this, rect, panel.Position.X, panel.Position.Y, panel.Size.X, panel.Size.Y,
                         SkyblockUi.C(82, 82, 92, 0.85f), 1f);

        McPixelIcons.Draw(this, rect, "coin", new Rect2(panel.Position.X + 10f, panel.Position.Y + 9f, 16f, 16f));
        SkyblockUi.Text(this, rect, $"携带金币：{_carriedCoins:N0}",
                        panel.Position.X + 30f, panel.Position.Y + 9f, 13, SkyblockUi.CoinGold);

        Rect2 track = CoinTrackRect();
        SkyblockUi.Fill(this, rect, track.Position.X, track.Position.Y, track.Size.X, track.Size.Y,
                        SkyblockUi.C(24, 24, 30));
        SkyblockUi.Frame(this, rect, track.Position.X, track.Position.Y, track.Size.X, track.Size.Y,
                         SkyblockUi.McShadow, 1f);

        double ratio = _warehouse.Coins > 0
            ? Math.Clamp(_carriedCoins / (double)_warehouse.Coins, 0.0, 1.0)
            : 0.0;
        if (ratio > 0.0)
        {
            float fw = Math.Max(2f, (float)(track.Size.X * ratio));
            SkyblockUi.Fill(this, rect, track.Position.X + 1f, track.Position.Y + 1f,
                            fw - 2f, track.Size.Y - 2f, SkyblockUi.CoinGold);
        }

        Rect2 handle = CoinHandleRect();
        bool hot = _coinDragging || handle.HasPoint(mouse);
        SkyblockUi.DrawMcButton(this, rect, handle, string.Empty, 12, McButtonStyle.Chip,
            selected: hot, hover: hot);

        foreach ((string label, double frac, Rect2 btnRect) in CoinPresetDefs())
        {
            bool active = _warehouse.Coins > 0
                ? Math.Abs(_carriedCoins - (int)Math.Round(_warehouse.Coins * frac)) <= 1
                : frac == 0.0;
            SkyblockUi.DrawMcButton(this, rect, btnRect, label, 12, McButtonStyle.Chip,
                enabled: _warehouse.Coins > 0 || frac == 0.0,
                selected: active, hover: btnRect.HasPoint(mouse));
        }

        bool shiftHeld = _root.Input.IsDown(Key.Shift);
        foreach ((string rawLabel, int delta, Rect2 btnRect) in CoinFineTuneDefs())
        {
            string label = shiftHeld
                ? (delta > 0 ? (delta >= 10000 ? "+1M" : "+100k") : (delta <= -10000 ? "-1M" : "-100k"))
                : rawLabel;
            bool canClick = delta > 0 ? _carriedCoins < _warehouse.Coins : _carriedCoins > 0;
            SkyblockUi.DrawMcButton(this, rect, btnRect, label, 11, McButtonStyle.Chip,
                enabled: canClick, hover: btnRect.HasPoint(mouse));
        }
    }
}
