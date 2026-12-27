using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 符卡特殊背景，逐层移植源版 `src/engine/spell_bg.py`。
///
/// 早先这里是「自定的一张渐变 + 噪点 + 三条流光」，与源版完全是两套东西：
/// 颜色不对（丝符被画成绿色，源版是银蓝）、淡入淡出时长不对（0.35s/0.75s vs 20/36 帧）、
/// 没有图案层、没有开符闪光与扩散光环、也没有中心微光与暗角。现在按源版结构重建：
///
///   底色填充 → 图案层（旋转 / 脉动 / 环绕 / 平铺滚动，叠加或普通混合）
///   → 开符闪光（14 帧）→ 扩散光环（45 帧）→ 中心微光（叠加）→ 暗角（压暗）
///
/// 淡入 20 帧 / 淡出 36 帧；开一张新符卡是**全新的一层**（源版每张符卡都 new 一个
/// SpellBackground），所以不做旧色交叉淡化。
///
/// 坐标系：挂在战斗区根节点下，本地坐标就是 0..576 × 0..670。
/// </summary>
public sealed partial class SpellBackground : Node2D
{
    // ---- 源版常量 ----
    private static readonly float AreaWidth = (float)BossEntity.AreaWidth;
    private static readonly float AreaHeight = (float)BossEntity.AreaHeight;

    /// <summary>源版 EFFECT_CENTER：略偏上，靠近 Boss。</summary>
    private static readonly Vector2 EffectCenter = new(AreaWidth / 2f, AreaHeight * 0.42f);

    private const int FadeInFrames = 20;
    private const int FadeOutFrames = 36;
    private const int BurstFrames = 45;
    private const int FlashFrames = 14;
    private const int BurstRadius = 340;

    // ==================================================================
    // 风格表（逐条对齐源版 STYLES 里一面用到的四种）
    // ==================================================================

    /// <summary>一层：图案 + 每帧数学变换（源版 `_Layer`）。</summary>
    private sealed record LayerDef(
        string Pattern,
        double RotSpeed = 0.0,
        double Scale = 1.0,
        double Pulse = 0.0,
        double Freq = 0.0,
        Vector2? Scroll = null,
        bool Add = true,
        (double Radius, double Speed)? Orbit = null,
        Vector2? Pos = null,
        float PanoramaSpeed = 0f,
        string PanoramaFloor = "stage3_panorama_floor",
        float PanoramaJunction = 159.5f / 192f,
        bool FullImage = false);

    /// <summary>Dim：整幅符卡背景的亮度系数（源版 STYLES 的 "dim"，1.0 = 不压暗）。</summary>
    private sealed record StyleDef(
        Color Base, Color Glow, Color Ring, bool Warp, LayerDef[] Layers, float Dim = 1f,
        bool TransparentOver3D = false);

    /// <summary>
    /// 四种符卡背景。颜色是源版里写死的元组，不要凭观感改：
    ///   罠符 spool   —— 金（base 9,8,16 / glow 26,20,8 / ring 255,200,110）
    ///   丝符 thread  —— 银蓝（6,9,18 / 12,20,38 / 170,210,255）
    ///   蛛符 tornado —— 紫（10,6,18 / 30,12,40 / 210,90,230）
    ///   魂符 soul    —— 暗紫（8,6,20 / 24,10,42 / 190,110,255），且不做正弦扭曲
    /// </summary>
    private static readonly Dictionary<string, StyleDef> Styles = new()
    {
        ["spool"] = new StyleDef(Rgb(9, 8, 16), Rgb(26, 20, 8), Rgb(255, 200, 110), true, new[]
        {
            new LayerDef("web_gold", RotSpeed: 0.28, Scale: 2.0, Pulse: 0.04, Freq: 0.35),
            new LayerDef("web_gold_dim", RotSpeed: -0.20, Scale: 2.7, Pulse: 0.05, Freq: 0.28),
            new LayerDef("thread_gold", Scroll: new Vector2(0f, 0.5f), Add: false),
            new LayerDef("icon_spool", RotSpeed: 0.35, Scale: 0.72, Pulse: 0.05, Freq: 0.40),
        }),

        ["thread"] = new StyleDef(Rgb(6, 9, 18), Rgb(12, 20, 38), Rgb(170, 210, 255), true, new[]
        {
            new LayerDef("thread_pale", Scroll: new Vector2(0f, 0.85f), Add: false),
            new LayerDef("web_pale", RotSpeed: 0.10, Scale: 2.2, Pulse: 0.03, Freq: 0.3),
            new LayerDef("spiral_purple_dim", RotSpeed: 0.45, Scale: 1.6, Pulse: 0.05, Freq: 0.4),
            new LayerDef("icon_string", RotSpeed: 0.60, Scale: 0.72, Pulse: 0.07, Freq: 0.35),
        }),

        ["tornado"] = new StyleDef(Rgb(10, 6, 18), Rgb(30, 12, 40), Rgb(210, 90, 230), true, new[]
        {
            new LayerDef("spiral_purple", RotSpeed: 1.4, Scale: 2.2, Pulse: 0.16, Freq: 0.55),
            new LayerDef("web_purple", RotSpeed: -0.55, Scale: 2.4, Pulse: 0.08, Freq: 0.4),
            new LayerDef("spiral_red", RotSpeed: -0.9, Scale: 1.35, Pulse: 0.10, Freq: 0.45),
            new LayerDef("icon_arack", RotSpeed: 2.20, Scale: 0.85, Pulse: 0.14, Freq: 0.55),
            new LayerDef("icon_essence", RotSpeed: 1.20, Scale: 0.42, Orbit: (150, 0.90)),
        }),

        ["wizardman_bureau"] = new StyleDef(Rgb(10, 7, 9), Rgb(30, 14, 18), Rgb(230, 110, 145), false,
            [new LayerDef("backgrounds/stage_ex/Wizardman_Bureau.png", FullImage: true)], .72f),
        ["riftwalker"] = new StyleDef(Rgb(7, 5, 20), Rgb(22, 12, 48), Rgb(120, 180, 255), false,
        [
            new LayerDef("backgrounds/stage_ex/Mirrorverse.png", FullImage: true),
            new LayerDef("thread_pale", Scroll: new Vector2(0f, .34f), Add: false),
            new LayerDef("spiral_purple_dim", RotSpeed: -.16, Scale: 2.2, Pulse: .04, Freq: .28),
        ], .68f),
        ["wyld_woods"] = new StyleDef(Rgb(6, 13, 8), Rgb(16, 36, 20), Rgb(150, 235, 140), false,
        [
            new LayerDef("canopy_green_dim", RotSpeed: .05, Scale: 2.7, Pulse: .03, Freq: .22),
            new LayerDef("canopy_green", RotSpeed: -.11, Scale: 2.1, Pulse: .05, Freq: .30),
            new LayerDef("thread_green", Scroll: new Vector2(0f, .34f), Add: false),
            new LayerDef("spiral_green_dim", RotSpeed: .16, Scale: 1.9, Pulse: .05, Freq: .28),
        ]),
        ["leech_supreme"] = new StyleDef(Rgb(5, 13, 16), Rgb(12, 36, 38), Rgb(120, 235, 205), false,
        [
            new LayerDef("backgrounds/stage_ex/Black_Lagoon.png", FullImage: true),
            new LayerDef("ripple_swamp", RotSpeed: -.05, Scale: 1.15, Pulse: .03, Freq: .18),
            new LayerDef("spiral_teal", RotSpeed: .14, Scale: 1.7, Pulse: .05, Freq: .26),
            new LayerDef("thread_green", Scroll: new Vector2(0f, .30f), Add: false),
        ], .70f),
        ["mirrorverse"] = new StyleDef(Rgb(6, 12, 26), Rgb(23, 15, 40), Rgb(170, 217, 244), false,
        [
            new LayerDef("backgrounds/stage_ex/Mirrorverse.png", FullImage: true),
        ], .32f),
        ["volt_harvest"] = new StyleDef(Rgb(5, 10, 23), Rgb(16, 26, 48), Rgb(135, 221, 250), false,
        [
            new LayerDef("thread_pale", Scroll: new Vector2(0f, .32f), Add: false),
            new LayerDef("spiral_purple_dim", RotSpeed: -.13, Scale: 2.35, Pulse: .04, Freq: .30),
            new LayerDef("spiral_teal", RotSpeed: .15, Scale: 1.65, Pulse: .04, Freq: .26),
        ], .56f),
        ["campaign"] = new StyleDef(Rgb(7, 7, 16), Rgb(24, 18, 34), Rgb(255, 224, 142), false,
        [
            new LayerDef("thread_pale", Scroll: new Vector2(0f, .22f), Add: false),
            new LayerDef("spiral_red", RotSpeed: .08, Scale: 2.4, Pulse: .03, Freq: .24),
            new LayerDef("spiral_teal", RotSpeed: -.08, Scale: 2.4, Pulse: .03, Freq: .24),
            new LayerDef("spiral_purple_dim", RotSpeed: .04, Scale: 1.9, Pulse: .04, Freq: .28),
        ], .60f),

        ["living_stillness"] = new StyleDef(Rgb(4, 12, 23), Rgb(10, 36, 48), Rgb(133, 230, 247), false,
            [new LayerDef("backgrounds/stage_ex/Living_Cave.png", FullImage: true)], .48f),
        ["bacte"] = new StyleDef(Rgb(8, 14, 17), Rgb(22, 32, 34), Rgb(142, 210, 112), false,
            [new LayerDef("backgrounds/stage_ex/floor.png", FullImage: true)], .38f),
        ["cerebral_citadel"] = new StyleDef(Rgb(9, 12, 27), Rgb(26, 29, 58), Rgb(220, 201, 255), false,
            [
                new LayerDef("backgrounds/stage_ex/The_Mountaintop.png", FullImage: true),
                new LayerDef("backgrounds/stage_ex/citadel_glass.png", FullImage: true),
            ], .79f),
        ["breach"] = new StyleDef(Rgb(7, 4, 17), Rgb(20, 12, 35), Rgb(174, 96, 247), false,
            [new LayerDef("backgrounds/stage_ex/The_Mountaintop.png", FullImage: true)], .48f),

        ["soul"] = new StyleDef(Rgb(8, 6, 20), Rgb(24, 10, 42), Rgb(190, 110, 255), false, new[]
        {
            new LayerDef("thread_pale", Scroll: new Vector2(0f, 0.35f), Add: false),
            new LayerDef("icon_fragment", RotSpeed: 0.40, Scale: 0.72, Pulse: 0.06, Freq: 0.35),
            new LayerDef("icon_fang", RotSpeed: 1.40, Scale: 0.50, Orbit: (140, 1.00)),
        }),

        // ---- 第二面 ----

        // 石符「Immobile Protector's Wraith」：末地石守护者怨灵祭坛（整体压暗，突出弹幕）
        ["stone"] = new StyleDef(Rgb(6, 5, 10), Rgb(16, 14, 8), Rgb(200, 190, 150), true, new[]
        {
            new LayerDef("stone_floor", Scroll: new Vector2(0f, 0.28f), Add: false),
            new LayerDef("monolith_pale", RotSpeed: 0.10, Scale: 2.2, Pulse: 0.03, Freq: 0.25),
            new LayerDef("debris_pale", RotSpeed: -0.06, Scale: 1.7, Add: false),
            new LayerDef("spiral_teal", RotSpeed: -0.45, Scale: 1.62, Pulse: 0.07, Freq: 0.40),
            new LayerDef("icon_endstone", RotSpeed: 0.28, Scale: 0.62, Pulse: 0.05, Freq: 0.35),
            new LayerDef("pillar_left", RotSpeed: 0.04, Scale: 0.62,
                         Pos: new Vector2(62f, (float)(AreaHeight * 0.60f))),
            new LayerDef("pillar_right", RotSpeed: -0.04, Scale: 0.62,
                         Pos: new Vector2(AreaWidth - 62f, (float)(AreaHeight * 0.60f))),
            new LayerDef("icon_golem", RotSpeed: 0.10, Scale: 0.46, Pulse: 0.04, Freq: 0.30, Orbit: (158, 0.55)),
            new LayerDef("icon_pearl", RotSpeed: 0.80, Scale: 0.40, Pulse: 0.08, Freq: 0.50, Orbit: (132, -0.75)),
            new LayerDef("icon_eye", RotSpeed: -0.60, Scale: 0.36, Pulse: 0.07, Freq: 0.45, Orbit: (186, 0.40)),
            new LayerDef("icon_rose", RotSpeed: 0.55, Scale: 0.32, Pulse: 0.09, Freq: 0.60, Orbit: (104, -1.05)),
        }, 0.58f),

        // 燃符「Fireball Barrage」：龙息火球
        ["fire"] = new StyleDef(Rgb(16, 7, 5), Rgb(46, 18, 6), Rgb(255, 150, 60), true, new[]
        {
            new LayerDef("bg_fire", Scroll: new Vector2(0f, 0.30f), Add: false),
            new LayerDef("spiral_red", RotSpeed: 0.80, Scale: 2.1, Pulse: 0.10, Freq: 0.45),
            new LayerDef("soul_fire", RotSpeed: -0.35, Scale: 1.9, Pulse: 0.06, Freq: 0.30),
            new LayerDef("icon_core", RotSpeed: 0.55, Scale: 0.66, Pulse: 0.08, Freq: 0.42),
            new LayerDef("icon_pearl", RotSpeed: -1.10, Scale: 0.38, Pulse: 0.10, Freq: 0.55, Orbit: (150, 0.9)),
        }, 0.62f),

        // 晶符「End Crystal Resonance」：黑曜石塔与末影水晶共鸣阵（压暗底图突出品红/冰青弹幕）
        ["crystal"] = new StyleDef(Rgb(8, 5, 18), Rgb(34, 14, 46), Rgb(224, 130, 255), true, new[]
        {
            new LayerDef("bg_end", Scroll: new Vector2(0f, 0.24f), Add: false),
            new LayerDef("mirror_shards_dim", RotSpeed: 0.16, Scale: 2.1, Pulse: 0.04, Freq: 0.28),
            new LayerDef("mirror_shards", RotSpeed: -0.22, Scale: 1.65, Pulse: 0.06, Freq: 0.36),
            new LayerDef("spiral_teal", RotSpeed: -0.32, Scale: 1.85, Pulse: 0.05, Freq: 0.32),
            new LayerDef("pillar_left", RotSpeed: 0.03, Scale: 0.58,
                         Pos: new Vector2(58f, (float)(AreaHeight * 0.58f))),
            new LayerDef("pillar_right", RotSpeed: -0.03, Scale: 0.58,
                         Pos: new Vector2(AreaWidth - 58f, (float)(AreaHeight * 0.58f))),
            new LayerDef("icon_eye", RotSpeed: 0.55, Scale: 0.36, Pulse: 0.07, Freq: 0.45, Orbit: (154, 0.72)),
        }, 0.50f),

        // 龙符「One with the Dragons」：末地深窟的紫涡与振翅同频。
        ["dragon"] = new StyleDef(Rgb(8, 5, 20), Rgb(26, 12, 46), Rgb(215, 145, 255), true, new[]
        {
            new LayerDef("backgrounds/stage2/bg1_.png", FullImage: true),
            new LayerDef("spiral_purple_dim", RotSpeed: 0.26, Scale: 2.2, Pulse: 0.09, Freq: 2.0 / 3.0),
        }, Dim: 0.62f),

        // 超符「Superiority」：黄金领域·龙鳞风暴
        ["superiority"] = new StyleDef(Rgb(14, 10, 4), Rgb(48, 36, 10), Rgb(255, 222, 120), true, new[]
        {
            new LayerDef("bg_gold", Scroll: new Vector2(0f, 0.35f), Add: false),
            new LayerDef("thread_gold", Scroll: new Vector2(0f, 0.60f), Add: false),
            new LayerDef("spiral_gold", RotSpeed: -0.70, Scale: 2.0, Pulse: 0.08, Freq: 0.40),
            new LayerDef("icon_helmet", RotSpeed: 0.40, Scale: 0.62, Pulse: 0.06, Freq: 0.35),
            new LayerDef("icon_superior_frag", RotSpeed: 1.30, Scale: 0.42, Pulse: 0.08, Freq: 0.50, Orbit: (150, 1.00)),
            new LayerDef("icon_core", RotSpeed: -0.80, Scale: 0.48, Pulse: 0.07, Freq: 0.45, Orbit: (186, -0.80)),
            new LayerDef("icon_terminator", RotSpeed: 0.90, Scale: 0.42, Pulse: 0.09, Freq: 0.55, Orbit: (122, 0.60)),
        }),
        ["watcher"] = new StyleDef(Rgb(4, 7, 14), Rgb(10, 26, 34), Rgb(120, 230, 240), true, new[]
        {
            new LayerDef("catacomb_floor", Scroll: new Vector2(0f, 0.30f), Add: false),
            new LayerDef("bolt_pale", RotSpeed: 0.35, Scale: 2.0, Pulse: 0.08, Freq: 0.5),
            new LayerDef("thread_pale", Scroll: new Vector2(0f, 0.8f), Add: false),
            new LayerDef("icon_watcher_eye", RotSpeed: 0.25, Scale: 0.62, Pulse: 0.06, Freq: 0.4),
            new LayerDef("icon_skull", RotSpeed: 1.10, Scale: 0.40, Pulse: 0.08, Freq: 0.5, Orbit: (150, 0.8)),
        }, 0.5f),
        ["watcher_crimson"] = new StyleDef(Rgb(14, 4, 8), Rgb(42, 10, 18), Rgb(238, 72, 84), true, new[]
        {
            new LayerDef("catacomb_floor", Scroll: new Vector2(0f, 0.36f), Add: false),
            new LayerDef("spiral_red", RotSpeed: -0.45, Scale: 2.1, Pulse: 0.08, Freq: 0.42),
            new LayerDef("thread_pale", Scroll: new Vector2(0f, 0.72f), Add: false),
            new LayerDef("icon_watcher_eye", RotSpeed: 0.32, Scale: 0.68, Pulse: 0.07, Freq: 0.45),
            new LayerDef("icon_dark_orb", RotSpeed: -1.05, Scale: 0.42, Pulse: 0.08, Freq: 0.52, Orbit: (156, -0.85)),
        }, 0.54f),
        ["undead"] = new StyleDef(Rgb(7, 9, 8), Rgb(18, 26, 16), Rgb(150, 230, 120), true, new[]
        {
            new LayerDef("stage3_panorama", PanoramaSpeed: 16f),
            new LayerDef("soul_violet", RotSpeed: 0.30, Scale: 2.2, Pulse: 0.07, Freq: 0.35),
            new LayerDef("thread_pale", Scroll: new Vector2(0f, 0.6f), Add: false),
            new LayerDef("icon_skull", RotSpeed: 0.50, Scale: 0.62, Pulse: 0.06, Freq: 0.4),
            new LayerDef("icon_dark_orb", RotSpeed: 1.20, Scale: 0.40, Pulse: 0.08, Freq: 0.5, Orbit: (140, 0.9)),
        }, 0.52f),
        ["bonzo"] = new StyleDef(Rgb(16, 6, 18), Rgb(46, 12, 40), Rgb(255, 140, 200), true, new[]
        {
            new LayerDef("stage3_panorama", PanoramaSpeed: 28f),
            new LayerDef("spiral_red", RotSpeed: 0.80, Scale: 2.1, Pulse: 0.10, Freq: 0.45),
            new LayerDef("soul_fire", RotSpeed: -0.40, Scale: 1.8, Pulse: 0.06, Freq: 0.30),
            new LayerDef("icon_balloon", RotSpeed: 0.45, Scale: 0.60, Pulse: 0.07, Freq: 0.40),
            new LayerDef("icon_balloon_cyan", RotSpeed: 1.20, Scale: 0.38, Pulse: 0.09, Freq: 0.55, Orbit: (140, 0.9)),
            new LayerDef("icon_balloon_gold", RotSpeed: -0.90, Scale: 0.34, Pulse: 0.08, Freq: 0.50, Orbit: (172, -0.7)),
        }, 0.45f),
        ["scarf"] = CatacombsStyle("scarf", 199.5f / 224f),
        ["sadan"] = CatacombsStyle("sadan", 238.5f / 272f),
        ["professor"] = WitherPanorama("professor", .9188482f),
        ["thorn"] = WitherPanorama("thorn", .8307292f),
        ["livid"] = WitherPanorama("livid", .8645833f),
        ["necron"] = WitherLordOverlay(Rgb(16, 6, 4), Rgb(42, 16, 8), Rgb(255, 118, 56), "spiral_red"),
        ["kaeman_dominion"] = new StyleDef(Rgb(7, 9, 8), Rgb(18, 26, 16), Rgb(150, 230, 120), false,
            [new LayerDef("backgrounds/stage6/kaeman1.png", FullImage: true)], .72f),
        ["kaeman_relics"] = new StyleDef(Rgb(8, 6, 20), Rgb(24, 10, 42), Rgb(190, 110, 255), true,
        [
            new LayerDef("soul_violet", .24, 2.2, .07, .3),
            new LayerDef("ka_web_violet", -.12, 2.6, .05, .25),
            new LayerDef("thread_pale", Scroll: new Vector2(0, .35f), Add: false),
            new LayerDef("ka_icon_fragment", .40, .72, .06, .35),
            new LayerDef("ka_icon_fang", 1.40, .50, Orbit: (140, 1.0)),
        ]),
        ["kaeman_withered_dragon"] = new StyleDef(Rgb(10, 5, 18), Rgb(32, 12, 40), Rgb(215, 145, 255), true,
        [
            new LayerDef("ka_bg_end", Scroll: new Vector2(0, .28f), Add: false),
            new LayerDef("spiral_purple", .55, 2.2, .07, .35),
            new LayerDef("ka_web_violet", -.25, 2.4, .05, .28),
            new LayerDef("ka_icon_dragon_pet", .22, .62, .05, .30),
            new LayerDef("ka_icon_claw", 1.20, .44, .08, .45, Orbit: (150, .85)),
            new LayerDef("ka_icon_scale", -.90, .38, .07, .40, Orbit: (178, -.65)),
            new LayerDef("ka_icon_pearl", .60, .34, .09, .55, Orbit: (118, 1.10)),
        ]),
        ["kaeman_slash"] = new StyleDef(Rgb(10, 4, 8), Rgb(34, 10, 18), Rgb(255, 96, 110), true,
        [
            new LayerDef("ka_stone_floor", Scroll: new Vector2(0, .28f), Add: false),
            new LayerDef("spiral_red", -.55, 2.1, .09, .42),
            new LayerDef("bolt_pale", .30, 2.3, .07, .38),
            new LayerDef("thread_pale", Scroll: new Vector2(0, .70f), Add: false),
            new LayerDef("ka_icon_fragment", .45, .66, .06, .38),
            new LayerDef("ka_icon_fang", 1.30, .44, .08, .48, Orbit: (150, .95)),
            new LayerDef("ka_icon_eye", -.70, .36, .07, .44, Orbit: (182, -.60)),
        ], .55f),
        ["kaeman_atomize"] = new StyleDef(Rgb(12, 3, 5), Rgb(38, 6, 10), Rgb(255, 74, 86), true,
        [
            new LayerDef("ka_stone_floor", Scroll: new Vector2(0, .28f), Add: false),
            new LayerDef("spiral_red", -.50, 2.2, .09, .42),
            new LayerDef("bolt_pale", .38, 2.4, .08, .44),
            new LayerDef("thread_pale", Scroll: new Vector2(0, .80f), Add: false),
            new LayerDef("ka_icon_fang", .50, .62, .07, .40),
            new LayerDef("ka_icon_skull", 1.10, .40, .08, .50, Orbit: (150, .85)),
        ], .55f),
        ["kaeman_slumber"] = new StyleDef(Rgb(9, 5, 20), Rgb(30, 12, 52), Rgb(200, 130, 255), true,
        [
            new LayerDef("backgrounds/stage6/spells/bg1.png", PanoramaSpeed: 14,
                PanoramaFloor: "backgrounds/stage6/spells/bossfloor1.png"),
            new LayerDef("soul_violet", .22, 2.3, .06, .28),
            new LayerDef("spiral_purple_dim", .45, 1.7, .06, .36),
            new LayerDef("thread_pale", Scroll: new Vector2(0, .45f), Add: false),
            new LayerDef("ka_web_violet", -.18, 2.4, .05, .26),
            new LayerDef("ka_icon_dark_orb", .55, .70, .09, .42),
            new LayerDef("ka_icon_skull", 1.10, .42, .08, .50, Orbit: (150, .90)),
        ], .50f),
        ["maxor"] = WitherLordOverlay(Rgb(12, 7, 8), Rgb(32, 14, 10), Rgb(255, 150, 70), "spiral_purple_dim"),
        ["storm"] = WitherLordOverlay(Rgb(6, 10, 18), Rgb(12, 24, 42), Rgb(170, 220, 255), "bolt_pale"),
        ["goldor"] = WitherLordOverlay(Rgb(12, 9, 4), Rgb(32, 22, 8), Rgb(255, 210, 90), "spiral_gold"),
    };

    private static StyleDef WitherLordOverlay(Color background, Color glow, Color ring, string accent) => new(
        background, glow, ring, false,
        [
            new LayerDef(accent, RotSpeed: 0.24, Scale: 2.0, Pulse: 0.05, Freq: 0.28),
        ], Dim: 0.92f, TransparentOver3D: true);

    private static StyleDef CatacombsStyle(string boss, float junction) => new(
        Rgb(7, 9, 8), Rgb(18, 26, 16), Rgb(150, 230, 120), false,
        [
            new LayerDef(boss + "_panorama", PanoramaSpeed: 16, PanoramaFloor: boss + "_panorama_floor",
                PanoramaJunction: junction),
            new LayerDef("thread_pale", Scroll: new Vector2(0, .6f), Add: false),
        ], .52f);

    private static StyleDef WitherPanorama(string boss, float junction, bool floor = true) => new(
        Rgb(7, 9, 8), Rgb(18, 26, 16), Rgb(150, 230, 120), floor,
        [
            new LayerDef($"backgrounds/stage5/{boss}/bg_{boss}.png", PanoramaSpeed: 16,
                PanoramaFloor: floor ? $"backgrounds/stage5/{boss}/fl_{boss}.png" : string.Empty,
                PanoramaJunction: junction),
            new LayerDef("thread_pale", Scroll: new Vector2(0, .6f), Add: false),
        ], .52f);

    private static StyleDef ArenaStyle(string boss, Color background, Color glow, Color ring, float dim) =>
        new(background, glow, ring, false, [new LayerDef($"backgrounds/stage5/{boss}/bg.png", FullImage: true)], dim);

    private const string DefaultStyle = "thread";
    private static readonly StyleDef BlackPlaceholder = new(Colors.Black, Colors.Black, Colors.Black, false, []);

    // ==================================================================
    // 状态
    // ==================================================================

    private BossEntity? _boss;
    private StyleDef _style = Styles[DefaultStyle];
    private int _version = -1;
    private int _timer;
    private double _elapsed;
    private bool _fading;
    private int _fadeOutT;
    private bool _done = true;

    private readonly List<LayerNode> _layerNodes = new();
    private FlashNode? _flash;
    private BurstNode? _burst;
    private GlowNode? _glow;
    private VignetteNode? _vignette;

    public bool UseBlackPlaceholder { get; init; }

    public SpellBackground()
    {
        Name = "SpellBackground";
        // 图案是拉大 / 旋转使用的，线性过滤才不会出像素块
        TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        Visible = false;
        // 由 StageState 按逻辑帧推进（源版 boss.update 里的 spell_bg.update），
        // 暂停时自然停住，结符后还能继续淡出。
        SetProcess(false);
    }

    public void Bind(BossEntity boss)
    {
        _boss = boss;
        _version = -1;
        _timer = 0;
        _fading = false;
        _fadeOutT = 0;
        _done = true;
        Visible = false;
        Modulate = Colors.White;
    }

    // ==================================================================
    // 推进（源版 SpellBackground.update / _overall_alpha）
    // ==================================================================

    public void Advance(double dt)
    {
        if (_boss == null)
            return;

        // 新符卡 = 全新的一层（源版每张符卡都新建一个 SpellBackground）
        if (_boss.SpellBgVersion != _version)
        {
            _version = _boss.SpellBgVersion;
            if (_version > 0)
                BuildFor(_boss);
            else
            {
                _done = true;
                Visible = false;
            }
        }

        if (_done)
            return;

        // 结符 / 击破：开始 36 帧淡出（源版 begin_fade_out 幂等）
        if (_boss.SpellBgFading)
            _fading = true;

        _timer++;
        _elapsed += dt;
        if (_fading)
        {
            _fadeOutT++;
            if (_fadeOutT >= FadeOutFrames)
            {
                _done = true;
                Visible = false;
                return;
            }
        }

        float alpha = OverallAlpha();
        float dim = _style.Dim;
        Modulate = new Color(dim, dim, dim, alpha);
        Visible = alpha > 0.002f;
        if (Visible)
            Animate();
    }

    private float OverallAlpha()
    {
        double k = _fading
            ? Math.Max(0.0, 1.0 - _fadeOutT / (double)FadeOutFrames)
            : Math.Min(1.0, _timer / (double)FadeInFrames);
        return (float)Math.Clamp(k, 0.0, 1.0);
    }

    /// <summary>每帧把「旋转 / 脉动 / 环绕 / 滚动 / 闪光 / 光环」写进各层节点。</summary>
    private void Animate()
    {
        double t = _timer;
        for (int i = 0; i < _layerNodes.Count; i++)
        {
            LayerNode node = _layerNodes[i];

            if (node.Def?.FullImage == true)
                continue;
            if (node is PanoramaLayer panorama)
            {
                panorama.SetTime(_elapsed);
                continue;
            }

            if (node is TiledLayer tiled)
            {
                tiled.SetOffset(t);
                continue;
            }

            // 图案贴图缺失的层会被跳过，所以变换参数必须跟着节点走，不能按下标回查
            LayerDef def = node.Def ?? _style.Layers[0];
            double angleDeg = (t * def.RotSpeed) % 360.0;
            double pulse = 1.0 + def.Pulse * Math.Sin(t * 0.01 * def.Freq * 6.28);
            double scale = def.Scale * pulse;

            Vector2 pos = def.Pos ?? EffectCenter;
            if (def.Orbit is { } orbit)
            {
                double ang = (t * orbit.Speed) * Math.PI / 180.0;
                pos += new Vector2((float)(orbit.Radius * Math.Cos(ang)),
                                   (float)(orbit.Radius * Math.Sin(ang)));
            }

            node.Position = pos;
            // pygame 的 rotozoom 正角度是逆时针，Godot 的 Rotation 在 y 向下坐标里
            // 正角度是顺时针 —— 取负号让两者的转向一致。
            node.Rotation = (float)(-angleDeg * Math.PI / 180.0);
            node.Scale = new Vector2((float)scale, (float)scale);
        }

        // 开符闪光：前 14 帧整幅加一层灰，亮度线性衰减到 0
        if (_flash != null)
        {
            float f = _timer < FlashFrames
                ? 38f * (1f - _timer / (float)FlashFrames)
                : 0f;
            _flash.SetFlash(f / 255f);
        }

        _burst?.SetProgress(t < BurstFrames ? t / BurstFrames : 1.0);
    }

    // ==================================================================
    // 构建一层的节点（源版 __init__ 里把所有静态资源一次性备好）
    // ==================================================================

    private void BuildFor(BossEntity boss)
    {
        string styleKey = boss.SpellBgStyle ?? DetectStyle(boss.CurrentSpell?.Name);
        StyleDef style = UseBlackPlaceholder
            ? BlackPlaceholder
            : Styles.GetValueOrDefault(styleKey, Styles[DefaultStyle]);

        ClearNodes();
        _style = style;
        _timer = 0;
        _elapsed = 0;
        _fading = false;
        _fadeOutT = 0;
        _done = false;

        // 底色画在根节点的 _Draw 里，永远在最底下
        QueueRedraw();

        for (int i = 0; i < style.Layers.Length; i++)
        {
            LayerDef def = style.Layers[i];
            Texture2D? texture = SpellPatterns.Get(def.Pattern);
            if (texture == null)
                continue;

            LayerNode node;
            if (def.FullImage)
            {
                node = new FullImageLayer(texture);
            }
            else if (def.PanoramaSpeed != 0)
            {
                var panorama = new PanoramaLayer();
                panorama.Setup(texture, def.PanoramaSpeed, SpellPatterns.Get(def.PanoramaFloor), def.PanoramaJunction);
                node = panorama;
            }
            else if (def.Scroll is { } scroll)
            {
                var tiled = new TiledLayer();
                tiled.Setup(texture, scroll);
                node = tiled;
            }
            else
            {
                var sprite = new PatternLayer();
                sprite.Setup(texture, def.Add);
                node = sprite;
            }

            node.Def = def;
            AddChild(node);
            _layerNodes.Add(node);
        }

        if (!UseBlackPlaceholder)
        {
            _flash = new FlashNode();
            AddChild(_flash);

            _burst = new BurstNode(style.Ring);
            AddChild(_burst);

            _glow = new GlowNode(style.Glow);
            AddChild(_glow);

            _vignette = new VignetteNode();
            AddChild(_vignette);
        }

        Visible = true;
        Modulate = new Color(1f, 1f, 1f, OverallAlpha());
        Animate();
    }

    private void ClearNodes()
    {
        foreach (LayerNode node in _layerNodes)
        {
            // 立刻从树上摘掉再释放：QueueFree 要到帧末才生效，
            // 否则换符卡的那一帧会同时画出新旧两套图案
            if (node.GetParent() == this)
                RemoveChild(node);
            node.QueueFree();
        }
        _layerNodes.Clear();

        _flash?.QueueFree();
        _burst?.QueueFree();
        _glow?.QueueFree();
        _vignette?.QueueFree();
        _flash = null;
        _burst = null;
        _glow = null;
        _vignette = null;
    }

    public override void _Draw()
    {
        if (_done)
            return;

        // 底色：源版 canvas.fill(base_color)；五面四领主透出下方的实时 3D 场域
        Color baseCol = _style.TransparentOver3D
            ? new Color(_style.Base.R, _style.Base.G, _style.Base.B, 0.24f)
            : _style.Base;
        DrawRect(new Rect2(0f, 0f, AreaWidth, AreaHeight), baseCol);
    }

    /// <summary>源版 `detect_style`：按符卡名挑风格。</summary>
    public static string DetectStyle(string? spellName)
    {
        string n = (spellName ?? string.Empty).ToLowerInvariant();
        if (n.Contains("spool") || n.Contains("罠"))
            return "spool";
        if (n.Contains("tornado") || n.Contains("蛛"))
            return "tornado";
        if (n.Contains("string") || n.Contains("thread") || n.Contains("丝"))
            return "thread";
        if (n.Contains("soul") || n.Contains("dark") || n.Contains("魂"))
            return "soul";
        return DefaultStyle;
    }

    // ==================================================================
    // 子节点：图案层 / 平铺层 / 闪光 / 光环 / 微光 / 暗角
    // ==================================================================

    private abstract partial class LayerNode : Node2D
    {
        /// <summary>该节点对应的层定义（旋转 / 脉动 / 环绕参数）。</summary>
        public LayerDef? Def { get; set; }

        protected LayerNode()
        {
            TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        }
    }

    private sealed partial class FullImageLayer : LayerNode
    {
        public FullImageLayer(Texture2D texture)
        {
            AddChild(new TextureRect
            {
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                Size = new Vector2(AreaWidth, AreaHeight),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
    }

    private sealed partial class PanoramaLayer : LayerNode
    {
        private ShaderMaterial? _panorama;
        private double _speed;

        public void Setup(Texture2D walls, double speed, Texture2D? floor, float junction)
        {
            Shader? shader = GD.Load<Shader>("res://resources/shaders/spell_panorama.gdshader");
            if (shader == null)
                return;

            _speed = speed;
            _panorama = new ShaderMaterial { Shader = shader };
            _panorama.SetShaderParameter("walls", walls);
            _panorama.SetShaderParameter("has_floor", floor != null);
            if (floor != null)
            {
                _panorama.SetShaderParameter("floor_texture", floor);
                _panorama.SetShaderParameter("floor_repeats", walls.GetWidth() / (float)floor.GetWidth());
                _panorama.SetShaderParameter("floor_seam", new Vector2(10f / floor.GetWidth(), 10f / floor.GetHeight()));
            }
            _panorama.SetShaderParameter("junction", junction);
            _panorama.SetShaderParameter("wall_seam", 12f / walls.GetWidth());
            Material = _panorama;
        }

        public void SetTime(double elapsed) =>
            _panorama?.SetShaderParameter("yaw", (float)(elapsed * _speed / 360 % 1));

        public override void _Draw()
        {
            if (_panorama != null)
                DrawRect(new Rect2(0, 0, AreaWidth, AreaHeight), Colors.White);
        }
    }

    /// <summary>旋转 / 脉动 / 环绕的图案层（源版 `_draw_sprite`）。</summary>
    private sealed partial class PatternLayer : LayerNode
    {
        private Texture2D? _texture;

        public void Setup(Texture2D texture, bool additive)
        {
            _texture = texture;
            if (additive)
            {
                Material = new CanvasItemMaterial
                {
                    BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
                };
            }
        }

        public override void _Draw()
        {
            if (_texture == null)
                return;

            Vector2 size = _texture.GetSize();
            DrawTextureRect(_texture,
                new Rect2(-size.X * 0.5f, -size.Y * 0.5f, size.X, size.Y), false);
        }
    }

    /// <summary>平铺滚动的丝线层（源版 `_draw_tiled`）。</summary>
    private sealed partial class TiledLayer : LayerNode
    {
        private Texture2D? _texture;
        private Vector2 _scroll;
        private float _ox;
        private float _oy;

        public void Setup(Texture2D texture, Vector2 scroll)
        {
            _texture = texture;
            _scroll = scroll;
        }

        public void SetOffset(double t)
        {
            if (_texture == null)
                return;

            Vector2 size = _texture.GetSize();
            _ox = Mathf.PosMod((float)(-_scroll.X * t), size.X);
            _oy = Mathf.PosMod((float)(-_scroll.Y * t), size.Y);
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_texture == null)
                return;

            Vector2 size = _texture.GetSize();
            for (float x = _ox - size.X; x < AreaWidth + size.X; x += size.X)
            for (float y = _oy - size.Y; y < AreaHeight + size.Y; y += size.Y)
                DrawTextureRect(_texture, new Rect2(x, y, size.X, size.Y), false);
        }
    }

    /// <summary>开符瞬间的整幅加色闪光（源版 `_flash_layer` + BLEND_RGB_ADD）。</summary>
    private sealed partial class FlashNode : Node2D
    {
        private float _value;

        public FlashNode()
        {
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        }

        public void SetFlash(float value)
        {
            if (Math.Abs(value - _value) < 1e-4f)
                return;
            _value = value;
            Visible = value > 0f;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_value <= 0f)
                return;
            DrawRect(new Rect2(0f, 0f, AreaWidth, AreaHeight),
                     new Color(_value, _value, _value, 1f));
        }
    }

    /// <summary>开符扩散光环（源版 `_draw_burst`）：两圈环，45 帧扩到 340px。</summary>
    private sealed partial class BurstNode : Node2D
    {
        private readonly Color _ringColor;
        private double _progress = 1.0;

        public BurstNode(Color ringColor)
        {
            _ringColor = ringColor;
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
            Position = EffectCenter;
        }

        public void SetProgress(double progress)
        {
            if (Math.Abs(progress - _progress) < 1e-4)
                return;
            _progress = progress;
            Visible = progress < 1.0;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_progress >= 1.0)
                return;

            double ease = 1.0 - Math.Pow(1.0 - _progress, 2.0);   // ease-out
            float r = (float)(24 + BurstRadius * ease);
            float a = (float)(120 * (1.0 - _progress)) / 255f;

            DrawArc(Vector2.Zero, r, 0, Mathf.Tau, 96,
                    new Color(_ringColor.R, _ringColor.G, _ringColor.B, a), 3f, true);
            DrawArc(Vector2.Zero, r + 9f, 0, Mathf.Tau, 96,
                    new Color(_ringColor.R, _ringColor.G, _ringColor.B, a * 0.5f), 1f, true);
        }
    }

    /// <summary>中心径向微光（源版 `_make_glow`，叠加）。</summary>
    private sealed partial class GlowNode : Node2D
    {
        private readonly Texture2D _texture;

        public GlowNode(Color glowColor)
        {
            _texture = SpellPatterns.Glow(glowColor);
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        }

        public override void _Draw()
            => DrawTextureRect(_texture, new Rect2(0f, 0f, AreaWidth, AreaHeight), false);
    }

    /// <summary>四周径向暗角（源版 `_make_vignette`，乘算压暗）。</summary>
    private sealed partial class VignetteNode : Node2D
    {
        private static Texture2D? _cached;

        public VignetteNode()
        {
            _cached ??= SpellPatterns.Vignette();
        }

        public override void _Draw()
        {
            if (_cached != null)
                DrawTextureRect(_cached, new Rect2(0f, 0f, AreaWidth, AreaHeight), false);
        }
    }

    private static Color Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f);
}
