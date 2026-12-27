using Godot;
using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Dialogue;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Game.Rendering;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 对话层（东方原版新作风格）：
///   • 双人立绘突破战斗区边界，按完整逻辑画面（960×720）裁剪：左侧自机探出左边框，
///     右侧 Boss 越出右边界叠在右侧 HUD 之上，构图放大至大半身；
///   • 说话者全亮靠前微弹、非说话者压暗后退，同侧多角色平滑出入场；
///   • 底部朝向说话者的悬浮圆角暗玻璃气泡框 + 独立名牌标签 + 逐字显现 + 右侧渐变 Boss 头衔卡。
///   • 推进：Z/Enter/Space/K/左键（未显完先补全整行，显完后翻页），Esc 跳过全部。
/// </summary>
public sealed partial class DialogueOverlay : Control
{
    public const int BoxHeight = 112;

    // --- 立绘布局与动效常量 ---
    private const float PortraitTargetHeight = 760f;
    private const float PortraitMaxWidth = 510f;
    private const float PortraitTopMargin = 62f;
    private const float LeftActiveCenterX = 148f;
    private const float LeftInactiveCenterX = 96f;
    private const float RightActiveCenterX = 595f;
    private const float RightInactiveCenterX = 650f;
    private const float OffscreenSlide = 95f;
    private const float InactiveBrightness = 0.46f;
    private const float InactiveAlpha = 0.94f;
    private const float InactiveOffsetY = 22f;
    private const float ActiveScaleBoost = 1.02f;
    private const float InactiveScaleBoost = 0.96f;
    private const double PortraitStateRate = 12.0;
    private const float BounceDuration = 0.14f;
    private const float BounceAmplitude = 5f;

    // --- 对话框与文字常量 ---
    private const float BoxWidth = 540f;
    private const float LeftBoxX = 84f;
    private const float RightBoxX = 138f;
    private const float CenterBoxX = 111f;
    private const float BoxBottomY = 686f;
    private const float BoxPadX = 22f;
    private const float BoxPadTop = 24f;
    private const float BoxPadBottom = 34f;
    private const float BoxMinHeight = 92f;
    private const double BoxSlideRate = 14.0;

    private const int BodyFont = 18;
    private const float BodyLineHeight = 28f;
    private const int NameFont = 19;
    private const int HintFont = 12;
    private const int BossTitleFont = 14;
    private const int BossNameFont = 24;

    private const float CharsPerSecond = 55f;
    private const int InputBufferFrames = 8;
    private const int RevealSkipBufferFrames = 4;

    private static readonly Color BoxFill = new(10f / 255f, 13f / 255f, 26f / 255f, 0.90f);
    private static readonly Color NameFill = new(14f / 255f, 18f / 255f, 36f / 255f, 0.96f);
    private static readonly Color NeutralAccent = new(176f / 255f, 188f / 255f, 218f / 255f);
    private static readonly Color HintColor = new(0.72f, 0.78f, 0.90f, 0.68f);

    private static readonly HashSet<string> RightFacingLatestBosses = new(StringComparer.Ordinal)
    {
        "Barry",
        "Goldor",
        "Kaeman",
        "Maxor",
        "Necron",
        "Sadan",
        "Scarf",
        "Storm",
        "The Watcher",
        "Thorn",
    };

    private static readonly Dictionary<string, Color> BossColors = new(StringComparer.Ordinal)
    {
        ["Arachne"] = new(0.95f, 0.27f, 0.36f),
        ["End Stone Protector"] = new(0.86f, 0.72f, 0.42f),
        ["Ender Dragon"] = new(0.72f, 0.40f, 1.00f),
        ["The Watcher"] = new(0.26f, 0.88f, 0.72f),
        ["Bonzo"] = new(1.00f, 0.56f, 0.30f),
        ["Scarf"] = new(0.44f, 0.62f, 1.00f),
        ["Sadan"] = new(0.94f, 0.38f, 0.32f),
        ["The Professor"] = new(0.48f, 0.84f, 0.76f),
        ["Thorn"] = new(0.42f, 0.86f, 0.48f),
        ["Livid"] = new(0.82f, 0.42f, 0.96f),
        ["Maxor"] = new(1.00f, 0.48f, 0.20f),
        ["Storm"] = new(0.32f, 0.76f, 1.00f),
        ["Goldor"] = new(0.98f, 0.78f, 0.28f),
        ["Necron"] = new(0.96f, 0.30f, 0.58f),
        ["Kaeman"] = new(0.68f, 0.46f, 1.00f),
        ["Wizardman"] = new(0.40f, 0.68f, 1.00f),
        ["Barry"] = new(0.96f, 0.76f, 0.34f),
    };

    private readonly GameRoot _root;
    private readonly DialogueScript _script;
    private readonly PortraitLayer _portraits;
    private readonly BoxLayer _boxLayer;
    private readonly Control _portraitClip;
    private readonly List<string> _wrapped = new();
    private readonly Dictionary<string, PortraitAnimState> _states = new();

    private readonly StyleBoxFlat _boxStyle = new();
    private readonly StyleBoxFlat _nameStyle = new();

    private int _index;
    private int _waitFrames = InputBufferFrames;
    private int _wrapIndex = -1;
    private float _wrapWidth = -1f;
    private float _wrapScale = -1f;
    private int _autoTimer;
    private readonly bool _autoAdvance;

    private float _elapsed;
    private float _lineElapsed;
    private float _bounceTimer;
    private float _boxX;

    public bool Finished { get; private set; }
    public DialogueScript Script => _script;

    public DialogueOverlay(GameRoot root, DialogueScript script, int startIndex = 0,
                           bool autoAdvance = false)
    {
        _root = root;
        _script = script;
        _autoAdvance = autoAdvance;
        _index = Math.Clamp(startIndex, 0, Math.Max(0, script.Lines.Count - 1));
        Name = "DialogueOverlay";
        MouseFilter = MouseFilterEnum.Ignore;

        _portraitClip = new Control
        {
            Name = "PortraitClip",
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(_portraitClip);

        _portraits = new PortraitLayer(root, script, this);
        _portraitClip.AddChild(_portraits);

        // 对话框独立一层盖在立绘之上
        _boxLayer = new BoxLayer(this);
        AddChild(_boxLayer);

        foreach (string name in script.Portraits.Keys)
        {
            string side = SideOf(name);
            float startX = side == "left"
                ? LeftInactiveCenterX - OffscreenSlide
                : RightInactiveCenterX + OffscreenSlide;
            _states[name] = new PortraitAnimState
            {
                Alpha = 0f,
                Brightness = InactiveBrightness,
                CenterX = startX,
                OffsetY = InactiveOffsetY,
                ScaleBoost = InactiveScaleBoost,
            };
        }

        _boxX = script.Lines.Count > 0 ? TargetBoxX(script.Lines[_index].Speaker) : CenterBoxX;
        _bounceTimer = BounceDuration;
    }

    public override void _Ready() => SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

    // --- 推进 ---

    /// <summary>每个逻辑帧调用一次（对话期间关卡逻辑是冻结的）。</summary>
    public void Tick(double dt)
    {
        if (Finished)
            return;

        float fdt = (float)dt;
        _elapsed += fdt;
        _lineElapsed += fdt;
        if (_bounceTimer > 0f)
            _bounceTimer = Math.Max(0f, _bounceTimer - fdt);

        UpdatePortraitStates(dt);
        UpdateBoxPosition(dt);
        SyncClip();

        if (_waitFrames > 0)
        {
            _waitFrames--;
            return;
        }

        InputService input = _root.Input;
        _autoTimer++;
        bool autoAdvance = _autoAdvance && _autoTimer % 45 == 0;
        bool manualAdvance = input.IsJustPressed(Key.Z) || input.IsJustPressed(Key.Enter) ||
                             input.IsJustPressed(Key.Space) || input.IsJustPressed(Key.K) ||
                             input.MouseClicked();
        bool skipAll = input.IsJustPressed(Key.Escape);

        if (skipAll)
        {
            _index = _script.Lines.Count;
            Finished = true;
            return;
        }

        if (manualAdvance && !IsCurrentLineRevealed())
        {
            _lineElapsed = 999f;
            _waitFrames = RevealSkipBufferFrames;
            return;
        }

        if (autoAdvance || manualAdvance)
        {
            _index++;
            if (_index >= _script.Lines.Count)
            {
                Finished = true;
                return;
            }

            _lineElapsed = 0f;
            _bounceTimer = BounceDuration;
            _waitFrames = InputBufferFrames;
        }
    }

    private bool IsCurrentLineRevealed()
    {
        if (_script.Lines.Count == 0)
            return true;
        DialogueLine line = _script.Lines[Math.Min(_index, _script.Lines.Count - 1)];
        return (int)(_lineElapsed * CharsPerSecond) >= line.Text.Length;
    }

    private void UpdateBoxPosition(double dt)
    {
        if (_script.Lines.Count == 0)
            return;
        string speaker = _script.Lines[Math.Min(_index, _script.Lines.Count - 1)].Speaker;
        float targetX = TargetBoxX(speaker);
        float k = (float)(1.0 - Math.Exp(-dt * BoxSlideRate));
        _boxX += (targetX - _boxX) * k;
    }

    private float TargetBoxX(string speaker)
    {
        if (!_script.Portraits.ContainsKey(speaker))
            return CenterBoxX;
        return SideOf(speaker) == "left" ? LeftBoxX : RightBoxX;
    }

    /// <summary>立绘平滑过渡：说话者全亮靠前、非说话者压暗退后，同侧切换者淡出滑离。</summary>
    private void UpdatePortraitStates(double dt)
    {
        if (_script.Lines.Count == 0)
            return;

        int page = Math.Min(_index, _script.Lines.Count - 1);
        string speaker = _script.Lines[page].Speaker;
        string? visibleLeft = ResolveVisibleOnSide("left", page);
        string? visibleRight = ResolveVisibleOnSide("right", page);
        float k = (float)(1.0 - Math.Exp(-dt * PortraitStateRate));

        foreach ((string name, PortraitAnimState state) in _states)
        {
            string side = SideOf(name);
            bool onStage = name == visibleLeft || name == visibleRight;
            bool active = onStage && name == speaker;

            float alphaTarget = !onStage ? 0f : (active ? 1f : InactiveAlpha);
            float brightTarget = active ? 1f : InactiveBrightness;
            float offsetYTarget = active ? 0f : InactiveOffsetY;
            float scaleTarget = active ? ActiveScaleBoost : InactiveScaleBoost;
            float centerXTarget = side == "left"
                ? (!onStage ? LeftInactiveCenterX - OffscreenSlide : (active ? LeftActiveCenterX : LeftInactiveCenterX))
                : (!onStage ? RightInactiveCenterX + OffscreenSlide : (active ? RightActiveCenterX : RightInactiveCenterX));

            state.Alpha += (alphaTarget - state.Alpha) * k;
            state.Brightness += (brightTarget - state.Brightness) * k;
            state.CenterX += (centerXTarget - state.CenterX) * k;
            state.OffsetY += (offsetYTarget - state.OffsetY) * k;
            state.ScaleBoost += (scaleTarget - state.ScaleBoost) * k;
        }
    }

    private string? ResolveVisibleOnSide(string side, int page)
    {
        for (int i = Math.Min(page, _script.Lines.Count - 1); i >= 0; i--)
        {
            string speaker = _script.Lines[i].Speaker;
            if (_script.Portraits.ContainsKey(speaker) && SideOf(speaker) == side)
                return speaker;
        }

        foreach (string name in _script.Portraits.Keys)
        {
            if (SideOf(name) == side)
                return name;
        }

        return null;
    }

    private string SideOf(string name) =>
        _script.Sides.TryGetValue(name, out string? side) ? side : "right";

    private void SyncClip()
    {
        PresentRect rect = _root.Presenter.Rect;
        _portraitClip.Position = new Vector2(rect.X, rect.Y);
        _portraitClip.Size = new Vector2(rect.Width, rect.Height);
        _portraits.Size = _portraitClip.Size;
        _portraits.QueueRedraw();
        _boxLayer.QueueRedraw();
    }

    // --- 绘制 ---

    /// <summary>由对话框层调用：画圆角气泡框、方向尖角、名牌、逐字正文与 Boss 头衔卡。</summary>
    internal void DrawBox(Control canvas, PresentRect rect)
    {
        if (Finished || _script.Lines.Count == 0)
            return;

        SyncClip();

        float s = (float)rect.Scale;
        int page = Math.Min(_index, _script.Lines.Count - 1);
        DialogueLine line = _script.Lines[page];
        Color accent = SpeakerColor(line);
        string speakerSide = _script.Portraits.ContainsKey(line.Speaker) ? SideOf(line.Speaker) : "center";

        List<string> rows = WrapText(line.Text, BoxWidth - BoxPadX * 2f, s);
        float contentHeight = Math.Max(1, rows.Count) * BodyLineHeight;
        float boxH = Math.Max(BoxMinHeight, contentHeight + BoxPadTop + BoxPadBottom);
        float boxX = _boxX;
        float boxY = BoxBottomY - boxH;

        // 1) 圆角暗玻璃气泡本体
        int borderPx = Math.Max(1, Mathf.RoundToInt(2f * s));
        int radiusPx = Math.Max(2, Mathf.RoundToInt(12f * s));
        ConfigureStyle(_boxStyle, BoxFill, new Color(accent.R, accent.G, accent.B, 0.88f),
                       borderPx, radiusPx, shadowSize: Mathf.RoundToInt(8f * s), shadowOffsetY: 4f * s);
        canvas.DrawStyleBox(_boxStyle, UiDraw.Rect(rect, boxX, boxY, BoxWidth, boxH));

        // 顶部内侧极细高光线
        UiDraw.FillRect(canvas, rect, boxX + 18f, boxY + 2f, BoxWidth - 36f, 1.2f,
                        new Color(1f, 1f, 1f, 0.09f));

        // 2) 朝向说话者的无缝气泡尖角
        if (speakerSide is "left" or "right")
            DrawSpeechTail(canvas, rect, boxX, boxY, speakerSide, new Color(accent.R, accent.G, accent.B, 0.88f), borderPx);

        // 3) 骑跨在框上沿的名牌胶囊标签
        DrawNameplate(canvas, rect, line.DisplayName, boxX, boxY, speakerSide, accent, s);

        // 4) 逐字显现正文
        int totalChars = 0;
        foreach (string r in rows)
            totalChars += r.Length;
        int revealed = _autoAdvance
            ? totalChars
            : Math.Min(totalChars, Math.Max(1, (int)(_lineElapsed * CharsPerSecond)));

        float textY = boxY + BoxPadTop;
        int remaining = revealed;
        foreach (string row in rows)
        {
            if (remaining <= 0)
                break;
            string slice = remaining >= row.Length ? row : row[..remaining];
            UiDraw.Text(canvas, rect, slice, boxX + BoxPadX, textY, BodyFont, UiDraw.White, shadow: true);
            remaining -= row.Length;
            textY += BodyLineHeight;
        }

        // 5) 底部页码与继续提示
        string counter = $"{page + 1} / {_script.Lines.Count}";
        UiDraw.Text(canvas, rect, counter, boxX + BoxPadX, boxY + boxH - 20f, HintFont, HintColor);

        if (revealed >= totalChars && _waitFrames <= 0)
        {
            float bob = MathF.Sin(_elapsed * 6f) * 2.5f;
            float hintW = UiDraw.Measure("▼", HintFont + 2, s);
            float triX = boxX + BoxWidth - BoxPadX - hintW;
            UiDraw.Text(canvas, rect, "▼", triX, boxY + boxH - 22f + bob,
                        HintFont + 2, UiDraw.Yellow, shadow: true);

            const string prompt = "Z 继续 · Esc 跳过";
            float promptW = UiDraw.Measure(prompt, HintFont, s);
            UiDraw.Text(canvas, rect, prompt, triX - promptW - 10f, boxY + boxH - 20f,
                        HintFont, HintColor);
        }

        // 6) 右侧独立渐变 Boss 头衔横幅卡
        if (_script.BossCard != null)
            DrawBossTitleBanner(canvas, rect, s);
    }

    private static void DrawSpeechTail(Control canvas, PresentRect rect, float boxX, float boxY,
                                       string side, Color borderColor, int borderPx)
    {
        float s = (float)rect.Scale;
        float baseLeft;
        float baseRight;
        float tipX;
        if (side == "left")
        {
            baseLeft = boxX + 68f;
            baseRight = boxX + 96f;
            tipX = boxX + 64f;
        }
        else
        {
            baseLeft = boxX + BoxWidth - 96f;
            baseRight = boxX + BoxWidth - 68f;
            tipX = boxX + BoxWidth - 64f;
        }

        float tipY = boxY - 14f;
        float coverOverlap = borderPx / Math.Max(0.01f, s) + 1.5f;

        Vector2 pLeftOverlap = UiDraw.P(rect, baseLeft, boxY + coverOverlap);
        Vector2 pRightOverlap = UiDraw.P(rect, baseRight, boxY + coverOverlap);
        Vector2 pTip = UiDraw.P(rect, tipX, tipY);

        float strokeCenterOffset = borderPx * 0.5f / Math.Max(0.01f, s);
        Vector2 pLeft = UiDraw.P(rect, baseLeft, boxY + strokeCenterOffset);
        Vector2 pRight = UiDraw.P(rect, baseRight, boxY + strokeCenterOffset);
        canvas.DrawColoredPolygon(new[] { pLeftOverlap, pLeft, pTip, pRight, pRightOverlap }, BoxFill);
        canvas.DrawPolyline(new[] { pLeft, pTip, pRight }, borderColor, Math.Max(1.5f, 2f * s), antialiased: true);
    }

    private void DrawNameplate(Control canvas, PresentRect rect, string displayName,
                               float boxX, float boxY, string side, Color accent, float scale)
    {
        float nameW = UiDraw.Measure(displayName, NameFont, scale);
        float pillW = nameW + 30f;
        const float pillH = 30f;
        float pillY = boxY - 16f;

        float rawX = side switch
        {
            "left" => boxX + 112f,
            "right" => boxX + BoxWidth - 112f - pillW,
            _ => boxX + (BoxWidth - pillW) * 0.5f,
        };
        float pillX = Math.Clamp(rawX, boxX + 14f, boxX + BoxWidth - 14f - pillW);

        int borderPx = Math.Max(1, Mathf.RoundToInt(1.5f * scale));
        int radiusPx = Math.Max(2, Mathf.RoundToInt(6f * scale));
        ConfigureStyle(_nameStyle, NameFill, new Color(accent.R, accent.G, accent.B, 0.92f),
                       borderPx, radiusPx, shadowSize: Mathf.RoundToInt(4f * scale), shadowOffsetY: 2f * scale);
        canvas.DrawStyleBox(_nameStyle, UiDraw.Rect(rect, pillX, pillY, pillW, pillH));

        UiDraw.FillRect(canvas, rect, pillX + 8f, pillY + 6f, 3f, pillH - 12f, accent);

        Color textColor = new(
            Mathf.Lerp(1f, accent.R, 0.16f),
            Mathf.Lerp(1f, accent.G, 0.16f),
            Mathf.Lerp(1f, accent.B, 0.16f));
        UiDraw.Text(canvas, rect, displayName, pillX + 17f, pillY + 4f, NameFont, textColor, shadow: true);
    }

    private void DrawBossTitleBanner(Control canvas, PresentRect rect, float scale)
    {
        if (_script.BossCard == null)
            return;

        float t = Math.Clamp(_elapsed / 0.35f, 0f, 1f);
        float ease = 1f - MathF.Pow(1f - t, 3f);
        float slideX = (1f - ease) * 48f;
        float alpha = ease;
        if (alpha <= 0.01f)
            return;

        Color bossAccent = BossColors.TryGetValue(_script.BossCard, out Color mapped)
            ? mapped
            : UiDraw.Yellow;

        float titleW = _script.BossTitle != null ? UiDraw.Measure(_script.BossTitle, BossTitleFont, scale) : 0f;
        float nameW = UiDraw.Measure(_script.BossCard, BossNameFont, scale);
        float bannerW = Math.Clamp(Math.Max(titleW, nameW) + 56f, 260f, 340f);

        const float baseRightX = 940f;
        const float topY = 466f;
        const float bannerH = 68f;
        float rightEdge = baseRightX + slideX;
        float leftEdge = rightEdge - bannerW;

        float midEdge = leftEdge + bannerW * 0.30f;
        Color gradLeft = new(10f / 255f, 12f / 255f, 24f / 255f, 0f);
        Color gradMid = new(10f / 255f, 12f / 255f, 24f / 255f, 0.74f * alpha);
        Color gradRight = new(10f / 255f, 12f / 255f, 24f / 255f, 0.90f * alpha);
        canvas.DrawPolygon(
            new[]
            {
                UiDraw.P(rect, leftEdge, topY),
                UiDraw.P(rect, midEdge, topY),
                UiDraw.P(rect, midEdge, topY + bannerH),
                UiDraw.P(rect, leftEdge, topY + bannerH),
            },
            new[] { gradLeft, gradMid, gradMid, gradLeft });
        canvas.DrawPolygon(
            new[]
            {
                UiDraw.P(rect, midEdge, topY),
                UiDraw.P(rect, rightEdge, topY),
                UiDraw.P(rect, rightEdge, topY + bannerH),
                UiDraw.P(rect, midEdge, topY + bannerH),
            },
            new[] { gradMid, gradRight, gradRight, gradMid });

        // 右端竖向主题光条
        UiDraw.FillRect(canvas, rect, rightEdge - 4f, topY + 2f, 4f, bannerH - 4f,
                        new Color(bossAccent.R, bossAccent.G, bossAccent.B, alpha));

        // 称号与名字之间的水平渐变分隔线
        const float lineY = topY + 28f;
        Color lineLeft = new(bossAccent.R, bossAccent.G, bossAccent.B, 0f);
        Color lineRight = new(bossAccent.R, bossAccent.G, bossAccent.B, 0.78f * alpha);
        canvas.DrawPolygon(
            new[]
            {
                UiDraw.P(rect, leftEdge + 24f, lineY),
                UiDraw.P(rect, rightEdge - 10f, lineY),
                UiDraw.P(rect, rightEdge - 10f, lineY + 1.5f),
                UiDraw.P(rect, leftEdge + 24f, lineY + 1.5f),
            },
            new[] { lineLeft, lineRight, lineRight, lineLeft });

        float textRight = rightEdge - 14f;
        if (_script.BossTitle != null)
        {
            UiDraw.Text(canvas, rect, _script.BossTitle, textRight - titleW, topY + 6f,
                        BossTitleFont, new Color(0.86f, 0.90f, 0.98f), alpha, shadow: true);
        }

        UiDraw.Text(canvas, rect, _script.BossCard, textRight - nameW, topY + 34f,
                    BossNameFont, UiDraw.Yellow, alpha, shadow: true);
    }

    private Color SpeakerColor(DialogueLine line)
    {
        if (_script.Portraits.ContainsKey(line.Speaker) && SideOf(line.Speaker) == "left")
        {
            string key = _root.Run?.Character.Key ?? _root.Config.PlayerCharacter;
            PlayerCharacterInfo info = PlayerCharacters.Get(key);
            return new Color(info.ColorR / 255f, info.ColorG / 255f, info.ColorB / 255f);
        }

        if (BossColors.TryGetValue(line.DisplayName, out Color bossColor))
            return bossColor;

        if (_script.Portraits.ContainsKey(line.Speaker))
            return new Color(0.96f, 0.58f, 0.36f);

        return NeutralAccent;
    }

    private static void ConfigureStyle(StyleBoxFlat style, Color bg, Color border,
                                       int borderWidth, int cornerRadius,
                                       int shadowSize, float shadowOffsetY)
    {
        style.BgColor = bg;
        style.BorderColor = border;
        style.BorderWidthLeft = borderWidth;
        style.BorderWidthTop = borderWidth;
        style.BorderWidthRight = borderWidth;
        style.BorderWidthBottom = borderWidth;
        style.CornerRadiusTopLeft = cornerRadius;
        style.CornerRadiusTopRight = cornerRadius;
        style.CornerRadiusBottomLeft = cornerRadius;
        style.CornerRadiusBottomRight = cornerRadius;
        style.CornerDetail = 8;
        style.ShadowColor = new Color(0f, 0f, 0f, 0.48f);
        style.ShadowSize = shadowSize;
        style.ShadowOffset = new Vector2(0f, shadowOffsetY);
        style.AntiAliasing = true;
        style.AntiAliasingSize = 1f;
    }

    /// <summary>逐字测量换行（超宽即折行），按 (index, width, scale) 缓存。</summary>
    private List<string> WrapText(string text, float maxWidth, float scale)
    {
        if (_wrapIndex == _index && Math.Abs(_wrapWidth - maxWidth) < 0.1f &&
            Math.Abs(_wrapScale - scale) < 0.001f && _wrapped.Count > 0)
        {
            return _wrapped;
        }

        _wrapped.Clear();
        _wrapIndex = _index;
        _wrapWidth = maxWidth;
        _wrapScale = scale;

        if (UiDraw.Measure(text, BodyFont, scale) <= maxWidth)
        {
            _wrapped.Add(text);
            return _wrapped;
        }

        string current = string.Empty;
        foreach (char c in text)
        {
            if (UiDraw.Measure(current + c, BodyFont, scale) > maxWidth)
            {
                _wrapped.Add(current);
                current = c.ToString();
            }
            else
            {
                current += c;
            }
        }

        if (current.Length > 0)
            _wrapped.Add(current);

        return _wrapped;
    }

    /// <summary>
    /// 立绘层：画在全逻辑画面（960×720）容器内，左右立绘可突破战斗区框外。
    /// 先画非说话者，再画说话者（说话者压在最前方）。
    /// </summary>
    private sealed partial class PortraitLayer : Control
    {
        private readonly GameRoot _root;
        private readonly DialogueScript _script;
        private readonly DialogueOverlay _owner;
        private readonly Dictionary<string, string> _paths = new();
        private readonly Dictionary<string, string> _expressionPaths = new();
        private int _expressionPage = -1;

        public PortraitLayer(GameRoot root, DialogueScript script, DialogueOverlay owner)
        {
            _root = root;
            _script = script;
            _owner = owner;
            foreach ((string name, string path) in script.Portraits)
                _paths[name] = BossSprites.ResolvePath(path, root.Config.BossArt);
            MouseFilter = MouseFilterEnum.Ignore;
            TextureFilter = TextureFilterEnum.LinearWithMipmaps;
            Name = "Portraits";
        }

        public override void _Draw()
        {
            if (_script.Lines.Count == 0)
                return;

            int page = Math.Min(_owner.Index, _script.Lines.Count - 1);
            DialogueLine line = _script.Lines[page];
            if (_expressionPage != page)
            {
                _expressionPage = page;
                foreach ((string name, string path) in _paths)
                    _expressionPaths[name] = BossSprites.DialoguePortraitPath(path, _script.ExpressionAt(name, page));
            }

            float scale = (float)_root.Presenter.Rect.Scale;

            foreach (KeyValuePair<string, string> entry in _paths)
            {
                if (entry.Key == line.Speaker)
                    continue;
                DrawOne(entry.Key, entry.Value, scale, isSpeaker: false);
            }

            if (_paths.TryGetValue(line.Speaker, out string? speakerPath))
                DrawOne(line.Speaker, speakerPath, scale, isSpeaker: true);
        }

        private void DrawOne(string name, string path, float scale, bool isSpeaker)
        {
            string expressionPath = _expressionPaths[name];
            PortraitImage? portrait = PortraitCache.Get(expressionPath);
            if (portrait == null && expressionPath != path)
                portrait = PortraitCache.Get(path);
            if (portrait == null)
                return;

            PortraitAnimState state = _owner.StateOf(name);
            if (state.Alpha <= 0.01f)
                return;

            float contentW = portrait.Source.Size.X;
            float contentH = portrait.Source.Size.Y;

            float height = PortraitTargetHeight;
            float width = Math.Max(1f, contentW * height / contentH);
            if (width > PortraitMaxWidth)
            {
                height *= PortraitMaxWidth / width;
                width = PortraitMaxWidth;
            }

            float baseTopY = Math.Max(PortraitTopMargin, DisplayOptions.LogicalHeight - height * 0.86f);
            float drawW = width * state.ScaleBoost;
            float drawH = height * state.ScaleBoost;
            float bounceY = isSpeaker ? _owner.SpeakerBounceOffset() : 0f;

            float x = state.CenterX - drawW * 0.5f;
            float y = baseTopY + state.OffsetY + bounceY;

            float b = state.Brightness;
            Color modulate = new(
                b,
                b + (1f - b) * 0.04f,
                b + (1f - b) * 0.22f,
                state.Alpha);

            bool flipH = _owner.SideOf(name) == "right"
                && path.StartsWith("sprites/bosses/Latest/", StringComparison.Ordinal)
                && RightFacingLatestBosses.Contains(name);

            if (flipH)
            {
                DrawSetTransform(new Vector2((x + drawW) * scale, y * scale), 0f, new Vector2(-1f, 1f));
                DrawTextureRectRegion(portrait.Texture, new Rect2(0f, 0f, drawW * scale, drawH * scale),
                                      portrait.Source, modulate);
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }
            else
            {
                var dest = new Rect2(x * scale, y * scale, drawW * scale, drawH * scale);
                DrawTextureRectRegion(portrait.Texture, dest, portrait.Source, modulate);
            }
        }
    }

    /// <summary>对话框层：只负责在立绘层之上画气泡框、名牌、文字与 Boss 头衔卡。</summary>
    private sealed partial class BoxLayer : Control
    {
        private readonly DialogueOverlay _owner;

        public BoxLayer(DialogueOverlay owner)
        {
            _owner = owner;
            Name = "DialogueBox";
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Ready() => SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        public override void _Draw() => _owner.DrawBox(this, _owner.PresentRect);
    }

    private sealed class PortraitAnimState
    {
        public float Alpha;
        public float Brightness;
        public float CenterX;
        public float OffsetY;
        public float ScaleBoost;
    }

    internal PresentRect PresentRect => _root.Presenter.Rect;
    internal int Index => _index;

    private float SpeakerBounceOffset()
    {
        if (_bounceTimer <= 0f)
            return 0f;
        float t = 1f - (_bounceTimer / BounceDuration);
        return -BounceAmplitude * MathF.Sin(t * MathF.PI);
    }

    private PortraitAnimState StateOf(string name) =>
        _states.TryGetValue(name, out PortraitAnimState? state)
            ? state
            : new PortraitAnimState { Alpha = 1f, Brightness = 1f, CenterX = RightActiveCenterX, ScaleBoost = ActiveScaleBoost };
}
