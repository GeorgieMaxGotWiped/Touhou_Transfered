using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

public partial class IntermissionState
{
    private const int InvTopCap = GridCols * 4; // 36 (Rows 1..4)

    private List<ItemStackEntry> FilteredInventoryEntries()
    {
        string cat = SkyblockLore.Categories[_invCatIdx].Key;
        return SkyblockLore.FilterAndSort(_inventory.GetInventoryEntries(), cat, _invSort);
    }

    private int InvItemsPerPage() => _storageMode ? InvTopCap + InvCap : InvTopCap + 27;

    private int InvHopperCol() => _storageMode ? 3 : 5;
    private int InvSortCol() => _storageMode ? 5 : 6;

    private void UpdateInventoryPage(InputService input)
    {
        List<ItemStackEntry> entries = FilteredInventoryEntries();
        if (entries.Count == 0)
        {
            if (ConfirmPressed(input))
                SetMessage($"{_bagName}中没有匹配物品");
            return;
        }

        int perPage = InvItemsPerPage();
        int totalPages = Math.Max(1, (entries.Count + perPage - 1) / perPage);
        _invSelected = Math.Clamp(_invSelected, 0, entries.Count - 1);

        int nextSel = _invSelected;
        if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A))
            nextSel = (_invSelected - 1 + entries.Count) % entries.Count;
        if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D))
            nextSel = (_invSelected + 1) % entries.Count;
        if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
            nextSel = _invSelected - GridCols >= 0 ? _invSelected - GridCols : _invSelected;
        if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
            nextSel = _invSelected + GridCols < entries.Count ? _invSelected + GridCols : _invSelected;

        if (input.IsJustPressed(Key.Pageup) || input.WheelDirection < 0)
        {
            if (totalPages > 1)
            {
                _invPage = (_invPage - 1 + totalPages) % totalPages;
                nextSel = Math.Min(entries.Count - 1, _invPage * perPage);
            }
            else
                nextSel = (_invSelected - 1 + entries.Count) % entries.Count;
        }
        if (input.IsJustPressed(Key.Pagedown) || input.WheelDirection > 0)
        {
            if (totalPages > 1)
            {
                _invPage = (_invPage + 1) % totalPages;
                nextSel = Math.Min(entries.Count - 1, _invPage * perPage);
            }
            else
                nextSel = (_invSelected + 1) % entries.Count;
        }

        if (nextSel != _invSelected)
        {
            _invSelected = nextSel;
            _invPage = _invSelected / perPage;
            _keyboardTooltipActive = true;
        }

        if (!_storageMode && ConfirmPressed(input))
        {
            EquipOrUnequip(entries[_invSelected]);
            List<ItemStackEntry> refreshed = FilteredInventoryEntries();
            _invSelected = refreshed.Count == 0 ? 0 : Math.Clamp(_invSelected, 0, refreshed.Count - 1);
            _invPage = refreshed.Count == 0 ? 0 : _invSelected / perPage;
        }
    }

    private void MouseInventoryClick(Vector2 mp, bool leftClick, bool rightClick)
    {
        List<ItemStackEntry> entries = FilteredInventoryEntries();
        int perPage = InvItemsPerPage();
        int totalPages = Math.Max(1, (entries.Count + perPage - 1) / perPage);

        // 1. Row 0 工具图标（分类漏斗 / 排序书本）
        if (SkyblockUi.ChestSlotRect(0, InvHopperCol()).HasPoint(mp))
        {
            int delta = rightClick ? -1 : 1;
            _invCatIdx = (_invCatIdx + delta + SkyblockLore.Categories.Length) % SkyblockLore.Categories.Length;
            _invPage = 0;
            _invSelected = 0;
            _root.Audio.PlaySfx("cursor", 0.5);
            return;
        }
        if (SkyblockUi.ChestSlotRect(0, InvSortCol()).HasPoint(mp))
        {
            _invSort = SkyblockLore.NextSort(_invSort);
            _invPage = 0;
            _invSelected = 0;
            _root.Audio.PlaySfx("cursor", 0.5);
            return;
        }

        // 2. Row 5 控制与分页槽
        if (leftClick)
        {
            if (_invPage > 0 && SkyblockUi.ChestSlotRect(5, 0).HasPoint(mp))
            {
                _invPage--;
                _invSelected = _invPage * perPage;
                return;
            }
            if (_invPage + 1 < totalPages && SkyblockUi.ChestSlotRect(5, 8).HasPoint(mp))
            {
                _invPage++;
                _invSelected = _invPage * perPage;
                return;
            }

            if (totalPages > 1)
            {
                int maxPagePanes = _storageMode ? 3 : 2;
                for (int p = 0; p < Math.Min(totalPages, maxPagePanes); p++)
                {
                    if (!SkyblockUi.ChestSlotRect(5, 1 + p).HasPoint(mp)) continue;
                    _invPage = p;
                    _invSelected = p * perPage;
                    return;
                }
            }

            if (_storageMode)
            {
                if (SkyblockUi.ChestSlotRect(5, 4).HasPoint(mp)) { GoMenu(); return; }
            }
            else
            {
                if (SkyblockUi.ChestSlotRect(5, 3).HasPoint(mp)) { OpenConfirm("extract"); return; }
                if (SkyblockUi.ChestSlotRect(5, 4).HasPoint(mp)) { OpenConfirm(_preStart ? "extract" : "exit"); return; }
                if (SkyblockUi.ChestSlotRect(5, 5).HasPoint(mp)) { OpenConfirm("next"); return; }
            }
        }

        // 3. 顶部 Rows 1..4（36 格）
        int start = _invPage * perPage;
        for (int i = 0; i < InvTopCap; i++)
        {
            int idx = start + i;
            if (idx >= entries.Count) break;
            Rect2 box = SkyblockUi.ChestSlotRect(1 + i / GridCols, i % GridCols);
            if (!box.HasPoint(mp)) continue;
            _invSelected = idx;
            if (!_storageMode)
                EquipOrUnequip(entries[idx]);
            return;
        }

        // 4. 下方 Inventory（仓库模式 36 格续页；休整模式 27 格续页 + 热键栏 6 装备槽）
        int botBagSlots = _storageMode ? InvCap : 27;
        for (int i = 0; i < botBagSlots; i++)
        {
            int idx = start + InvTopCap + i;
            if (idx >= entries.Count) break;
            Rect2 box = SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols);
            if (!box.HasPoint(mp)) continue;
            _invSelected = idx;
            if (!_storageMode)
                EquipOrUnequip(entries[idx]);
            return;
        }

        if (!_storageMode)
        {
            for (int col = 0; col < ItemCatalog.EquipmentSlots.Length; col++)
            {
                if (!SkyblockUi.ChestSlotRect(9, col).HasPoint(mp)) continue;
                string slot = ItemCatalog.EquipmentSlots[col];
                if (_inventory.UnequipSlot(slot))
                {
                    SaveInventory();
                    SetMessage($"已卸下 {ItemData.Catalog.SlotLabels.GetValueOrDefault(slot, slot)}");
                    _root.Audio.PlaySfx("cursor", 0.5);
                }
                return;
            }
        }
    }

    private void DrawInventoryPage()
    {
        Vector2 mouse = Mouse;

        if (_storageMode)
        {
            DrawTopTabRow(false,
                (3, "hopper", _invCatIdx > 0, false),
                (4, "ender_chest", false, false),
                (5, "book", false, false));
        }
        else
        {
            DrawTopTabRow(false,
                (5, "hopper", _invCatIdx > 0, false),
                (6, "book", false, false));
        }

        List<ItemStackEntry> entries = FilteredInventoryEntries();
        int perPage = InvItemsPerPage();
        int totalPages = Math.Max(1, (entries.Count + perPage - 1) / perPage);
        _invPage = Math.Clamp(_invPage, 0, totalPages - 1);
        _invSelected = entries.Count == 0 ? 0 : Math.Clamp(_invSelected, 0, entries.Count - 1);
        int start = _invPage * perPage;

        // 1. 顶部 Rows 1..4 (36 格)
        for (int i = 0; i < InvTopCap; i++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(1 + i / GridCols, i % GridCols);
            int idx = start + i;
            if (idx >= entries.Count)
            {
                SkyblockUi.DrawChestSlot(this, R, box);
                continue;
            }
            ItemStackEntry e = entries[idx];
            SkyblockUi.DrawChestSlot(this, R, box,
                hover: box.HasPoint(mouse),
                selected: _keyboardTooltipActive && idx == _invSelected,
                rarityUnderline: SkyblockUi.RarityBg(e.Item.Rarity),
                equipped: e.EquippedSlot != null,
                reforged: e.Prefix != null);
            ItemIconCache.Draw(this, R, e.Id, box, 5f);
            SkyblockUi.CountBadge(this, R, box, e.Count, 14);
        }

        // 2. Row 5 SkyBlock 分页与控制栏
        int maxPagePanes = _storageMode ? 3 : 2;
        for (int col = 0; col < GridCols; col++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(5, col);
            bool hover = box.HasPoint(mouse);

            if (col == 0 && _invPage > 0)
            {
                SkyblockUi.DrawChestSlot(this, R, box, hover: hover);
                McPixelIcons.Draw(this, R, "arrow_left", box, 6f);
                continue;
            }
            if (col == 8 && _invPage + 1 < totalPages)
            {
                SkyblockUi.DrawChestSlot(this, R, box, hover: hover);
                McPixelIcons.Draw(this, R, "arrow_right", box, 6f);
                continue;
            }

            if (totalPages > 1 && col >= 1 && col <= Math.Min(totalPages, maxPagePanes))
            {
                int pageIdx = col - 1;
                SkyblockUi.DrawChestSlot(this, R, box,
                    hover: hover,
                    activeTab: _invPage == pageIdx,
                    pane: "pane_purple");
                SkyblockUi.Text(this, R, (pageIdx + 1).ToString(),
                                box.Position.X + box.Size.X - 5f, box.Position.Y + box.Size.Y - 19f,
                                14, Colors.White, shadow: true, align: "right");
                continue;
            }

            string? ctrl = null;
            string? hotkeyTag = null;
            if (_storageMode && col == 4)
            {
                ctrl = "barrier";
                hotkeyTag = "Esc";
            }
            else if (!_storageMode)
            {
                ctrl = col switch
                {
                    3 => "ender_pearl",
                    4 => "barrier",
                    5 => "nether_star",
                    _ => null,
                };
                hotkeyTag = col switch
                {
                    3 => "B",
                    4 => "Esc",
                    5 => "N",
                    _ => null,
                };
            }

            if (ctrl != null)
            {
                SkyblockUi.DrawChestSlot(this, R, box, hover: hover, hotkeyTag: hotkeyTag);
                McPixelIcons.Draw(this, R, ctrl, box, 6f);
            }
            else
            {
                SkyblockUi.DrawChestSlot(this, R, box, pane: "pane_black");
            }
        }

        // 3. 中间 Inventory 标签
        string invLabel = _storageMode ? "Storage · 扩展格 (37-72)" : "Inventory · 扩展格与已装备热键栏";
        SkyblockUi.Text(this, R, invLabel, SkyblockUi.ChestGridX + 2f, SkyblockUi.ChestInvLabelY,
                        16, SkyblockUi.McTitle, shadow: false);
        SkyblockUi.Text(this, R, $"{entries.Count} 类 · {entries.Sum(e => e.Count)} 件",
                        SkyblockUi.ChestGridX + SkyblockUi.ChestSlotSize * 9f - 2f,
                        SkyblockUi.ChestInvLabelY + 2f, 13, SkyblockUi.McSubTitle, shadow: false, align: "right");

        // 4. 下方 9×3 + 9×1
        int botBagSlots = _storageMode ? InvCap : 27;
        for (int i = 0; i < botBagSlots; i++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols);
            int idx = start + InvTopCap + i;
            if (idx >= entries.Count)
            {
                SkyblockUi.DrawChestSlot(this, R, box);
                continue;
            }
            ItemStackEntry e = entries[idx];
            SkyblockUi.DrawChestSlot(this, R, box,
                hover: box.HasPoint(mouse),
                selected: _keyboardTooltipActive && idx == _invSelected,
                rarityUnderline: SkyblockUi.RarityBg(e.Item.Rarity),
                equipped: e.EquippedSlot != null,
                reforged: e.Prefix != null);
            ItemIconCache.Draw(this, R, e.Id, box, 5f);
            SkyblockUi.CountBadge(this, R, box, e.Count, 14);
        }

        if (!_storageMode)
        {
            for (int col = 0; col < GridCols; col++)
            {
                Rect2 box = SkyblockUi.ChestSlotRect(9, col);
                if (col >= ItemCatalog.EquipmentSlots.Length)
                {
                    SkyblockUi.DrawChestSlot(this, R, box, pane: "pane_black");
                    continue;
                }
                string slot = ItemCatalog.EquipmentSlots[col];
                ItemDef? item = _inventory.GetEquippedItem(slot);
                string? prefix = _inventory.GetEquippedPrefix(slot);
                if (item != null)
                {
                    SkyblockUi.DrawChestSlot(this, R, box,
                        hover: box.HasPoint(mouse),
                        rarityUnderline: SkyblockUi.RarityBg(item.Rarity),
                        equipped: true,
                        reforged: prefix != null);
                    ItemIconCache.Draw(this, R, item.Id, box, 5f);
                }
                else
                {
                    SkyblockUi.DrawChestSlot(this, R, box, hover: box.HasPoint(mouse), pane: "pane_lightgray");
                    McPixelIcons.Draw(this, R, $"slot_{slot}", box, 9f);
                }
            }
        }
    }

    private void DrawInventoryTooltip()
    {
        Vector2 mp = Mouse;
        if (DrawTabTooltipIfHovered(mp))
            return;

        // 1. Row 0 工具图标
        if (SkyblockUi.ChestSlotRect(0, InvHopperCol()).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip($"分类筛选：{SkyblockLore.Categories[_invCatIdx].Label}",
                    SkyblockUi.McTextGreen,
                    new[] { ("点击切换显示的物品分类", SkyblockUi.McTextGray) }, "左键/右键切换!"));
            return;
        }
        if (SkyblockUi.ChestSlotRect(0, InvSortCol()).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip($"排序方式：{SkyblockLore.SortLabel(_invSort)}",
                    SkyblockUi.McTextAqua,
                    new[] { ("在 稀有度 / 名称 / 数量 之间切换排序", SkyblockUi.McTextGray) }, "点击切换!"));
            return;
        }
        if (_storageMode && SkyblockUi.ChestSlotRect(0, 4).HasPoint(mp))
        {
            List<ItemStackEntry> all = _inventory.GetInventoryEntries();
            int w = all.Where(e => e.Item.ItemType == "weapon").Sum(e => e.Count);
            int a = all.Where(e => e.Item.ItemType == "armor").Sum(e => e.Count);
            int acc = all.Where(e => e.Item.ItemType == "accessory").Sum(e => e.Count);
            int st = all.Where(e => e.Item.ItemType == "reforge_stone").Sum(e => e.Count);
            int mat = all.Where(e => e.Item.ItemType is "material" or "consumable").Sum(e => e.Count);
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("星街仓库概览 · Storage", SkyblockUi.CoinGold,
                    new[]
                    {
                        ($"武器: {w}  ·  护甲: {a}  ·  护符: {acc}", SkyblockUi.McTextGray),
                        ($"重铸石: {st}  ·  材料: {mat}", SkyblockUi.McTextGray),
                    }));
            return;
        }

        // 2. Row 5 控制图标
        List<ItemStackEntry> entries = FilteredInventoryEntries();
        int perPage = InvItemsPerPage();
        int totalPages = Math.Max(1, (entries.Count + perPage - 1) / perPage);

        if (_invPage > 0 && SkyblockUi.ChestSlotRect(5, 0).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("上一页", SkyblockUi.McTextGreen,
                    new[] { ($"前往第 {_invPage} 页", SkyblockUi.McTextGray) }, "点击翻页!"));
            return;
        }
        if (_invPage + 1 < totalPages && SkyblockUi.ChestSlotRect(5, 8).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("下一页", SkyblockUi.McTextGreen,
                    new[] { ($"前往第 {_invPage + 2} 页", SkyblockUi.McTextGray) }, "点击翻页!"));
            return;
        }
        if (SkyblockUi.ChestSlotRect(5, 4).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("返回主菜单 (Esc)", SkyblockUi.McTextRed,
                    new[] { (_storageMode ? "保存仓库并返回主菜单" : "退出并返回主菜单", SkyblockUi.McTextGray) }, "点击返回!"));
            return;
        }
        if (!_storageMode && SkyblockUi.ChestSlotRect(5, 3).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip(_preStart ? "放弃出征 (B)" : "撤离入库 (B)", SkyblockUi.McTextRed,
                    new[] { (_preStart ? "将携带物资退回仓库" : "结束本局并存入仓库", SkyblockUi.McTextGray) }, "点击确认!"));
            return;
        }
        if (!_storageMode && SkyblockUi.ChestSlotRect(5, 5).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip(_preStart ? "出发进入第 1 面 (N)" : $"进入第 {_stageNum + 1} 面 (N)",
                    SkyblockUi.McTextGreen,
                    new[] { ("确认当前整备并开启战斗", SkyblockUi.McTextGray) }, "点击确认!"));
            return;
        }

        // 3. 顶部与下方物品槽
        int start = _invPage * perPage;
        for (int i = 0; i < InvTopCap; i++)
        {
            int idx = start + i;
            if (idx >= entries.Count) break;
            if (!SkyblockUi.ChestSlotRect(1 + i / GridCols, i % GridCols).HasPoint(mp)) continue;
            DrawInvEntryTooltip(mp, entries[idx]);
            return;
        }

        int botBagSlots = _storageMode ? InvCap : 27;
        for (int i = 0; i < botBagSlots; i++)
        {
            int idx = start + InvTopCap + i;
            if (idx >= entries.Count) break;
            if (!SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols).HasPoint(mp)) continue;
            DrawInvEntryTooltip(mp, entries[idx]);
            return;
        }

        if (!_storageMode)
        {
            for (int col = 0; col < ItemCatalog.EquipmentSlots.Length; col++)
            {
                if (!SkyblockUi.ChestSlotRect(9, col).HasPoint(mp)) continue;
                string slot = ItemCatalog.EquipmentSlots[col];
                ItemDef? item = _inventory.GetEquippedItem(slot);
                if (item == null) return;
                SkyblockUi.ItemTooltip(this, R, mp,
                    SkyblockLore.BuildTooltipLines(_inventory, item, _inventory.GetEquippedPrefix(slot),
                        equippedSlot: slot, actionHint: "点击卸下!"));
                return;
            }
        }

        // 4. 键盘光标悬停提示回退
        if (_keyboardTooltipActive && _invSelected >= 0 && _invSelected < entries.Count)
        {
            int idxInPage = _invSelected - start;
            if (idxInPage >= 0 && idxInPage < perPage)
            {
                Rect2 selBox = idxInPage < InvTopCap
                    ? SkyblockUi.ChestSlotRect(1 + idxInPage / GridCols, idxInPage % GridCols)
                    : SkyblockUi.ChestSlotRect(6 + (idxInPage - InvTopCap) / GridCols, (idxInPage - InvTopCap) % GridCols);
                Vector2 anchor = new Vector2(selBox.Position.X + selBox.Size.X * 0.72f,
                                             selBox.Position.Y + selBox.Size.Y * 0.72f);
                DrawInvEntryTooltip(anchor, entries[_invSelected]);
            }
        }
    }

    private void DrawInvEntryTooltip(Vector2 mp, ItemStackEntry e)
    {
        string? hint = _storageMode
            ? null
            : (e.Item.IsEquippable ? (e.EquippedSlot != null ? "点击卸下!" : "点击装备!") : null);
        SkyblockUi.ItemTooltip(this, R, mp,
            SkyblockLore.BuildTooltipLines(_inventory, e.Item, e.Prefix,
                count: e.Count, equippedSlot: e.EquippedSlot, actionHint: hint));
    }
}
