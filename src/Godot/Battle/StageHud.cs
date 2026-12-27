using Godot;
using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.UI;

namespace TouhouTransfered.Game.Battle;

/// <summary>
/// 战斗 HUD：
///   · 右侧信息面板（x=626, w=334）：高对比暗玻璃分层卡片，依次为
///     标题/关卡头 → 得分与战况卡 → 残机/符卡/火力/擦弹卡 → 职业专属机制面板 →
///     装备 C 技能卡 → Boss 血量卡 → 底部双行键位提示。
///   · 战斗区覆层：底部 Enemy 指示条、时符倒计时、Last Spell 禁 B 提示、
///     关名标题、C 技能浮字、调试靶场、暂停/结算/练习浮层。
/// </summary>
public sealed partial class StageHud : Control
{
    private const int PanelX = DisplayOptions.PanelLeft;    // 626
    private const int PanelW = DisplayOptions.PanelWidth;   // 334
    private const int ScreenW = DisplayOptions.LogicalWidth;
    private const int ScreenH = DisplayOptions.LogicalHeight;

    private const float CardX = PanelX + 14f;               // 640
    private const float CardW = PanelW - 28f;               // 306
    private const float InnerPad = 12f;
    private const float ContentX = CardX + InnerPad;        // 652
    private const float ContentW = CardW - InnerPad * 2f;   // 282
    private const float ContentRight = ContentX + ContentW; // 934

    private const int TinyFont = 12;
    private const int CaptionFont = 13;
    private const int BodyFont = 15;
    private const int SmallFont = 16;
    private const int SubHeadFont = 18;
    private const int MediumFont = 22;
    private const int ScoreFont = 28;
    private const int LargeFont = 36;
    private const int HugeFont = 48;

    private static readonly Color PanelBg = new(10f / 255f, 14f / 255f, 26f / 255f, 226f / 255f);
    private static readonly Color CardBg = new(16f / 255f, 22f / 255f, 38f / 255f, 212f / 255f);
    private static readonly Color SubCardBg = new(11f / 255f, 16f / 255f, 28f / 255f, 216f / 255f);
    private static readonly Color TrackBg = new(24f / 255f, 32f / 255f, 52f / 255f, 235f / 255f);
    private static readonly Color BorderSubtle = new(74f / 255f, 92f / 255f, 126f / 255f, 120f / 255f);
    private static readonly Color TextPrimary = new(238f / 255f, 244f / 255f, 255f / 255f);
    private static readonly Color TextLabel = new(168f / 255f, 186f / 255f, 214f / 255f);
    private static readonly Color TextMuted = new(126f / 255f, 142f / 255f, 170f / 255f);

    private static readonly Color Gold = new(1f, 226f / 255f, 102f / 255f);
    private static readonly Color Red = new(1f, 74f / 255f, 84f / 255f);
    private static readonly Color Blue = new(68f / 255f, 204f / 255f, 1f);
    private static readonly Color Orange = new(1f, 174f / 255f, 68f / 255f);
    private static readonly Color Emerald = new(72f / 255f, 238f / 255f, 152f / 255f);
    private static readonly Color DarkGray = new(56f / 255f, 66f / 255f, 88f / 255f);

    private readonly GameRoot _root;
    private readonly StageState _stage;
    private Texture2D? _title;
    private Texture2D? _titleShadow;
    private Texture2D? _bgmTitle;
    private Texture2D? _bgmTitleShadow;
    private Texture2D? _bossBgmTitle;
    private Texture2D? _bossBgmTitleShadow;
    private Texture2D? _hudHeart;
    private Texture2D? _hudBomb;
    private bool _hudIconsLoaded;

    private void EnsureHudIcons()
    {
        if (_hudIconsLoaded)
            return;
        _hudIconsLoaded = true;
        _hudHeart = AssetLibrary.Exists("gui/mc_icons/hud_heart.png")
            ? AssetLibrary.LoadTexture("gui/mc_icons/hud_heart.png") : null;
        _hudBomb = AssetLibrary.Exists("gui/mc_icons/hud_bomb.png")
            ? AssetLibrary.LoadTexture("gui/mc_icons/hud_bomb.png") : null;
    }

    public StageHud(GameRoot root, StageState stage)
    {
        _root = root;
        _stage = stage;
        Name = "StageHud";
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Ready() => SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

    public override void _Draw()
    {
        PresentRect rect = _root.Presenter.Rect;
        DrawPanel(rect);
        DrawEnemyMarker(rect);
        DrawTimeSpellTimer(rect);
        DrawLastSpellBombWarning(rect);
        DrawItemPopups(rect);
        DrawStageTitle(rect);
        DrawEquipmentSkillMessage(rect);
        DrawDebugRange(rect);
        if (_stage.Stage6Banner is { } banner)
            DrawCentered(rect, banner.Text,
                DisplayOptions.BattleOffsetX + DisplayOptions.BattleAreaWidth / 2f, 86, MediumFont,
                new Color(.85f, .72f, 1, banner.Opacity));

        if (_stage.Paused)
            DrawPause(rect);
        else if (_stage.GameOver)
            DrawGameOver(rect);
        else if (_stage.Cleared)
            DrawStageClear(rect);

        if (_stage.PracticeInfo != null && !_stage.Paused)
            DrawPracticeOverlay(rect);
    }

    // ==================== 右侧主面板 ====================

    private void DrawPanel(PresentRect rect)
    {
        Color accent = CharacterAccent();

        // 暗玻璃背景 + 左侧主题竖线
        UiDraw.FillRect(this, rect, PanelX, 0, PanelW, ScreenH, PanelBg);
        UiDraw.FillRect(this, rect, PanelX, 0, PanelW, 92, new Color(accent.R, accent.G, accent.B, 0.08f));
        UiDraw.FillRect(this, rect, PanelX, 0, 2, ScreenH, new Color(accent.R, accent.G, accent.B, 0.55f));
        UiDraw.FillRect(this, rect, PanelX + 2, 0, 1, ScreenH, new Color(1f, 1f, 1f, 0.06f));

        DrawHeader(rect, accent);
        DrawScoreCard(rect);
        DrawResourceCard(rect);
        DrawClassAbilityCard(rect, accent);
        float afterSkillY = DrawEquipmentSkillCard(rect);
        DrawBossCard(rect, afterSkillY + 8f);
        DrawBottomHints(rect);
    }

    private void DrawHeader(PresentRect rect, Color accent)
    {
        // Row 1：标题 + 时间/倍速
        UiDraw.Text(this, rect, "东方天空街", CardX, 12, 20, TextPrimary, shadow: true);
        int seconds = _stage.StageFrame / 60;
        string clock = $"{seconds / 60:00}:{seconds % 60:00}  ·  {GameRoot.FormatSpeed(_root.Speed.Speed)}";
        DrawRight(rect, clock, CardX + CardW, 17, CaptionFont, TextLabel);

        // Row 2：关卡名 + 阶段徽章
        string phaseText = _stage.PhaseText;
        float badgeW = Measure(rect, phaseText, TinyFont) + 14f;
        float stageMaxW = CardW - badgeW - 8f;
        UiDraw.Text(this, rect, _stage.StageName, CardX, 41, BodyFont, new Color(0.86f, 0.91f, 0.99f), width: stageMaxW);

        Color phaseTint = phaseText.Contains("BOSS", StringComparison.OrdinalIgnoreCase)
            ? Red
            : accent;
        DrawPill(rect, CardX + CardW - badgeW, 40, badgeW, 19, phaseText, TinyFont,
            new Color(phaseTint.R, phaseTint.G, phaseTint.B, 0.20f),
            new Color(phaseTint.R, phaseTint.G, phaseTint.B, 0.72f),
            new Color(Math.Min(1f, phaseTint.R + 0.25f), Math.Min(1f, phaseTint.G + 0.25f), Math.Min(1f, phaseTint.B + 0.25f)));

        // 底部分隔光条
        UiDraw.FillRect(this, rect, CardX, 66, CardW, 1, BorderSubtle);
        UiDraw.FillRect(this, rect, CardX, 66, 72, 2, new Color(accent.R, accent.G, accent.B, 0.85f));
    }

    private void DrawScoreCard(PresentRect rect)
    {
        const float y = 74f;
        const float h = 56f;
        DrawCard(rect, CardX, y, CardW, h, BorderSubtle);
        UiDraw.FillRect(this, rect, CardX, y, 3, h, new Color(Gold.R, Gold.G, Gold.B, 0.80f));

        UiDraw.Text(this, rect, "SCORE", ContentX, y + 6, TinyFont, TextLabel);

        // 战况统计放右上角，高可读性
        string hitsText = $"被弹 {_stage.Hits}";
        string killsText = $"击破 {_stage.Kills}  ·  ";
        float hitsW = Measure(rect, hitsText, TinyFont);
        float killsW = Measure(rect, killsText, TinyFont);
        UiDraw.Text(this, rect, killsText, ContentRight - hitsW - killsW, y + 6, TinyFont, TextLabel);
        UiDraw.Text(this, rect, hitsText, ContentRight - hitsW, y + 6, TinyFont,
            _stage.Hits > 0 ? new Color(1f, 0.56f, 0.56f) : Emerald);

        // 分数大号金字
        DrawRight(rect, _stage.Run.Score.ToString("N0"), ContentRight, y + 21, ScoreFont, Gold, shadow: true);
    }

    private void DrawResourceCard(PresentRect rect)
    {
        const float y = 138f;
        const float h = 138f;
        DrawCard(rect, CardX, y, CardW, h, BorderSubtle);

        // 残机（显示 lives - 1，与东方口径一致）
        EnsureHudIcons();
        float ry = y + 10f;
        UiDraw.Text(this, rect, "残机", ContentX, ry + 2, BodyFont, TextLabel);
        DrawCompactIconRow(rect, _hudHeart, "♥", Math.Max(0, _stage.Run.Lives - 1), Red, ry);

        // 炸弹
        ry += 30f;
        UiDraw.Text(this, rect, "符卡", ContentX, ry + 2, BodyFont, TextLabel);
        DrawCompactIconRow(rect, _hudBomb, "✿", _stage.Run.Bombs, Orange, ry);

        // POWER + 1.00/2.00/3.00/4.00 分档刻度条
        ry += 32f;
        int power = _stage.Player.Power;
        bool maxPower = power >= PlayerShotEmitter.MaxPower;
        UiDraw.Text(this, rect, "POWER", ContentX, ry + 1, BodyFont, TextLabel);
        string powerText = maxPower ? "MAX  4.00" : $"{power / 100.0:0.00} / 4.00";
        DrawRight(rect, powerText, ContentRight, ry, SubHeadFont, maxPower ? Gold : Blue);

        float barY = ry + 23f;
        float ratio = Math.Clamp(power / 400f, 0f, 1f);
        DrawBar(rect, ContentX, barY, ContentW, 8f, ratio, maxPower ? Gold : Blue);
        for (int tier = 1; tier <= 3; tier++)
        {
            float tx = ContentX + ContentW * (tier / 4f);
            UiDraw.FillRect(this, rect, tx, barY, 1, 8f, new Color(0f, 0f, 0f, 0.55f));
        }

        // GRAZE
        ry += 38f;
        UiDraw.Text(this, rect, "GRAZE", ContentX, ry + 1, BodyFont, TextLabel);
        DrawRight(rect, _stage.Run.Graze.ToString("N0"), ContentRight, ry, SubHeadFont, Emerald);
    }

    // ==================== 职业专属机制面板 ====================

    private void DrawClassAbilityCard(PresentRect rect, Color accent)
    {
        const float y = 284f;
        const float h = 186f;
        CharacterAbilityState abilities = _stage.Abilities;

        // 卡片底板 + 主题色边框 & 左侧竖条
        UiDraw.FillRect(this, rect, CardX, y, CardW, h, CardBg);
        UiDraw.FillRect(this, rect, CardX, y, CardW, 30, new Color(accent.R, accent.G, accent.B, 0.16f));
        UiDraw.FillRect(this, rect, CardX, y, 4, h, new Color(accent.R, accent.G, accent.B, 0.92f));
        UiDraw.OutlineRect(this, rect, CardX, y, CardW, h, new Color(accent.R, accent.G, accent.B, 0.58f), 1.2f);
        UiDraw.FillRect(this, rect, CardX + 4, y + 30, CardW - 4, 1, new Color(accent.R, accent.G, accent.B, 0.28f));

        // 标题行
        (string classTitle, string modeTag, Color modeColor) = abilities.Key switch
        {
            "mage" => ("魔法使  MAGE", _stage.Player.Focused ? "LCM 射线" : "RCM 冰镰",
                _stage.Player.Focused ? Gold : Blue),
            "archer" => ("弓手  ARCHER", _stage.Player.Focused ? "专注狙击" : "广域齐射",
                _stage.Player.Focused ? new Color(0.88f, 0.55f, 1f) : accent),
            "tank" => ("重装  TANK", abilities.StoneShield ? "石盾就绪" : "石盾充能",
                abilities.StoneShield ? Gold : TextLabel),
            _ => ("冰焰  FROZEN BLAZE", _stage.Player.Focused ? "收束 +30%" : "光环游击",
                _stage.Player.Focused ? Blue : accent),
        };

        UiDraw.Text(this, rect, classTitle, ContentX, y + 7, BodyFont, TextPrimary);
        float tagW = Measure(rect, modeTag, TinyFont) + 14f;
        DrawPill(rect, ContentRight - tagW, y + 6, tagW, 18, modeTag, TinyFont,
            new Color(modeColor.R, modeColor.G, modeColor.B, 0.22f),
            new Color(modeColor.R, modeColor.G, modeColor.B, 0.80f),
            new Color(Math.Min(1f, modeColor.R + 0.25f), Math.Min(1f, modeColor.G + 0.25f), Math.Min(1f, modeColor.B + 0.25f)));

        float bodyY = y + 38f;
        switch (abilities.Key)
        {
            case "mage":
                DrawMageBody(rect, abilities, accent, bodyY);
                break;
            case "archer":
                DrawArcherBody(rect, abilities, accent, bodyY);
                break;
            case "tank":
                DrawTankBody(rect, abilities, accent, bodyY);
                break;
            default:
                DrawFrozenBlazeBody(rect, abilities, accent, bodyY);
                break;
        }
    }

    private void DrawMageBody(PresentRect rect, CharacterAbilityState abilities, Color accent, float y)
    {
        bool lcm = _stage.Player.Focused;
        float halfW = (ContentW - 8f) / 2f;

        // 1) RCM / LCM 双态指示卡
        DrawModeBox(rect, ContentX, y, halfW, 38f, "RCM 冰镰蝙蝠", "5路宽翼铺场", !lcm, Blue);
        DrawModeBox(rect, ContentX + halfW + 8f, y, halfW, 38f, "LCM 聚焦射线",
            _stage.Player.Power >= 400 ? "合流 ×1.23" : "合流 ×1.12", lcm, Gold);

        // 2) 魔力汲取槽（低速擦弹 -> 返 B）
        y += 46f;
        UiDraw.Text(this, rect, "魔力汲取（低速擦弹）", ContentX, y, CaptionFont, TextLabel);
        DrawRight(rect, $"{abilities.Mana} / {CharacterAbilityState.MageManaThreshold}", ContentRight, y, CaptionFont, Blue);
        float manaRatio = Math.Clamp(abilities.Mana / (float)CharacterAbilityState.MageManaThreshold, 0f, 1f);
        DrawBar(rect, ContentX, y + 19f, ContentW, 9f, manaRatio, Blue);

        // 3) 本面返 B 进度点
        y += 37f;
        bool capped = abilities.ManaBombsThisStage >= CharacterAbilityState.MageMaxManaBombsPerStage;
        UiDraw.Text(this, rect, "本面返 B 上限", ContentX, y + 1, CaptionFont, TextLabel);
        if (capped)
        {
            DrawRight(rect, "已满 2/2B · 溢出 +15k分", ContentRight, y + 1, CaptionFont, Gold);
        }
        else
        {
            string countStr = $"{abilities.ManaBombsThisStage}/{CharacterAbilityState.MageMaxManaBombsPerStage} B";
            float countW = Measure(rect, countStr, CaptionFont);
            DrawRight(rect, countStr, ContentRight, y + 1, CaptionFont, Orange);
            DrawPipSquares(rect, ContentRight - countW - 8f, y + 3f,
                CharacterAbilityState.MageMaxManaBombsPerStage, abilities.ManaBombsThisStage, Orange);
        }

        // 4) Wither Shield 护盾状态 / 冷却缩减
        y += 28f;
        if (abilities.WitherShieldFrames > 0)
        {
            float shieldRatio = Math.Clamp(abilities.WitherShieldFrames / (float)CharacterAbilityState.MageWitherShieldDuration, 0f, 1f);
            UiDraw.Text(this, rect, "Wither Shield 护盾", ContentX, y, CaptionFont, Emerald);
            DrawRight(rect, $"{abilities.WitherShieldFrames / 60f:0.00}s", ContentRight, y, CaptionFont, Emerald);
            DrawBar(rect, ContentX, y + 18f, ContentW, 7f, shieldRatio, Emerald);
        }
        else
        {
            UiDraw.FillRect(this, rect, ContentX, y, ContentW, 24f, SubCardBg);
            UiDraw.OutlineRect(this, rect, ContentX, y, ContentW, 24f, BorderSubtle);
            UiDraw.Text(this, rect, "护盾：符卡后 45f", ContentX + 8, y + 5, TinyFont, TextLabel);
            DrawRight(rect, "C 技能次数 +1", ContentRight - 8, y + 5, TinyFont, accent);
        }
    }

    private void DrawArcherBody(PresentRect rect, CharacterAbilityState abilities, Color accent, float y)
    {
        // 1) 专注狙击进度条（低速命中叠 0~20%）
        int focusPct = (int)Math.Round(abilities.ArcherFocusBonusPct);
        int focusMax = (int)CharacterAbilityState.ArcherFocusMaxBonusPct;
        float focusRatio = Math.Clamp((float)(abilities.ArcherFocusBonusPct / CharacterAbilityState.ArcherFocusMaxBonusPct), 0f, 1f);
        Color focusColor = _stage.Player.Focused ? new Color(0.88f, 0.50f, 1f) : accent;

        UiDraw.Text(this, rect, "专注狙击（低速命中）", ContentX, y, CaptionFont, TextLabel);
        DrawRight(rect, $"+{focusPct}% / +{focusMax}%", ContentRight, y, CaptionFont,
            focusPct > 0 ? Gold : TextLabel);
        DrawBar(rect, ContentX, y + 19f, ContentW, 9f, focusRatio, focusColor);

        // 2) 高爆箭冷却条（真实追踪 _shot.ExplosiveCooldownFrames）
        y += 38f;
        int cd = _stage.Shot.ExplosiveCooldownFrames;
        int cdMax = Math.Max(1, _stage.Shot.ExplosiveCooldownMax(_stage.Player.Power));
        bool ready = cd <= 0;
        float cdRatio = ready ? 1f : Math.Clamp(1f - cd / (float)cdMax, 0f, 1f);

        UiDraw.Text(this, rect, "高爆箭（溅射 + 清弹）", ContentX, y, CaptionFont, TextLabel);
        double cdSec = Math.Ceiling(cd / 6.0) / 10.0;
        DrawRight(rect, ready ? "就绪！" : $"{cdSec:0.0}s", ContentRight, y, CaptionFont,
            ready ? Orange : TextLabel);
        DrawBar(rect, ContentX, y + 19f, ContentW, 9f, cdRatio, ready ? Orange : new Color(0.95f, 0.48f, 0.32f));

        // 3) Double Shot & Bouncy Arrows 双列参数卡
        y += 40f;
        float halfW = (ContentW - 8f) / 2f;
        int power = _stage.Player.Power;
        int tier = PlayerShotEmitter.PowerTier(power);
        int dsPct = tier >= 4 ? 45 : (tier == 3 ? 36 : (tier == 2 ? 28 : 20));

        DrawStatTile(rect, ContentX, y, halfW, 56f, "Double Shot", $"{dsPct}%", "2帧追击连射", focusColor);
        DrawStatTile(rect, ContentX + halfW + 8f, y, halfW, 56f, "Bouncy 弹射", "非中路 ×1",
            tier >= 3 ? "收束强化已生效" : "3.00火收束强化", Blue);
    }

    private void DrawTankBody(PresentRect rect, CharacterAbilityState abilities, Color accent, float y)
    {
        // 1) 石盾核心状态块（就绪 vs 充能 0/2..1/2 + 符卡无伤指示灯）
        const float shieldH = 62f;
        if (abilities.StoneShield)
        {
            UiDraw.FillRect(this, rect, ContentX, y, ContentW, shieldH, new Color(Gold.R, Gold.G, Gold.B, 0.14f));
            UiDraw.OutlineRect(this, rect, ContentX, y, ContentW, shieldH, new Color(Gold.R, Gold.G, Gold.B, 0.80f), 1.3f);

            UiDraw.Text(this, rect, "◆ 石盾 · 就绪", ContentX + 10, y + 8, BodyFont, Gold);
            float badgeW = Measure(rect, "免死 + 600反震", TinyFont) + 12f;
            DrawPill(rect, ContentRight - 8 - badgeW, y + 8, badgeW, 18, "免死 + 600反震", TinyFont,
                new Color(Gold.R, Gold.G, Gold.B, 0.22f), new Color(Gold.R, Gold.G, Gold.B, 0.75f), Gold);

            UiDraw.Text(this, rect, "抵消一次致命并清弹（破盾清空斧层）", ContentX + 10, y + 36, TinyFont, TextLabel);
        }
        else
        {
            UiDraw.FillRect(this, rect, ContentX, y, ContentW, shieldH, SubCardBg);
            UiDraw.OutlineRect(this, rect, ContentX, y, ContentW, shieldH, BorderSubtle);

            UiDraw.Text(this, rect, "◇ 石盾 · 重铸充能", ContentX + 10, y + 8, BodyFont, TextPrimary);
            int prog = abilities.TankCleanSpellProgress;
            int need = CharacterAbilityState.TankCleanSpellsPerRecharge;
            string progText = $"{prog}/{need} 卡";
            float progW = Measure(rect, progText, CaptionFont);
            DrawRight(rect, progText, ContentRight - 10, y + 9, CaptionFont, prog > 0 ? Gold : TextLabel);
            DrawPipSquares(rect, ContentRight - 10 - progW - 8f, y + 11f, need, prog, Gold);

            // 实时显示当前 Boss 符卡的无伤资格状态
            bool inBossSpell = _stage.Boss is { Alive: true, Phase: BossPhase.Spell };
            string statusLine;
            Color statusColor;
            if (inBossSpell && _stage.SpellCardClean)
            {
                statusLine = "● 本卡无伤中（No Hit / B / C / 盾）";
                statusColor = Emerald;
            }
            else if (inBossSpell)
            {
                statusLine = "✕ 本卡已破无伤（无法累计充能）";
                statusColor = new Color(1f, 0.56f, 0.56f);
            }
            else
            {
                statusLine = "需严格无伤（No Hit/B/C/盾）收 2 卡";
                statusColor = TextMuted;
            }
            UiDraw.Text(this, rect, statusLine, ContentX + 10, y + 36, TinyFont, statusColor);
        }

        // 2) AOTS 飞斧 10 段叠层条
        y += shieldH + 12f;
        int stacks = abilities.AxeStacks;
        int maxStacks = CharacterAbilityState.TankAxeMaxStacks;
        UiDraw.Text(this, rect, "AOTS 飞斧叠层", ContentX, y, CaptionFont, TextLabel);
        DrawRight(rect, $"{stacks}/{maxStacks}  ·  ×{abilities.TankAxeBonusMult:0.00}", ContentRight, y, CaptionFont,
            stacks > 0 ? Orange : TextLabel);
        DrawSegmentedBar(rect, ContentX, y + 20f, ContentW, 11f, maxStacks, stacks, Orange);

        // 3) 宽决死 + 满火追踪状态行
        y += 40f;
        UiDraw.FillRect(this, rect, ContentX, y, ContentW, 24f, SubCardBg);
        UiDraw.OutlineRect(this, rect, ContentX, y, ContentW, 24f, BorderSubtle);
        UiDraw.Text(this, rect, "宽决死：36 帧 · 1B 常规鞭", ContentX + 8, y + 5, TinyFont, TextLabel);
        int tankTier = PlayerShotEmitter.PowerTier(_stage.Player.Power);
        string trackLabel = tankTier switch
        {
            >= 4 => "追踪 3列",
            2 or 3 => "追踪 2列",
            1 => "追踪 1列",
            _ => "追踪未解锁",
        };
        DrawRight(rect, trackLabel, ContentRight - 8, y + 5, TinyFont, tankTier >= 4 ? Gold : accent);
    }

    private void DrawFrozenBlazeBody(PresentRect rect, CharacterAbilityState abilities, Color accent, float y)
    {
        // 1) 冰焰光环主块：半径 + 减速 + 灼烧节拍脉冲条
        const float auraH = 62f;
        UiDraw.FillRect(this, rect, ContentX, y, ContentW, auraH, new Color(Blue.R, Blue.G, Blue.B, 0.10f));
        UiDraw.OutlineRect(this, rect, ContentX, y, ContentW, auraH, new Color(Blue.R, Blue.G, Blue.B, 0.55f));

        double scarfSlow = _stage.Player.Focused ? _stage.BattleFx.Num("graze_slow_pct") : 0.0;
        double totalSlow = Math.Min(CharacterAbilityState.MaxCombinedSlowPct,
            CharacterAbilityState.FbAuraSlowPct + Math.Max(0.0, scarfSlow));
        double powerT = Math.Clamp(_stage.Player.Power / (double)PlayerShotEmitter.MaxPower, 0.0, 1.0);
        double burnDmg = CharacterAbilityState.FbBurnBaseDamage +
                         (CharacterAbilityState.FbBurnMaxDamage - CharacterAbilityState.FbBurnBaseDamage) * powerT;

        UiDraw.Text(this, rect, "冰焰光环", ContentX + 10, y + 8, BodyFont, TextPrimary);
        string auraBadge = $"{(int)abilities.AuraRadius}px  ·  减速 -{totalSlow:0}%";
        DrawRight(rect, auraBadge, ContentRight - 10, y + 9, CaptionFont, Blue);

        UiDraw.Text(this, rect, $"近敌灼烧 {burnDmg:0} 伤 / 0.2s", ContentX + 10, y + 32, TinyFont, TextLabel);
        float pulse = Math.Clamp(abilities.AuraBurnTimer / (float)CharacterAbilityState.FbBurnInterval, 0f, 1f);
        DrawBar(rect, ContentX + 10, y + 48f, ContentW - 20f, 6f, pulse, Blue);

        // 2) 低速冰箭收束状态条
        y += auraH + 10f;
        bool focused = _stage.Player.Focused;
        UiDraw.FillRect(this, rect, ContentX, y, ContentW, 30f,
            focused ? new Color(Blue.R, Blue.G, Blue.B, 0.18f) : SubCardBg);
        UiDraw.OutlineRect(this, rect, ContentX, y, ContentW, 30f,
            focused ? new Color(Blue.R, Blue.G, Blue.B, 0.78f) : BorderSubtle);
        UiDraw.Text(this, rect, focused ? "低速形态：冰箭收束 +30% 增伤" : "高速形态：三路冰箭 + 追踪游击",
            ContentX + 10, y + 8, CaptionFont, focused ? TextPrimary : TextLabel);

        // 3) Bling Armor 被动状态
        y += 38f;
        bool exDisabled = _stage.Run.Extra;
        UiDraw.FillRect(this, rect, ContentX, y, ContentW, 28f,
            exDisabled ? SubCardBg : new Color(Gold.R, Gold.G, Gold.B, 0.12f));
        UiDraw.OutlineRect(this, rect, ContentX, y, ContentW, 28f,
            exDisabled ? BorderSubtle : new Color(Gold.R, Gold.G, Gold.B, 0.62f));
        UiDraw.Text(this, rect, "Bling Armor", ContentX + 10, y + 7, CaptionFont, exDisabled ? TextMuted : Gold);
        DrawRight(rect, exDisabled ? "Ex 面禁用装备" : "正向装备词条 ×1.20", ContentRight - 10, y + 7, CaptionFont,
            exDisabled ? TextMuted : TextPrimary);
    }

    // ==================== 装备 C 技能卡 & Boss 血量卡 ====================

    private float DrawEquipmentSkillCard(PresentRect rect)
    {
        const float y = 478f;

        if (_stage.ActiveSkill is { Definition: { } skill } active)
        {
            const float h = 68f;
            bool isRunning = active.HasActiveEffect;
            bool hasCharge = active.Remaining > 0;
            Color border = isRunning
                ? new Color(Emerald.R, Emerald.G, Emerald.B, 0.85f)
                : (hasCharge ? new Color(Gold.R, Gold.G, Gold.B, 0.55f) : BorderSubtle);

            DrawCard(rect, CardX, y, CardW, h, border);
            if (isRunning)
                UiDraw.FillRect(this, rect, CardX, y, 4, h, Emerald);
            else if (hasCharge)
                UiDraw.FillRect(this, rect, CardX, y, 4, h, Gold);

            // 装备图标槽
            float iconX = ContentX;
            float iconY = y + 16f;
            UiDraw.FillRect(this, rect, iconX, iconY, 36, 36, SubCardBg);
            UiDraw.OutlineRect(this, rect, iconX, iconY, 36, 36, BorderSubtle);
            ItemIconCache.Draw(this, rect, skill.Id, new Rect2(iconX + 2f, iconY + 2f, 32f, 32f));

            // 第一行：[C] 技能名 + 剩余次数
            float tx = iconX + 44f;
            DrawPill(rect, tx, y + 12f, 24f, 18f, "C", TinyFont,
                new Color(Gold.R, Gold.G, Gold.B, 0.22f), new Color(Gold.R, Gold.G, Gold.B, 0.80f), Gold);
            string chargeText = $"{active.Remaining}/{active.MaxCharges}";
            float chargeW = Measure(rect, chargeText, BodyFont);
            UiDraw.Text(this, rect, skill.Name, tx + 30f, y + 12f, BodyFont, TextPrimary,
                width: ContentRight - (tx + 30f) - chargeW - 6f);
            DrawRight(rect, chargeText, ContentRight, y + 12f, BodyFont, hasCharge ? Gold : TextMuted);

            // 第二行：次数点数 + 状态标签
            int pips = Math.Min(active.MaxCharges, 6);
            float pipX = tx;
            for (int i = 0; i < pips; i++)
            {
                bool filled = i < active.Remaining;
                UiDraw.FillRect(this, rect, pipX + i * 14f, y + 42f, 10f, 10f,
                    filled ? (isRunning ? Emerald : Gold) : TrackBg);
                UiDraw.OutlineRect(this, rect, pipX + i * 14f, y + 42f, 10f, 10f,
                    filled ? new Color(1f, 1f, 1f, 0.35f) : BorderSubtle);
            }

            string stateStr = isRunning ? "生效中" : (hasCharge ? "按 C 施放" : "本面已用完");
            if (_stage.Abilities.Key == "mage" && !isRunning)
                stateStr += " · Mage+1";
            DrawRight(rect, stateStr, ContentRight, y + 40f, TinyFont,
                isRunning ? Emerald : (hasCharge ? TextLabel : TextMuted));

            return y + h;
        }

        // 无主动装备或 Ex 禁用时只占一条极简细条，不浪费空间
        const float slimH = 34f;
        DrawCard(rect, CardX, y, CardW, slimH, BorderSubtle);
        DrawPill(rect, ContentX, y + 8f, 24f, 18f, "C", TinyFont,
            TrackBg, BorderSubtle, TextMuted);
        string emptyText = _stage.Run.Extra ? "C 技能 · Ex 面装备禁用" : "C 技能 · 未装备主动道具";
        UiDraw.Text(this, rect, emptyText, ContentX + 32f, y + 9f, CaptionFont, TextMuted);
        return y + slimH;
    }

    private void DrawBossCard(PresentRect rect, float y)
    {
        if (_stage.Boss is not { Alive: true, CombatEnabled: true } boss)
            return;

        // 保证不压到键位栏（键位栏从 y=634 开始）
        const float h = 62f;
        if (y + h > 626f)
            y = 626f - h;

        DrawCard(rect, CardX, y, CardW, h, new Color(Red.R, Red.G, Red.B, 0.65f));
        UiDraw.FillRect(this, rect, CardX, y, 4, h, Red);

        DrawPill(rect, ContentX, y + 9f, 40f, 18f, "BOSS", TinyFont,
            new Color(Red.R, Red.G, Red.B, 0.25f), new Color(Red.R, Red.G, Red.B, 0.85f), new Color(1f, 0.72f, 0.74f));

        string rightText = boss.ExtraPattern is ExtraSpells.HiveMindState hive
            ? $"第 {hive.Round + 1}/5 轮 · Shen {hive.Shen}"
            : $"{Math.Max(0, boss.Hp):N0} / {boss.MaxHp:N0}";
        float rightW = Measure(rect, rightText, CaptionFont);
        UiDraw.Text(this, rect, boss.Name, ContentX + 46f, y + 9f, BodyFont, TextPrimary,
            width: ContentW - 50f - rightW);
        DrawRight(rect, rightText, ContentRight, y + 10f, CaptionFont, new Color(1f, 0.76f, 0.76f));

        // 血条 + 当前符卡/非符阶段说明
        float hpRatio = boss.MaxHp > 0 ? Math.Clamp((float)(boss.Hp / boss.MaxHp), 0f, 1f) : 0f;
        DrawBar(rect, ContentX, y + 34f, ContentW, 8f, hpRatio, Red);

        string sub = boss.Phase == BossPhase.Spell && boss.CurrentSpell != null
            ? boss.CurrentSpell.Name
            : "非符阶段";
        UiDraw.Text(this, rect, sub, ContentX, y + 45f, TinyFont, TextLabel, width: ContentW);
    }

    // ==================== 底部双行高可读键位栏 ====================

    private void DrawBottomHints(PresentRect rect)
    {
        const float topY = 636f;
        UiDraw.FillRect(this, rect, CardX, topY, CardW, 1, BorderSubtle);

        DrawKeyHintRow(rect, topY + 10f, new (string Key, string Label)[]
        {
            ("Z", "射击"),
            ("Shift", "低速"),
            ("X", "符卡"),
            ("C", "技能"),
        });

        DrawKeyHintRow(rect, topY + 38f, new (string Key, string Label)[]
        {
            ("Esc", _stage.DebugTarget != null ? "返回" : "暂停"),
            ("F8/F9", "变速"),
            ("F11", "全屏"),
        });
    }

    private void DrawKeyHintRow(PresentRect rect, float y, (string Key, string Label)[] items)
    {
        float x = CardX;
        float gap = 10f;
        foreach (var (key, label) in items)
        {
            float keyW = Measure(rect, key, TinyFont) + 10f;
            float labelW = Measure(rect, label, TinyFont);
            DrawPill(rect, x, y, keyW, 19f, key, TinyFont,
                new Color(34f / 255f, 44f / 255f, 68f / 255f, 0.90f),
                new Color(108f / 255f, 128f / 255f, 164f / 255f, 0.72f),
                TextPrimary);
            UiDraw.Text(this, rect, label, x + keyW + 4f, y + 3f, TinyFont, TextLabel);
            x += keyW + 4f + labelW + gap;
        }
    }

    // ==================== HUD 排版绘制辅助 ====================

    private Color CharacterAccent()
    {
        var info = _stage.Run.Character;
        return new Color(info.ColorR / 255f, info.ColorG / 255f, info.ColorB / 255f);
    }

    private float Measure(PresentRect rect, string text, int size) =>
        UiDraw.Measure(text, size, (float)rect.Scale);

    private void DrawRight(PresentRect rect, string text, float rightX, float y, int size, Color color,
                           bool shadow = false)
    {
        float w = Measure(rect, text, size);
        UiDraw.Text(this, rect, text, rightX - w, y, size, color, shadow: shadow);
    }

    private void DrawCentered(PresentRect rect, string text, float centerX, float y, int size, Color color)
    {
        float w = Measure(rect, text, size);
        UiDraw.Text(this, rect, text, centerX - w / 2f, y, size, color);
    }

    private void DrawCard(PresentRect rect, float x, float y, float w, float h, Color border)
    {
        UiDraw.FillRect(this, rect, x, y, w, h, CardBg);
        UiDraw.OutlineRect(this, rect, x, y, w, h, border);
    }

    private void DrawPill(PresentRect rect, float x, float y, float w, float h, string text, int fontSize,
                          Color bg, Color border, Color fg)
    {
        UiDraw.FillRect(this, rect, x, y, w, h, bg);
        UiDraw.OutlineRect(this, rect, x, y, w, h, border);
        float tw = Measure(rect, text, fontSize);
        UiDraw.Text(this, rect, text, x + (w - tw) / 2f, y + (h - fontSize) / 2f - 1f, fontSize, fg);
    }

    private void DrawBar(PresentRect rect, float x, float y, float w, float h, float ratio, Color fill)
    {
        ratio = Math.Clamp(ratio, 0f, 1f);
        UiDraw.FillRect(this, rect, x, y, w, h, TrackBg);
        if (ratio > 0.001f)
            UiDraw.FillRect(this, rect, x, y, w * ratio, h, fill);
        UiDraw.OutlineRect(this, rect, x, y, w, h, BorderSubtle);
    }

    private void DrawSegmentedBar(PresentRect rect, float x, float y, float w, float h, int total, int filled, Color fill)
    {
        const float gap = 3f;
        float segW = (w - gap * (total - 1)) / total;
        for (int i = 0; i < total; i++)
        {
            float sx = x + i * (segW + gap);
            bool active = i < filled;
            UiDraw.FillRect(this, rect, sx, y, segW, h, active ? fill : TrackBg);
            UiDraw.OutlineRect(this, rect, sx, y, segW, h,
                active ? new Color(1f, 1f, 1f, 0.32f) : BorderSubtle);
        }
    }

    private void DrawPipSquares(PresentRect rect, float rightX, float y, int total, int filled, Color fill)
    {
        const float size = 10f;
        const float gap = 5f;
        float startX = rightX - (total * size + Math.Max(0, total - 1) * gap);
        for (int i = 0; i < total; i++)
        {
            bool active = i < filled;
            float px = startX + i * (size + gap);
            UiDraw.FillRect(this, rect, px, y, size, size, active ? fill : TrackBg);
            UiDraw.OutlineRect(this, rect, px, y, size, size,
                active ? new Color(1f, 1f, 1f, 0.40f) : BorderSubtle);
        }
    }

    private void DrawModeBox(PresentRect rect, float x, float y, float w, float h,
                             string title, string subtitle, bool active, Color activeColor)
    {
        Color bg = active ? new Color(activeColor.R, activeColor.G, activeColor.B, 0.18f) : SubCardBg;
        Color border = active ? new Color(activeColor.R, activeColor.G, activeColor.B, 0.85f) : BorderSubtle;
        UiDraw.FillRect(this, rect, x, y, w, h, bg);
        UiDraw.OutlineRect(this, rect, x, y, w, h, border, active ? 1.3f : 1f);
        UiDraw.Text(this, rect, title, x + 8, y + 4, CaptionFont, active ? TextPrimary : TextMuted);
        UiDraw.Text(this, rect, subtitle, x + 8, y + 20, TinyFont, active ? activeColor : TextMuted);
    }

    private void DrawStatTile(PresentRect rect, float x, float y, float w, float h,
                              string title, string value, string sub, Color valueColor)
    {
        UiDraw.FillRect(this, rect, x, y, w, h, SubCardBg);
        UiDraw.OutlineRect(this, rect, x, y, w, h, BorderSubtle);
        UiDraw.Text(this, rect, title, x + 8, y + 5, TinyFont, TextLabel);
        UiDraw.Text(this, rect, value, x + 8, y + 20, SubHeadFont, valueColor);
        UiDraw.Text(this, rect, sub, x + 8, y + 40, TinyFont, TextMuted);
    }

    /// <summary>高可读图标行（右对齐；最多平铺 7 枚原版图标，超出自动切「图标 ×N」防挤压）。</summary>
    private void DrawCompactIconRow(PresentRect rect, Texture2D? tex, string fallbackGlyph,
                                    int count, Color color, float y)
    {
        if (count <= 0)
        {
            DrawRight(rect, "0", ContentRight, y + 2, BodyFont, TextMuted);
            return;
        }

        if (count > 7)
        {
            string countText = $"×{count}";
            float tw = Measure(rect, countText, MediumFont);
            DrawRight(rect, countText, ContentRight, y, MediumFont, color);
            if (tex != null)
            {
                const float iconSize = 18f;
                DrawTextureRect(tex, UiDraw.Rect(rect, ContentRight - tw - iconSize - 5f, y + 2f, iconSize, iconSize), false);
            }
            else
            {
                DrawRight(rect, $"{fallbackGlyph} {countText}", ContentRight, y, MediumFont, color);
            }
            return;
        }

        if (tex != null)
        {
            const float iconSize = 18f;
            const float gap = 3f;
            float x = ContentRight - (iconSize + gap) * count + gap;
            for (int i = 0; i < count; i++)
            {
                DrawTextureRect(tex, UiDraw.Rect(rect, x, y + 2f, iconSize, iconSize), false);
                x += iconSize + gap;
            }
            return;
        }

        float iconW = Measure(rect, fallbackGlyph, MediumFont) + 2f;
        float fx = ContentRight - iconW * count;
        for (int i = 0; i < count; i++)
        {
            UiDraw.Text(this, rect, fallbackGlyph, fx, y - 2, MediumFont, color);
            fx += iconW;
        }
    }

    // ==================== 战斗区覆层（保留原语义与交互） ====================

    private void DrawDebugRange(PresentRect rect)
    {
        if (_stage.DebugTarget is not { } target)
            return;

        const float left = DisplayOptions.BattleOffsetX;
        const float top = DisplayOptions.BattleOffsetY;
        float cx = left + (float)target.X;
        float cy = top + (float)target.Y;
        float scale = (float)rect.Scale;
        float size = (float)target.Size;
        float radius = size * .6f;
        Vector2 center = UiDraw.P(rect, cx, cy);
        Color accent = target.RefreshFrames > 0 ? UiDraw.Green : new Color(.41f, .83f, 1f);
        DrawCircle(center, radius * scale, new Color(accent, .22f), antialiased: true);
        DrawArc(center, radius * scale, 0, Mathf.Tau, 40, accent, Math.Max(1f, scale), true);
        DrawArc(center, size * scale, Mathf.Pi / 8, Mathf.Tau + Mathf.Pi / 8,
            9, new Color(accent, .72f), 2 * scale, true);

        const float meterWidth = 116;
        float meterY = cy + size + 7;
        UiDraw.FillRect(this, rect, cx - meterWidth / 2, meterY, meterWidth, 5, new Color(.13f, .17f, .22f));
        UiDraw.FillRect(this, rect, cx - meterWidth / 2, meterY, meterWidth * (float)(target.Hp / target.MaxHp), 5, accent);

        string[] lines =
        [
            "测试战斗区    Esc 返回主菜单",
            $"自机 {_stage.Run.Character.Label}    1–4 切换",
            $"靶子宽 {radius * 2:0.#} px    血量 {target.Hp:0} / {target.MaxHp:0}    打空 {target.Depletions} 次",
            "Q W E R T Y 切换体型    P 回满血",
        ];
        const int font = 14, lineHeight = 15;
        float boxWidth = 0;
        foreach (string line in lines)
            boxWidth = Math.Max(boxWidth, UiDraw.Measure(line, font, scale));
        UiDraw.FillRect(this, rect, left + 8, top + 5, boxWidth + 16, lines.Length * lineHeight + 10, new Color(0, 0, 0, .71f));
        for (int i = 0; i < lines.Length; i++)
            UiDraw.Text(this, rect, lines[i], left + 16, top + 10 + lineHeight * i, font, UiDraw.White);
    }

    private void DrawEquipmentSkillMessage(PresentRect rect)
    {
        if (_stage.ActiveSkill is not { Message.Length: > 0 } active)
            return;

        float x = DisplayOptions.BattleOffsetX + 10;
        float y = DisplayOptions.BattleOffsetY + (_stage.Boss is { Alive: true } ? 44 : 10);
        float width = UiDraw.Measure(active.Message, SmallFont, (float)rect.Scale);
        UiDraw.FillRect(this, rect, x - 6, y - 3, width + 12, SmallFont + 6, new Color(0, 0, 0, .62f));
        UiDraw.Text(this, rect, active.Message, x, y, SmallFont, new Color(.52f, 1, .64f));
    }

    private void DrawTimeSpellTimer(PresentRect rect)
    {
        if (_stage.Boss?.CountdownSecondsLeft() is not int seconds)
            return;

        string text = seconds.ToString("00");
        float x = PanelX - 14 - UiDraw.Measure(text, LargeFont, (float)rect.Scale);
        float y = DisplayOptions.BattleOffsetY + DisplayOptions.BattleAreaHeight - 12 - LargeFont;
        Color shadow = Color.Color8(8, 10, 16);
        UiDraw.Text(this, rect, text, x - 2, y, LargeFont, shadow);
        UiDraw.Text(this, rect, text, x + 2, y, LargeFont, shadow);
        UiDraw.Text(this, rect, text, x, y - 2, LargeFont, shadow);
        UiDraw.Text(this, rect, text, x, y + 2, LargeFont, shadow);
        UiDraw.Text(this, rect, text, x, y, LargeFont, UiDraw.White);
    }

    private void DrawLastSpellBombWarning(PresentRect rect)
    {
        if (!_stage.ShowLastSpellBombWarning)
            return;

        const string text = "LAST SPELL 中无法使用 Bomb！";
        const float left = DisplayOptions.BattleOffsetX + 8;
        const float maxWidth = PanelX - 8 - left;
        float width = Math.Min(UiDraw.Measure(text, SmallFont, (float)rect.Scale), maxWidth);
        float centerX = DisplayOptions.BattleOffsetX + (float)_stage.Player.X;
        float x = Math.Clamp(centerX - width / 2, left, PanelX - width - 8);
        float y = DisplayOptions.BattleOffsetY + (float)_stage.Player.Y - 46;
        UiDraw.Text(this, rect, text, x, y, SmallFont, UiDraw.Yellow, shadow: true, width: maxWidth);
    }

    private void DrawStageTitle(PresentRect rect)
    {
        if (_stage.UsesDelayedStageTitle)
        {
            DrawDelayedStageTitles(rect);
            return;
        }

        int remaining = 180 - _stage.StageFrame;
        if (remaining <= 0 || _stage.StageTitle is not { } path)
            return;

        DrawTitleLayer(rect, path, ref _title, ref _titleShadow, Math.Min(1f, remaining / 30f), Vector2.Zero);
    }

    private void DrawDelayedStageTitles(PresentRect rect)
    {
        int frame = _stage.StageFrame;
        if (frame >= 75 && frame < 300 && _stage.StageTitle is { } titlePath)
        {
            int elapsed = frame - 75;
            float fadeIn = Math.Min(1f, elapsed / 30f);
            float fadeOut = Math.Min(1f, (300 - frame) / 40f);
            float alpha = Math.Min(fadeIn, fadeOut);
            var offset = new Vector2(0f, (1f - fadeIn) * 10f);
            DrawTitleLayer(rect, titlePath, ref _title, ref _titleShadow, alpha, offset);
        }

        if (frame >= 45 && frame < 280 && _stage.StageBgmTitle is { } bgmPath)
        {
            int elapsed = frame - 45;
            float fadeIn = Math.Min(1f, elapsed / 25f);
            float fadeOut = Math.Min(1f, (280 - frame) / 35f);
            float alpha = Math.Min(fadeIn, fadeOut);
            var offset = new Vector2((1f - fadeIn) * 12f, 0f);
            DrawTitleLayer(rect, bgmPath, ref _bgmTitle, ref _bgmTitleShadow, alpha, offset);
        }

        if (_stage.BossBgmTitle is { } bossBgmPath && _stage.BossBgmTitleFrame is >= 0 and < 240)
        {
            int bossFrame = _stage.BossBgmTitleFrame;
            float fadeIn = Math.Min(1f, bossFrame / 25f);
            float fadeOut = Math.Min(1f, (240 - bossFrame) / 35f);
            float alpha = Math.Min(fadeIn, fadeOut);
            var offset = new Vector2((1f - fadeIn) * 12f, 0f);
            DrawTitleLayer(rect, bossBgmPath, ref _bossBgmTitle, ref _bossBgmTitleShadow, alpha, offset);
        }
    }

    private void DrawTitleLayer(PresentRect rect, string path, ref Texture2D? texture,
                                ref Texture2D? shadowTexture, float alpha, Vector2 logicalOffset)
    {
        if (alpha <= 0f)
            return;

        texture ??= AssetLibrary.LoadTexture(path);
        if (texture == null)
            return;

        if (shadowTexture == null)
        {
            Image shadow = texture.GetImage();
            shadow.Resize(Math.Max(1, shadow.GetWidth() / 6), Math.Max(1, shadow.GetHeight() / 6), Image.Interpolation.Bilinear);
            shadowTexture = ImageTexture.CreateFromImage(shadow);
        }

        float scale = (float)rect.Scale;
        Rect2 area = UiDraw.Rect(rect,
            DisplayOptions.BattleOffsetX + logicalOffset.X,
            DisplayOptions.BattleOffsetY + logicalOffset.Y,
            DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight);
        Rect2 shadowArea = new(area.Position + new Vector2(6, 8) * scale, area.Size);
        DrawTextureRect(shadowTexture, shadowArea, false, new Color(0, 0, 0, alpha * (150f / 255)));
        DrawTextureRect(texture, area, false, new Color(1, 1, 1, alpha));
    }

    private void DrawEnemyMarker(PresentRect rect)
    {
        float barY = ScreenH - 13;
        float left = DisplayOptions.BattleOffsetX;
        float right = left + DisplayOptions.BattleAreaWidth;

        UiDraw.Text(this, rect, "Enemy", left, barY - 10, SmallFont, TextLabel);

        float labelW = UiDraw.Measure("Enemy", SmallFont, (float)rect.Scale);
        float lineLeft = left + labelW + 10;
        UiDraw.FillRect(this, rect, lineLeft, barY, right - lineLeft, 2, DarkGray);

        if (_stage.Boss is not { Alive: true } boss || boss.Phase == BossPhase.Escaping)
            return;

        float mx = Math.Clamp(left + (float)boss.X, lineLeft, right);
        UiDraw.FillRect(this, rect, mx, barY - 4, 2, 8, Red);
        DrawColoredPolygon(new[]
        {
            UiDraw.P(rect, mx, barY - 9),
            UiDraw.P(rect, mx - 4, barY - 3),
            UiDraw.P(rect, mx + 4, barY - 3),
        }, Red);
    }

    private void DrawItemPopups(PresentRect rect)
    {
        IReadOnlyList<StageState.ItemPopup> popups = _stage.ItemPopups;
        for (int i = 0; i < popups.Count; i++)
        {
            StageState.ItemPopup popup = popups[i];
            int timer = popup.Timer;
            if (timer > 180)
                continue;

            float alpha = timer > 150 ? Math.Min(255, (180 - timer) * 10) : 255f;
            const float h = 54f;
            float slide = timer < 30 ? (30 - timer) * 1.6f : 0f;
            float y = 568f + slide;

            float panelAlpha = Math.Min(232f, alpha) / 255f;
            float textAlpha = alpha / 255f;
            Color rarity = SkyblockUi.RarityBg(popup.Item.Rarity);
            UiDraw.FillRect(this, rect, CardX, y, CardW, h,
                new Color(16f / 255f, 22f / 255f, 38f / 255f, panelAlpha));
            UiDraw.FillRect(this, rect, CardX, y, 4, h, new Color(rarity.R, rarity.G, rarity.B, textAlpha));
            UiDraw.OutlineRect(this, rect, CardX, y, CardW, h, new Color(rarity.R, rarity.G, rarity.B, textAlpha * 0.8f));

            ItemIconCache.Draw(this, rect, popup.Item.Id, new Rect2(CardX + 12f, y + 11f, 32f, 32f));

            UiDraw.Text(this, rect, popup.Item.Name, CardX + 52f, y + 7f, BodyFont, rarity, textAlpha, width: CardW - 60f);
            UiDraw.Text(this, rect, $"{popup.Item.Rarity} · {popup.Item.ItemType}",
                CardX + 52f, y + 29f, CaptionFont, TextLabel, textAlpha);
        }
    }

    // ==================== 全屏暂停 / 结算 / 练习覆层 ====================

    private void DrawPause(PresentRect rect)
    {
        float cx = ScreenW / 2f;

        UiDraw.FillRect(this, rect, 0, 0, ScreenW, ScreenH, new Color(0f, 0f, 0f, 160f / 255f));
        DrawCentered(rect, "PAUSED", cx, 250, HugeFont, UiDraw.White);

        string[][] options =
        {
            new[] { "继续", "回到战斗" },
            new[] { "放弃", _stage.AbandonHint },
        };

        float y = 330;
        for (int i = 0; i < options.Length; i++)
        {
            bool selected = i == _stage.PauseSelected;
            Color color = selected ? UiDraw.Yellow : UiDraw.White;
            float w = Measure(rect, options[i][0], LargeFont);
            float x = cx - w / 2f;

            if (selected)
            {
                UiDraw.Text(this, rect, "> ", x - 36, y, LargeFont, UiDraw.Yellow);
                DrawCentered(rect, options[i][1], cx, y + 44, SmallFont, TextLabel);
            }

            UiDraw.Text(this, rect, options[i][0], x, y, LargeFont, color);
            y += 64;
        }

        DrawCentered(rect, "↑↓ 选择   Z/Enter 确认   Esc 继续", cx, y + 10, SmallFont, TextLabel);
    }

    private void DrawStageClear(PresentRect rect)
    {
        float cx = ScreenW / 2f;

        UiDraw.FillRect(this, rect, 0, 0, ScreenW, ScreenH, new Color(0f, 0f, 0f, 160f / 255f));
        DrawCentered(rect, "STAGE CLEAR!", cx, 200, HugeFont, UiDraw.Yellow);
        DrawCentered(rect, _stage.StageName, cx, 260, MediumFont, UiDraw.White);
        DrawCentered(rect, $"Score: {_stage.Run.Score:N0}", cx, 310, LargeFont, UiDraw.White);
        DrawCentered(rect, "Press ENTER to continue", cx, 380, SmallFont, TextLabel);
    }

    private void DrawGameOver(PresentRect rect)
    {
        float cx = ScreenW / 2f;

        UiDraw.FillRect(this, rect, 0, 0, ScreenW, ScreenH, new Color(0f, 0f, 0f, 180f / 255f));
        DrawCentered(rect, "GAME OVER", cx, 200, HugeFont, Red);
        DrawCentered(rect, $"Final Score: {_stage.Run.Score:N0}", cx, 280, LargeFont, UiDraw.White);
        DrawCentered(rect, "Press R to Retry  |  ESC to Menu", cx, 340, SmallFont, TextLabel);
        DrawCentered(rect, "本轮获得的装备与金币不会保留", cx, 375, SmallFont, TextLabel);
    }

    private void DrawPracticeOverlay(PresentRect rect)
    {
        if (!_stage.PracticeDone)
        {
            string hint = _root.PracticeLog.Enabled
                ? $"练习记录中  ·  {_root.PracticeLog.Status}  ·  Esc 暂停"
                : "符卡练习  Esc 暂停（继续 / 放弃）";
            UiDraw.Text(this, rect, hint,
                DisplayOptions.BattleOffsetX + 10,
                DisplayOptions.BattleOffsetY + DisplayOptions.BattleAreaHeight - 20,
                SmallFont, TextLabel);
            return;
        }

        float cx = ScreenW / 2f;
        UiDraw.FillRect(this, rect, 0, 0, ScreenW, ScreenH, new Color(0f, 0f, 0f, 160f / 255f));
        DrawCentered(rect, "符卡击破！", cx, 240, HugeFont, UiDraw.Green);
        DrawCentered(rect, _stage.PracticeInfo!.CardLabel, cx, 320, MediumFont, UiDraw.Yellow);
        if (_root.PracticeLog.Enabled)
            DrawCentered(rect, $"本地记录  ·  {_root.PracticeLog.Status}", cx, 355, SmallFont, UiDraw.White);
        DrawCentered(rect, "[R] 重试    [N] 下一张    [Esc] 返回选择", cx, 384, SmallFont, UiDraw.White);
    }
}
