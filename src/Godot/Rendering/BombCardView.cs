using Godot;
using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.UI;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 自机 Bomb（符卡）的画面层 —— 逐项对齐源版 `entities/player_spell.py` 的三张卡：
///
///   · 神剑「Wither Impact」：Hyperion 逐把锁敌（锁定线）→ 瞬移 → 沿路径白爆
///   · 「Salvation」：Terminator 在自机身前升起蓄力 → 向上射出红色 poof 射线 → 淡出
///   · 「Soul Whip」：黑 poof 串成的长鞭一波波甩向敌人（鞭梢白高光 + 鞭身清弹）
///
/// 逻辑全在 `Core/Player/PlayerSpellCards.cs`（逐帧、可回放），这里只按卡片给出的
/// 几何数据贴图：位置是战斗区逻辑坐标，尺寸按 PresentRect.Scale 放大。
///
/// 层序：ZIndex 6 —— 在弹幕（0/2）、消弹特效（5）、自机演出（4）之上，
/// Boss 横幅（50）与 HUD 之下。
/// </summary>
public sealed partial class BombCardView : Control
{
    // 震屏偏移（源版把 offset_x/offset_y 传进 player_spell.draw：横幅与卡片
    // 效果作为一个整体跟着战斗区一起抖）
    private int _shakeX;
    private int _shakeY;
    private float ArenaX => DisplayOptions.BattleOffsetX + _shakeX;
    private float ArenaY => DisplayOptions.BattleOffsetY + _shakeY;

    // 源版素材表（尺寸都是「逻辑像素高度」）
    private const float PortraitHeight = 560f;
    private const float HyperionHeight = 88f;
    private const float TerminatorHeight = 56f;

    // 「Salvation」射线的烟：poof.png 染红后的尺寸档 / 旋转档
    private static readonly int[] SmokeSizes = { 62, 48, 34 };
    private static readonly int[] SmokeAngles = { 0, 34, 68, 112 };
    private const float SmokeStep = 20f;

    // 「Soul Whip」鞭身：poof.png 染成近黑 / 深灰，外加一圈灰描边
    private static readonly int[] WhipSizes = { 44, 36, 28, 22 };
    private static readonly int[] WhipAngles = { 0, 40, 80, 120, 160, 200, 240, 280, 320 };
    private const int WhipRimPad = 3;

    private static readonly Color SalvationTint = new(1f, 52f / 255f, 52f / 255f);
    private static readonly Color WhipCore = new(24f / 255f, 24f / 255f, 28f / 255f);
    private static readonly Color WhipGray = new(72f / 255f, 72f / 255f, 80f / 255f);
    private static readonly Color WhipRim = new(112f / 255f, 112f / 255f, 120f / 255f);

    private readonly GameRoot _root;

    private PlayerSpellCard? _card;
    private string? _portraitPath;

    private Texture2D? _portrait;
    private Texture2D? _hyperion;
    private Texture2D? _terminator;
    private Texture2D? _poof;
    private Texture2D? _flash;
    private GradientTexture2D? _laserGlow;
    private GifClip? _firework;
    private Texture2D[] _explosionFrames = Array.Empty<Texture2D>();

    public BombCardView(GameRoot root)
    {
        _root = root;
        Name = "BombCard";
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 6;
        TextureFilter = TextureFilterEnum.Nearest;   // 像素素材放大要硬边

        _hyperion = AssetLibrary.LoadTexture("sprites/self/Hyperion.png");
        _terminator = AssetLibrary.LoadTexture("sprites/self/Terminator.png");
        _poof = AssetLibrary.LoadTexture("sprites/bullets/poof.png");
        _flash = AssetLibrary.Exists("sprites/particles/mc/flash.png")
            ? AssetLibrary.LoadTexture("sprites/particles/mc/flash.png")
            : null;
        _firework = AssetLibrary.LoadGif("sprites/bullets/firework");
        var list = new List<Texture2D>();
        for (int i = 0; i < 17; i++)
        {
            string path = $"sprites/bullets/explosion_frames/f{i:00}.png";
            if (!AssetLibrary.Exists(path))
                break;
            if (AssetLibrary.LoadTexture(path) is { } tex)
                list.Add(tex);
        }
        _explosionFrames = list.ToArray();
    }

    public override void _Ready() => SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

    /// <summary>换一张卡（放 Bomb 时调用）；传 null 收掉。</summary>
    public void Bind(PlayerSpellCard? card, PlayerCharacterInfo character)
    {
        _card = card;
        string portraitPath = character.GetPortraitPath(_root.Config.BossArt);
        if (_portraitPath != portraitPath)
        {
            _portraitPath = portraitPath;
            _portrait = AssetLibrary.LoadTexture(portraitPath);
        }

        QueueRedraw();
    }

    public void Clear()
    {
        _card = null;
        QueueRedraw();
    }

    /// <summary>震屏偏移（每帧由 StageState 推入；与战斗区整体位移同值）。</summary>
    public void SetShake(int sx, int sy)
    {
        _shakeX = sx;
        _shakeY = sy;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_card != null)
            QueueRedraw();
    }

    // ------------------------------------------------------------------
    // 绘制入口
    // ------------------------------------------------------------------
    public override void _Draw()
    {
        if (_card == null || !_card.Visible)
            return;

        PresentRect rect = _root.Presenter.Rect;
        switch (_card)
        {
            case WitherImpactCard wither:
                DrawWither(wither, rect);
                break;
            case SalvationCard salvation:
                DrawSalvation(salvation, rect);
                break;
            case SoulWhipCard whip:
                DrawSoulWhip(whip, rect);
                break;
            case AbsoluteZeroCard zero:
                DrawAbsoluteZero(zero, rect);
                break;
        }

        DrawBanner(_card, rect);
    }

    // ------------------------------------------------------------------
    // 1) 神剑「Wither Impact」
    // ------------------------------------------------------------------
    private void DrawWither(WitherImpactCard card, PresentRect rect)
    {
        // 爆炸垫在 Hyperion 下面
        foreach (WitherStrike? strike in card.Strikes)
        {
            if (strike is not { Triggered: true })
                continue;
            int age = card.Timer - strike.TriggeredAt;
            if (age >= 0 && age <= card.ExplosionFrames)
                DrawWitherExplosion(card, strike, age, rect);
        }

        if (card.Timer > 0)
            DrawHyperions(card, rect);
    }

    private void DrawHyperions(WitherImpactCard card, PresentRect rect)
    {
        (int activeIndex, int local) = card.CombatProgress();
        int combatEnd = card.StrikeCount * card.StrikeDuration;
        int finalAge = Math.Max(0, card.Timer - combatEnd);

        for (int i = 0; i < card.StrikeCount; i++)
        {
            WitherStrike? strike = i < card.Strikes.Count ? card.Strikes[i] : null;

            // 已经斩出去的：停在落点上，全部斩完之后淡出
            if (strike is { Triggered: true })
            {
                int age = card.Timer - strike.TriggeredAt;
                float alpha = age <= card.ExplosionFrames ? 140f / 255f : 120f / 255f;
                if (finalAge > 0)
                    alpha = Math.Max(0f, 140f - finalAge * 14f) / 255f;
                DrawSprite(_hyperion, strike.TargetX, strike.TargetY, HyperionHeight,
                           (float)(strike.Angle + Math.PI / 2), rect,
                           new Color(1f, 1f, 1f, alpha));
                continue;
            }

            // 正在斩的那一把：先锁定（画瞄准线），锁满就瞬移
            if (i == activeIndex && strike != null)
            {
                if (local < card.AimFrames)
                    DrawAimingWither(card, strike, local, rect);
                else
                    DrawSprite(_hyperion, strike.TargetX, strike.TargetY, HyperionHeight,
                               (float)(strike.Angle + Math.PI / 2), rect, Colors.White);
                continue;
            }

            if (finalAge > 0)
                continue;

            // 还没轮到的：悬在自机身前，剑尖朝上
            (double wx, double wy) = card.FrontPosition(i);
            DrawSprite(_hyperion, wx, wy, HyperionHeight, 0f, rect,
                       new Color(1f, 1f, 1f, 225f / 255f));
        }
    }

    private void DrawAimingWither(WitherImpactCard card, WitherStrike strike, int local,
                                  PresentRect rect)
    {
        DrawSprite(_hyperion, strike.StartX, strike.StartY, HyperionHeight,
                   (float)(strike.Angle + Math.PI / 2), rect, Colors.White);

        double progress = Math.Min(1.0, (local + 1) / (double)card.AimFrames);
        Vector2 from = UiDraw.P(rect, (float)strike.StartX, (float)strike.StartY);
        Vector2 to = UiDraw.P(rect,
            (float)(strike.StartX + (strike.TargetX - strike.StartX) * progress),
            (float)(strike.StartY + (strike.TargetY - strike.StartY) * progress));
        float s = (float)rect.Scale;
        DrawLine(from, to, Colors.White, Math.Max(1f, 2f * s), true);
        DrawLine(from, to, new Color(180f / 255f, 235f / 255f, 1f), Math.Max(1f, 1f * s), true);
    }

    private void DrawWitherExplosion(WitherImpactCard card, WitherStrike strike, int age,
                                     PresentRect rect)
    {
        double dx = strike.TargetX - strike.StartX;
        double dy = strike.TargetY - strike.StartY;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (length <= 0.001)
            return;

        // 起手迅速撑开、末尾淡掉
        double attack = Math.Min(1.0, age / Math.Max(1.0, card.ExplosionFrames * 0.35));
        double fade = Math.Max(0.0, 1.0 - (age - card.ExplosionFrames * 0.62)
                                         / Math.Max(1.0, card.ExplosionFrames * 0.38));
        double intensity = attack * fade;
        if (intensity <= 0.0)
            return;

        double maxRadius = Math.Max(22.0, Math.Min(82.0, 26.0 + length * 0.16));
        double baseRadius = Math.Max(8.0, maxRadius * intensity);
        int steps = Math.Max(6, Math.Min(16, (int)(length / 22.0) + 1));
        float s = (float)rect.Scale;
        float progress = (float)Math.Clamp(age / (double)Math.Max(1, card.ExplosionFrames), 0.0, 1.0);
        float alpha = (float)Math.Clamp(intensity, 0.0, 1.0);

        Texture2D? expTex = _explosionFrames.Length > 0
            ? _explosionFrames[Math.Min(_explosionFrames.Length - 1, (int)(progress * _explosionFrames.Length))]
            : null;

        // 沿瞬移路径爆发 MC 像素爆破云团与白烟（取代串珠白圆）
        for (int k = 0; k <= steps; k++)
        {
            double t = k / (double)steps;
            double edge = Math.Abs(t - 0.5) * 2.0;
            float size = (float)Math.Max(14.0, baseRadius * (0.55 + 0.65 * edge)) * s;
            Vector2 center = UiDraw.P(rect,
                (float)(strike.StartX + dx * t), (float)(strike.StartY + dy * t));
            float rot = ((k * 3 + age) & 3) * (Mathf.Pi * 0.5f);

            if (expTex != null)
                DrawRotatedTexture(expTex, center, size * 1.45f, rot, new Color(1f, 1f, 1f, alpha * 0.92f));
            if (_poof != null)
                DrawRotatedTexture(_poof, center, size * 1.15f, -rot, new Color(0.92f, 0.95f, 1f, alpha * 0.65f));
            if (_flash != null && progress < 0.45f && (k == 0 || k == steps || k == steps / 2))
                DrawRotatedTexture(_flash, center, size * 1.8f, rot, new Color(1f, 0.98f, 0.95f, (1f - progress / 0.45f) * 0.85f));
        }

        // 中轴白芯余烬
        Vector2 a = UiDraw.P(rect, (float)strike.StartX, (float)strike.StartY);
        Vector2 b = UiDraw.P(rect, (float)strike.TargetX, (float)strike.TargetY);
        DrawLine(a, b, new Color(1f, 1f, 1f, alpha * 0.72f), Math.Max(1.5f, (float)(2.4 * intensity) * s), true);
    }

    // ------------------------------------------------------------------
    // 2) 「Salvation」
    // ------------------------------------------------------------------
    private void DrawSalvation(SalvationCard card, PresentRect rect)
    {
        (double x, double y) = card.BeamOrigin();
        double intensity = card.BeamIntensity;
        if (intensity > 0.0)
            DrawSalvationBeam(card, x, y, intensity, rect);

        DrawTerminator(card, x, y, rect);
    }

    private void DrawSalvationBeam(SalvationCard card, double x, double y, double intensity,
                                   PresentRect rect)
    {
        float s = (float)rect.Scale;
        double core = Math.Clamp(intensity, 0.0, 1.0);
        float px = (float)(rect.X + (ArenaX + x) * rect.Scale);
        float py = (float)(rect.Y + (ArenaY + y) * rect.Scale);
        float reach = (float)LaserMotion.Ease(Math.Min(card.Timer / (double)card.ChargeFrames,
            (card.TotalFrames - card.Timer) / (double)card.FadeFrames));
        float top = Mathf.Lerp(py, (float)rect.Y - 24f * s, reach);
        if (py <= top)
            return;

        float half = (float)SalvationCard.BeamHalfWidth;
        float height = py - top;

        float spread = half * 1.5f * s * Mathf.Sqrt(reach);
        DrawTextureRect(_laserGlow ??= LaserView.CreateSkillGlow(),
            new Rect2(px - spread, top, spread * 2, height), false, new Color(1f, 1f, 1f, (float)core));

        // 射线本体：红色 poof 一簇压一簇铺满整条射线（逐帧轮换尺寸 / 旋转 / 抖动）
        if (_poof != null)
        {
            int index = (int)(card.Timer * 0.35);
            float wobbleUnit = s;
            float yy = height;
            int i = 0;
            while (yy > -SmokeSizes[0] * s)
            {
                int slot = (index + i * 3) % (SmokeSizes.Length * SmokeAngles.Length);
                int sizeIdx = slot / SmokeAngles.Length;
                int angleIdx = slot % SmokeAngles.Length;
                double wobble = Math.Sin((card.Timer + i * 9) * 0.18) * 5.0;

                float tileSize = SmokeSizes[sizeIdx] * s;
                var color = new Color(SalvationTint.R, SalvationTint.G, SalvationTint.B,
                                      (float)(240.0 / 255.0 * core));
                DrawRotatedTexture(_poof, new Vector2(px + (float)wobble * wobbleUnit,
                                                      top + yy - tileSize * 0.5f),
                                   tileSize, Mathf.DegToRad(SmokeAngles[angleIdx]), color);
                yy -= SmokeStep * s;
                i++;
            }
        }

        // 中轴白芯 + 枪口
        DrawLine(new Vector2(px, top), new Vector2(px, py),
                 new Color(1f, 210f / 255f, 210f / 255f, (float)core),
                 Math.Max(1f, (float)(4.0 * core) * s), true);
        DrawLine(new Vector2(px, top), new Vector2(px, py),
                 new Color(1f, 1f, 1f, (float)core),
                 Math.Max(1f, (float)(2.0 * core) * s), true);
        DrawCircle(new Vector2(px, py), ((float)(7.0 * core) + 3f) * s,
                   new Color(1f, 90f / 255f, 90f / 255f, (float)core));
        DrawCircle(new Vector2(px, py), ((float)(3.0 * core) + 2f) * s,
                   new Color(1f, 245f / 255f, 245f / 255f, (float)core));
    }

    private void DrawTerminator(SalvationCard card, double x, double y, PresentRect rect)
    {
        if (_terminator == null)
            return;

        double rise = card.TerminatorRise;
        float alpha = (float)Math.Clamp(card.TerminatorAlpha, 0.0, 1.0);
        // 源版 `_load_terminator(..., angle=-55)`：pygame 的 rotate 正角是逆时针，
        // 所以 -55° 等于顺时针 55°，换成 Godot 的顺时针正角就是 +55°。
        DrawSprite(_terminator, x, y + rise, TerminatorHeight, Mathf.DegToRad(55f), rect,
                   new Color(1f, 1f, 1f, alpha));
    }

    // ------------------------------------------------------------------
    // 3) 「Soul Whip」
    // ------------------------------------------------------------------
    private void DrawSoulWhip(SoulWhipCard card, PresentRect rect)
    {
        foreach (SoulWhipLash lash in card.Lashes)
        {
            int age = card.Timer - lash.SpawnFrame;
            if (age < 0 || age >= card.LashFrames)
                continue;

            List<WhipPoint> spine = card.LashSpine(lash, age);
            if (spine.Count < 2)
                continue;

            DrawLashBody(card, spine, rect);
            DrawLashTip(card, spine, age, rect);
        }
    }

    private void DrawLashBody(SoulWhipCard card, List<WhipPoint> spine, PresentRect rect)
    {
        float s = (float)rect.Scale;

        if (_poof == null)
        {
            // 没有 poof 素材时退成一条深色折线（保证还看得见鞭）
            for (int i = 0; i + 1 < spine.Count; i++)
            {
                DrawLine(UiDraw.P(rect, (float)spine[i].X, (float)spine[i].Y),
                         UiDraw.P(rect, (float)spine[i + 1].X, (float)spine[i + 1].Y),
                         WhipCore, Math.Max(1f, 4f * s), true);
            }

            return;
        }

        for (int i = 0; i < spine.Count; i++)
        {
            WhipPoint pt = spine[i];
            int sizeIdx = Math.Min(WhipSizes.Length - 1, (int)(pt.S * WhipSizes.Length));
            // 切线角可能是负的（鞭往另一边绷），取模前先归一到非负
            int angleIdx = ((int)Math.Round(pt.AngleDeg / 40.0) % WhipAngles.Length
                            + WhipAngles.Length) % WhipAngles.Length;
            Color core = (i / 2) % 2 == 0 ? WhipCore : WhipGray;
            float rotation = Mathf.DegToRad(WhipAngles[angleIdx]);

            Vector2 center = UiDraw.P(rect, (float)pt.X, (float)pt.Y);
            float tileSize = WhipSizes[sizeIdx] * s;

            // 先垫一圈灰描边，再叠黑本体（纯黑在深色背景上会糊掉）
            DrawRotatedTexture(_poof, center, tileSize + WhipRimPad * s, rotation, WhipRim);
            DrawRotatedTexture(_poof, center, tileSize, rotation, core);
        }
    }

    private void DrawLashTip(SoulWhipCard card, List<WhipPoint> spine, int age,
                             PresentRect rect)
    {
        double fade = card.LashTipFlash(age);
        if (fade <= 0.0)
            return;

        WhipPoint tip = spine[^1];
        Vector2 center = UiDraw.P(rect, (float)tip.X, (float)tip.Y);
        float s = (float)rect.Scale;

        DrawCircle(center, Math.Max(1f, (float)(7.0 * fade) * s),
                   new Color(150f / 255f, 150f / 255f, 158f / 255f, 1f));
        DrawCircle(center, Math.Max(1f, (float)(4.0 * fade) * s),
                   new Color(216f / 255f, 216f / 255f, 222f / 255f, 1f));
        DrawCircle(center, Math.Max(1f, (float)(2.0 * fade) * s),
                   new Color(250f / 255f, 250f / 255f, 252f / 255f, 1f));
    }

    // ------------------------------------------------------------------
    // 4) 霜焰「Absolute Zero」（全 MC 像素粒子：poof 冰雾 + firework 冰晶 + explosion 霜爆）
    // ------------------------------------------------------------------
    private void DrawAbsoluteZero(AbsoluteZeroCard card, PresentRect rect)
    {
        float s = (float)rect.Scale;
        float cx = ArenaX + (float)card.OriginX;
        float cy = ArenaY + (float)card.OriginY;
        float minX = ArenaX, maxX = ArenaX + DisplayOptions.BattleAreaWidth;
        float minY = ArenaY, maxY = ArenaY + DisplayOptions.BattleAreaHeight;

        // 冻结期：淡冰蓝薄霜 + 自机周身旋转 MC 冰雾团 + 全屏飘雪星芒
        if (card.FreezeActive)
        {
            double freezeT = card.Timer / (double)Math.Max(1, card.FreezeFrames);
            float frostAlpha = (float)(0.12 * Math.Sin(Math.Clamp(freezeT, 0.0, 1.0) * Math.PI));
            UiDraw.FillRect(this, rect, ArenaX, ArenaY, DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight,
                            new Color(144f / 255f, 210f / 255f, 1f, frostAlpha));

            float alpha = (float)Math.Clamp(0.90 * (1.0 - freezeT * 0.25), 0.0, 1.0);
            float r = (float)(34.0 + 18.0 * Math.Sin(freezeT * Math.PI));
            double rot = card.Timer * 0.07;

            // 自机周围 12 簇旋转冰雾 poof + 6 枚冰晶 firework
            for (int i = 0; i < 12; i++)
            {
                double a = rot + i * (Math.Tau / 12.0);
                float px = cx + (float)Math.Cos(a) * r;
                float py = cy + (float)Math.Sin(a) * r;
                if (px < minX || px > maxX || py < minY || py > maxY)
                    continue;
                Vector2 pt = UiDraw.P(rect, px, py);
                if (_poof != null)
                {
                    float sz = (20f + (i % 3) * 6f) * s;
                    Color tint = i % 2 == 0
                        ? new Color(138f / 255f, 215f / 255f, 1f, alpha * 0.72f)
                        : new Color(220f / 255f, 245f / 255f, 1f, alpha * 0.80f);
                    DrawRotatedTexture(_poof, pt, sz, (float)(a + card.Timer * 0.05), tint);
                }
                if (i % 2 == 0 && _firework?.FrameAt((card.Timer + i * 7) * (1000.0 / 60.0)) is { } fw)
                {
                    DrawRotatedTexture(fw, pt, 16f * s, (float)a, new Color(235f / 255f, 250f / 255f, 1f, alpha));
                }
            }

            // 全屏飘落的 MC 霜晶微粒（确定性伪随机，不闪屏）
            for (int i = 0; i < 28; i++)
            {
                int seed = i * 97 + 13;
                float sx = minX + ((seed * 37) % DisplayOptions.BattleAreaWidth);
                float sy = minY + (((seed * 53) + card.Timer * (1 + (i % 3))) % DisplayOptions.BattleAreaHeight);
                Texture2D? fw = _firework?.FrameAt((card.Timer + i * 11) * (1000.0 / 60.0));
                if (fw != null)
                {
                    float fsz = (10f + (i % 3) * 4f) * s;
                    DrawRotatedTexture(fw, UiDraw.P(rect, sx, sy), fsz, (float)(card.Timer * 0.04 + i),
                        new Color(195f / 255f, 238f / 255f, 1f, alpha * 0.62f));
                }
            }
        }

        // 霜焰冲击波：密排 MC 冰雾 poof + 冰晶 firework + 霜爆 explosion 环形向外扩散
        foreach (FrostWave wave in card.Waves)
        {
            int age = card.Timer - wave.SpawnFrame;
            if (age < 0 || age > card.WaveDuration)
                continue;

            double t = age / (double)Math.Max(1, card.WaveDuration);
            float alpha = (float)Math.Clamp(Math.Pow(1.0 - t, 0.75), 0.0, 1.0);
            float r = (float)wave.CurrentRadius;
            if (r <= 4f)
                continue;

            int count = Math.Clamp((int)(r * Math.Tau / 24.0), 16, 72);
            double spin = wave.SpawnFrame * 0.13 + age * 0.018;
            Texture2D? expTex = _explosionFrames.Length > 0
                ? _explosionFrames[Math.Min(_explosionFrames.Length - 1, (int)(t * _explosionFrames.Length))]
                : null;

            for (int i = 0; i < count; i++)
            {
                double a = spin + i * (Math.Tau / count);
                float wobble = MathF.Sin((float)(i * 2.3 + age * 0.25)) * 7f;
                float px = cx + (float)Math.Cos(a) * (r + wobble);
                float py = cy + (float)Math.Sin(a) * (r + wobble);
                if (px < minX - 18f || px > maxX + 18f || py < minY - 18f || py > maxY + 18f)
                    continue;

                Vector2 pt = UiDraw.P(rect, Math.Clamp(px, minX, maxX), Math.Clamp(py, minY, maxY));

                // 主环：蓝白交错的 MC poof 霜焰云团
                if (_poof != null)
                {
                    float sz = (34f - 10f * (float)t + (i % 3) * 6f) * s;
                    Color outerIce = new(108f / 255f, 198f / 255f, 1f, alpha * 0.82f);
                    Color innerFrost = new(226f / 255f, 246f / 255f, 1f, alpha * 0.88f);
                    DrawRotatedTexture(_poof, pt, sz, (float)(a + (i % 4) * 0.7), outerIce);
                    if (i % 2 == 0)
                        DrawRotatedTexture(_poof, pt, sz * 0.62f, (float)(-a), innerFrost);
                }

                // 节点点缀：冰晶 firework 与霜爆帧
                if (i % 3 == 0 && _firework?.FrameAt((age + i * 5) * (1000.0 / 60.0)) is { } fw)
                {
                    DrawRotatedTexture(fw, pt, (18f + 6f * alpha) * s, (float)a,
                        new Color(240f / 255f, 252f / 255f, 1f, alpha));
                }
                else if (i % 5 == 0 && expTex != null)
                {
                    DrawRotatedTexture(expTex, pt, (26f + 12f * (float)t) * s, (float)a,
                        new Color(165f / 255f, 232f / 255f, 1f, alpha * 0.72f));
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // 横幅（四张卡共用：立绘居中 + 名牌，源版 `_draw_spell_banner`）
    // ------------------------------------------------------------------
    private void DrawBanner(PlayerSpellCard card, PresentRect rect)
    {
        if (card.Timer <= 0 || card.Timer > card.BannerFrames || card.BannerFrames <= 0)
            return;

        double t = card.Timer / (double)card.BannerFrames;
        double fadeIn = 8.0 / card.BannerFrames;
        double fadeOut = 10.0 / card.BannerFrames;
        float alpha;
        if (t < fadeIn)
            alpha = (float)(t / fadeIn);
        else if (t > 1.0 - fadeOut)
            alpha = (float)((1.0 - t) / fadeOut);
        else
            alpha = 1f;
        alpha = Mathf.Clamp(alpha, 0f, 1f);

        float cx = DisplayOptions.BattleAreaWidth / 2f;
        float cy = DisplayOptions.BattleAreaHeight / 2f + (float)(t * 24.0);

        if (_portrait != null)
        {
            // 源版 `_load_image(PORTRAIT_HEIGHT, max_width=BATTLE_AREA_WIDTH - 80)`：
            // 立绘太高 560，但宽不能超过 496 —— 超了就按宽度收，高度相应缩小
            float s = (float)rect.Scale;
            float h = PortraitHeight;
            float w = h * _portrait.GetWidth() / Math.Max(1, _portrait.GetHeight());
            const float maxWidth = DisplayOptions.BattleAreaWidth - 80f;
            if (w > maxWidth)
            {
                w = maxWidth;
                h = w * _portrait.GetHeight() / Math.Max(1, _portrait.GetWidth());
            }

            var dest = new Rect2(rect.X + (ArenaX + cx) * s - w * s / 2f,
                                 rect.Y + (ArenaY + cy) * s - h * s / 2f,
                                 w * s, h * s);
            DrawTextureRect(_portrait, dest, false, new Color(1f, 1f, 1f, alpha));
        }

        // 符卡名名牌：深色底 62% + 白边 2px + 白字，中心在立绘中心下方 165
        string name = card.Name;
        float textW = UiDraw.Measure(name, 36, (float)rect.Scale);
        float boxW = textW + 48f;
        const float boxH = 52f;
        float boxX = cx - boxW / 2f;
        float boxY = cy + 165f - boxH / 2f;

        UiDraw.FillRect(this, rect, boxX, boxY, boxW, boxH,
                        new Color(10f / 255f, 14f / 255f, 26f / 255f, 0.62f * alpha));
        UiDraw.OutlineRect(this, rect, boxX, boxY, boxW, boxH,
                           new Color(1f, 1f, 1f, 0.85f * alpha), 2f);
        UiDraw.Text(this, rect, name, boxX + 24f, boxY + (boxH - 36f) / 2f, 36,
                    new Color(1f, 1f, 1f, alpha));
    }

    // ------------------------------------------------------------------
    // 贴图小工具
    // ------------------------------------------------------------------

    /// <summary>按「逻辑坐标 + 逻辑高度」画一张可旋转的贴图（中心对齐）。</summary>
    private void DrawSprite(Texture2D? tex, double x, double y, float height,
                            float rotation, PresentRect rect, Color modulate)
    {
        if (tex == null)
            return;

        float s = (float)rect.Scale;
        float h = height * s;
        float w = h * tex.GetWidth() / Math.Max(1, tex.GetHeight());
        Vector2 center = UiDraw.P(rect, (float)(ArenaX + x), (float)(ArenaY + y));

        DrawSetTransform(center, rotation, Vector2.One);
        DrawTextureRect(tex, new Rect2(-w / 2f, -h / 2f, w, h), false, modulate);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>以 center 为中心、边长 size 的正方形贴图，按 rotation 旋转。</summary>
    private void DrawRotatedTexture(Texture2D tex, Vector2 center, float size, float rotation,
                                    Color modulate)
    {
        DrawSetTransform(center, rotation, Vector2.One);
        DrawTextureRect(tex, new Rect2(-size / 2f, -size / 2f, size, size), false, modulate);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
