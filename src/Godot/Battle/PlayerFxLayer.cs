using Godot;
using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.UI;

namespace TouhouTransfered.Game.Battle;

/// <summary>
/// 自机一侧的演出层（画在战斗区之上、HUD 之下）：Bomb 立绘横幅、白闪、扩散环、
/// 背景染色，以及中弹后的**决死 Bomb 结界**。
///
/// 对齐源版：
///   - `ui/menu.py::_draw_death_window`：红色收缩结界（半径 58→12，三层圆）
///   - `entities/player_spell.py`：立绘 + 符卡名横幅 30 帧（PORTRAIT_HEIGHT=560，
///     这里按战斗区高度收到 440，避免盖住自机与弹幕）
///   - 每张 Bomb 的实际效果（Hyperion 三连斩 / Salvation 射线 / Soul Whip）尚未移植，
///     这里只做「横幅 + 白闪 + 环 + 染色」这套通用演出（见 docs/12 的 F-01）
/// </summary>
public sealed partial class PlayerFxLayer : Control
{
    private const float ArenaX = DisplayOptions.BattleOffsetX;
    private const float ArenaY = DisplayOptions.BattleOffsetY;
    private const float ArenaW = DisplayOptions.BattleAreaWidth;
    private const float ArenaH = DisplayOptions.BattleAreaHeight;

    private readonly GameRoot _root;

    // --- Bomb 反馈（源版 _update_battle_shake 的五条包络，逐帧由 StageState 推入） ---
    private double _flashAlpha;      // 框内泛光（贴边最亮、往内二次渐隐）
    private double _darkenAlpha;     // 蓄力压暗（同一张泛光贴图换近黑颜色）
    private double _burstAlpha;      // 发射爆亮（加法混合）
    private double _veilAlpha;       // 整幅黑幕
    private Color _tintColor = new(0.4f, 0.7f, 1f);

    private AdditiveRect? _burstLayer;

    /// <summary>框内泛光 / 压暗贴图缓存：形状固定，亮度交给 alpha 调制。</summary>
    private static readonly Dictionary<(int W, int H, int Reach, int R, int G, int B), ImageTexture?>
        RimCache = new();

    /// <summary>
    /// 决死窗口剩余帧数 / 窗口总帧数（源版 `death_window` 与 DEATHBOMB_WINDOW_FRAMES）。
    /// 用**逻辑帧**计数而不是真实时间：源版的结界半径就是按剩余窗口帧数算的
    /// （`_draw_death_window` 里 t = 1 - death_window/24），走真实时间会在
    /// 暂停 / 变速 / 掉帧时和窗口脱节。
    /// </summary>
    private int _barrierFrames;
    private int _barrierTotal = 1;
    private Vector2 _barrierPos;

    private const int DebugHitDuration = 15;
    private Vector2 _debugHitPos;
    internal int DebugHitFrames { get; private set; }

    // --- 收点线与 Power 提示（纯逻辑帧驱动） ---
    private int _pocLineFrames;
    private int _pocLineTotal = 180;
    private int _powerBannerFrames;
    private int _powerBannerTotal = 90;
    private string _powerBannerText = string.Empty;
    private bool _powerBannerFull;
    private int _powerCalloutFrames;
    private int _powerCalloutTotal = 48;
    private string _powerCalloutText = string.Empty;
    private Vector2 _powerCalloutPos;
    private bool _powerCalloutPositive;

    public PlayerFxLayer(GameRoot root, PlayerCharacterInfo character)
    {
        _root = root;
        Name = "PlayerFx";
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 7;
        // 框内泛光贴图按逻辑分辨率烤、随渲染倍率放大 —— 必须线性采样，
        // 否则 2x/3x 下泛光边缘会出硬台阶（源版 blit_gpu_fg 是 GPU 线性采样）
        TextureFilter = TextureFilterEnum.Linear;   // 弹幕（0/2）、自机演出（4）、符卡效果（6）之上，Boss 横幅（50）之下
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        // 发射爆亮要加法混合，单独一个子层挂 CanvasItemMaterial（Add）
        _burstLayer = new AdditiveRect(this)
        {
            Name = "BombBurst",
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_burstLayer);
    }

    public override void _Process(double delta)
    {
        // 结界完全由逻辑帧驱动（见 SetBarrierFrames），这里不做时间推进
    }

    // --- 外部入口 ---

    /// <summary>
    /// Bomb 反馈包络（源版 _update_battle_shake）：StageState 每帧推进 BombFeedback
    /// 后把五条包络折算好的 alpha 推进来。alpha 都是 0~1（源版 0~255 除以 255）。
    /// </summary>
    public void SyncBomb(double flash, double darken, double burst, double veil,
                         double tintAlpha, (byte R, byte G, byte B) tintColor)
    {
        _flashAlpha = flash;
        _darkenAlpha = darken;
        _burstAlpha = burst;
        _veilAlpha = veil;
        _tintColor = new Color(tintColor.R / 255f, tintColor.G / 255f, tintColor.B / 255f);
        _tintColor.A = Mathf.Clamp((float)tintAlpha, 0f, 1f);

        if (_burstLayer != null)
        {
            (byte br, byte bg, byte bb) = BombFeedback.BurstColor;
            Color c = new(br / 255f, bg / 255f, bb / 255f,
                          Mathf.Clamp((float)(BombFeedback.BurstPeak / 255.0 * burst), 0f, 1f));
            _burstLayer.Color = c;
            _burstLayer.QueueRedraw();
        }

        QueueRedraw();
    }

    internal void PlayDebugHit(double x, double y)
    {
        // 持续压弹时先播完当前一圈，避免每帧重置。
        if (DebugHitFrames > 0)
            return;

        _debugHitPos = new Vector2((float)x, (float)y);
        DebugHitFrames = DebugHitDuration;
        QueueRedraw();
    }

    internal void TickDebugHit()
    {
        if (DebugHitFrames <= 0)
            return;

        DebugHitFrames--;
        QueueRedraw();
    }

    /// <summary>中弹：红色收缩结界（源版 _on_player_hit 只有 sfx + 结界，没有白闪）。</summary>
    public void PlayHit(double x, double y, int totalFrames)
    {
        _barrierTotal = Math.Max(1, totalFrames);
        _barrierFrames = _barrierTotal;
        _barrierPos = new Vector2((float)x, (float)y);
        QueueRedraw();
    }

    /// <summary>每逻辑帧同步一次剩余窗口帧数（半径按它收缩）。</summary>
    public void SetBarrierFrames(int framesLeft)
    {
        _barrierFrames = Math.Max(0, framesLeft);
        QueueRedraw();
    }

    /// <summary>决死成功或死亡结算时收掉结界。</summary>
    public void ClearBarrier()
    {
        _barrierFrames = 0;
        QueueRedraw();
    }

    public void Clear()
    {
        SyncBomb(0, 0, 0, 0, 0, (0, 0, 0));
        _barrierFrames = 0;
        DebugHitFrames = 0;
        _pocLineFrames = 0;
        _powerBannerFrames = 0;
        _powerCalloutFrames = 0;
        QueueRedraw();
    }

    internal void ShowPocLine(int frames = 180)
    {
        _pocLineTotal = Math.Max(1, frames);
        _pocLineFrames = _pocLineTotal;
        QueueRedraw();
    }

    internal void ShowPowerBanner(string text, bool isFullPower)
    {
        _powerBannerText = text;
        _powerBannerFull = isFullPower;
        _powerBannerTotal = 90;
        _powerBannerFrames = _powerBannerTotal;
        QueueRedraw();
    }

    internal void ShowPowerCallout(string text, double x, double y, bool positive)
    {
        _powerCalloutText = text;
        _powerCalloutPos = new Vector2((float)x, (float)y);
        _powerCalloutPositive = positive;
        _powerCalloutTotal = 48;
        _powerCalloutFrames = _powerCalloutTotal;
        QueueRedraw();
    }

    internal void TickPowerFx()
    {
        bool dirty = false;
        if (_pocLineFrames > 0)
        {
            _pocLineFrames--;
            dirty = true;
        }
        if (_powerBannerFrames > 0)
        {
            _powerBannerFrames--;
            dirty = true;
        }
        if (_powerCalloutFrames > 0)
        {
            _powerCalloutFrames--;
            dirty = true;
        }
        if (dirty)
            QueueRedraw();
    }

    // --- 绘制 ---

    public override void _Draw()
    {
        PresentRect rect = _root.Presenter.Rect;

        DrawBombLayers(rect);
        DrawPocLine(rect);
        DrawPowerBanner(rect);
        DrawPowerCallout(rect);
        DrawBarrier(rect);
        DrawDebugHit(rect);
    }

    private void DrawPocLine(PresentRect rect)
    {
        if (_pocLineFrames <= 0)
            return;

        int elapsed = _pocLineTotal - _pocLineFrames;
        float alpha = elapsed < 15
            ? elapsed / 15f
            : (_pocLineFrames < 40 ? _pocLineFrames / 40f : 1f);
        alpha = Mathf.Clamp(alpha, 0f, 1f) * 0.85f;

        float lineY = ArenaY + ArenaH * 0.25f;
        float s = (float)rect.Scale;
        Color gold = new(1f, 0.88f, 0.42f, alpha);
        const float dash = 12f;
        const float gap = 8f;
        for (float x = ArenaX + 6f; x < ArenaX + ArenaW - 6f; x += dash + gap)
        {
            float endX = Math.Min(x + dash, ArenaX + ArenaW - 6f);
            DrawLine(UiDraw.P(rect, x, lineY), UiDraw.P(rect, endX, lineY), gold, Math.Max(1f, 1.5f * s));
        }

        UiDraw.TextCentered(this, rect, "ITEM GET BORDER LINE",
            ArenaX + ArenaW * 0.5f, lineY - 18f, 13, new Color(1f, 0.93f, 0.62f), alpha);
    }

    private void DrawPowerBanner(PresentRect rect)
    {
        if (_powerBannerFrames <= 0)
            return;

        int elapsed = _powerBannerTotal - _powerBannerFrames;
        float alpha = elapsed < 10
            ? elapsed / 10f
            : (_powerBannerFrames < 24 ? _powerBannerFrames / 24f : 1f);
        alpha = Mathf.Clamp(alpha, 0f, 1f);

        float cx = ArenaX + ArenaW * 0.5f;
        float cy = ArenaY + 148f;
        float w = 260f;
        float h = 36f;
        Color accent = _powerBannerFull
            ? new Color(1f, 0.86f, 0.30f)
            : new Color(0.55f, 0.86f, 1f);

        UiDraw.FillRect(this, rect, cx - w * 0.5f, cy - h * 0.5f, w, h,
            new Color(0.06f, 0.05f, 0.03f, 0.52f * alpha));
        UiDraw.FillRect(this, rect, cx - w * 0.5f, cy - h * 0.5f, w, 2f,
            new Color(accent.R, accent.G, accent.B, 0.90f * alpha));
        UiDraw.FillRect(this, rect, cx - w * 0.5f, cy + h * 0.5f - 2f, w, 2f,
            new Color(accent.R, accent.G, accent.B, 0.90f * alpha));
        UiDraw.TextCentered(this, rect, _powerBannerText, cx, cy - 11f, 20, accent, alpha);
    }

    private void DrawPowerCallout(PresentRect rect)
    {
        if (_powerCalloutFrames <= 0)
            return;

        float t = 1f - _powerCalloutFrames / (float)_powerCalloutTotal;
        float alpha = _powerCalloutFrames < 18 ? _powerCalloutFrames / 18f : 1f;
        float x = ArenaX + _powerCalloutPos.X;
        float y = ArenaY + _powerCalloutPos.Y - t * 22f;
        Color color = _powerCalloutPositive
            ? new Color(1f, 0.90f, 0.35f)
            : new Color(1f, 0.48f, 0.48f);

        UiDraw.TextCentered(this, rect, _powerCalloutText, x, y, 13, color, alpha);
    }

    private void DrawDebugHit(PresentRect rect)
    {
        if (DebugHitFrames <= 0)
            return;

        Vector2 center = UiDraw.P(rect, ArenaX + _debugHitPos.X, ArenaY + _debugHitPos.Y);
        float scale = (float)rect.Scale;
        float fade = DebugHitFrames / (float)DebugHitDuration;
        float radius = (44f - 33f * fade * fade) * scale;
        Color red = new(1f, 0.12f, 0.18f, fade);
        Color white = new(1f, 0.96f, 0.88f, fade);
        DrawArc(center, radius, 0, Mathf.Tau, 64, red, 5f * scale, true);
        DrawArc(center, radius, 0, Mathf.Tau, 64, white, 1.5f * scale, true);
        for (int i = 0; i < 8; i++)
        {
            Vector2 dir = Vector2.FromAngle(i * Mathf.Tau / 8);
            Vector2 start = center + dir * (radius + 4f * scale);
            DrawLine(start, start + dir * (10f * fade * scale), white, 2f * scale, true);
        }
    }

    private void DrawBombLayers(PresentRect rect)
    {
        // Bomb 的四层遮罩，与源版 draw 里的顺序一致：黑幕 → 爆亮 → 压暗 → 泛光。
        // 都只盖战斗区，HUD / 边框 / 右侧面板不动。
        if (_veilAlpha > 0)
            UiDraw.FillRect(this, rect, ArenaX, ArenaY, ArenaW, ArenaH,
                            new Color(0f, 0f, 0f, (float)_veilAlpha));
        if (_burstAlpha > 0 && _burstLayer != null)
            _burstLayer.QueueRedraw();   // 爆亮由加法混合的子层画（见 _Ready）
        if (_darkenAlpha > 0)
            DrawRim(rect, BombFeedback.DarkenColor, (float)_darkenAlpha);
        if (_flashAlpha > 0)
            DrawRim(rect, BombFeedback.FlashColor, (float)_flashAlpha);
    }

    /// <summary>
    /// 战斗区「框内贴着边框的那一圈」贴图（源版 bomb_flash_rim）：紧贴边框最亮、
    /// 往内按 (1 − dist/reach)² 渐隐，离四条边都超过 reach 的中央透明。
    /// 两轴取大 —— 贴任意一条边都亮，角上更亮。形状固定按颜色缓存一张。
    /// </summary>
    private static ImageTexture RimTexture(int reach, (byte R, byte G, byte B) color)
    {
        var key = (DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight,
                   reach, color.R, color.G, color.B);
        if (RimCache.TryGetValue(key, out ImageTexture? cached))
            return cached!;

        int w = DisplayOptions.BattleAreaWidth, h = DisplayOptions.BattleAreaHeight;
        var image = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        Span<float> ax = stackalloc float[w];   // 到左右边框的距离 → 亮度
        for (int x = 0; x < w; x++)
        {
            float d = Math.Min(x, w - 1 - x);
            ax[x] = d >= reach ? 0f : MathF.Pow(1f - d / reach, 2f);
        }

        for (int y = 0; y < h; y++)
        {
            float dy = Math.Min(y, h - 1 - y);
            float ay = dy >= reach ? 0f : MathF.Pow(1f - dy / reach, 2f);
            for (int x = 0; x < w; x++)
            {
                float v = MathF.Max(ax[x], ay);   // 两轴取大
                image.SetPixel(x, y,
                    new Color(color.R / 255f, color.G / 255f, color.B / 255f, v));
            }
        }

        ImageTexture texture = ImageTexture.CreateFromImage(image);
        RimCache[key] = texture;
        return texture;
    }

    private void DrawRim(PresentRect rect, (byte R, byte G, byte B) color, float alpha)
    {
        ImageTexture rim = RimTexture(BombFeedback.FlashReach, color);
        DrawTextureRect(rim,
            UiDraw.Rect(rect, ArenaX, ArenaY, ArenaW, ArenaH),
            false, new Color(1f, 1f, 1f, alpha));
    }

    /// <summary>决死 Bomb 结界（源版 _draw_death_window）。</summary>
    private void DrawBarrier(PresentRect rect)
    {
        if (_barrierFrames <= 0)
            return;

        // 源版：t = 1 - death_window / 24；radius = max(12, 58*(1-t) + 12)
        double t = 1.0 - _barrierFrames / (double)_barrierTotal;
        double radius = Math.Max(12.0, 58.0 * (1.0 - t) + 12.0);
        Vector2 center = UiDraw.P(rect, ArenaX + _barrierPos.X, ArenaY + _barrierPos.Y);

        // 本层是窗口坐标（不是战斗区 SubViewport 内的逻辑坐标），半径和线宽都要
        // 乘呈现倍率。之前只换算圆心、没换算半径，3x 下红圈只有应有的 1/3 大。
        float s = (float)rect.Scale;
        float r = (float)radius * s;

        DrawCircle(center, r, new Color(1f, 48f / 255f, 48f / 255f, 48f / 255f));
        DrawArc(center, r, 0, Mathf.Tau, 96,
                new Color(1f, 64f / 255f, 64f / 255f, 235f / 255f),
                Mathf.Max(1f, 3f * s), true);
        DrawArc(center, (float)Math.Max(6.0, radius - 7.0) * s, 0, Mathf.Tau, 96,
                new Color(1f, 150f / 255f, 150f / 255f, 170f / 255f),
                Mathf.Max(1f, s), true);
    }

    /// <summary>加法混合矩形（源版 blit_gpu_fg(..., add=True)）：发射那一帧整幅亮一下。</summary>
    private sealed partial class AdditiveRect : Control
    {
        private readonly PlayerFxLayer _owner;
        public Color Color = Colors.Transparent;

        public AdditiveRect(PlayerFxLayer owner)
        {
            _owner = owner;
            Material = new CanvasItemMaterial
            {
                BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
            };
        }

        public override void _Draw()
        {
            if (Color.A <= 0f)
                return;
            // 只盖战斗区（与源版 battle_rect 一致），按呈现倍数换算到窗口坐标
            DrawRect(UiDraw.Rect(_owner._root.Presenter.Rect, ArenaX, ArenaY, ArenaW, ArenaH),
                     Color);
        }
    }
}
