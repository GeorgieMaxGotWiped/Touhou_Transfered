using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

public partial class IntermissionState
{
    // 对称 2×4 左侧装备与状态区：Col 1 护甲四件套，Col 2 武器 / 护符 / C技能 / 套装激活
    private static readonly (int Row, int Col, string Slot)[] GearSlotLayout =
    {
        (1, 1, "helmet"),
        (2, 1, "chestplate"),
        (3, 1, "leggings"),
        (4, 1, "boots"),
        (1, 2, "weapon"),
        (2, 2, "accessory"),
    };

    private static readonly (int Row, int Col, string Icon, string Key)[] StatIconLayout =
    {
        (1, 6, "sword", "combat"),
        (1, 7, "apple_gold", "vital"),
        (2, 6, "book", "cskill"),
        (2, 7, "clock", "speed"),
        (3, 6, "potion", "passives"),
        (3, 7, "nether_star", "character"),
    };

    private string? ActiveArmorSetId()
    {
        foreach (var (setId, members) in ItemCatalog.ArmorSets)
        {
            if (members.All(id => _inventory.IsEquipped(id)))
                return setId;
        }
        return null;
    }

    private void UpdateEquipmentPage(InputService input)
    {
        List<ItemStackEntry> entries = _inventory.GetInventoryEntries();

        if (input.IsJustPressed(Key.Tab))
        {
            _equipFocusArea = _equipFocusArea == "gear" ? "bag" : "gear";
            _keyboardTooltipActive = true;
            return;
        }

        if (_equipFocusArea == "gear")
        {
            if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A) ||
                input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
            {
                _equipSlotSel = (_equipSlotSel - 1 + GearSlotLayout.Length) % GearSlotLayout.Length;
                _keyboardTooltipActive = true;
            }
            if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D))
            {
                _equipSlotSel = (_equipSlotSel + 1) % GearSlotLayout.Length;
                _keyboardTooltipActive = true;
            }
            if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
            {
                if (_equipSlotSel == GearSlotLayout.Length - 1 && entries.Count > 0)
                    _equipFocusArea = "bag";
                else
                    _equipSlotSel = (_equipSlotSel + 1) % GearSlotLayout.Length;
                _keyboardTooltipActive = true;
            }

            string curSlot = GearSlotLayout[_equipSlotSel].Slot;
            if (input.IsJustPressed(Key.X))
            {
                if (_inventory.UnequipSlot(curSlot))
                {
                    SaveInventory();
                    SetMessage($"已卸下 {ItemData.Catalog.SlotLabels.GetValueOrDefault(curSlot, curSlot)}");
                    _root.Audio.PlaySfx("cursor", 0.5);
                }
                return;
            }

            if (ConfirmPressed(input))
            {
                _choosingSlot = curSlot;
                _chooseSelected = 0;
                _choosePage = 0;
            }
            return;
        }

        // _equipFocusArea == "bag"
        if (entries.Count == 0)
        {
            _equipFocusArea = "gear";
            if (ConfirmPressed(input))
                SetMessage($"{_bagName}中没有可整备物品");
            return;
        }

        _equipBagSel = Math.Clamp(_equipBagSel, 0, entries.Count - 1);
        int next = _equipBagSel;
        if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A))
            next = (_equipBagSel - 1 + entries.Count) % entries.Count;
        if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D))
            next = (_equipBagSel + 1) % entries.Count;
        if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
        {
            if (_equipBagSel % InvCap < GridCols)
            {
                _equipFocusArea = "gear";
                _keyboardTooltipActive = true;
                return;
            }
            next = _equipBagSel - GridCols;
        }
        if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
            next = _equipBagSel + GridCols < entries.Count ? _equipBagSel + GridCols : _equipBagSel;

        int wheelDir = input.WheelDirection;
        if (wheelDir != 0)
            next = (_equipBagSel + wheelDir + entries.Count) % entries.Count;

        if (next != _equipBagSel)
        {
            _equipBagSel = next;
            _keyboardTooltipActive = true;
        }
        _equipBagPage = _equipBagSel / InvCap;

        if (ConfirmPressed(input))
            EquipOrUnequip(entries[_equipBagSel]);
    }

    private void UpdateEquipChooserKeys(InputService input)
    {
        List<ItemStackEntry> entries = _inventory.GetEquippableEntriesForSlot(_choosingSlot!);
        if (input.IsJustPressed(Key.Escape) || input.IsJustPressed(Key.X))
        {
            _choosingSlot = null;
            _chooseSelected = 0;
            return;
        }
        if (entries.Count == 0)
        {
            if (ConfirmPressed(input))
            {
                _choosingSlot = null;
                _chooseSelected = 0;
                SetMessage("背包中没有该部位的可装备物品");
            }
            return;
        }

        _chooseSelected = Math.Clamp(_chooseSelected, 0, entries.Count - 1);
        if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A))
            _chooseSelected = (_chooseSelected - 1 + entries.Count) % entries.Count;
        if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D))
            _chooseSelected = (_chooseSelected + 1) % entries.Count;
        if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
            _chooseSelected = _chooseSelected - GridCols >= 0 ? _chooseSelected - GridCols : _chooseSelected;
        if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
            _chooseSelected = _chooseSelected + GridCols < entries.Count ? _chooseSelected + GridCols : _chooseSelected;

        _choosePage = _chooseSelected / 27;

        if (ConfirmPressed(input))
            EquipChooserItem(entries[_chooseSelected]);
    }

    private void MouseEquipmentClick(Vector2 mp, bool leftClick, bool rightClick)
    {
        // 1. 装备槽位：左键打开选择弹窗，右键直接卸下
        for (int i = 0; i < GearSlotLayout.Length; i++)
        {
            var g = GearSlotLayout[i];
            if (!SkyblockUi.ChestSlotRect(g.Row, g.Col).HasPoint(mp)) continue;
            _equipFocusArea = "gear";
            _equipSlotSel = i;
            if (rightClick)
            {
                if (_inventory.UnequipSlot(g.Slot))
                {
                    SaveInventory();
                    SetMessage($"已卸下 {ItemData.Catalog.SlotLabels.GetValueOrDefault(g.Slot, g.Slot)}");
                    _root.Audio.PlaySfx("cursor", 0.5);
                }
            }
            else if (leftClick)
            {
                _choosingSlot = g.Slot;
                _chooseSelected = 0;
                _choosePage = 0;
                _root.Audio.PlaySfx("cursor", 0.45);
            }
            return;
        }

        // 2. Row 5 导航与控制图标
        List<ItemStackEntry> entries = _inventory.GetInventoryEntries();
        int bagPages = Math.Max(1, (entries.Count + InvCap - 1) / InvCap);
        if (leftClick)
        {
            if (bagPages > 1 && _equipBagPage > 0 && SkyblockUi.ChestSlotRect(5, 0).HasPoint(mp))
            {
                _equipBagPage--;
                _equipBagSel = _equipBagPage * InvCap;
                return;
            }
            if (bagPages > 1 && _equipBagPage + 1 < bagPages && SkyblockUi.ChestSlotRect(5, 8).HasPoint(mp))
            {
                _equipBagPage++;
                _equipBagSel = _equipBagPage * InvCap;
                return;
            }
            if (SkyblockUi.ChestSlotRect(5, 3).HasPoint(mp)) { OpenConfirm("extract"); return; }
            if (SkyblockUi.ChestSlotRect(5, 4).HasPoint(mp)) { OpenConfirm(_preStart ? "extract" : "exit"); return; }
            if (SkyblockUi.ChestSlotRect(5, 5).HasPoint(mp)) { OpenConfirm("next"); return; }
        }

        // 3. 下方 Inventory 36 格（Rows 6..9）：点击即穿戴/卸下
        (List<ItemStackEntry> visible, int start) = VisibleSlice(entries, _equipBagPage, InvCap);
        for (int i = 0; i < visible.Count; i++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols);
            if (!box.HasPoint(mp)) continue;
            _equipFocusArea = "bag";
            _equipBagSel = start + i;
            EquipOrUnequip(visible[i]);
            return;
        }
    }

    private void MouseChooserClick(Vector2 mp, bool leftClick, bool rightClick)
    {
        const float cx = SkyblockUi.ChestX;
        const float cy = 188f;
        float gridX = cx + 21f;
        float gridTop = cy + 51f;

        if (rightClick || SkyblockUi.LocalChestSlotRect(gridX, gridTop, 3, 4).HasPoint(mp))
        {
            _choosingSlot = null;
            _chooseSelected = 0;
            return;
        }
        if (SkyblockUi.LocalChestSlotRect(gridX, gridTop, 3, 3).HasPoint(mp))
        {
            if (_inventory.UnequipSlot(_choosingSlot!))
            {
                SaveInventory();
                SetMessage($"已卸下 {ItemData.Catalog.SlotLabels.GetValueOrDefault(_choosingSlot!, _choosingSlot!)}");
            }
            _choosingSlot = null;
            _chooseSelected = 0;
            return;
        }

        List<ItemStackEntry> entries = _inventory.GetEquippableEntriesForSlot(_choosingSlot!);
        (List<ItemStackEntry> visible, int start) = VisibleSlice(entries, _choosePage, 27);
        for (int i = 0; i < visible.Count; i++)
        {
            Rect2 slot = SkyblockUi.LocalChestSlotRect(gridX, gridTop, i / GridCols, i % GridCols);
            if (!slot.HasPoint(mp)) continue;
            _chooseSelected = start + i;
            EquipChooserItem(visible[i]);
            return;
        }
    }

    private void EquipChooserItem(ItemStackEntry entry)
    {
        (bool ok, string? err) = _inventory.Equip(entry.Id, entry.Prefix);
        if (!ok)
        {
            SetMessage(err ?? "装备失败");
            return;
        }
        SaveInventory();
        SetMessage($"已装备：{entry.DisplayName}");
        _choosingSlot = null;
        _chooseSelected = 0;
        _root.Audio.PlaySfx("cursor", 0.6);
    }

    private void EquipOrUnequip(ItemStackEntry entry)
    {
        ItemDef item = entry.Item;
        string? prefix = entry.Prefix;
        if (!item.IsEquippable)
        {
            SetMessage("该物品无法装备");
            return;
        }
        if (_inventory.IsEquipped(item.Id, prefix))
        {
            if (!_inventory.UnequipItem(item.Id))
            {
                SetMessage("卸下失败");
                return;
            }
            SaveInventory();
            SetMessage($"已卸下：{_inventory.GetDisplayName(item.Id, prefix)}");
            _root.Audio.PlaySfx("cursor", 0.5);
        }
        else
        {
            (bool ok, string? err) = _inventory.Equip(item.Id, prefix);
            if (!ok)
            {
                SetMessage(err ?? "装备失败");
                return;
            }
            SaveInventory();
            SetMessage($"已装备：{_inventory.GetDisplayName(item.Id, prefix)}");
            _root.Audio.PlaySfx("cursor", 0.6);
        }
    }

    // ---- 绘制（对称 2×4 左侧装备与状态 + 右侧属性图标） ----

    private void DrawEquipmentPage()
    {
        Vector2 mouse = Mouse;
        DrawTopTabRow(showDepartAtCol8: false);

        List<ItemStackEntry> entries = _inventory.GetInventoryEntries();
        int bagPages = Math.Max(1, (entries.Count + InvCap - 1) / InvCap);
        _equipBagPage = Math.Clamp(_equipBagPage, 0, bagPages - 1);

        var gearMap = new Dictionary<(int Row, int Col), (int Index, string Slot)>();
        for (int i = 0; i < GearSlotLayout.Length; i++)
            gearMap[(GearSlotLayout[i].Row, GearSlotLayout[i].Col)] = (i, GearSlotLayout[i].Slot);

        var statMap = new Dictionary<(int Row, int Col), string>();
        foreach (var s in StatIconLayout)
            statMap[(s.Row, s.Col)] = s.Icon;

        string? cSkillId = _inventory.GetCSkillEquippedId();
        string? activeSet = ActiveArmorSetId();

        // Rows 1..5
        for (int row = 1; row <= 5; row++)
        {
            for (int col = 0; col < GridCols; col++)
            {
                Rect2 box = SkyblockUi.ChestSlotRect(row, col);
                bool hover = box.HasPoint(mouse);

                if (gearMap.TryGetValue((row, col), out var g))
                {
                    ItemDef? item = _inventory.GetEquippedItem(g.Slot);
                    string? prefix = _inventory.GetEquippedPrefix(g.Slot);
                    bool sel = _keyboardTooltipActive && _equipFocusArea == "gear" && g.Index == _equipSlotSel;
                    if (item != null)
                    {
                        SkyblockUi.DrawChestSlot(this, R, box,
                            hover: hover,
                            selected: sel,
                            rarityUnderline: SkyblockUi.RarityBg(item.Rarity),
                            equipped: true,
                            reforged: prefix != null);
                        ItemIconCache.Draw(this, R, item.Id, box, 5f);
                    }
                    else
                    {
                        SkyblockUi.DrawChestSlot(this, R, box,
                            hover: hover,
                            selected: sel,
                            pane: "pane_lightgray");
                        McPixelIcons.Draw(this, R, $"slot_{g.Slot}", box, 9f);
                    }
                    continue;
                }

                // (3,2) C技能激活指示槽
                if (row == 3 && col == 2)
                {
                    if (cSkillId != null)
                    {
                        SkyblockUi.DrawChestSlot(this, R, box, hover: hover, activeTab: true);
                        ItemIconCache.Draw(this, R, cSkillId, box, 5f);
                        SkyblockUi.DrawSlotHotkey(this, R, box, "C");
                    }
                    else
                    {
                        SkyblockUi.DrawChestSlot(this, R, box, hover: hover, pane: "pane_lightgray", dimmed: true);
                        McPixelIcons.Draw(this, R, "book", box, 9f, C(190, 190, 200, 0.55f));
                    }
                    continue;
                }

                // (4,2) 套装激活指示槽
                if (row == 4 && col == 2)
                {
                    if (activeSet != null)
                    {
                        SkyblockUi.DrawChestSlot(this, R, box, hover: hover, placed: true);
                        McPixelIcons.Draw(this, R, "emerald", box, 6f);
                    }
                    else
                    {
                        SkyblockUi.DrawChestSlot(this, R, box, hover: hover, pane: "pane_lightgray", dimmed: true);
                        McPixelIcons.Draw(this, R, "armor", box, 9f, C(190, 190, 200, 0.55f));
                    }
                    continue;
                }

                // (2,4) 中央自机立绘槽
                if (row == 2 && col == 4)
                {
                    SkyblockUi.DrawChestSlot(this, R, box, hover: hover);
                    if (_run != null)
                    {
                        Texture2D? sprite = AssetLibrary.LoadTexture(_run.Character.IdlePath)
                                            ?? AssetLibrary.LoadTexture(_run.Character.PortraitPath);
                        if (sprite != null)
                        {
                            float inner = 44f;
                            float sc = Math.Min(inner / sprite.GetWidth(), inner / sprite.GetHeight());
                            float dw = sprite.GetWidth() * sc;
                            float dh = sprite.GetHeight() * sc;
                            DrawTextureRect(sprite,
                                UiDraw.Rect(R, box.Position.X + (box.Size.X - dw) / 2f,
                                            box.Position.Y + (box.Size.Y - dh) / 2f, dw, dh), false);
                        }
                    }
                    continue;
                }

                if (statMap.TryGetValue((row, col), out string? sIcon))
                {
                    SkyblockUi.DrawChestSlot(this, R, box, hover: hover);
                    McPixelIcons.Draw(this, R, sIcon, box, 6f);
                    continue;
                }

                if (row == 5)
                {
                    (string? ctrlIcon, string? tag) = col switch
                    {
                        0 when bagPages > 1 && _equipBagPage > 0 => ("arrow_left", null),
                        3 => ("ender_pearl", "B"),
                        4 => ("barrier", "Esc"),
                        5 => ("nether_star", "N"),
                        8 when bagPages > 1 && _equipBagPage + 1 < bagPages => ("arrow_right", null),
                        _ => ((string?)null, (string?)null),
                    };
                    if (ctrlIcon != null)
                    {
                        SkyblockUi.DrawChestSlot(this, R, box, hover: hover);
                        McPixelIcons.Draw(this, R, ctrlIcon, box, 6f);
                        if (tag != null)
                            SkyblockUi.DrawSlotHotkey(this, R, box, tag);
                        continue;
                    }
                }

                SkyblockUi.DrawChestSlot(this, R, box, pane: "pane_black");
            }
        }

        // 中间 Inventory 标签
        SkyblockUi.Text(this, R, "Inventory · 点击物品穿戴/卸下",
                        SkyblockUi.ChestGridX + 2f, SkyblockUi.ChestInvLabelY,
                        16, SkyblockUi.McTitle, shadow: false);
        if (bagPages > 1)
        {
            SkyblockUi.Text(this, R, $"第 {_equipBagPage + 1}/{bagPages} 页",
                            SkyblockUi.ChestGridX + SkyblockUi.ChestSlotSize * 9f - 2f,
                            SkyblockUi.ChestInvLabelY + 2f, 13, SkyblockUi.McSubTitle, shadow: false, align: "right");
        }

        // 下方 9×3 + 9×1 背包格
        (List<ItemStackEntry> visible, int start) = VisibleSlice(entries, _equipBagPage, InvCap);
        for (int i = 0; i < InvCap; i++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols);
            if (i >= visible.Count)
            {
                SkyblockUi.DrawChestSlot(this, R, box);
                continue;
            }
            ItemStackEntry e = visible[i];
            SkyblockUi.DrawChestSlot(this, R, box,
                hover: box.HasPoint(mouse),
                selected: _keyboardTooltipActive && _equipFocusArea == "bag" && start + i == _equipBagSel,
                rarityUnderline: SkyblockUi.RarityBg(e.Item.Rarity),
                equipped: e.EquippedSlot != null,
                reforged: e.Prefix != null);
            ItemIconCache.Draw(this, R, e.Id, box, 5f);
            SkyblockUi.CountBadge(this, R, box, e.Count, 14);
        }
    }

    private void DrawEquipChooser()
    {
        SkyblockUi.Fill(this, R, 0f, 0f, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight,
                        C(0, 0, 0, 0.62f));

        const float cx = SkyblockUi.ChestX;
        const float cy = 188f;
        const float cw = SkyblockUi.ChestW;
        const float ch = 288f;
        SkyblockUi.DrawWindow(this, R, new Rect2(cx, cy, cw, ch));

        string slotLabel = ItemData.Catalog.SlotLabels.GetValueOrDefault(_choosingSlot!, _choosingSlot!);
        SkyblockUi.Text(this, R, $"Select {slotLabel} · 选择装备", cx + 23f, cy + 18f,
                        18, SkyblockUi.McTitle, shadow: false);

        float gridX = cx + 21f;
        float gridTop = cy + 51f;
        Vector2 mp = Mouse;
        List<ItemStackEntry> entries = _inventory.GetEquippableEntriesForSlot(_choosingSlot!);
        (List<ItemStackEntry> visible, int start) = VisibleSlice(entries, _choosePage, 27);
        ItemStackEntry? hovered = null;
        int hoveredCtrl = -1;

        for (int i = 0; i < 27; i++)
        {
            Rect2 slot = SkyblockUi.LocalChestSlotRect(gridX, gridTop, i / GridCols, i % GridCols);
            if (i >= visible.Count)
            {
                SkyblockUi.DrawChestSlot(this, R, slot);
                continue;
            }
            ItemStackEntry e = visible[i];
            bool hover = slot.HasPoint(mp);
            if (hover) hovered = e;
            SkyblockUi.DrawChestSlot(this, R, slot,
                hover: hover,
                selected: start + i == _chooseSelected,
                rarityUnderline: SkyblockUi.RarityBg(e.Item.Rarity),
                equipped: e.EquippedSlot != null,
                reforged: e.Prefix != null);
            ItemIconCache.Draw(this, R, e.Id, slot, 5f);
            SkyblockUi.CountBadge(this, R, slot, e.Count, 14);
        }

        for (int col = 0; col < GridCols; col++)
        {
            Rect2 slot = SkyblockUi.LocalChestSlotRect(gridX, gridTop, 3, col);
            bool hover = slot.HasPoint(mp);
            if (col == 3)
            {
                if (hover) hoveredCtrl = 3;
                bool hasEq = _inventory.GetEquippedItem(_choosingSlot!) != null;
                SkyblockUi.DrawChestSlot(this, R, slot, hover: hover, dimmed: !hasEq);
                McPixelIcons.Draw(this, R, "bag", slot, 6f);
            }
            else if (col == 4)
            {
                if (hover) hoveredCtrl = 4;
                SkyblockUi.DrawChestSlot(this, R, slot, hover: hover);
                McPixelIcons.Draw(this, R, "barrier", slot, 6f);
                SkyblockUi.DrawSlotHotkey(this, R, slot, "Esc");
            }
            else
            {
                SkyblockUi.DrawChestSlot(this, R, slot, pane: "pane_black");
            }
        }

        if (hovered != null)
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildTooltipLines(_inventory, hovered.Item, hovered.Prefix,
                    count: hovered.Count, equippedSlot: hovered.EquippedSlot,
                    actionHint: "左键点击装备!"));
        }
        else if (hoveredCtrl == 3)
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip($"卸下当前{slotLabel}", SkyblockUi.McTextRed,
                    new[] { ("将该部位当前装备卸下并留在背包", SkyblockUi.McTextGray) }, "点击卸下!"));
        }
        else if (hoveredCtrl == 4)
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("取消", SkyblockUi.McTextRed,
                    new[] { ("返回装备与属性界面", SkyblockUi.McTextGray) }, "点击或按 Esc 取消!"));
        }
    }

    private void DrawEquipmentTooltip()
    {
        Vector2 mp = Mouse;
        if (DrawTabTooltipIfHovered(mp))
            return;

        // 1. 装备槽 Tooltip
        foreach (var g in GearSlotLayout)
        {
            if (!SkyblockUi.ChestSlotRect(g.Row, g.Col).HasPoint(mp)) continue;
            DrawGearSlotTooltip(mp, g.Slot);
            return;
        }

        // 2. (3,2) C技能槽 & (4,2) 套装加成槽
        if (SkyblockUi.ChestSlotRect(3, 2).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp, BuildStatIconTooltip("cskill"));
            return;
        }
        if (SkyblockUi.ChestSlotRect(4, 2).HasPoint(mp))
        {
            string? activeSet = ActiveArmorSetId();
            var desc = new List<(string, Color)>();
            if (activeSet == "lapis")
            {
                desc.Add(("✔ 已激活：Lapis Armor 四件套", SkyblockUi.McTextGreen));
                desc.Add(("四件齐全时提供额外的防御与经验/掉落加成", SkyblockUi.McTextGray));
            }
            else if (activeSet == "heavy")
            {
                desc.Add(("✔ 已激活：Heavy Armor 四件套", SkyblockUi.McTextGreen));
                desc.Add(("四件齐全时提供高额防御与减伤效果", SkyblockUi.McTextGray));
            }
            else
            {
                desc.Add(("当前未集齐 4 件同名护甲套装", SkyblockUi.McTextGray));
                desc.Add(("集齐 Lapis / Heavy 四件套可激活套装特效", SkyblockUi.McTextDarkGray));
            }
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("套装加成 · Set Bonus",
                    activeSet != null ? SkyblockUi.McTextGreen : SkyblockUi.McTextGray, desc));
            return;
        }

        // 3. 中央自机简介槽 (2,4)
        if (SkyblockUi.ChestSlotRect(2, 4).HasPoint(mp) && _run != null)
        {
            var desc = new List<(string, Color)>();
            foreach (string line in _run.Character.Intro)
                desc.Add((line, SkyblockUi.McTextGray));
            desc.Add((string.Empty, Colors.White));
            desc.Add(($"高速移速: {_run.Character.SpeedNormal:0.#} · 低速移速: {_run.Character.SpeedFocused:0.#}", SkyblockUi.McTextAqua));
            desc.Add(($"初始残机: {_run.Character.StartLives} · 符卡: {_run.Character.StartBombs}", SkyblockUi.McTextGreen));
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip(_run.Character.Title, SkyblockUi.CoinGold, desc));
            return;
        }

        // 4. 右侧属性详情图标 Tooltip
        foreach (var s in StatIconLayout)
        {
            if (!SkyblockUi.ChestSlotRect(s.Row, s.Col).HasPoint(mp)) continue;
            SkyblockUi.ItemTooltip(this, R, mp, BuildStatIconTooltip(s.Key));
            return;
        }

        // 5. Row 5 按钮 Tooltip
        if (SkyblockUi.ChestSlotRect(5, 3).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip(_preStart ? "放弃出征 (B)" : "撤离入库 (B)",
                    SkyblockUi.McTextRed,
                    new[] { (_preStart ? "取消出征并将全部携带物资退回仓库" : "结束本局远征并将战利品存入仓库", SkyblockUi.McTextGray) },
                    "点击确认!"));
            return;
        }
        if (SkyblockUi.ChestSlotRect(5, 4).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("返回主菜单 (Esc)", SkyblockUi.McTextRed,
                    new[] { ("退出当前界面并返回主菜单", SkyblockUi.McTextGray) }, "点击确认!"));
            return;
        }
        if (SkyblockUi.ChestSlotRect(5, 5).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip(_preStart ? "出发进入第 1 面 (N)" : $"进入第 {_stageNum + 1} 面 (N)",
                    SkyblockUi.McTextGreen,
                    new[] { ("确认当前装备并开启战斗", SkyblockUi.McTextGray) }, "点击确认!"));
            return;
        }

        // 6. 下方背包槽位 Tooltip
        List<ItemStackEntry> entries = _inventory.GetInventoryEntries();
        (List<ItemStackEntry> visible, int start) = VisibleSlice(entries, _equipBagPage, InvCap);
        for (int i = 0; i < visible.Count; i++)
        {
            if (!SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols).HasPoint(mp)) continue;
            ItemStackEntry e = visible[i];
            string? hint = e.Item.IsEquippable
                ? (e.EquippedSlot != null ? "点击卸下!" : "点击装备!")
                : null;
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildTooltipLines(_inventory, e.Item, e.Prefix,
                    count: e.Count, equippedSlot: e.EquippedSlot, actionHint: hint));
            return;
        }

        // 7. 键盘焦点 Tooltip 回退
        if (_keyboardTooltipActive)
        {
            if (_equipFocusArea == "gear")
            {
                var g = GearSlotLayout[Math.Clamp(_equipSlotSel, 0, GearSlotLayout.Length - 1)];
                Rect2 box = SkyblockUi.ChestSlotRect(g.Row, g.Col);
                DrawGearSlotTooltip(new Vector2(box.Position.X + box.Size.X, box.Position.Y + 12f), g.Slot);
            }
            else if (entries.Count > 0)
            {
                int idx = Math.Clamp(_equipBagSel, 0, entries.Count - 1) - start;
                if (idx >= 0 && idx < visible.Count)
                {
                    ItemStackEntry e = visible[idx];
                    Rect2 box = SkyblockUi.ChestSlotRect(6 + idx / GridCols, idx % GridCols);
                    string? hint = e.Item.IsEquippable ? (e.EquippedSlot != null ? "Enter 卸下!" : "Enter 装备!") : null;
                    SkyblockUi.ItemTooltip(this, R,
                        new Vector2(box.Position.X + box.Size.X, box.Position.Y + 12f),
                        SkyblockLore.BuildTooltipLines(_inventory, e.Item, e.Prefix,
                            count: e.Count, equippedSlot: e.EquippedSlot, actionHint: hint));
                }
            }
        }
    }

    private void DrawGearSlotTooltip(Vector2 anchor, string slot)
    {
        string slotLabel = ItemData.Catalog.SlotLabels.GetValueOrDefault(slot, slot);
        ItemDef? item = _inventory.GetEquippedItem(slot);
        if (item != null)
        {
            string? prefix = _inventory.GetEquippedPrefix(slot);
            SkyblockUi.ItemTooltip(this, R, anchor,
                SkyblockLore.BuildTooltipLines(_inventory, item, prefix,
                    equippedSlot: slot,
                    actionHint: "左键/Enter 更换 · 右键/X 卸下!"));
        }
        else
        {
            SkyblockUi.ItemTooltip(this, R, anchor,
                SkyblockLore.BuildMenuButtonTooltip($"空{slotLabel}槽位", SkyblockUi.McTextGray,
                    new[] { ($"在此槽位穿戴一件{slotLabel}", SkyblockUi.McTextDarkGray) },
                    "左键/Enter 从背包选择装备!"));
        }
    }

    private List<(string Text, Color Color)> BuildStatIconTooltip(string key)
    {
        Dictionary<string, double> stats = _inventory.GetEquippedStats();
        switch (key)
        {
            case "combat":
            {
                double cd = stats.GetValueOrDefault("crit_damage", 0.0);
                return SkyblockLore.BuildMenuButtonTooltip("战斗属性 · Combat Stats", SkyblockUi.McTextRed,
                    new[]
                    {
                        ($"☠ 暴击伤害加成: +{cd:0.###}%", SkyblockUi.StatCrit),
                        ("由武器、护甲及重铸前缀提供", SkyblockUi.McTextGray),
                    });
            }
            case "vital":
            {
                double hp = stats.GetValueOrDefault("health", 0.0);
                double def = stats.GetValueOrDefault("defense", 0.0);
                double regen = stats.GetValueOrDefault("health_regen", 0.0);
                return SkyblockLore.BuildMenuButtonTooltip("生存属性 · Health & Defense", SkyblockUi.CoinGold,
                    new[]
                    {
                        ($"❤ 生命: +{hp:0.###}", SkyblockUi.StatHealth),
                        ($"❈ 防御: +{def:0.###}", SkyblockUi.StatDefense),
                        ($"❣ 生命回复: +{regen:0.###}", SkyblockUi.StatHealth),
                    });
            }
            case "cskill":
            {
                string? cId = _inventory.GetCSkillEquippedId();
                if (cId != null && ItemData.Catalog.CSkills.TryGetValue(cId, out CSkillDef? cs))
                {
                    int per = _run?.Character.Key == "mage" ? cs.PerStage + 1 : cs.PerStage;
                    string? slot = _inventory.GetEquippedSlot(cId);
                    string? prefix = slot != null ? _inventory.GetEquippedPrefix(slot) : null;
                    return SkyblockLore.BuildMenuButtonTooltip($"C技能 · {cs.Name}", SkyblockUi.Orange,
                        new[]
                        {
                            ($"来源：{_inventory.GetDisplayName(cId, prefix)}", SkyblockUi.McTextAqua),
                            (cs.Desc, SkyblockUi.McTextGray),
                            ($"每面可用次数：{per}" + (_run?.Character.Key == "mage" ? "（魔法使 +1）" : ""), SkyblockUi.McTextGreen),
                            ($"✎ 总智力：+{stats.GetValueOrDefault("intelligence", 0.0):0.###}", SkyblockUi.StatIntel),
                        });
                }
                return SkyblockLore.BuildMenuButtonTooltip("智力与 C 技能", SkyblockUi.McTextAqua,
                    new[]
                    {
                        ($"✎ 智力: +{stats.GetValueOrDefault("intelligence", 0.0):0.###}", SkyblockUi.StatIntel),
                        ("当前未装备带 C 技能的武器或饰品", SkyblockUi.McTextGray),
                    });
            }
            case "speed":
            {
                double spd = stats.GetValueOrDefault("speed", 0.0);
                return SkyblockLore.BuildMenuButtonTooltip("速度与操控 · Speed", Colors.White,
                    new[]
                    {
                        ($"✦ 装备速度加成: +{spd:0.###}", SkyblockUi.StatSpeed),
                        (_run != null ? $"基础高速/低速: {_run.Character.SpeedNormal:0.#} / {_run.Character.SpeedFocused:0.#}" : "基础移速", SkyblockUi.McTextGray),
                    });
            }
            case "passives":
            {
                ItemEffects eff = ItemEffects.Aggregate(_inventory, Math.Max(1, _stageNum));
                var shown = new Dictionary<string, EffectValue>();
                foreach (var kv in eff.Values)
                {
                    if (kv.Value.IsBool ? kv.Value.Flag : (kv.Value.Number != 0.0 && kv.Value.Number != 1.0))
                        shown[kv.Key] = kv.Value;
                }
                List<string> lines = EffectLore.Build(shown);
                var desc = new List<(string, Color)>();
                if (lines.Count == 0)
                    desc.Add(("暂无额外被动词条", SkyblockUi.McTextGray));
                else
                    foreach (string l in lines)
                        desc.Add(("• " + l, SkyblockUi.McTextGreen));
                if (_run?.Character.Key == "frozen_blaze")
                    desc.Add(("★ Bling Armor：百分比词条 ×1.20", SkyblockUi.McTextAqua));
                return SkyblockLore.BuildMenuButtonTooltip("当前被动效果 · Active Effects", SkyblockUi.McTextGreen, desc);
            }
            default:
            {
                string title = _run?.Character.Title ?? "自机特性";
                var desc = _run?.Character.Intro.Select(l => (l, SkyblockUi.McTextGray)).ToList()
                           ?? new List<(string, Color)>();
                return SkyblockLore.BuildMenuButtonTooltip(title, SkyblockUi.CoinGold, desc);
            }
        }
    }
}
