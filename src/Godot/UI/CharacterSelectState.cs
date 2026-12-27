using Godot;
using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 东方原作风格自机选择界面（Player Select）：
///   • 顶部「Player Select / 自机选择」描边标题与饰线；
///   • 左侧大立绘舞台 + 旋转东方几何魔法阵 + 切换时的横向滑入交叉淡化；
///   • 右侧半透明和风暗色情报卡：称号 / 描边大名 / 游戏内实机立绘与自机弹预览 /
///     残机·符卡·高低速移速条 / 高低速射击 / 职业被动 / 专属符卡高亮框；
///   • 底部横向 4 自机切换卡 + 决定按钮 + 操作提示，完整支持键盘、滚轮与鼠标。
/// </summary>
public partial class CharacterSelectState : Control, IGameState
{
    // --- 逻辑坐标布局（960×720）---
    private const float HeaderX = 46f;
    private const float HeaderY = 18f;
    private const float HeaderRuleY = 66f;

    private const float PortraitCenterX = 242f;
    private const float PortraitFeetY = 594f;
    private const float PortraitHeight = 502f;
    private const float MagicCircleY = 348f;

    private static readonly Rect2 LeftArrowRect = new(14, 314, 34, 64);
    private static readonly Rect2 RightArrowRect = new(422, 314, 34, 64);

    private static readonly Rect2 CardRect = new(462, 82, 460, 500);
    private const float CardPadX = 18f;

    private const float StripY = 602f;
    private const float StripH = 54f;
    private const float StripX = 46f;
    private const float StripCardW = 168f;
    private const float StripGap = 14f;
    private static readonly Rect2 ConfirmBtn = new(776, 602, 142, 54);

    private const float HintY = 678f;

    private const float SwitchDuration = 0.24f;

    private const int TitleFont = 32;
    private const int LargeFont = 28;
    private const int MediumFont = 20;
    private const int SmallFont = 14;
    private const int TinyFont = 13;

    private readonly GameRoot _root;
    private readonly bool _extra;
    private readonly Entrance _intro = new();
    private readonly List<string> _keys = new();
    private readonly List<Mote> _motes = new();

    private Texture2D? _background;
    private Texture2D? _hudHeart;
    private Texture2D? _hudBomb;
    private int _index;
    private int _prevIndex = -1;
    private int _switchDir = 1;
    private double _switchT = 1.0;
    private double _time;
    private Color _themeColor;
    private Vector2 _lastMouse = new(-1, -1);

    private sealed class Mote
    {
        public float X;
        public float Y;
        public float SpeedY;
        public float DriftX;
        public float Size;
        public float Phase;
        public float Alpha;
    }

    private sealed record CharacterDossier(
        string Subtitle,
        string HighShot,
        string LowShot,
        string Growth,
        string Ability1,
        string Ability2,
        string SpellName,
        string SpellDesc,
        string SpellDeathNote,
        string ShortZh,
        string ShortEn);

    public CharacterSelectState(GameRoot root, bool extra = false)
    {
        _root = root;
        _extra = extra;
        Name = "CharacterSelect";
        TextureFilter = TextureFilterEnum.Linear;
    }

    /// <summary>当前选中的机体。</summary>
    public string CharacterKey => _keys.Count > 0 ? _keys[Math.Clamp(_index, 0, _keys.Count - 1)] : PlayerCharacters.DefaultKey;

    public void Enter()
    {
        _keys.Clear();
        _keys.AddRange(PlayerCharacters.Selectable);
        string current = PlayerCharacters.Normalize(_root.Config.PlayerCharacter);
        _index = Math.Max(0, _keys.IndexOf(current));
        _prevIndex = -1;
        _switchT = 1.0;
        _time = 0.0;
        _themeColor = ColorOf(PlayerCharacters.Get(CharacterKey));

        InitMotes();
        _root.UiLayer.AddChild(this);
        _intro.Reset();
        _root.Audio.StopMusic();
        _background = AssetLibrary.LoadTexture("backgrounds/bg_0.png");
        _hudHeart = AssetLibrary.Exists("gui/mc_icons/hud_heart.png")
            ? AssetLibrary.LoadTexture("gui/mc_icons/hud_heart.png") : null;
        _hudBomb = AssetLibrary.Exists("gui/mc_icons/hud_bomb.png")
            ? AssetLibrary.LoadTexture("gui/mc_icons/hud_bomb.png") : null;
        if (_background == null)
            GD.PushWarning("[CharacterSelect] bg_0.png 缺失，用纯色兜底");
    }

    public void Exit() => QueueFree();
    public void Pause() { }
    public void Resume() { }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Update(double dt)
    {
        double clampedDt = Math.Clamp(dt, 0.0, 0.05);
        _time += clampedDt;
        _intro.Update(clampedDt);

        if (_switchT < 1.0)
            _switchT = Math.Min(1.0, _switchT + clampedDt / SwitchDuration);

        Color targetColor = ColorOf(PlayerCharacters.Get(CharacterKey));
        float lerpK = (float)Math.Min(1.0, clampedDt * 10.0);
        _themeColor = _themeColor.Lerp(targetColor, lerpK);

        UpdateMotes((float)clampedDt);
        HandleInput();
        QueueRedraw();
    }

    private void InitMotes()
    {
        _motes.Clear();
        var rng = new Random(20261206);
        for (int i = 0; i < 28; i++)
        {
            _motes.Add(new Mote
            {
                X = (float)(rng.NextDouble() * DisplayOptions.LogicalWidth),
                Y = (float)(rng.NextDouble() * DisplayOptions.LogicalHeight),
                SpeedY = 14f + (float)(rng.NextDouble() * 24f),
                DriftX = -12f + (float)(rng.NextDouble() * 24f),
                Size = 2.0f + (float)(rng.NextDouble() * 3.5f),
                Phase = (float)(rng.NextDouble() * Math.Tau),
                Alpha = 0.14f + (float)(rng.NextDouble() * 0.24f),
            });
        }
    }

    private void UpdateMotes(float dt)
    {
        for (int i = 0; i < _motes.Count; i++)
        {
            Mote m = _motes[i];
            m.Y -= m.SpeedY * dt;
            m.X += (m.DriftX + MathF.Sin((float)_time * 1.4f + m.Phase) * 10f) * dt;
            if (m.Y < -12f)
            {
                m.Y = DisplayOptions.LogicalHeight + 12f;
                m.X = (m.X + DisplayOptions.LogicalWidth) % DisplayOptions.LogicalWidth;
            }
            if (m.X < -12f) m.X += DisplayOptions.LogicalWidth + 24f;
            if (m.X > DisplayOptions.LogicalWidth + 12f) m.X -= DisplayOptions.LogicalWidth + 24f;
        }
    }

    // --- 交互 ---

    private void HandleInput()
    {
        InputService input = _root.Input;

        if (input.IsJustPressed(Key.Escape) || input.IsJustPressed(Key.X) ||
            input.IsJustPressed(Key.Backspace))
        {
            _root.Audio.PlaySfx("cancel_menu");
            _root.Machine.Switch(new MainMenuState(_root));
            return;
        }

        if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A) ||
            input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
            Move(-1);
        if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D) ||
            input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
            Move(1);

        int wheel = input.WheelDirection;
        if (wheel != 0)
            Move(wheel);

        if (input.IsJustPressed(Key.Enter) || input.IsJustPressed(Key.Z) ||
            input.IsJustPressed(Key.Space))
        {
            Confirm();
            return;
        }

        Vector2 mouse = input.LogicalMouse;
        bool clicked = input.MouseClicked();
        if (mouse.DistanceTo(_lastMouse) > 0.01f)
            _lastMouse = mouse;

        if (!clicked)
            return;

        if (ConfirmBtn.HasPoint(mouse))
        {
            Confirm();
            return;
        }

        if (LeftArrowRect.HasPoint(mouse))
        {
            Move(-1);
            return;
        }

        if (RightArrowRect.HasPoint(mouse))
        {
            Move(1);
            return;
        }

        for (int i = 0; i < _keys.Count; i++)
        {
            if (!StripCardRect(i).HasPoint(mouse))
                continue;

            if (i == _index)
                Confirm();
            else
                SelectIndex(i, i > _index ? 1 : -1);
            return;
        }
    }

    private void Move(int direction)
    {
        if (_keys.Count < 2)
            return;

        int next = (_index + direction + _keys.Count) % _keys.Count;
        SelectIndex(next, direction >= 0 ? 1 : -1);
    }

    private void SelectIndex(int next, int dir)
    {
        _prevIndex = _index;
        _index = next;
        _switchDir = dir;
        _switchT = 0.0;
        _root.Audio.PlaySfx("cursor");
    }

    private void Confirm()
    {
        _root.Config.PlayerCharacter = PlayerCharacters.Normalize(CharacterKey);
        _root.SaveConfig();
        _root.Audio.PlaySfx("ok");
        _root.Machine.Switch(new DifficultyState(_root, _extra));
    }

    private static Rect2 StripCardRect(int index) =>
        new(StripX + index * (StripCardW + StripGap), StripY, StripCardW, StripH);

    // --- 绘制 ---

    public override void _Draw()
    {
        PresentRect rect = _root.Presenter.Rect;
        PlayerCharacterInfo character = PlayerCharacters.Get(CharacterKey);
        double ease = EaseOutCubic(_switchT);

        DrawBackdrop(rect);
        DrawMagicCircle(rect, _intro.Item(0.6));
        DrawPortraits(rect, character, ease, _intro.Item(0.8));
        DrawArrows(rect, _intro.Item(1.2));
        DrawHeader(rect, _intro.Item(0));
        DrawDossierCard(rect, character, ease, _intro.Item(1.1));
        DrawBottomStrip(rect, _intro.Item(1.8));
        DrawConfirm(rect, _intro.Item(2.0));
        DrawHint(rect, _intro.Item(2.4));
    }

    private void DrawBackdrop(PresentRect rect)
    {
        if (_background != null)
            DrawTextureRect(_background,
                            UiDraw.Rect(rect, 0, 0, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight),
                            false);
        else
            UiDraw.FillRect(this, rect, 0, 0, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight,
                            new Color(0.016f, 0.016f, 0.063f));

        // 压暗底图，留出暗紫蓝东方夜色基调
        UiDraw.FillRect(this, rect, 0, 0, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight,
                        new Color(4f / 255f, 6f / 255f, 16f / 255f, 0.76f));

        // 左侧主题色氛围光晕（随自机平滑过渡）
        float s = (float)rect.Scale;
        Vector2 glowCenter = UiDraw.P(rect, PortraitCenterX, MagicCircleY);
        for (int i = 5; i >= 1; i--)
        {
            float r = (80f + i * 56f) * s;
            float a = 0.036f * (6 - i) / 5f;
            DrawCircle(glowCenter, r, new Color(_themeColor.R, _themeColor.G, _themeColor.B, a));
        }

        // 顶部与底部柔暗边带，衬托标题与底部角色栏
        UiDraw.FillRect(this, rect, 0, 0, DisplayOptions.LogicalWidth, 72,
                        new Color(0f, 0f, 0f, 0.42f));
        UiDraw.FillRect(this, rect, 0, 588, DisplayOptions.LogicalWidth, 132,
                        new Color(0f, 0f, 0f, 0.52f));

        // 飘动微光粒子（东方菜单经典灵光氛围）
        foreach (Mote m in _motes)
        {
            float pulse = 0.7f + 0.3f * MathF.Sin((float)_time * 2.2f + m.Phase);
            float alpha = m.Alpha * pulse;
            Vector2 p = UiDraw.P(rect, m.X, m.Y);
            float r = m.Size * s;
            Color c = new(
                Mathf.Lerp(_themeColor.R, 1f, 0.45f),
                Mathf.Lerp(_themeColor.G, 1f, 0.45f),
                Mathf.Lerp(_themeColor.B, 1f, 0.45f),
                alpha);
            DrawColoredPolygon(new[]
            {
                p + new Vector2(0, -r),
                p + new Vector2(r * 0.7f, 0),
                p + new Vector2(0, r),
                p + new Vector2(-r * 0.7f, 0),
            }, c);
        }
    }

    /// <summary>角色背后的旋转东方几何魔法阵。</summary>
    private void DrawMagicCircle(PresentRect rect, (int Alpha, float Dy) tint)
    {
        (int alpha, float dy) = tint;
        if (alpha <= 0)
            return;

        float a = alpha / 255f;
        float s = (float)rect.Scale;
        Vector2 center = UiDraw.P(rect, PortraitCenterX, MagicCircleY - dy * 0.5f);
        float outerR = 166f * s;
        float innerR = 144f * s;

        Color line = new(_themeColor.R, _themeColor.G, _themeColor.B, 0.24f * a);
        Color soft = new(Mathf.Lerp(_themeColor.R, 1f, 0.35f),
                         Mathf.Lerp(_themeColor.G, 1f, 0.35f),
                         Mathf.Lerp(_themeColor.B, 1f, 0.35f),
                         0.15f * a);

        DrawArc(center, outerR, 0f, Mathf.Tau, 72, line, Math.Max(1f, 1.5f * s), true);
        DrawArc(center, innerR, 0f, Mathf.Tau, 72, soft, Math.Max(1f, 1.1f * s), true);
        DrawArc(center, 92f * s, 0f, Mathf.Tau, 48, soft, Math.Max(1f, 1.0f * s), true);

        // 外圈旋转符文虚弧
        double rot = _time * 0.28;
        const int segs = 12;
        for (int i = 0; i < segs; i++)
        {
            double a0 = rot + i * Math.Tau / segs;
            double a1 = a0 + Math.Tau / segs * 0.48;
            DrawArc(center, 155f * s, (float)a0, (float)a1, 8, line, Math.Max(1f, 2.0f * s), true);
        }

        // 两个反向缓慢旋转的正三角形组成六芒魔法阵
        for (int tri = 0; tri < 2; tri++)
        {
            double baseA = (tri == 0 ? rot * 0.65 : -rot * 0.65 + Math.PI / 3.0);
            var pts = new Vector2[4];
            for (int k = 0; k < 4; k++)
            {
                double ang = baseA + k * Math.Tau / 3.0;
                pts[k] = center + new Vector2((float)Math.Cos(ang) * innerR, (float)Math.Sin(ang) * innerR);
            }
            DrawPolyline(pts, soft, Math.Max(1f, 1.3f * s), true);
        }
    }

    /// <summary>顶部「Player Select」东方风描边标题栏。</summary>
    private void DrawHeader(PresentRect rect, (int Alpha, float Dy) tint)
    {
        (int alpha, float dy) = tint;
        if (alpha <= 0)
            return;

        float a = alpha / 255f;
        float s = (float)rect.Scale;
        Color titleColor = _extra ? new Color(1f, 0.92f, 0.48f) : new Color(1f, 0.96f, 0.86f);
        Color titleOutline = _extra
            ? new Color(0.42f, 0.16f, 0.04f)
            : new Color(_themeColor.R * 0.32f, _themeColor.G * 0.32f, _themeColor.B * 0.42f);

        string mainTitle = "Player Select";
        DrawOutlinedText(rect, mainTitle, HeaderX, HeaderY - dy, TitleFont, titleColor, titleOutline, a);

        float mainW = UiDraw.Measure(mainTitle, TitleFont, s);
        string sub = _extra ? "自机选择  ·  Extra Stage" : "自机选择";
        UiDraw.Text(this, rect, sub, HeaderX + mainW + 18f, HeaderY + 14f - dy, SmallFont,
                    _extra ? UiDraw.Yellow : new Color(0.76f, 0.80f, 0.88f), a);

        // 右上角：模式标记与序号
        string rightTag = _extra
            ? $"EXTRA  ·  {_index + 1:00} / {_keys.Count:00}"
            : $"CATACOMBS  ·  {_index + 1:00} / {_keys.Count:00}";
        float tagW = UiDraw.Measure(rightTag, SmallFont, s);
        UiDraw.Text(this, rect, rightTag, DisplayOptions.LogicalWidth - HeaderX - tagW, HeaderY + 14f - dy,
                    SmallFont, _extra ? UiDraw.Yellow : new Color(0.68f, 0.72f, 0.82f), a);

        // 顶部细金/主题饰线
        float ruleY = HeaderRuleY - dy;
        UiDraw.FillRect(this, rect, HeaderX, ruleY, DisplayOptions.LogicalWidth - HeaderX * 2f, 1f,
                        new Color(_themeColor.R, _themeColor.G, _themeColor.B, 0.45f * a));
        UiDraw.FillRect(this, rect, HeaderX, ruleY - 1f, 180f, 2f,
                        new Color(_themeColor.R, _themeColor.G, _themeColor.B, 0.92f * a));
    }

    /// <summary>主角立绘与切换交叉滑入动画。</summary>
    private void DrawPortraits(PresentRect rect, PlayerCharacterInfo character, double ease,
                               (int Alpha, float Dy) tint)
    {
        (int introAlpha, float introDy) = tint;
        if (introAlpha <= 0)
            return;

        float baseAlpha = introAlpha / 255f;

        // 上一位角色淡出滑走
        if (_prevIndex >= 0 && _prevIndex < _keys.Count && _prevIndex != _index && _switchT < 1.0)
        {
            PlayerCharacterInfo prevChar = PlayerCharacters.Get(_keys[_prevIndex]);
            float prevAlpha = (float)(1.0 - ease) * 0.65f * baseAlpha;
            float prevDx = (float)(-_switchDir * 58.0 * ease);
            DrawSinglePortrait(rect, prevChar, PortraitCenterX + prevDx, PortraitFeetY - introDy,
                               prevAlpha, dim: 0.72f);
        }

        // 当前角色从切换方向滑入
        float currAlpha = (float)Math.Clamp(0.25 + 0.75 * ease, 0.0, 1.0) * baseAlpha;
        float currDx = (float)(_switchDir * 56.0 * (1.0 - ease));
        float breathY = MathF.Sin((float)_time * 1.8f) * 2.5f;
        DrawSinglePortrait(rect, character, PortraitCenterX + currDx, PortraitFeetY - introDy + breathY,
                           currAlpha, dim: 1.0f);
    }

    private void DrawSinglePortrait(PresentRect rect, PlayerCharacterInfo character,
                                    float centerX, float feetY, float alpha, float dim)
    {
        if (alpha <= 0.01f)
            return;

        PortraitImage? portrait = PortraitCache.Get(character.GetPortraitPath(_root.Config.BossArt));
        if (portrait == null)
        {
            UiDraw.TextCentered(this, rect, "（缺立绘）", centerX, feetY - 240, MediumFont, UiDraw.Gray, alpha);
            return;
        }

        float height = PortraitHeight;
        float width = portrait.Source.Size.X * (height / portrait.Source.Size.Y);
        const float maxW = 420f;
        if (width > maxW)
        {
            width = maxW;
            height = portrait.Source.Size.Y * (width / portrait.Source.Size.X);
        }

        var dest = UiDraw.Rect(rect, centerX - width / 2f, feetY - height, width, height);
        DrawTextureRectRegion(portrait.Texture, dest, portrait.Source,
                              new Color(dim, dim, dim, alpha));
    }

    /// <summary>左右切换箭头（支持鼠标点击）。</summary>
    private void DrawArrows(PresentRect rect, (int Alpha, float Dy) tint)
    {
        (int alpha, float dy) = tint;
        if (alpha <= 0)
            return;

        float a = alpha / 255f;
        float sway = MathF.Sin((float)_time * 4.0f) * 3f;
        Vector2 mouse = _root.Input.LogicalMouse;

        DrawChevron(rect, LeftArrowRect, -1, sway, LeftArrowRect.HasPoint(mouse), a, dy);
        DrawChevron(rect, RightArrowRect, 1, sway, RightArrowRect.HasPoint(mouse), a, dy);
    }

    private void DrawChevron(PresentRect rect, Rect2 box, int dir, float sway, bool hover, float alpha, float dy)
    {
        float cx = box.Position.X + box.Size.X / 2f + dir * sway;
        float cy = box.Position.Y + box.Size.Y / 2f - dy;
        Color col = hover
            ? new Color(1f, 1f, 1f, alpha)
            : new Color(_themeColor.R, _themeColor.G, _themeColor.B, 0.72f * alpha);
        float w = 10f;
        float h = 16f;
        Vector2 tip = UiDraw.P(rect, cx + dir * w * 0.5f, cy);
        Vector2 top = UiDraw.P(rect, cx - dir * w * 0.5f, cy - h);
        Vector2 bot = UiDraw.P(rect, cx - dir * w * 0.5f, cy + h);
        float stroke = Math.Max(1.5f, (hover ? 3.0f : 2.2f) * (float)rect.Scale);
        DrawPolyline(new[] { top, tip, bot }, col, stroke, true);
    }

    /// <summary>右侧东方风格自机性能情报卡。</summary>
    private void DrawDossierCard(PresentRect rect, PlayerCharacterInfo character, double ease,
                                 (int Alpha, float Dy) tint)
    {
        (int alpha, float dy) = tint;
        if (alpha <= 0)
            return;

        float a = alpha / 255f;
        float slideX = (float)((1.0 - ease) * 18.0);
        var panel = new Rect2(CardRect.Position.X + slideX, CardRect.Position.Y - dy,
                              CardRect.Size.X, CardRect.Size.Y);
        Color accent = ColorOf(character);
        Color brightAccent = new(Mathf.Lerp(accent.R, 1f, 0.25f),
                                 Mathf.Lerp(accent.G, 1f, 0.25f),
                                 Mathf.Lerp(accent.B, 1f, 0.25f));

        // 半透明和风墨蓝底板 + 左侧主题色竖条 + 细边与四角饰线
        UiDraw.FillRect(this, rect, panel.Position.X, panel.Position.Y, panel.Size.X, panel.Size.Y,
                        new Color(8f / 255f, 11f / 255f, 24f / 255f, 0.74f * a));
        UiDraw.FillRect(this, rect, panel.Position.X, panel.Position.Y, 4f, panel.Size.Y,
                        new Color(accent.R, accent.G, accent.B, 0.92f * a));
        UiDraw.OutlineRect(this, rect, panel.Position.X, panel.Position.Y, panel.Size.X, panel.Size.Y,
                           new Color(accent.R, accent.G, accent.B, 0.35f * a), 1f);
        DrawCornerTicks(rect, panel, new Color(brightAccent.R, brightAccent.G, brightAccent.B, 0.78f * a));

        CharacterDossier dossier = DossierOf(character.Key);
        float x = panel.Position.X + CardPadX;
        float right = panel.Position.X + panel.Size.X - CardPadX;
        float contentW = right - x;
        float y = panel.Position.Y + 16f;

        // 1) 称号 + 描边角色大名 + 右侧实机小人/自机弹预览
        UiDraw.Text(this, rect, dossier.Subtitle, x, y, TinyFont, brightAccent, a, width: contentW - 86f);
        DrawOutlinedText(rect, character.Label, x, y + 18f, LargeFont, UiDraw.White, Dim(accent, 0.35f), a);
        DrawSpritePreview(rect, character, right - 74f, y + 2f, accent, a);

        y += 66f;
        UiDraw.FillRect(this, rect, x, y, contentW, 1f, new Color(accent.R, accent.G, accent.B, 0.38f * a));
        y += 12f;

        // 2) 初始残机 / 初始符卡 / 高低速移速条
        DrawBasicStats(rect, character, x, y, contentW, brightAccent, a);
        y += 78f;

        // 3) 射击形态（高速 / 低速 / 满火成长）
        DrawSectionHeader(rect, "射击类型  SHOT TYPE", x, y, contentW, brightAccent, a);
        y += 22f;
        DrawTaggedLine(rect, "高速", dossier.HighShot, x, y, contentW, new Color(1f, 0.86f, 0.45f), UiDraw.White, a);
        y += 23f;
        DrawTaggedLine(rect, "低速", dossier.LowShot, x, y, contentW, new Color(0.55f, 0.90f, 1f), UiDraw.White, a);
        y += 23f;
        DrawTaggedLine(rect, "成长", dossier.Growth, x, y, contentW, new Color(0.68f, 0.92f, 0.68f),
                       new Color(0.84f, 0.88f, 0.94f), a);
        y += 30f;

        // 4) 职业被动（Skyblock Ability）
        DrawSectionHeader(rect, "职业被动  ABILITY", x, y, contentW, brightAccent, a);
        y += 22f;
        UiDraw.Text(this, rect, dossier.Ability1, x, y, SmallFont, UiDraw.White, a, width: contentW);
        y += 24f;
        UiDraw.Text(this, rect, dossier.Ability2, x, y, SmallFont, new Color(0.88f, 0.92f, 0.98f), a, width: contentW);
        y += 34f;

        // 5) 专属符卡（Spell Card 高亮框）
        float spellH = panel.Position.Y + panel.Size.Y - y - 16f;
        var spellBox = new Rect2(x, y, contentW, Math.Max(92f, spellH));
        UiDraw.FillRect(this, rect, spellBox.Position.X, spellBox.Position.Y, spellBox.Size.X, spellBox.Size.Y,
                        new Color(accent.R * 0.16f, accent.G * 0.16f, accent.B * 0.22f, 0.78f * a));
        UiDraw.OutlineRect(this, rect, spellBox.Position.X, spellBox.Position.Y, spellBox.Size.X, spellBox.Size.Y,
                           new Color(accent.R, accent.G, accent.B, 0.58f * a), 1.2f);
        UiDraw.FillRect(this, rect, spellBox.Position.X, spellBox.Position.Y, spellBox.Size.X, 2f,
                        new Color(brightAccent.R, brightAccent.G, brightAccent.B, 0.85f * a));

        float sx = spellBox.Position.X + 14f;
        float sw = spellBox.Size.X - 28f;
        UiDraw.Text(this, rect, "SPELL CARD  ·  自机符卡", sx, spellBox.Position.Y + 9f,
                    TinyFont, new Color(1f, 0.88f, 0.45f), a);
        DrawOutlinedText(rect, dossier.SpellName, sx, spellBox.Position.Y + 28f, MediumFont,
                         UiDraw.White, Dim(accent, 0.32f), a);
        UiDraw.Text(this, rect, dossier.SpellDesc, sx, spellBox.Position.Y + 58f,
                    SmallFont, new Color(0.88f, 0.92f, 0.98f), a, width: sw);
        UiDraw.Text(this, rect, dossier.SpellDeathNote, sx, spellBox.Position.Y + 80f,
                    TinyFont, new Color(0.68f, 0.75f, 0.86f), a, width: sw);
    }

    /// <summary>右侧标题区里的实机小人 + 自机弹预览小框。</summary>
    private void DrawSpritePreview(PresentRect rect, PlayerCharacterInfo character,
                                   float x, float y, Color accent, float alpha)
    {
        const float boxW = 74f;
        const float boxH = 56f;
        UiDraw.FillRect(this, rect, x, y, boxW, boxH, new Color(0f, 0f, 0f, 0.45f * alpha));
        UiDraw.OutlineRect(this, rect, x, y, boxW, boxH, new Color(accent.R, accent.G, accent.B, 0.42f * alpha), 1f);

        PortraitImage? idle = PortraitCache.Get(character.IdlePath);
        if (idle != null)
        {
            float bob = MathF.Sin((float)_time * 4.2f) * 2f;
            const float targetH = 44f;
            float w = idle.Source.Size.X * (targetH / idle.Source.Size.Y);
            if (w > 38f) w = 38f;
            var dst = UiDraw.Rect(rect, x + 22f - w / 2f, y + (boxH - targetH) / 2f + bob, w, targetH);
            DrawTextureRectRegion(idle.Texture, dst, idle.Source, new Color(1f, 1f, 1f, alpha));
        }

        Texture2D? bullet = AssetLibrary.LoadTexture(character.BulletPath);
        if (bullet != null)
        {
            float s = (float)rect.Scale;
            float bx = x + 54f;
            float by = y + boxH / 2f;
            Vector2 center = UiDraw.P(rect, bx, by);
            float size = 22f * s;
            float rot = -(float)(character.BulletAngle * Math.PI / 180.0);
            DrawSetTransform(center, rot, Vector2.One);
            DrawTextureRect(bullet, new Rect2(-size / 2f, -size / 2f, size, size), false,
                            new Color(1f, 1f, 1f, alpha));
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }

    private void DrawBasicStats(PresentRect rect, PlayerCharacterInfo character,
                                float x, float y, float width, Color accent, float alpha)
    {
        float half = width / 2f;

        // 残机 / 符卡图标行（原版 MC 红心与 SkyBlock 宝珠）
        UiDraw.Text(this, rect, "初期残机", x, y, TinyFont + 1, new Color(0.70f, 0.74f, 0.82f), alpha);
        DrawStatIcons(rect, _hudHeart, '♥', Math.Max(1, character.StartLives), x + 68f, y,
                      new Color(1f, 0.36f, 0.38f), alpha);

        UiDraw.Text(this, rect, "初期符卡", x + half, y, TinyFont + 1, new Color(0.70f, 0.74f, 0.82f), alpha);
        DrawStatIcons(rect, _hudBomb, '✿', Math.Max(1, character.StartBombs), x + half + 68f, y,
                      new Color(1f, 0.68f, 0.28f), alpha);

        // 高速 / 低速 数值进度条
        DrawSpeedBar(rect, "高速移动", character.SpeedNormal, 8.5, x, y + 26f, width, accent, alpha);
        DrawSpeedBar(rect, "低速移动", character.SpeedFocused, 3.0, x, y + 50f, width,
                     new Color(0.50f, 0.88f, 1f), alpha);
    }

    private void DrawStatIcons(PresentRect rect, Texture2D? tex, char fallback, int count,
                               float x, float y, Color color, float alpha)
    {
        if (tex == null)
        {
            string glyphs = new string(fallback, count);
            UiDraw.Text(this, rect, $"{glyphs}  ({count})", x, y - 1f, SmallFont + 1, color, alpha);
            return;
        }

        const float iconSize = 15f;
        const float gap = 2f;
        var tint = new Color(1f, 1f, 1f, alpha);
        for (int i = 0; i < count; i++)
            DrawTextureRect(tex, UiDraw.Rect(rect, x + i * (iconSize + gap), y + 1f, iconSize, iconSize), false, tint);
        UiDraw.Text(this, rect, $"({count})", x + count * (iconSize + gap) + 4f, y - 1f, SmallFont, color, alpha);
    }

    private void DrawSpeedBar(PresentRect rect, string label, double value, double maxVal,
                              float x, float y, float width, Color barColor, float alpha)
    {
        UiDraw.Text(this, rect, label, x, y, TinyFont + 1, new Color(0.72f, 0.76f, 0.84f), alpha);

        float barX = x + 68f;
        float barW = width - 114f;
        float barY = y + 4f;
        const float barH = 8f;
        float fill = (float)Math.Clamp(value / maxVal, 0.0, 1.0);

        UiDraw.FillRect(this, rect, barX, barY, barW, barH, new Color(1f, 1f, 1f, 0.10f * alpha));
        UiDraw.FillRect(this, rect, barX, barY, barW * fill, barH,
                        new Color(barColor.R, barColor.G, barColor.B, 0.88f * alpha));
        UiDraw.OutlineRect(this, rect, barX, barY, barW, barH, new Color(1f, 1f, 1f, 0.22f * alpha), 1f);

        string num = $"{value:0.0}";
        float numW = UiDraw.Measure(num, TinyFont + 1, (float)rect.Scale);
        UiDraw.Text(this, rect, num, x + width - numW, y, TinyFont + 1, UiDraw.White, alpha);
    }

    private void DrawSectionHeader(PresentRect rect, string title, float x, float y, float width,
                                   Color accent, float alpha)
    {
        string label = $"◆ {title}";
        UiDraw.Text(this, rect, label, x, y, TinyFont, accent, alpha);
        float labelW = UiDraw.Measure(label, TinyFont, (float)rect.Scale);
        float lineX = x + labelW + 10f;
        if (lineX < x + width)
            UiDraw.FillRect(this, rect, lineX, y + 7f, x + width - lineX, 1f,
                            new Color(accent.R, accent.G, accent.B, 0.30f * alpha));
    }

    private void DrawTaggedLine(PresentRect rect, string tag, string text, float x, float y, float width,
                                Color tagColor, Color textColor, float alpha)
    {
        UiDraw.FillRect(this, rect, x, y + 1f, 38f, 17f, new Color(tagColor.R, tagColor.G, tagColor.B, 0.18f * alpha));
        UiDraw.OutlineRect(this, rect, x, y + 1f, 38f, 17f, new Color(tagColor.R, tagColor.G, tagColor.B, 0.52f * alpha), 1f);
        UiDraw.TextCentered(this, rect, tag, x + 19f, y + 1f, TinyFont, tagColor, alpha);
        UiDraw.Text(this, rect, text, x + 46f, y, SmallFont, textColor, alpha, width: Math.Max(0f, width - 46f));
    }

    private void DrawCornerTicks(PresentRect rect, Rect2 box, Color color)
    {
        const float len = 10f;
        float x0 = box.Position.X, y0 = box.Position.Y;
        float x1 = x0 + box.Size.X, y1 = y0 + box.Size.Y;
        UiDraw.FillRect(this, rect, x1 - len, y0, len, 2f, color);
        UiDraw.FillRect(this, rect, x1 - 2f, y0, 2f, len, color);
        UiDraw.FillRect(this, rect, x1 - len, y1 - 2f, len, 2f, color);
        UiDraw.FillRect(this, rect, x1 - 2f, y1 - len, 2f, len, color);
    }

    /// <summary>底部横向 4 自机切换卡（支持鼠标点击切换 / 再次点击确定）。</summary>
    private void DrawBottomStrip(PresentRect rect, (int Alpha, float Dy) tint)
    {
        (int alpha, float dy) = tint;
        if (alpha <= 0)
            return;

        float a = alpha / 255f;
        Vector2 mouse = _root.Input.LogicalMouse;

        for (int i = 0; i < _keys.Count; i++)
        {
            string key = _keys[i];
            PlayerCharacterInfo info = PlayerCharacters.Get(key);
            CharacterDossier dossier = DossierOf(key);
            Color col = ColorOf(info);
            bool selected = i == _index;
            Rect2 hit = StripCardRect(i);
            bool hover = !selected && hit.HasPoint(mouse);

            float lift = selected ? -4f : (hover ? -2f : 0f);
            var draw = new Rect2(hit.Position.X, hit.Position.Y + lift - dy, hit.Size.X, hit.Size.Y);

            Color bg = selected
                ? new Color(col.R * 0.24f, col.G * 0.24f, col.B * 0.30f, 0.88f * a)
                : (hover
                    ? new Color(1f, 1f, 1f, 0.10f * a)
                    : new Color(8f / 255f, 10f / 255f, 20f / 255f, 0.72f * a));
            UiDraw.FillRect(this, rect, draw.Position.X, draw.Position.Y, draw.Size.X, draw.Size.Y, bg);

            Color border = selected
                ? new Color(col.R, col.G, col.B, 0.95f * a)
                : (hover ? new Color(0.7f, 0.74f, 0.82f, 0.65f * a) : new Color(0.28f, 0.30f, 0.38f, 0.65f * a));
            UiDraw.OutlineRect(this, rect, draw.Position.X, draw.Position.Y, draw.Size.X, draw.Size.Y,
                               border, selected ? 2f : 1f);

            if (selected)
                UiDraw.FillRect(this, rect, draw.Position.X, draw.Position.Y, draw.Size.X, 3f,
                                new Color(col.R, col.G, col.B, a));

            // 左侧圆形徽记
            float s = (float)rect.Scale;
            Vector2 badgeC = UiDraw.P(rect, draw.Position.X + 24f, draw.Position.Y + draw.Size.Y / 2f);
            DrawCircle(badgeC, 14f * s, new Color(0f, 0f, 0f, 0.6f * a));
            DrawArc(badgeC, 14f * s, 0f, Mathf.Tau, 28,
                    selected ? new Color(col.R, col.G, col.B, a) : new Color(col.R * 0.55f, col.G * 0.55f, col.B * 0.55f, a),
                    Math.Max(1f, 1.5f * s), true);
            string glyph = info.Initial();
            UiDraw.TextCentered(this, rect, glyph, draw.Position.X + 24f, draw.Position.Y + 17f,
                                SmallFont, selected ? col : Dim(col, 0.65f), a);

            // 名称 + 英文副标
            UiDraw.Text(this, rect, dossier.ShortZh, draw.Position.X + 46f, draw.Position.Y + 9f,
                        SmallFont + 2, selected ? UiDraw.White : new Color(0.62f, 0.66f, 0.74f), a);
            UiDraw.Text(this, rect, dossier.ShortEn, draw.Position.X + 46f, draw.Position.Y + 31f,
                        TinyFont - 1, selected ? col : new Color(0.45f, 0.48f, 0.56f), a);
        }
    }

    private void DrawConfirm(PresentRect rect, (int Alpha, float Dy) tint)
    {
        (int alpha, float dy) = tint;
        if (alpha <= 0)
            return;

        float a = alpha / 255f;
        var draw = new Rect2(ConfirmBtn.Position.X, ConfirmBtn.Position.Y - dy, ConfirmBtn.Size.X, ConfirmBtn.Size.Y);
        bool hover = ConfirmBtn.HasPoint(_root.Input.LogicalMouse);
        float pulse = 0.75f + 0.25f * MathF.Sin((float)_time * 4.2f);

        Color fill = hover
            ? new Color(_themeColor.R * 0.34f, _themeColor.G * 0.34f, _themeColor.B * 0.42f, 0.92f * a)
            : new Color(12f / 255f, 16f / 255f, 30f / 255f, 0.88f * a);
        Color edge = hover
            ? new Color(1f, 0.96f, 0.72f, a)
            : new Color(_themeColor.R, _themeColor.G, _themeColor.B, (0.65f + 0.3f * pulse) * a);

        UiDraw.FillRect(this, rect, draw.Position.X, draw.Position.Y, draw.Size.X, draw.Size.Y, fill);
        UiDraw.OutlineRect(this, rect, draw.Position.X, draw.Position.Y, draw.Size.X, draw.Size.Y, edge, hover ? 2.2f : 1.5f);

        UiDraw.TextCentered(this, rect, "出 征", draw.Position.X + draw.Size.X / 2f, draw.Position.Y + 8f,
                            MediumFont, hover ? UiDraw.Yellow : UiDraw.White, a);
        UiDraw.TextCentered(this, rect, "Z / Enter", draw.Position.X + draw.Size.X / 2f, draw.Position.Y + 33f,
                            TinyFont - 1, new Color(0.70f, 0.75f, 0.84f), a);
    }

    private void DrawHint(PresentRect rect, (int Alpha, float Dy) tint)
    {
        (int alpha, float dy) = tint;
        if (alpha <= 0)
            return;

        float a = alpha / 255f;
        string hint = _extra
            ? "← / → / 滚轮 切换自机    Z / Enter 确定    Esc / X 返回    ※ Ex 面禁用装备，仅机体原生能力生效"
            : "← / → / ↑ / ↓ / 滚轮 切换自机    点击底部卡片或左右箭头切换    Z / Enter 确定    Esc / X 返回";
        UiDraw.TextCentered(this, rect, hint, DisplayOptions.LogicalWidth / 2f, HintY - dy,
                            TinyFont + 1, _extra ? new Color(1f, 0.88f, 0.50f) : new Color(0.62f, 0.66f, 0.74f), a);
    }

    /// <summary>经典东方风描边文字（四向偏移描边 + 亮色本体）。</summary>
    private void DrawOutlinedText(PresentRect rect, string text, float x, float y, int size,
                                  Color fill, Color outline, float alpha)
    {
        const float o = 1.5f;
        UiDraw.Text(this, rect, text, x - o, y, size, outline, alpha);
        UiDraw.Text(this, rect, text, x + o, y, size, outline, alpha);
        UiDraw.Text(this, rect, text, x, y - o, size, outline, alpha);
        UiDraw.Text(this, rect, text, x, y + o, size, outline, alpha);
        UiDraw.Text(this, rect, text, x + 2f, y + 2f, size, new Color(0f, 0f, 0f), alpha * 0.65f);
        UiDraw.Text(this, rect, text, x, y, size, fill, alpha);
    }

    private static CharacterDossier DossierOf(string key) => PlayerShotSpec.Normalize(key) switch
    {
        "mage" => new(
            "地下城魔导士  ·  Dungeon Mage",
            "RCM 宽翼穿透冰镰 + 引导蝙蝠 + 3 道烟花射线",
            "LCM 收起双翼，射线合流增伤 ×1.12 集中穿透",
            "Power 1.00~4.00：子机逐档增至 5 路，射线 CD 缩至 10 帧且满火 +10% 伤",
            "• 冷却缩减：装备的 C 技能每面可用次数 +1",
            "• 魔力汲取：低速擦弹满 250 返还 1B（每面限 2 次）",
            "神剑「Wither Impact」",
            "Hyperion 锁敌三连瞬移清弹，结束后附带 45 帧护盾",
            "决死强化：升级为 5 连斩，爆发更高、覆盖更广",
            "魔法使", "MAGE"),
        "archer" => new(
            "地下城神射手  ·  Dungeon Archer",
            "5 弹道高伤扇形箭，非中路箭命中可弹射 1 次",
            "弹道大幅收束，持续命中叠狙击专注（最高 +20%）",
            "Power 1.00~4.00：箭阵逐档增至 5 路，双发率升至 45%、爆炸箭 1.5s/发",
            "• Double Shot：25%~45% 概率 2 帧后追加连射",
            "• Bouncy & Explosive：箭矢弹射清杂 + 爆炸箭溅射",
            "「Salvation」",
            "Terminator 专属红色贯穿光束，蓄力短、单体最高",
            "决死强化：蓄力仅 9 帧，光束持续更久且帧伤提升",
            "弓手", "ARCHER"),
        "tank" => new(
            "地下城重装壁垒  ·  Dungeon Tank",
            "3 路平行穿透投斧（AOTS）+ 2 列追踪副弹",
            "双侧飞斧向中轴微收聚点，稳健穿透压制",
            "Power 1.00~4.00：飞斧与追踪鞭逐档平滑扩展至 3+3 全速阵型",
            "• AOTS 叠伤：飞斧连续命中叠 10 层，最高 ×1.65",
            "• 石盾 & 宽决死：石盾免死反震（无伤收 2 卡重铸）",
            "「Soul Whip」",
            "起手近身消弹并全场甩鞭清场，高覆盖稳健解围",
            "决死特性：36 帧超宽窗口，仅耗 1B 发动常规鞭幕",
            "重装", "TANK"),
        _ => new(
            "冰焰圣装流派  ·  Frozen Blaze + Blaze Pet",
            "3 路冰箭齐射 + 2 列自动追踪副弹，稳健游击",
            "冰箭收束增伤 +30%，冰焰光环扩大至 88px",
            "Power 1.00~4.00：冰箭与烈焰宠逐档扩至 3+3 全速，满火光环 96px",
            "• 冰焰光环：每 0.2s 灼烧近敌并压慢敌弹 12%",
            "• Bling Armor：正篇正向装备词条 ×1.20（Ex 无效）",
            "霜焰「Absolute Zero」",
            "冻结全屏敌弹，随后 3 波全屏霜焰环粉碎弹幕",
            "决死强化：延长冻结并释放 4 波全屏霜焰冲击环",
            "冰焰", "FROZEN BLAZE"),
    };

    private static double EaseOutCubic(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return 1.0 - Math.Pow(1.0 - t, 3.0);
    }

    private static Color ColorOf(PlayerCharacterInfo info) =>
        new(info.ColorR / 255f, info.ColorG / 255f, info.ColorB / 255f);

    private static Color Dim(Color color, float factor) =>
        new(color.R * factor, color.G * factor, color.B * factor);
}

/// <summary>立绘：按内容裁掉透明边（min_alpha=8）后的纹理与源矩形。</summary>
public sealed class PortraitImage
{
    public Texture2D Texture = null!;
    public Rect2I Source;
    public float Height => Source.Size.Y;
}

/// <summary>
/// 立绘缓存：源版 _portrait() 的做法是「按内容包围盒裁剪 → 等比缩放到目标高度」。
/// 这里把裁剪后的子图单独建成纹理，绘制时整张缩放，不做逐帧裁切。
/// </summary>
public static class PortraitCache
{
    private static readonly Dictionary<string, PortraitImage?> Cache = new();

    public static PortraitImage? Get(string relativePath)
    {
        if (Cache.TryGetValue(relativePath, out PortraitImage? cached))
            return cached;

        using Image? image = AssetLibrary.LoadImage(relativePath);
        PortraitImage? result = null;

        if (image != null)
        {
            image.Convert(Image.Format.Rgba8);
            Rect2I bbox = BoundingRect(image, 8);
            if (bbox.Size.X > 0 && bbox.Size.Y > 0)
            {
                using Image cropped = image.GetRegion(bbox);
                if (!cropped.HasMipmaps())
                    cropped.GenerateMipmaps();
                result = new PortraitImage
                {
                    Texture = ImageTexture.CreateFromImage(cropped),
                    Source = new Rect2I(0, 0, cropped.GetWidth(), cropped.GetHeight()),
                };
            }
        }

        Cache[relativePath] = result;
        return result;
    }

    /// <summary>透明边包围盒（alpha &gt; minAlpha 的最小矩形）。</summary>
    private static Rect2I BoundingRect(Image image, int minAlpha)
    {
        int width = image.GetWidth();
        int height = image.GetHeight();
        byte[] data = image.GetData();
        int stride = width * 4;
        int left = width, top = height, right = -1, bottom = -1;

        for (int y = 0; y < height; y++)
        {
            int rowStart = y * stride;
            for (int x = 0; x < width; x++)
            {
                if (data[rowStart + x * 4 + 3] <= minAlpha)
                    continue;

                if (x < left) left = x;
                if (x > right) right = x;
                if (y < top) top = y;
                if (y > bottom) bottom = y;
            }
        }

        if (right < left || bottom < top)
            return new Rect2I(0, 0, 0, 0);
        return new Rect2I(left, top, right - left + 1, bottom - top + 1);
    }
}
