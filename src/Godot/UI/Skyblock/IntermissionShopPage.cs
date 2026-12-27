using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TouhouTransfered.Core.Items;

namespace TouhouTransfered.Game.UI;

public partial class IntermissionState
{
    private const int ShopInteriorCols = 7;
    private const int ShopInteriorRows = 4;
    private const int ShopPageCap = ShopInteriorCols * ShopInteriorRows; // 28

    private sealed class ShopRow
    {
        public ItemDef Item = null!;
        public int Count;
        public string? Prefix;
        public string DisplayName = string.Empty;
        public int BuyPrice;
        public int SellPrice;
    }

    private static readonly (int Row, string Icon, string Label, int CatIdx)[] ShopCatColumn =
    {
        (1, "sword", "武器", 1),
        (2, "helmet", "护甲", 2),
        (3, "ring", "护符", 3),
        (4, "bag", "重铸石与材料", 4),
    };

    private List<ShopRow> CurrentShopBuyStock()
    {
        var list = new List<ShopRow>();
        var seen = new HashSet<string>();
        foreach ((_, List<ShopEntry> group) in _inventory.GetShopStockGrouped())
        {
            foreach (ShopEntry e in group)
            {
                if (seen.Add(e.Item.Id))
                {
                    list.Add(new ShopRow
                    {
                        Item = e.Item,
                        DisplayName = e.Item.Name,
                        BuyPrice = e.BuyPrice,
                        Count = 1,
                    });
                }
            }
        }
        foreach (ShopEntry e in _inventory.GetShopStock())
        {
            if (seen.Add(e.Item.Id))
            {
                list.Add(new ShopRow
                {
                    Item = e.Item,
                    DisplayName = e.Item.Name,
                    BuyPrice = e.BuyPrice,
                    Count = 1,
                });
            }
        }

        return list.Where(r => MatchesShopCat(r.Item, _shopCatIdx)).ToList();
    }

    private static bool MatchesShopCat(ItemDef item, int catIdx) => catIdx switch
    {
        1 => item.ItemType == "weapon",
        2 => item.ItemType == "armor",
        3 => item.ItemType == "accessory",
        4 => item.ItemType is "reforge_stone" or "material" or "consumable",
        _ => true,
    };

    private List<ShopRow> CurrentShopSellStock() =>
        _inventory.GetSellableEntries().Select(e => new ShopRow
        {
            Item = e.Item,
            Count = e.Count,
            Prefix = e.Prefix,
            DisplayName = e.DisplayName,
            SellPrice = e.SellPrice,
        }).ToList();

    private void UpdateShopPage(InputService input)
    {
        if (input.IsJustPressed(Key.A))
        {
            _shopFocus = "buy";
            _keyboardTooltipActive = true;
        }
        if (input.IsJustPressed(Key.D))
        {
            _shopFocus = "sell";
            _keyboardTooltipActive = true;
        }

        if (_shopFocus == "buy")
        {
            List<ShopRow> buy = CurrentShopBuyStock();
            if (buy.Count == 0) return;
            _shopSelected = Math.Clamp(_shopSelected, 0, buy.Count - 1);
            int totalPages = Math.Max(1, (buy.Count + ShopPageCap - 1) / ShopPageCap);

            int next = _shopSelected;
            if (input.IsJustPressed(Key.Left)) next = (_shopSelected - 1 + buy.Count) % buy.Count;
            if (input.IsJustPressed(Key.Right)) next = (_shopSelected + 1) % buy.Count;
            if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
                next = _shopSelected - ShopInteriorCols >= 0 ? _shopSelected - ShopInteriorCols : _shopSelected;
            if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
                next = _shopSelected + ShopInteriorCols < buy.Count ? _shopSelected + ShopInteriorCols : _shopSelected;

            if (input.IsJustPressed(Key.Pageup) || input.WheelDirection < 0)
            {
                _shopPage = (_shopPage - 1 + totalPages) % totalPages;
                next = Math.Min(buy.Count - 1, _shopPage * ShopPageCap);
            }
            if (input.IsJustPressed(Key.Pagedown) || input.WheelDirection > 0)
            {
                _shopPage = (_shopPage + 1) % totalPages;
                next = Math.Min(buy.Count - 1, _shopPage * ShopPageCap);
            }

            if (next != _shopSelected)
            {
                _shopSelected = next;
                _shopPage = _shopSelected / ShopPageCap;
                _keyboardTooltipActive = true;
            }

            if (ConfirmPressed(input))
                BuyShopItem(buy[_shopSelected]);
        }
        else
        {
            List<ShopRow> sell = CurrentShopSellStock();
            if (sell.Count == 0)
            {
                if (ConfirmPressed(input))
                    SetMessage("背包中没有可出售的物品");
                return;
            }
            _shopSellSelected = Math.Clamp(_shopSellSelected, 0, sell.Count - 1);
            int next = _shopSellSelected;
            if (input.IsJustPressed(Key.Left)) next = (_shopSellSelected - 1 + sell.Count) % sell.Count;
            if (input.IsJustPressed(Key.Right)) next = (_shopSellSelected + 1) % sell.Count;
            if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
                next = _shopSellSelected - GridCols >= 0 ? _shopSellSelected - GridCols : _shopSellSelected;
            if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
                next = _shopSellSelected + GridCols < sell.Count ? _shopSellSelected + GridCols : _shopSellSelected;

            if (next != _shopSellSelected)
            {
                _shopSellSelected = next;
                _shopSellPage = _shopSellSelected / InvCap;
                _keyboardTooltipActive = true;
            }

            if (ConfirmPressed(input))
                SellShopItem(sell[_shopSellSelected], input.IsDown(Key.Shift));
        }
    }

    private void MouseShopClick(Vector2 mp, bool leftClick, bool rightClick)
    {
        List<ShopRow> buy = CurrentShopBuyStock();
        int totalPages = Math.Max(1, (buy.Count + ShopPageCap - 1) / ShopPageCap);

        if (leftClick)
        {
            // 1. 左列 0 分类筛选图标
            foreach (var c in ShopCatColumn)
            {
                if (!SkyblockUi.ChestSlotRect(c.Row, 0).HasPoint(mp)) continue;
                _shopCatIdx = _shopCatIdx == c.CatIdx ? 0 : c.CatIdx;
                _shopPage = 0;
                _shopSelected = 0;
                _root.Audio.PlaySfx("cursor", 0.5);
                return;
            }

            // 2. Row 5 翻页与控制栏
            if (_shopPage > 0 && SkyblockUi.ChestSlotRect(5, 0).HasPoint(mp))
            {
                _shopPage--;
                _shopSelected = _shopPage * ShopPageCap;
                return;
            }
            if (_shopPage + 1 < totalPages && SkyblockUi.ChestSlotRect(5, 8).HasPoint(mp))
            {
                _shopPage++;
                _shopSelected = _shopPage * ShopPageCap;
                return;
            }
            if (SkyblockUi.ChestSlotRect(5, 2).HasPoint(mp))
            {
                _shopFocus = "sell";
                _keyboardTooltipActive = true;
                SetMessage("点击下方 Inventory 物品即可出售（左键 1 件 / 右键整组）");
                _root.Audio.PlaySfx("ok", 0.45);
                return;
            }
            if (SkyblockUi.ChestSlotRect(5, 3).HasPoint(mp)) { OpenConfirm("extract"); return; }
            if (SkyblockUi.ChestSlotRect(5, 4).HasPoint(mp)) { OpenConfirm(_preStart ? "extract" : "exit"); return; }
            if (SkyblockUi.ChestSlotRect(5, 5).HasPoint(mp)) { OpenConfirm("next"); return; }
        }

        // 3. 中央 7×4 商品槽（左键直接购买）
        (List<ShopRow> visBuy, int bStart) = VisibleSlice(buy, _shopPage, ShopPageCap);
        for (int i = 0; i < visBuy.Count; i++)
        {
            int row = 1 + i / ShopInteriorCols;
            int col = 1 + i % ShopInteriorCols;
            if (!SkyblockUi.ChestSlotRect(row, col).HasPoint(mp)) continue;
            _shopFocus = "buy";
            _shopSelected = bStart + i;
            if (leftClick)
                BuyShopItem(visBuy[i]);
            return;
        }

        // 4. 下方 Inventory 36 格（左键卖 1 件，右键 / Shift 卖整组）
        List<ShopRow> sell = CurrentShopSellStock();
        (List<ShopRow> visSell, int sStart) = VisibleSlice(sell, _shopSellPage, InvCap);
        for (int i = 0; i < visSell.Count; i++)
        {
            if (!SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols).HasPoint(mp)) continue;
            _shopFocus = "sell";
            _shopSellSelected = sStart + i;
            SellShopItem(visSell[i], rightClick || _root.Input.IsDown(Key.Shift));
            return;
        }
    }

    private void BuyShopItem(ShopRow entry)
    {
        int price = entry.BuyPrice;
        if (_inventory.SpendCoins(price))
        {
            _inventory.AddItem(entry.Item.Id, 1);
            SaveInventory();
            SetMessage($"购买成功：{entry.Item.Name}（-{price:N0} Coins）");
            _root.Audio.PlaySfx("ok", 0.55);
        }
        else
        {
            SetMessage($"金币不足（需要 {price:N0} Coins）");
            _root.Audio.PlaySfx("cancel_menu", 0.5);
        }
    }

    private void SellShopItem(ShopRow entry, bool sellAll)
    {
        int qty = sellAll ? Math.Max(1, entry.Count) : 1;
        int totalGain = entry.SellPrice * qty;
        if (_inventory.RemoveItem(entry.Item.Id, qty, entry.Prefix))
        {
            _inventory.AddCoins(totalGain);
            SaveInventory();
            SetMessage($"出售成功：{entry.DisplayName} ×{qty}（+{totalGain:N0} Coins）");
            _root.Audio.PlaySfx("ok", 0.55);
        }
    }

    // ---- 绘制（完全还原 Farm Merchant 商店界面） ----

    private void DrawShopPage()
    {
        Vector2 mouse = Mouse;
        DrawTopTabRow();

        List<ShopRow> buy = CurrentShopBuyStock();
        int totalPages = Math.Max(1, (buy.Count + ShopPageCap - 1) / ShopPageCap);
        _shopPage = Math.Clamp(_shopPage, 0, totalPages - 1);
        _shopSelected = buy.Count == 0 ? 0 : Math.Clamp(_shopSelected, 0, buy.Count - 1);

        if (totalPages > 1)
        {
            SkyblockUi.Text(this, R, $"第 {_shopPage + 1}/{totalPages} 页",
                            SkyblockUi.ChestGridX + SkyblockUi.ChestSlotSize * 9f - 2f,
                            SkyblockUi.ChestY + 23f, 13, SkyblockUi.McSubTitle, shadow: false, align: "right");
        }

        (List<ShopRow> visBuy, int bStart) = VisibleSlice(buy, _shopPage, ShopPageCap);

        // Rows 1..4
        for (int row = 1; row <= 4; row++)
        {
            for (int col = 0; col < GridCols; col++)
            {
                Rect2 box = SkyblockUi.ChestSlotRect(row, col);
                bool hover = box.HasPoint(mouse);

                if (col == 0)
                {
                    var cat = ShopCatColumn[row - 1];
                    SkyblockUi.DrawChestSlot(this, R, box, hover: hover, activeTab: _shopCatIdx == cat.CatIdx);
                    McPixelIcons.Draw(this, R, cat.Icon, box, 6f);
                    continue;
                }
                if (col == 8)
                {
                    SkyblockUi.DrawChestSlot(this, R, box, pane: "pane_black");
                    continue;
                }

                int idxInPage = (row - 1) * ShopInteriorCols + (col - 1);
                if (idxInPage >= visBuy.Count)
                {
                    SkyblockUi.DrawChestSlot(this, R, box);
                    continue;
                }

                ShopRow itemRow = visBuy[idxInPage];
                SkyblockUi.DrawChestSlot(this, R, box,
                    hover: hover,
                    selected: _keyboardTooltipActive && _shopFocus == "buy" && bStart + idxInPage == _shopSelected,
                    rarityUnderline: SkyblockUi.RarityBg(itemRow.Item.Rarity),
                    unaffordableDot: _inventory.Coins < itemRow.BuyPrice);
                ItemIconCache.Draw(this, R, itemRow.Item.Id, box, 5f);
            }
        }

        // Row 5 Merchant 控制栏
        for (int col = 0; col < GridCols; col++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(5, col);
            bool hover = box.HasPoint(mouse);
            string? icon = col switch
            {
                0 when _shopPage > 0 => "arrow_left",
                2 => "hopper",
                3 => "ender_pearl",
                4 => "barrier",
                5 => "nether_star",
                8 when _shopPage + 1 < totalPages => "arrow_right",
                _ => null,
            };

            if (icon == null)
            {
                SkyblockUi.DrawChestSlot(this, R, box, pane: "pane_black");
                continue;
            }
            string? tag = col switch { 3 => "B", 4 => "Esc", 5 => "N", _ => null };
            SkyblockUi.DrawChestSlot(this, R, box, hover: hover, hotkeyTag: tag);
            McPixelIcons.Draw(this, R, icon, box, 6f);
        }

        // 中间 Inventory 标签（点击下方背包物品直接出售）
        List<ShopRow> sell = CurrentShopSellStock();
        SkyblockUi.Text(this, R, "Inventory · 点击下方物品直接出售",
                        SkyblockUi.ChestGridX + 2f, SkyblockUi.ChestInvLabelY,
                        16, SkyblockUi.McTitle, shadow: false);
        SkyblockUi.Text(this, R, $"可出售 {sell.Count} 组",
                        SkyblockUi.ChestGridX + SkyblockUi.ChestSlotSize * 9f - 2f,
                        SkyblockUi.ChestInvLabelY + 2f, 13, SkyblockUi.McSubTitle, shadow: false, align: "right");

        int sellPages = Math.Max(1, (sell.Count + InvCap - 1) / InvCap);
        _shopSellPage = Math.Clamp(_shopSellPage, 0, sellPages - 1);
        _shopSellSelected = sell.Count == 0 ? 0 : Math.Clamp(_shopSellSelected, 0, sell.Count - 1);
        (List<ShopRow> visSell, int sStart) = VisibleSlice(sell, _shopSellPage, InvCap);

        for (int i = 0; i < InvCap; i++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols);
            if (i >= visSell.Count)
            {
                SkyblockUi.DrawChestSlot(this, R, box);
                continue;
            }
            ShopRow sr = visSell[i];
            bool eq = _inventory.IsEquipped(sr.Item.Id, sr.Prefix);
            SkyblockUi.DrawChestSlot(this, R, box,
                hover: box.HasPoint(mouse),
                selected: _keyboardTooltipActive && _shopFocus == "sell" && sStart + i == _shopSellSelected,
                rarityUnderline: SkyblockUi.RarityBg(sr.Item.Rarity),
                equipped: eq,
                reforged: sr.Prefix != null);
            ItemIconCache.Draw(this, R, sr.Item.Id, box, 5f);
            SkyblockUi.CountBadge(this, R, box, sr.Count, 14);
        }
    }

    private void DrawShopTooltip()
    {
        Vector2 mp = Mouse;
        if (DrawTabTooltipIfHovered(mp))
            return;

        // 1. 左侧分类按钮
        foreach (var c in ShopCatColumn)
        {
            if (!SkyblockUi.ChestSlotRect(c.Row, 0).HasPoint(mp)) continue;
            bool active = _shopCatIdx == c.CatIdx;
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip($"分类：{c.Label}",
                    active ? SkyblockUi.CoinGold : SkyblockUi.McTextGreen,
                    new[] { ("只显示该类型的商品", SkyblockUi.McTextGray) },
                    active ? "点击取消筛选!" : "点击筛选!"));
            return;
        }

        // 2. Row 5 控制图标
        List<ShopRow> buy = CurrentShopBuyStock();
        int totalPages = Math.Max(1, (buy.Count + ShopPageCap - 1) / ShopPageCap);

        if (_shopPage > 0 && SkyblockUi.ChestSlotRect(5, 0).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("上一页", SkyblockUi.McTextGreen,
                    new[] { ($"前往第 {_shopPage} 页", SkyblockUi.McTextGray) }, "点击翻页!"));
            return;
        }
        if (_shopPage + 1 < totalPages && SkyblockUi.ChestSlotRect(5, 8).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("下一页", SkyblockUi.McTextGreen,
                    new[] { ($"前往第 {_shopPage + 2} 页", SkyblockUi.McTextGray) }, "点击翻页!"));
            return;
        }
        if (SkyblockUi.ChestSlotRect(5, 2).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("出售物品 · Sell Item", SkyblockUi.McTextGreen,
                    new[]
                    {
                        ("直接点击下方 Inventory 中的物品即可出售", SkyblockUi.McTextGray),
                        ("左键出售 1 件 · 右键 / Shift 出售整组", SkyblockUi.McTextAqua),
                    }));
            return;
        }
        if (SkyblockUi.ChestSlotRect(5, 3).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip(_preStart ? "放弃出征 (B)" : "撤离入库 (B)",
                    SkyblockUi.McTextRed,
                    new[] { (_preStart ? "将携带物资退回仓库" : "结束本局并存入仓库", SkyblockUi.McTextGray) }, "点击确认!"));
            return;
        }
        if (SkyblockUi.ChestSlotRect(5, 4).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("返回主菜单 (Esc)", SkyblockUi.McTextRed,
                    new[] { ("退出并返回主菜单", SkyblockUi.McTextGray) }, "点击返回!"));
            return;
        }
        if (SkyblockUi.ChestSlotRect(5, 5).HasPoint(mp))
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip(_preStart ? "出发进入第 1 面 (N)" : $"进入第 {_stageNum + 1} 面 (N)",
                    SkyblockUi.McTextGreen,
                    new[] { ("确认整备并开始战斗", SkyblockUi.McTextGray) }, "点击确认!"));
            return;
        }

        // 3. 中央 7×4 商品槽
        (List<ShopRow> visBuy, _) = VisibleSlice(buy, _shopPage, ShopPageCap);
        for (int i = 0; i < visBuy.Count; i++)
        {
            if (!SkyblockUi.ChestSlotRect(1 + i / ShopInteriorCols, 1 + i % ShopInteriorCols).HasPoint(mp))
                continue;
            ShopRow e = visBuy[i];
            int owned = _inventory.TotalCount(e.Item.Id);
            bool afford = _inventory.Coins >= e.BuyPrice;
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildTooltipLines(_inventory, e.Item, null,
                    count: owned > 0 ? owned : null,
                    buyPrice: e.BuyPrice,
                    coinsAvailable: _inventory.Coins,
                    actionHint: afford ? "左键点击购买 1 件!" : "金币不足!"));
            return;
        }

        // 4. 下方出售背包槽
        List<ShopRow> sell = CurrentShopSellStock();
        (List<ShopRow> visSell, _) = VisibleSlice(sell, _shopSellPage, InvCap);
        for (int i = 0; i < visSell.Count; i++)
        {
            if (!SkyblockUi.ChestSlotRect(6 + i / GridCols, i % GridCols).HasPoint(mp))
                continue;
            ShopRow e = visSell[i];
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildTooltipLines(_inventory, e.Item, e.Prefix,
                    count: e.Count,
                    sellPrice: e.SellPrice,
                    actionHint: e.Count > 1 ? "左键出售 1 件 · 右键/Shift 全部出售!" : "左键点击出售!"));
            return;
        }

        // 5. 键盘光标悬停提示回退
        if (_keyboardTooltipActive)
        {
            if (_shopFocus == "buy" && _shopSelected >= 0 && _shopSelected < buy.Count)
            {
                int bIdxInPage = _shopSelected - (_shopPage * ShopPageCap);
                if (bIdxInPage >= 0 && bIdxInPage < visBuy.Count)
                {
                    Rect2 selBox = SkyblockUi.ChestSlotRect(1 + bIdxInPage / ShopInteriorCols, 1 + bIdxInPage % ShopInteriorCols);
                    Vector2 anchor = new Vector2(selBox.Position.X + selBox.Size.X * 0.72f,
                                                 selBox.Position.Y + selBox.Size.Y * 0.72f);
                    ShopRow e = visBuy[bIdxInPage];
                    int owned = _inventory.TotalCount(e.Item.Id);
                    bool afford = _inventory.Coins >= e.BuyPrice;
                    SkyblockUi.ItemTooltip(this, R, anchor,
                        SkyblockLore.BuildTooltipLines(_inventory, e.Item, null,
                            count: owned > 0 ? owned : null,
                            buyPrice: e.BuyPrice,
                            coinsAvailable: _inventory.Coins,
                            actionHint: afford ? "确认键购买 1 件!" : "金币不足!"));
                }
            }
            else if (_shopFocus == "sell" && _shopSellSelected >= 0 && _shopSellSelected < sell.Count)
            {
                int sIdxInPage = _shopSellSelected - (_shopSellPage * InvCap);
                if (sIdxInPage >= 0 && sIdxInPage < visSell.Count)
                {
                    Rect2 selBox = SkyblockUi.ChestSlotRect(6 + sIdxInPage / GridCols, sIdxInPage % GridCols);
                    Vector2 anchor = new Vector2(selBox.Position.X + selBox.Size.X * 0.72f,
                                                 selBox.Position.Y + selBox.Size.Y * 0.72f);
                    ShopRow e = visSell[sIdxInPage];
                    SkyblockUi.ItemTooltip(this, R, anchor,
                        SkyblockLore.BuildTooltipLines(_inventory, e.Item, e.Prefix,
                            count: e.Count,
                            sellPrice: e.SellPrice,
                            actionHint: e.Count > 1 ? "确认键出售 1 件 · Shift 全部出售!" : "确认键出售!"));
                }
            }
        }
    }
}
