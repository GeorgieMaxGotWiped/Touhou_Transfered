using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

public partial class IntermissionState
{
    private const int ForgeEquipCap = GridCols * 3; // 27 (Rows 6..8)
    private const int ForgeStoneCap = GridCols;     // 9  (Row 9 Hotbar)

    private List<ForgeItemEntry> SortedForgeItems()
    {
        (_, List<ForgeItemEntry> items) = _inventory.GetForgeEntries();
        return items
            .OrderByDescending(e => e.Equipped)
            .ThenByDescending(e => SkyblockLore.RarityRank(e.Item.Rarity))
            .ThenBy(e => e.DisplayName, StringComparer.Ordinal)
            .ToList();
    }

    private static (Rect2 Prev, Rect2 Next) ForgeInvPagerRects() =>
        (new Rect2(SkyblockUi.ChestGridX + 372f, SkyblockUi.ChestInvLabelY - 1f, 22f, 20f),
         new Rect2(SkyblockUi.ChestGridX + 462f, SkyblockUi.ChestInvLabelY - 1f, 22f, 20f));

    private void UpdateForgePage(InputService input)
    {
        (List<ForgeStoneEntry> stones, _) = _inventory.GetForgeEntries();
        List<ForgeItemEntry> items = SortedForgeItems();

        if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A))
        {
            _forgeMode = "item";
            _keyboardTooltipActive = true;
        }
        if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D))
        {
            _forgeMode = "stone";
            _keyboardTooltipActive = true;
        }

        if (input.IsJustPressed(Key.X))
        {
            ClearAnvil();
            return;
        }
        if (input.IsJustPressed(Key.R))
        {
            ForgeConfirmClick();
            return;
        }

        int wheelDir = input.WheelDirection;
        if (_forgeMode == "stone")
        {
            if (stones.Count == 0)
            {
                if (ConfirmPressed(input))
                    SetMessage($"{_bagName}中没有重铸石");
                return;
            }
            _forgeStoneIdx = Math.Clamp(_forgeStoneIdx, 0, stones.Count - 1);
            if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W) || wheelDir < 0)
            {
                _forgeStoneIdx = (_forgeStoneIdx - 1 + stones.Count) % stones.Count;
                _keyboardTooltipActive = true;
            }
            if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S) || wheelDir > 0)
            {
                _forgeStoneIdx = (_forgeStoneIdx + 1) % stones.Count;
                _keyboardTooltipActive = true;
            }
            _forgeStonePage = _forgeStoneIdx / ForgeStoneCap;

            if (ConfirmPressed(input))
            {
                _placedStoneId = stones[_forgeStoneIdx].Id;
                _root.Audio.PlaySfx("cursor", 0.5);
            }
        }
        else
        {
            if (items.Count == 0)
            {
                if (ConfirmPressed(input))
                    SetMessage($"{_bagName}中没有可重铸的装备");
                return;
            }
            _forgeItemIdx = Math.Clamp(_forgeItemIdx, 0, items.Count - 1);
            if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W) || wheelDir < 0)
            {
                _forgeItemIdx = (_forgeItemIdx - 1 + items.Count) % items.Count;
                _keyboardTooltipActive = true;
            }
            if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S) || wheelDir > 0)
            {
                _forgeItemIdx = (_forgeItemIdx + 1) % items.Count;
                _keyboardTooltipActive = true;
            }
            _forgeItemPage = _forgeItemIdx / ForgeEquipCap;

            if (ConfirmPressed(input))
            {
                _placedItemId = items[_forgeItemIdx].Id;
                _placedItemPrefix = items[_forgeItemIdx].Prefix;
                _root.Audio.PlaySfx("cursor", 0.5);
            }
        }
    }

    private void MouseForgeClick(Vector2 mp, bool leftClick, bool rightClick)
    {
        (List<ForgeStoneEntry> stones, _) = _inventory.GetForgeEntries();
        List<ForgeItemEntry> items = SortedForgeItems();
        int itemPages = Math.Max(1, (items.Count + ForgeEquipCap - 1) / ForgeEquipCap);

        if (leftClick)
        {
            // 1. 铁砧按钮 (2,4)
            if (SkyblockUi.ChestSlotRect(2, 4).HasPoint(mp))
            {
                ForgeConfirmClick();
                return;
            }

            // 2. 取回已放入装备 (3,2) / 重铸石 (3,6)
            if (SkyblockUi.ChestSlotRect(3, 2).HasPoint(mp) && _placedItemId != null)
            {
                _placedItemId = null;
                _placedItemPrefix = null;
                _root.Audio.PlaySfx("cursor", 0.5);
                return;
            }
            if (SkyblockUi.ChestSlotRect(3, 6).HasPoint(mp) && _placedStoneId != null)
            {
                _placedStoneId = null;
                _root.Audio.PlaySfx("cursor", 0.5);
                return;
            }

            // 3. Row 5 关闭 (5,4) 与 清空袋 (5,8)
            if (SkyblockUi.ChestSlotRect(5, 4).HasPoint(mp))
            {
                if (_storageMode) GoMenu();
                else OpenConfirm(_preStart ? "extract" : "exit");
                return;
            }
            if (SkyblockUi.ChestSlotRect(5, 8).HasPoint(mp))
            {
                ClearAnvil();
                return;
            }

            // 4. 装备翻页
            if (itemPages > 1)
            {
                (Rect2 prev, Rect2 next) = ForgeInvPagerRects();
                if (prev.HasPoint(mp))
                {
                    _forgeItemPage = (_forgeItemPage - 1 + itemPages) % itemPages;
                    _forgeItemIdx = _forgeItemPage * ForgeEquipCap;
                    return;
                }
                if (next.HasPoint(mp))
                {
                    _forgeItemPage = (_forgeItemPage + 1) % itemPages;
                    _forgeItemIdx = _forgeItemPage * ForgeEquipCap;
                    return;
                }
            }
        }

        // 5. 下方 Rows 6..8（可重铸装备）：左键放入 (3,2)，右键取回
        (List<ForgeItemEntry> visItems, int itemStart) = VisibleSlice(items, _forgeItemPage, ForgeEquipCap);
        for (int i = 0; i < visItems.Count; i++)
        {
            if (!SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols).HasPoint(mp)) continue;
            _forgeMode = "item";
            _forgeItemIdx = itemStart + i;
            ForgeItemEntry e = visItems[i];
            if (rightClick)
            {
                if (_placedItemId == e.Id && _placedItemPrefix == e.Prefix)
                {
                    _placedItemId = null;
                    _placedItemPrefix = null;
                }
            }
            else
            {
                _placedItemId = e.Id;
                _placedItemPrefix = e.Prefix;
                _root.Audio.PlaySfx("cursor", 0.5);
            }
            return;
        }

        // 6. 底部 Row 9 热键栏（重铸石）：左键放入 (3,6)，右键取回
        (List<ForgeStoneEntry> visStones, int stoneStart) = VisibleSlice(stones, _forgeStonePage, ForgeStoneCap);
        for (int i = 0; i < visStones.Count; i++)
        {
            if (!SkyblockUi.ChestSlotRect(9, i).HasPoint(mp)) continue;
            _forgeMode = "stone";
            _forgeStoneIdx = stoneStart + i;
            ForgeStoneEntry st = visStones[i];
            if (rightClick)
            {
                if (_placedStoneId == st.Id)
                    _placedStoneId = null;
            }
            else
            {
                _placedStoneId = st.Id;
                _root.Audio.PlaySfx("cursor", 0.5);
            }
            return;
        }
    }

    private void ClearAnvil()
    {
        _placedItemId = null;
        _placedStoneId = null;
        _placedItemPrefix = null;
        _root.Audio.PlaySfx("cursor", 0.5);
    }

    private void ForgeConfirmClick()
    {
        if (_placedItemId == null || _placedStoneId == null)
        {
            string missing = _placedItemId == null && _placedStoneId == null
                ? "装备与重铸石"
                : (_placedItemId == null ? "待重铸装备" : "重铸石");
            SetMessage($"请先放入{missing}");
            return;
        }

        (bool ok, string? err) = _inventory.ApplyReForge(_placedItemId, _placedStoneId, _placedItemPrefix);
        SaveInventory();
        if (ok)
        {
            string? prefix = ItemData.Catalog.ReforgeStones.GetValueOrDefault(_placedStoneId);
            int cost = _inventory.GetReForgeCost(_placedItemId);
            string shown = _inventory.GetDisplayName(_placedItemId, prefix);
            SetMessage($"重铸成功：{shown}（-{cost:N0} Coins）");
            _root.Audio.PlaySfx("ok", 0.7);
            _placedItemId = null;
            _placedStoneId = null;
            _placedItemPrefix = null;
            _forgeStoneIdx = 0;
            _forgeStonePage = 0;
        }
        else
        {
            SetMessage(err ?? "重铸失败");
            _root.Audio.PlaySfx("cancel_menu", 0.5);
        }
    }

    // ---- 绘制（完全对齐 wiki Reforge_anvil_gui1.png） ----

    private void DrawForgePage()
    {
        Vector2 mouse = Mouse;
        DrawTopTabRow(showDepartAtCol8: true);

        (List<ForgeStoneEntry> stones, _) = _inventory.GetForgeEntries();
        List<ForgeItemEntry> items = SortedForgeItems();

        ItemDef? placedItem = _placedItemId != null ? ItemData.Catalog.Get(_placedItemId) : null;
        ItemDef? placedStone = _placedStoneId != null ? ItemData.Catalog.Get(_placedStoneId) : null;
        bool bothPlaced = placedItem != null && placedStone != null;
        int cost = placedItem != null ? _inventory.GetReForgeCost(placedItem.Id) : 0;
        bool readyToForge = bothPlaced && _inventory.Coins >= cost;

        string leftPane = placedItem != null ? "pane_lime" : "pane_red";
        string rightPane = placedStone != null ? "pane_lime" : "pane_red";
        string bottomPane = readyToForge ? "pane_lime" : "pane_red";

        // Rows 1..5 精确对齐 Reforge_anvil_gui1.png
        for (int row = 1; row <= 5; row++)
        {
            for (int col = 0; col < GridCols; col++)
            {
                Rect2 box = SkyblockUi.ChestSlotRect(row, col);
                bool hover = box.HasPoint(mouse);

                if (row == 1)
                {
                    if (col is 2 or 3) SkyblockUi.DrawChestSlot(this, R, box, pane: leftPane);
                    else if (col is 5 or 6) SkyblockUi.DrawChestSlot(this, R, box, pane: rightPane);
                    else if (col == 4)
                    {
                        if (bothPlaced)
                        {
                            SkyblockUi.DrawChestSlot(this, R, box,
                                hover: hover,
                                rarityUnderline: SkyblockUi.RarityBg(placedItem!.Rarity),
                                reforged: true,
                                placed: true);
                            ItemIconCache.Draw(this, R, placedItem.Id, box, 5f);
                        }
                        else
                        {
                            SkyblockUi.DrawChestSlot(this, R, box, hover: hover);
                            McPixelIcons.Draw(this, R, "barrier", box, 6f);
                        }
                    }
                    else
                        SkyblockUi.DrawChestSlot(this, R, box, pane: "pane_black");
                }
                else if (row == 2)
                {
                    if (col == 2) SkyblockUi.DrawChestSlot(this, R, box, pane: leftPane);
                    else if (col == 6) SkyblockUi.DrawChestSlot(this, R, box, pane: rightPane);
                    else if (col == 4)
                    {
                        SkyblockUi.DrawChestSlot(this, R, box, hover: hover, activeTab: readyToForge,
                            hotkeyTag: readyToForge ? "R" : null);
                        McPixelIcons.Draw(this, R, "anvil", box, 6f);
                    }
                    else
                        SkyblockUi.DrawChestSlot(this, R, box, pane: "pane_black");
                }
                else if (row == 3)
                {
                    if (col == 2)
                    {
                        // 左输入格（纯 #8B8B8B 空槽）
                        SkyblockUi.DrawChestSlot(this, R, box,
                            hover: hover,
                            rarityUnderline: placedItem != null ? SkyblockUi.RarityBg(placedItem.Rarity) : null,
                            reforged: _placedItemPrefix != null);
                        if (placedItem != null)
                            ItemIconCache.Draw(this, R, placedItem.Id, box, 5f);
                        else
                            McPixelIcons.Draw(this, R, "slot_weapon", box, 10f, new Color(1f, 1f, 1f, 0.35f));
                    }
                    else if (col == 6)
                    {
                        // 右输入格（纯 #8B8B8B 空槽）
                        SkyblockUi.DrawChestSlot(this, R, box,
                            hover: hover,
                            rarityUnderline: placedStone != null ? SkyblockUi.RarityBg(placedStone.Rarity) : null);
                        if (placedStone != null)
                            ItemIconCache.Draw(this, R, placedStone.Id, box, 5f);
                        else
                            McPixelIcons.Draw(this, R, "emerald", box, 10f, new Color(1f, 1f, 1f, 0.35f));
                    }
                    else
                        SkyblockUi.DrawChestSlot(this, R, box, pane: "pane_black");
                }
                else if (row == 4)
                {
                    SkyblockUi.DrawChestSlot(this, R, box, pane: "pane_black");
                }
                else // row == 5
                {
                    if (col == 4)
                    {
                        SkyblockUi.DrawChestSlot(this, R, box, hover: hover, hotkeyTag: "Esc");
                        McPixelIcons.Draw(this, R, "barrier", box, 6f);
                    }
                    else if (col == 8)
                    {
                        SkyblockUi.DrawChestSlot(this, R, box, hover: hover, hotkeyTag: "X");
                        McPixelIcons.Draw(this, R, "bag", box, 6f);
                    }
                    else
                    {
                        SkyblockUi.DrawChestSlot(this, R, box, pane: bottomPane);
                    }
                }
            }
        }

        // 中间 Inventory 标签（上 3 行可重铸装备，底行重铸石）
        SkyblockUi.Text(this, R, "Inventory · 上方装备 / 底行重铸石",
                        SkyblockUi.ChestGridX + 2f, SkyblockUi.ChestInvLabelY,
                        15, SkyblockUi.McTitle, shadow: false);

        int itemPages = Math.Max(1, (items.Count + ForgeEquipCap - 1) / ForgeEquipCap);
        _forgeItemPage = Math.Clamp(_forgeItemPage, 0, itemPages - 1);
        _forgeItemIdx = items.Count == 0 ? 0 : Math.Clamp(_forgeItemIdx, 0, items.Count - 1);
        if (itemPages > 1)
        {
            (Rect2 prevRect, Rect2 nextRect) = ForgeInvPagerRects();
            SkyblockUi.DrawMcButton(this, R, prevRect, "<", 12, McButtonStyle.Chip, hover: prevRect.HasPoint(mouse));
            SkyblockUi.Text(this, R, $"{_forgeItemPage + 1}/{itemPages}",
                            SkyblockUi.ChestGridX + 428f, SkyblockUi.ChestInvLabelY + 2f,
                            12, SkyblockUi.McTitle, shadow: false, align: "center");
            SkyblockUi.DrawMcButton(this, R, nextRect, ">", 12, McButtonStyle.Chip, hover: nextRect.HasPoint(mouse));
        }

        // Rows 6..8 可重铸装备
        (List<ForgeItemEntry> visItems, int itemStart) = VisibleSlice(items, _forgeItemPage, ForgeEquipCap);
        for (int i = 0; i < ForgeEquipCap; i++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols);
            if (i >= visItems.Count)
            {
                SkyblockUi.DrawChestSlot(this, R, box);
                continue;
            }
            ForgeItemEntry e = visItems[i];
            bool placed = _placedItemId == e.Id && _placedItemPrefix == e.Prefix;
            SkyblockUi.DrawChestSlot(this, R, box,
                hover: box.HasPoint(mouse),
                selected: _keyboardTooltipActive && _forgeMode == "item" && itemStart + i == _forgeItemIdx,
                rarityUnderline: SkyblockUi.RarityBg(e.Item.Rarity),
                equipped: e.Equipped,
                reforged: e.Prefix != null,
                placed: placed);
            ItemIconCache.Draw(this, R, e.Id, box, 5f);
            SkyblockUi.CountBadge(this, R, box, e.Count, 14);
        }

        // Row 9 热键栏重铸石
        int stonePages = Math.Max(1, (stones.Count + ForgeStoneCap - 1) / ForgeStoneCap);
        _forgeStonePage = Math.Clamp(_forgeStonePage, 0, stonePages - 1);
        _forgeStoneIdx = stones.Count == 0 ? 0 : Math.Clamp(_forgeStoneIdx, 0, stones.Count - 1);
        (List<ForgeStoneEntry> visStones, int stoneStart) = VisibleSlice(stones, _forgeStonePage, ForgeStoneCap);
        for (int i = 0; i < ForgeStoneCap; i++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(9, i);
            if (i >= visStones.Count)
            {
                SkyblockUi.DrawChestSlot(this, R, box);
                continue;
            }
            ForgeStoneEntry st = visStones[i];
            bool placed = _placedStoneId == st.Id;
            SkyblockUi.DrawChestSlot(this, R, box,
                hover: box.HasPoint(mouse),
                selected: _keyboardTooltipActive && _forgeMode == "stone" && stoneStart + i == _forgeStoneIdx,
                rarityUnderline: SkyblockUi.RarityBg(st.Item.Rarity),
                placed: placed);
            ItemIconCache.Draw(this, R, st.Id, box, 5f);
            SkyblockUi.CountBadge(this, R, box, st.Count, 14);
        }
    }

    private void DrawForgeTooltip()
    {
        Vector2 mp = Mouse;
        if (DrawTabTooltipIfHovered(mp))
            return;

        ItemDef? placedItem = _placedItemId != null ? ItemData.Catalog.Get(_placedItemId) : null;
        ItemDef? placedStone = _placedStoneId != null ? ItemData.Catalog.Get(_placedStoneId) : null;
        bool bothPlaced = placedItem != null && placedStone != null;
        int cost = placedItem != null ? _inventory.GetReForgeCost(placedItem.Id) : 0;

        // 1. 成品预览槽 (1,4)
        if (SkyblockUi.ChestSlotRect(1, 4).HasPoint(mp))
        {
            if (bothPlaced)
            {
                string? newPrefix = ItemData.Catalog.ReforgeStones.GetValueOrDefault(placedStone!.Id);
                SkyblockUi.ItemTooltip(this, R, mp,
                    SkyblockLore.BuildTooltipLines(_inventory, placedItem!, newPrefix,
                        reforgeCost: cost, coinsAvailable: _inventory.Coins,
                        actionHint: "重铸后成品预览!"));
            }
            else
            {
                SkyblockUi.ItemTooltip(this, R, mp,
                    SkyblockLore.BuildMenuButtonTooltip("重铸成品预览", SkyblockUi.McTextRed,
                        new[] { ("请先分别放入待重铸装备与重铸石", SkyblockUi.McTextGray) }));
            }
            return;
        }

        // 2. 铁砧按钮 (2,4)
        if (SkyblockUi.ChestSlotRect(2, 4).HasPoint(mp))
        {
            if (bothPlaced)
            {
                string? newPrefix = ItemData.Catalog.ReforgeStones.GetValueOrDefault(placedStone!.Id);
                bool afford = _inventory.Coins >= cost;
                SkyblockUi.ItemTooltip(this, R, mp,
                    SkyblockLore.BuildMenuButtonTooltip("重铸物品 · Reforge Item",
                        afford ? SkyblockUi.McTextGreen : SkyblockUi.McTextRed,
                        new[]
                        {
                            ($"目标成品：{_inventory.GetDisplayName(placedItem!.Id, newPrefix)}", SkyblockUi.RarityBg(placedItem.Rarity)),
                            ($"花费：{cost:N0} Coins", afford ? SkyblockUi.CoinGold : SkyblockUi.McTextRed),
                        },
                        afford ? "左键或按 R 立即重铸!" : "金币不足!"));
            }
            else
            {
                SkyblockUi.ItemTooltip(this, R, mp,
                    SkyblockLore.BuildMenuButtonTooltip("重铸物品 · Reforge Item", SkyblockUi.McTextGreen,
                        new[]
                        {
                            ("将待重铸装备放入左侧 (3,3) 空槽", SkyblockUi.McTextGray),
                            ("将重铸石放入右侧 (3,7) 空槽", SkyblockUi.McTextGray),
                        },
                        "点击下方物品与重铸石放入!"));
            }
            return;
        }

        // 3. 左右输入槽 (3,2) & (3,6)
        if (SkyblockUi.ChestSlotRect(3, 2).HasPoint(mp))
        {
            if (placedItem != null)
            {
                SkyblockUi.ItemTooltip(this, R, mp,
                    SkyblockLore.BuildTooltipLines(_inventory, placedItem, _placedItemPrefix,
                        reforgeCost: cost, coinsAvailable: _inventory.Coins,
                        actionHint: "点击取回!"));
            }
            else
            {
                SkyblockUi.ItemTooltip(this, R, mp,
                    SkyblockLore.BuildMenuButtonTooltip("待重铸装备槽", SkyblockUi.McTextGray,
                        new[] { ("点击下方 Inventory 中的武器/护甲放入此处", SkyblockUi.McTextDarkGray) }));
            }
            return;
        }
        if (SkyblockUi.ChestSlotRect(3, 6).HasPoint(mp))
        {
            if (placedStone != null)
            {
                SkyblockUi.ItemTooltip(this, R, mp,
                    SkyblockLore.BuildTooltipLines(_inventory, placedStone, null,
                        actionHint: "点击取回!"));
            }
            else
            {
                SkyblockUi.ItemTooltip(this, R, mp,
                    SkyblockLore.BuildMenuButtonTooltip("重铸石槽", SkyblockUi.McTextGray,
                        new[] { ("点击最底行热键栏中的重铸石放入此处", SkyblockUi.McTextDarkGray) }));
            }
            return;
        }

        // 4. Row 5 关闭 (5,4) 与 清空袋 (5,8)
        if (SkyblockUi.ChestSlotRect(5, 4).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("返回主菜单 (Esc)", SkyblockUi.McTextRed,
                    new[] { ("退出并返回主菜单", SkyblockUi.McTextGray) }, "点击返回!"));
            return;
        }
        if (SkyblockUi.ChestSlotRect(5, 8).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("清空铁砧 (X)", SkyblockUi.CoinGold,
                    new[] { ("取回铁砧中已放入的装备与重铸石", SkyblockUi.McTextGray) }, "点击或按 X 清空!"));
            return;
        }

        // 5. 下方装备与底行重铸石 Tooltip
        List<ForgeItemEntry> items = SortedForgeItems();
        (List<ForgeItemEntry> visItems, _) = VisibleSlice(items, _forgeItemPage, ForgeEquipCap);
        for (int i = 0; i < visItems.Count; i++)
        {
            if (!SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols).HasPoint(mp)) continue;
            ForgeItemEntry e = visItems[i];
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildTooltipLines(_inventory, e.Item, e.Prefix,
                    count: e.Count,
                    equippedSlot: e.Equipped ? _inventory.GetEquippedSlot(e.Id, e.Prefix) : null,
                    reforgeCost: e.Cost,
                    coinsAvailable: _inventory.Coins,
                    actionHint: "左键放入铁砧 · 右键取回!"));
            return;
        }

        (List<ForgeStoneEntry> stones, _) = _inventory.GetForgeEntries();
        (List<ForgeStoneEntry> visStones, _) = VisibleSlice(stones, _forgeStonePage, ForgeStoneCap);
        for (int i = 0; i < visStones.Count; i++)
        {
            if (!SkyblockUi.ChestSlotRect(9, i).HasPoint(mp)) continue;
            ForgeStoneEntry st = visStones[i];
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildTooltipLines(_inventory, st.Item, null,
                    count: st.Count,
                    actionHint: "左键放入铁砧 · 右键取回!"));
            return;
        }

        // 6. 键盘光标悬停提示回退
        if (_keyboardTooltipActive)
        {
            if (_forgeMode == "item" && _forgeItemIdx >= 0 && _forgeItemIdx < items.Count)
            {
                int iInPage = _forgeItemIdx - (_forgeItemPage * ForgeEquipCap);
                if (iInPage >= 0 && iInPage < visItems.Count)
                {
                    Rect2 selBox = SkyblockUi.ChestSlotRect(6 + iInPage / GridCols, iInPage % GridCols);
                    Vector2 anchor = new Vector2(selBox.Position.X + selBox.Size.X * 0.72f,
                                                 selBox.Position.Y + selBox.Size.Y * 0.72f);
                    ForgeItemEntry e = visItems[iInPage];
                    SkyblockUi.ItemTooltip(this, R, anchor,
                        SkyblockLore.BuildTooltipLines(_inventory, e.Item, e.Prefix,
                            count: e.Count,
                            equippedSlot: e.Equipped ? _inventory.GetEquippedSlot(e.Id, e.Prefix) : null,
                            reforgeCost: e.Cost,
                            coinsAvailable: _inventory.Coins,
                            actionHint: "确认键放入或取回!"));
                }
            }
            else if (_forgeMode == "stone" && _forgeStoneIdx >= 0 && _forgeStoneIdx < stones.Count)
            {
                int sInPage = _forgeStoneIdx - (_forgeStonePage * ForgeStoneCap);
                if (sInPage >= 0 && sInPage < visStones.Count)
                {
                    Rect2 selBox = SkyblockUi.ChestSlotRect(9, sInPage);
                    Vector2 anchor = new Vector2(selBox.Position.X + selBox.Size.X * 0.72f,
                                                 selBox.Position.Y + selBox.Size.Y * 0.72f);
                    ForgeStoneEntry st = visStones[sInPage];
                    SkyblockUi.ItemTooltip(this, R, anchor,
                        SkyblockLore.BuildTooltipLines(_inventory, st.Item, null,
                            count: st.Count,
                            actionHint: "确认键放入或取回!"));
                }
            }
        }
    }
}
