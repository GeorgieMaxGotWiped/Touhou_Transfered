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
/// 关卡间休整界面 & 本地仓库（居中 528×666 原版 Minecraft 双箱 + 右侧多段彩色 Hypixel SkyBlock 计分板）：
///   · 顶行 Row 0 为带 1~4 快捷键角标的 SkyBlock 页签栏
///   · 确认弹窗采用 9×3 居中 MC 箱子（Enter 绿方块 / Esc 红方块）
///   · 右侧计分板实时展示 Purse、生命/防御/智力、C 技能与锻造状态
/// </summary>
public partial class IntermissionState : Control, IGameState
{
    private const int GridCols = 9;
    private const int InvCap = GridCols * 4; // 36 (9×3 背包 + 9×1 快捷栏)

    private string[] _pageIds = { "equip", "inventory", "shop", "forge" };
    private string[] _pageLabels = { "装备与属性", "背包", "商店", "重铸铁砧" };
    private string[] _pageIcons = { "armor", "chest", "emerald", "anvil" };
    private string _bagName = "背包";
    private bool _storageMode;

    private readonly GameRoot _root;
    private readonly RunState? _run;
    private readonly int _stageNum;
    private readonly bool _preStart;
    private ItemInventory _inventory;

    private int _pageIdx;
    private string _message = string.Empty;
    private int _messageTimer;
    private double _messageAge;
    private Color _messageColor = SkyblockUi.McTextGreen;
    private string? _confirmAction; // null / "exit" / "extract" / "next"
    private int _confirmChoice;

    // 装备页状态
    private string _equipFocusArea = "gear"; // "gear" / "bag"
    private int _equipSlotSel;
    private int _equipBagSel;
    private int _equipBagPage;
    private string? _choosingSlot;
    private int _chooseSelected;
    private int _choosePage;

    // 背包/仓库页状态
    private int _invCatIdx;
    private ItemSortMode _invSort = ItemSortMode.RarityDesc;
    private int _invPage;
    private int _invSelected;

    // 商店页状态
    private string _shopFocus = "buy"; // "buy" (top 7x4) / "sell" (bottom 9x4)
    private int _shopCatIdx;           // 0=全部 1=武器 2=护甲 3=护符 4=石头与材料
    private int _shopPage;
    private int _shopSellPage;
    private int _shopSelected;
    private int _shopSellSelected;

    // 锻造页状态
    private string _forgeMode = "stone";
    private int _forgeStoneIdx;
    private int _forgeItemIdx;
    private int _forgeItemPage;
    private int _forgeStonePage;
    private string? _placedItemId;
    private string? _placedStoneId;
    private string? _placedItemPrefix;

    // 动效与键盘 Tooltip 状态
    private double _uiTime;
    private double _coinTarget;
    private double _coinAnim;
    private bool _keyboardTooltipActive;
    private Vector2 _lastMouse = new(-1, -1);

    public IntermissionState(GameRoot root, RunState run, int stageNum, bool preStart = false)
    {
        _root = root;
        _run = run;
        _stageNum = stageNum;
        _preStart = preStart;
        _inventory = run.Inventory ?? new ItemInventory(ItemData.Catalog);
    }

    /// <summary>主菜单进入的本地仓库（StorageState 复用）。</summary>
    public IntermissionState(GameRoot root)
    {
        _root = root;
        _run = null;
        _stageNum = 0;
        _preStart = false;
        _storageMode = true;
        _bagName = "仓库";
        _pageIds = new[] { "inventory", "forge" };
        _pageLabels = new[] { "仓库存物", "重铸工坊" };
        _pageIcons = new[] { "chest", "anvil" };
        _inventory = Warehouse.Load(ItemData.Catalog, ConfigPaths.WarehouseFile);
    }

    public void Enter()
    {
        _root.UiLayer.AddChild(this);
        _root.Audio.StopMusic();

        _equipFocusArea = "gear";
        _equipSlotSel = 0;
        _equipBagSel = 0;
        _equipBagPage = 0;
        _choosingSlot = null;
        _chooseSelected = 0;
        _choosePage = 0;

        _invCatIdx = 0;
        _invSort = ItemSortMode.RarityDesc;
        _invPage = 0;
        _invSelected = 0;

        _shopFocus = "buy";
        _shopCatIdx = 0;
        _shopPage = 0;
        _shopSellPage = 0;
        _shopSelected = 0;
        _shopSellSelected = 0;

        _forgeMode = "stone";
        _forgeStoneIdx = 0;
        _forgeItemIdx = 0;
        _forgeItemPage = 0;
        _forgeStonePage = 0;
        _placedItemId = null;
        _placedStoneId = null;
        _placedItemPrefix = null;

        _message = string.Empty;
        _messageTimer = 0;
        _confirmAction = null;
        _confirmChoice = 0;
        _keyboardTooltipActive = false;

        if (_storageMode)
            _inventory = Warehouse.Load(ItemData.Catalog, ConfigPaths.WarehouseFile);

        if (_root.PageStart >= 0)
            SetPage(_root.PageStart);

        _uiTime = 0.0;
        _coinTarget = _inventory.Coins;
        _coinAnim = _inventory.Coins;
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
        TextureFilter = TextureFilterEnum.Nearest;
    }

    // ---- 存档 / 提示 / 导航 ----

    private void SaveInventory()
    {
        if (_storageMode)
        {
            Warehouse.Save(_inventory, ConfigPaths.WarehouseFile);
            return;
        }
        _run!.SetInventory(_inventory, Math.Max(1, _stageNum));
    }

    private void SetMessage(string text, int frames = 90)
    {
        _message = text;
        _messageTimer = frames;
        _messageAge = 0.0;
        string[] warnWords = { "不足", "失败", "请先", "没有", "空的", "不能", "无法" };
        _messageColor = warnWords.Any(text.Contains) ? SkyblockUi.McTextRed : SkyblockUi.McTextGreen;
    }

    private string CurrentPageId => _pageIds[Math.Clamp(_pageIdx, 0, _pageIds.Length - 1)];
    private bool IsPage(string id) => CurrentPageId == id;

    private void SetPage(int idx)
    {
        _pageIdx = ((idx % _pageLabels.Length) + _pageLabels.Length) % _pageLabels.Length;
        _choosingSlot = null;
        _chooseSelected = 0;
        _message = string.Empty;
        _keyboardTooltipActive = false;
    }

    private void GoMenu()
    {
        SaveInventory();
        _root.Machine.Switch(new MainMenuState(_root));
    }

    private void ContinueNextStage()
    {
        SaveInventory();
        int next = _stageNum <= 0 ? 1 : _stageNum + 1;
        if (!Battle.StagePlan.Available(next))
        {
            if (_stageNum < 6)
                _root.ShowNotice($"第 {next} 面尚未接入 · 回到主菜单", 2500);
            _root.Machine.Switch(new MainMenuState(_root));
            return;
        }
        if (_run == null)
            return;
        _run.SetInventory(_inventory, next);
        _root.SwitchStage(_run, null, next);
    }

    private void Extract()
    {
        SaveInventory();
        ItemInventory warehouse = Warehouse.Load(ItemData.Catalog, ConfigPaths.WarehouseFile);
        warehouse.MergeFrom(_inventory);
        Warehouse.Save(warehouse, ConfigPaths.WarehouseFile);
        _root.ShowNotice(_preStart ? "已取消出征：携带的物资已退回仓库" : "已撤离：本局物资已存入仓库", 3000);
        _root.Machine.Switch(new MainMenuState(_root));
    }

    private void OpenConfirm(string action)
    {
        _confirmAction = action;
        _confirmChoice = 0;
    }

    private static bool ConfirmPressed(InputService keys) =>
        keys.IsJustPressed(Key.Enter) || keys.IsJustPressed(Key.Z) || keys.IsJustPressed(Key.Space);

    private void ExecuteConfirmAction(string? action)
    {
        if (action == "exit") GoMenu();
        else if (action == "extract") Extract();
        else if (action == "next") ContinueNextStage();
    }

    private void UpdateConfirmDialog(InputService keys)
    {
        if (keys.IsJustPressed(Key.Escape) || keys.IsJustPressed(Key.X))
        {
            _confirmAction = null;
            return;
        }
        if (keys.IsJustPressed(Key.Left) || keys.IsJustPressed(Key.A) ||
            keys.IsJustPressed(Key.Right) || keys.IsJustPressed(Key.D) ||
            keys.IsJustPressed(Key.Up) || keys.IsJustPressed(Key.Down))
        {
            _confirmChoice = (_confirmChoice + 1) % 2;
        }
        if (ConfirmPressed(keys))
        {
            string? action = _confirmAction;
            _confirmAction = null;
            if (_confirmChoice == 1)
                ExecuteConfirmAction(action);
        }
    }

    // ---- 更新 ----

    public void Update(double dt)
    {
        dt = Math.Clamp(dt, 0.0, 0.05);
        _uiTime += dt;

        double targetCoins = _inventory.Coins;
        _coinTarget = targetCoins;
        _coinAnim += (targetCoins - _coinAnim) * Math.Min(1.0, dt * 16.0);
        if (Math.Abs(targetCoins - _coinAnim) < 0.35)
            _coinAnim = targetCoins;

        if (_messageTimer > 0)
        {
            _messageAge += dt;
            _messageTimer--;
            if (_messageTimer <= 0)
                _message = string.Empty;
        }

        InputService input = _root.Input;
        Vector2 mp = input.LogicalMouse;
        if (mp.DistanceTo(_lastMouse) > 1.5f)
        {
            _lastMouse = mp;
            _keyboardTooltipActive = false;
        }

        bool leftClick = input.MouseClicked(MouseButton.Left);
        bool rightClick = input.MouseClicked(MouseButton.Right);

        if (_confirmAction != null)
        {
            if (leftClick) MouseConfirmClick(mp);
            else UpdateConfirmDialog(input);
            QueueRedraw();
            return;
        }

        if (_storageMode)
        {
            UpdateStorageMode(input, mp, leftClick, rightClick);
            QueueRedraw();
            return;
        }

        if (_choosingSlot != null)
        {
            if (leftClick || rightClick) MouseChooserClick(mp, leftClick, rightClick);
            else UpdateEquipChooserKeys(input);
            QueueRedraw();
            return;
        }

        if (leftClick || rightClick)
        {
            MouseUiClick(mp, leftClick, rightClick);
            QueueRedraw();
            return;
        }

        if (input.IsJustPressed(Key.Escape))
        {
            OpenConfirm(_preStart ? "extract" : "exit");
            QueueRedraw();
            return;
        }
        if (input.IsJustPressed(Key.N))
        {
            OpenConfirm("next");
            QueueRedraw();
            return;
        }
        if (input.IsJustPressed(Key.B))
        {
            OpenConfirm("extract");
            QueueRedraw();
            return;
        }

        if (HandleTabHotkeys(input))
        {
            QueueRedraw();
            return;
        }

        switch (CurrentPageId)
        {
            case "equip": UpdateEquipmentPage(input); break;
            case "inventory": UpdateInventoryPage(input); break;
            case "shop": UpdateShopPage(input); break;
            default: UpdateForgePage(input); break;
        }

        QueueRedraw();
    }

    private bool HandleTabHotkeys(InputService input)
    {
        if (input.IsJustPressed(Key.Q)) { SetPage(_pageIdx - 1); return true; }
        if (input.IsJustPressed(Key.E)) { SetPage(_pageIdx + 1); return true; }
        if (input.IsJustPressed(Key.Key1) && _pageIds.Length >= 1) { SetPage(0); return true; }
        if (input.IsJustPressed(Key.Key2) && _pageIds.Length >= 2) { SetPage(1); return true; }
        if (input.IsJustPressed(Key.Key3) && _pageIds.Length >= 3) { SetPage(2); return true; }
        if (input.IsJustPressed(Key.Key4) && _pageIds.Length >= 4) { SetPage(3); return true; }
        return false;
    }

    private void UpdateStorageMode(InputService input, Vector2 mp, bool leftClick, bool rightClick)
    {
        if (leftClick || rightClick)
        {
            MouseUiClick(mp, leftClick, rightClick);
            return;
        }
        if (input.IsJustPressed(Key.Escape) || input.IsJustPressed(Key.B))
        {
            GoMenu();
            return;
        }
        if (HandleTabHotkeys(input))
            return;

        if (IsPage("inventory")) UpdateInventoryPage(input);
        else UpdateForgePage(input);
    }

    private void MouseUiClick(Vector2 mp, bool leftClick, bool rightClick)
    {
        if (leftClick)
        {
            for (int i = 0; i < _pageIds.Length; i++)
            {
                if (!SkyblockUi.ChestSlotRect(0, i).HasPoint(mp)) continue;
                SetPage(i);
                _root.Audio.PlaySfx("cursor", 0.5);
                return;
            }
            if (!_storageMode && IsPage("forge") && SkyblockUi.ChestSlotRect(0, 8).HasPoint(mp))
            {
                OpenConfirm("next");
                return;
            }
        }

        switch (CurrentPageId)
        {
            case "equip": MouseEquipmentClick(mp, leftClick, rightClick); break;
            case "inventory": MouseInventoryClick(mp, leftClick, rightClick); break;
            case "shop": MouseShopClick(mp, leftClick, rightClick); break;
            default: MouseForgeClick(mp, leftClick, rightClick); break;
        }
    }

    private void MouseConfirmClick(Vector2 mp)
    {
        const float cx = SkyblockUi.ChestX;
        const float cy = 236f;
        float gridX = cx + 21f;
        float gridTop = cy + 51f;

        if (SkyblockUi.LocalChestSlotRect(gridX, gridTop, 1, 2).HasPoint(mp))
        {
            string? action = _confirmAction;
            _confirmAction = null;
            ExecuteConfirmAction(action);
            return;
        }
        if (SkyblockUi.LocalChestSlotRect(gridX, gridTop, 1, 6).HasPoint(mp))
        {
            _confirmAction = null;
        }
    }

    // ---- 绘制公共外壳 / Row 0 页签 / 计分板 / 确认箱 ----

    private PresentRect R => _root.Presenter.Rect;
    private Vector2 Mouse => _root.Input.LogicalMouse;
    private static Color C(int r, int g, int b, float a = 1f) => SkyblockUi.C(r, g, b, a);

    private string ChestTitle() => CurrentPageId switch
    {
        "equip" => "Your Equipment and Stats",
        "inventory" => _storageMode ? "Storage · 星街仓库" : "Backpack · 背包",
        "shop" => "SkyBlock Merchant · 商店",
        "forge" => "Reforge Item · 重铸铁砧",
        _ => "SkyBlock Menu",
    };

    public override void _Draw()
    {
        PresentRect rect = R;
        if (rect.Scale <= 0.0)
            return;

        const float H = DisplayOptions.LogicalHeight;

        SkyblockUi.DrawBackdrop(this, rect);
        SkyblockUi.DrawWindow(this, rect,
            new Rect2(SkyblockUi.ChestX, SkyblockUi.ChestY, SkyblockUi.ChestW, SkyblockUi.ChestH));

        SkyblockUi.Text(this, rect, ChestTitle(), SkyblockUi.ChestGridX + 2f, SkyblockUi.ChestY + 18f,
                        19, SkyblockUi.McTitle, shadow: false);

        DrawSideScoreboard(rect);

        switch (CurrentPageId)
        {
            case "equip": DrawEquipmentPage(); break;
            case "inventory": DrawInventoryPage(); break;
            case "shop": DrawShopPage(); break;
            default: DrawForgePage(); break;
        }

        string hint = _storageMode
            ? "Q/E 或 1-2 切页 · 方向键/悬停查看属性 · Esc 返回主菜单"
            : "Q/E 或 1-4 切页 · N 出发/下一关 · B 放弃/撤离 · Esc 返回";
        SkyblockUi.Text(this, rect, hint, SkyblockUi.ChestX + SkyblockUi.ChestW / 2f, H - 22f,
                        12, C(150, 150, 165), shadow: true, align: "center");

        DrawMessageToast();

        if (_confirmAction != null)
            DrawConfirmChest();
        else if (_choosingSlot != null)
            DrawEquipChooser();
        else
            DrawCurrentPageTooltip();
    }

    private void DrawTopTabRow(bool showDepartAtCol8 = false, params (int Col, string Icon, bool Active, bool Dimmed)[] extras)
    {
        Vector2 mouse = Mouse;
        var extraMap = new Dictionary<int, (string Icon, bool Active, bool Dimmed)>();
        foreach (var e in extras)
            extraMap[e.Col] = (e.Icon, e.Active, e.Dimmed);

        for (int col = 0; col < GridCols; col++)
        {
            Rect2 box = SkyblockUi.ChestSlotRect(0, col);
            bool hover = box.HasPoint(mouse);

            if (col < _pageIds.Length)
            {
                SkyblockUi.DrawChestSlot(this, R, box, hover: hover, activeTab: col == _pageIdx);
                McPixelIcons.Draw(this, R, _pageIcons[col], box, 6f);
                SkyblockUi.DrawSlotHotkey(this, R, box, (col + 1).ToString());
                continue;
            }

            if (showDepartAtCol8 && !_storageMode && col == 8)
            {
                SkyblockUi.DrawChestSlot(this, R, box, hover: hover);
                McPixelIcons.Draw(this, R, "nether_star", box, 6f);
                SkyblockUi.DrawSlotHotkey(this, R, box, "N");
                continue;
            }

            if (extraMap.TryGetValue(col, out var ex))
            {
                SkyblockUi.DrawChestSlot(this, R, box, hover: hover, activeTab: ex.Active, dimmed: ex.Dimmed);
                McPixelIcons.Draw(this, R, ex.Icon, box, 6f);
                continue;
            }

            SkyblockUi.DrawChestSlot(this, R, box, pane: "pane_black");
        }
    }

    private bool DrawTabTooltipIfHovered(Vector2 mp)
    {
        for (int i = 0; i < _pageIds.Length; i++)
        {
            if (!SkyblockUi.ChestSlotRect(0, i).HasPoint(mp)) continue;
            string desc = _pageIds[i] switch
            {
                "equip" => "穿戴头盔、胸甲、护腿、靴子、武器与护符",
                "inventory" => _storageMode ? "查看与筛选本地仓库中的所有物品" : "浏览背包物品与当前已装备道具",
                "shop" => "购买装备、重铸石或出售战利品换取金币",
                "forge" => "使用重铸石与金币为武器/护甲赋予前缀",
                _ => string.Empty,
            };
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip($"[{i + 1}] {_pageLabels[i]}",
                    i == _pageIdx ? SkyblockUi.CoinGold : SkyblockUi.McTextGreen,
                    new[] { (desc, SkyblockUi.McTextGray) },
                    i == _pageIdx ? "当前所在页面" : "点击切换页面!"));
            return true;
        }

        if (!_storageMode && IsPage("forge") && SkyblockUi.ChestSlotRect(0, 8).HasPoint(mp))
        {
            string label = _preStart ? "出发进入第 1 面 (N)" : $"进入第 {_stageNum + 1} 面 (N)";
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip(label, SkyblockUi.McTextGreen,
                    new[] { ("确认当前配装并开始下一场战斗", SkyblockUi.McTextGray) },
                    "点击或按 N 确认!"));
            return true;
        }

        return false;
    }

    private void DrawSideScoreboard(PresentRect rect)
    {
        var lines = new List<(string Text, Color Color)[]>();
        if (_storageMode)
        {
            List<ItemStackEntry> entries = _inventory.GetInventoryEntries();
            (List<ForgeStoneEntry> stones, _) = _inventory.GetForgeEntries();
            int total = entries.Sum(e => e.Count);
            lines.Add(new[] { ("本地仓库", SkyblockUi.McTextGray) });
            lines.Add(new[] { ("⏣ 星街仓库", SkyblockUi.McTextAqua) });
            lines.Add(Array.Empty<(string, Color)>());
            lines.Add(new[] { ("Purse: ", Colors.White), ($"{(long)Math.Round(_coinAnim):N0}", SkyblockUi.CoinGold) });
            lines.Add(Array.Empty<(string, Color)>());
            lines.Add(new[] { ("种类: ", SkyblockUi.McTextGray), ($"{entries.Count} 类", Colors.White) });
            lines.Add(new[] { ("总数: ", SkyblockUi.McTextGray), ($"{total} 件", Colors.White) });
            lines.Add(new[] { ("重铸石: ", SkyblockUi.McTextGray), ($"{stones.Count} 种", SkyblockUi.McTextAqua) });
        }
        else
        {
            Dictionary<string, double> stats = _inventory.GetEquippedStats();
            int hp = (int)Math.Round(stats.GetValueOrDefault("health", 0.0));
            int def = (int)Math.Round(stats.GetValueOrDefault("defense", 0.0));
            int intel = (int)Math.Round(stats.GetValueOrDefault("intelligence", 0.0));
            int eqCount = ItemCatalog.EquipmentSlots.Count(s => _inventory.GetEquippedItem(s) != null);
            string? cId = _inventory.GetCSkillEquippedId();
            string cName = cId != null && ItemData.Catalog.CSkills.TryGetValue(cId, out CSkillDef? cs)
                ? cs.Name : "未装备";

            lines.Add(new[] { (_preStart ? "出发前整备" : $"第 {_stageNum} 面结束", SkyblockUi.McTextGray) });
            lines.Add(new[] { ("⏣ 东方天空街", SkyblockUi.McTextAqua) });
            lines.Add(Array.Empty<(string, Color)>());
            lines.Add(new[] { ("Purse: ", Colors.White), ($"{(long)Math.Round(_coinAnim):N0}", SkyblockUi.CoinGold) });
            lines.Add(Array.Empty<(string, Color)>());
            if (_run != null)
            {
                Color cCol = new(_run.Character.ColorR / 255f, _run.Character.ColorG / 255f, _run.Character.ColorB / 255f);
                lines.Add(new[] { ("自机: ", SkyblockUi.McTextGray), (_run.Character.Label, cCol) });
            }
            lines.Add(new[] { ("❤ 生命: ", SkyblockUi.StatHealth), ($"+{hp}", Colors.White) });
            lines.Add(new[] { ("❈ 防御: ", SkyblockUi.StatDefense), ($"+{def}", Colors.White) });
            lines.Add(new[] { ("✎ 智力: ", SkyblockUi.StatIntel), ($"+{intel}", Colors.White) });
            lines.Add(new[] { ("✦ C技能: ", SkyblockUi.Orange), (cName, cId != null ? SkyblockUi.McTextYellow : SkyblockUi.McTextGray) });
            lines.Add(new[] { ("装备栏: ", SkyblockUi.McTextGray), ($"{eqCount}/6", Colors.White) });
        }

        if (IsPage("forge"))
        {
            ItemDef? pItem = _placedItemId != null ? ItemData.Catalog.Get(_placedItemId) : null;
            ItemDef? pStone = _placedStoneId != null ? ItemData.Catalog.Get(_placedStoneId) : null;
            lines.Add(Array.Empty<(string, Color)>());
            lines.Add(new[] { ("重铸台状态", SkyblockUi.CoinGold) });
            lines.Add(pItem != null
                ? new[] { ("装备: ", SkyblockUi.McTextGray), (pItem.Name, SkyblockUi.RarityBg(pItem.Rarity)) }
                : new[] { ("装备: ", SkyblockUi.McTextGray), ("待放入", SkyblockUi.McTextDarkGray) });

            if (pStone != null)
            {
                string? pre = ItemData.Catalog.ReforgeStones.GetValueOrDefault(pStone.Id);
                string preName = pre != null && ItemData.Catalog.Reforges.TryGetValue(pre, out ReforgeDef? rf)
                    ? rf.Name : pStone.Name;
                lines.Add(new[] { ("前缀: ", SkyblockUi.McTextGray), ($"→ {preName}", SkyblockUi.McTextAqua) });
            }
            else
            {
                lines.Add(new[] { ("重铸石: ", SkyblockUi.McTextGray), ("待放入", SkyblockUi.McTextDarkGray) });
            }

            if (pItem != null)
            {
                int cost = _inventory.GetReForgeCost(pItem.Id);
                bool afford = _inventory.Coins >= cost;
                lines.Add(new[] { ("费用: ", SkyblockUi.McTextGray), ($"{cost:N0}", afford ? SkyblockUi.CoinGold : SkyblockUi.McTextRed) });
            }
        }

        SkyblockUi.DrawScoreboardRich(this, rect, "SKYBLOCK", lines, topY: 96f);
    }

    private void DrawCurrentPageTooltip()
    {
        switch (CurrentPageId)
        {
            case "equip": DrawEquipmentTooltip(); break;
            case "inventory": DrawInventoryTooltip(); break;
            case "shop": DrawShopTooltip(); break;
            default: DrawForgeTooltip(); break;
        }
    }

    private void DrawMessageToast()
    {
        if (_message.Length == 0)
            return;

        double fadeIn = EaseOutCubic(_messageAge / 0.14);
        double fadeOut = EaseOutCubic(Math.Min(1.0, _messageTimer / 18.0));
        double presence = Math.Min(fadeIn, fadeOut);
        if (presence <= 0.02)
            return;

        string text = SkyblockUi.FitText(_message, 14, 480f, (float)R.Scale);
        float w = Math.Min(500f, SkyblockUi.TextWidth(text, 14, (float)R.Scale) + 32f);
        float y = DisplayOptions.LogicalHeight - 56f + (float)Math.Round((1.0 - fadeIn) * 6.0);
        var box = new Rect2(SkyblockUi.ChestX + (SkyblockUi.ChestW - w) / 2f, y, w, 28f);
        float alpha = (float)presence;

        SkyblockUi.DrawDarkPanel(this, R, box, _messageColor, SkyblockUi.Blend(_messageColor, Colors.Black, 0.55), alpha);
        Color txtCol = new(_messageColor.R, _messageColor.G, _messageColor.B, alpha);
        SkyblockUi.TextCenteredInBox(this, R, box, text, 14, txtCol);
    }

    private void DrawConfirmChest()
    {
        if (_confirmAction == null)
            return;

        SkyblockUi.Fill(this, R, 0f, 0f, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight,
                        C(0, 0, 0, 0.62f));

        const float cx = SkyblockUi.ChestX;
        const float cy = 236f;
        const float cw = SkyblockUi.ChestW;
        const float ch = 234f;
        SkyblockUi.DrawWindow(this, R, new Rect2(cx, cy, cw, ch));

        string title = _confirmAction switch
        {
            "exit" => "Confirm Exit · 退出确认",
            "extract" => _preStart ? "Abandon Run · 放弃出征" : "Extract · 撤离结算",
            "next" => _preStart ? "Depart · 确认出发" : "Next Stage · 进入下一关",
            _ => "Confirm",
        };
        SkyblockUi.Text(this, R, title, cx + 23f, cy + 18f, 18, SkyblockUi.McTitle, shadow: false);

        string msg = _confirmAction switch
        {
            "exit" => "确定要退出并返回主菜单吗？（本局物资不会保留）",
            "extract" => _preStart
                ? "确定要放弃出征吗？携带物资与金币将退回仓库。"
                : "确定要撤离吗？本局全部物资与金币将存入仓库。",
            "next" => _preStart ? "确认当前配装，立即出发进入第 1 面？" : $"确认整备完毕，进入第 {_stageNum + 1} 面？",
            _ => "确定执行操作吗？",
        };

        float gridX = cx + 21f;
        float gridTop = cy + 51f;
        Vector2 mp = Mouse;
        int hoveredSlot = -1;

        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < GridCols; col++)
            {
                Rect2 slot = SkyblockUi.LocalChestSlotRect(gridX, gridTop, row, col);
                bool hover = slot.HasPoint(mp);

                if (row == 1 && col == 2)
                {
                    if (hover) hoveredSlot = 1;
                    SkyblockUi.DrawChestSlot(this, R, slot, hover: hover, selected: _confirmChoice == 1);
                    McPixelIcons.Draw(this, R, "terracotta_lime", slot, 6f);
                    SkyblockUi.DrawSlotHotkey(this, R, slot, "Enter");
                }
                else if (row == 1 && col == 4)
                {
                    if (hover) hoveredSlot = 2;
                    SkyblockUi.DrawChestSlot(this, R, slot, hover: hover);
                    McPixelIcons.Draw(this, R, "book", slot, 6f);
                }
                else if (row == 1 && col == 6)
                {
                    if (hover) hoveredSlot = 0;
                    SkyblockUi.DrawChestSlot(this, R, slot, hover: hover, selected: _confirmChoice == 0);
                    McPixelIcons.Draw(this, R, "terracotta_red", slot, 6f);
                    SkyblockUi.DrawSlotHotkey(this, R, slot, "Esc");
                }
                else
                {
                    SkyblockUi.DrawChestSlot(this, R, slot, pane: "pane_black");
                }
            }
        }

        var msgBox = new Rect2(cx, cy + ch + 10f, cw, 34f);
        SkyblockUi.DrawDarkPanel(this, R, msgBox);
        SkyblockUi.TextCenteredInBox(this, R, msgBox, msg, 14, SkyblockUi.PanelText);

        if (hoveredSlot == 1)
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("确认执行", SkyblockUi.McTextGreen,
                    new[] { (msg, SkyblockUi.McTextGray) }, "点击确定!"));
        }
        else if (hoveredSlot == 0)
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("取消返回", SkyblockUi.McTextRed,
                    new[] { ("关闭弹窗并返回当前界面", SkyblockUi.McTextGray) }, "点击取消 (Esc)!"));
        }
        else if (hoveredSlot == 2)
        {
            SkyblockUi.ItemTooltip(this, R, mp,
                SkyblockLore.BuildMenuButtonTooltip("操作说明", SkyblockUi.CoinGold,
                    new[] { (msg, SkyblockUi.McTextGray) }));
        }
    }

    private static double EaseOutCubic(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return 1.0 - Math.Pow(1.0 - t, 3.0);
    }

    private static (List<T> Visible, int Start) VisibleSlice<T>(IReadOnlyList<T> entries, int page, int capacity)
    {
        int totalPages = Math.Max(1, (entries.Count + capacity - 1) / capacity);
        int clamped = Math.Clamp(page, 0, totalPages - 1);
        int start = clamped * capacity;
        return (entries.Skip(start).Take(capacity).ToList(), start);
    }
}
