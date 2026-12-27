using System;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Game.Rendering;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 战斗框内的 Boss 本体。常规形态在逻辑坐标附近轻微上下浮动。
/// </summary>
public sealed partial class BossBody : Node2D
{
    internal const double NormalHeight = BossEntity.AreaHeight / 5.0;
    private const double HoverAmplitude = 5.0;
    private const double HoverSpeed = 2.2;

    private Sprite2D? _sprite;
    private BossMagicCircle? _magicCircle;
    private BossBattleSprites? _battleSprites;
    private BossBattleAnimation? _animation;
    private bool _showBattlePoses;
    private Texture2D? _baseTexture;
    private double _spriteHeight;
    private bool _canHover;
    private double _defeatDialogueTime;
    private float _revivalProgress = -1f;

    internal (Texture2D Texture, double Height)? DisplayArt =>
        _sprite?.Texture is { } texture ? (texture, _spriteHeight) : null;

    /// <summary>
    /// 源版 `_hide_body_after_death`：击破演出开始后本体永久不再绘制
    /// （演出层自己会把立绘画完，两者同时出现会「双影」）。
    /// </summary>
    private bool _hidden;

    public void HideBody()
    {
        _hidden = true;
        Visible = false;
        if (_magicCircle != null)
            _magicCircle.Visible = false;
    }

    internal void Bind(BossEntity boss, string relativePath, string maskPath, double spriteHeight, BossBattleSprites? battleSprites)
    {
        _magicCircle = new BossMagicCircle { Name = "BossMagicCircle" };
        AddChild(_magicCircle);

        _sprite = new Sprite2D
        {
            Centered = true,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        AddChild(_sprite);
        _battleSprites = battleSprites;
        _animation = battleSprites?.CreateAnimation();
        SetArt(boss, relativePath, maskPath, spriteHeight);
    }

    public void SetArt(BossEntity boss, string relativePath, string maskPath, double maskHeight, double? specialHeight = null,
                       bool showBattlePoses = true)
    {
        if (_sprite == null)
            return;

        _baseTexture = BossSprites.Texture(relativePath, trim: specialHeight == null);
        _spriteHeight = specialHeight ?? NormalHeight;
        _canHover = specialHeight == null && _battleSprites?.CanHover != false;
        _showBattlePoses = showBattlePoses;
        RefreshTexture(boss, resize: true);

        // 血环跟随显示尺寸，命中判定仍按此战的配置尺寸计算。
        Texture2D? bounds = _baseTexture ?? _sprite.Texture;
        boss.SpriteHalfExtent = bounds == null
            ? 0.0 : Math.Max(bounds.GetWidth() * _spriteHeight / bounds.GetHeight(), _spriteHeight) * 0.5;
        boss.Mask = BossSprites.Mask(maskPath, specialHeight ?? maskHeight);
    }

    private void RefreshTexture(BossEntity boss, bool resize = false)
    {
        Texture2D? pose = _showBattlePoses ? _animation?.ForBoss(boss) : null;
        ApplyTexture(pose ?? _baseTexture, resize);
    }

    private void ApplyTexture(Texture2D? texture, bool resize = false)
    {
        if (!resize && _sprite!.Texture == texture)
            return;

        _sprite!.Texture = texture;
        if (texture != null)
        {
            float scale = (float)(_spriteHeight / texture.GetHeight());
            _sprite.Scale = new Vector2(scale, scale);
        }
        QueueRedraw();
    }

    internal void RefreshDefeatDialogue(BossEntity boss, double dt)
    {
        if (_animation == null || _sprite == null)
            return;

        _defeatDialogueTime += dt;
        double hover = _canHover ? Math.Sin(_defeatDialogueTime * HoverSpeed) * HoverAmplitude : 0.0;
        Position = new Vector2((float)boss.X, (float)(boss.Y + hover));
        ApplyTexture(_animation.IdleAt(_defeatDialogueTime));
        Visible = true;
    }

    public void Refresh(BossEntity boss)
    {
        double hover = _canHover && !boss.Entering && boss.Phase != BossPhase.Escaping
            ? Math.Sin(boss.VisualTime * HoverSpeed) * HoverAmplitude
            : 0.0;
        Position = new Vector2((float)boss.X, (float)(boss.Y + hover));

        bool visible = !_hidden && boss.Alive;
        Visible = visible;
        if (_sprite == null)
            return;

        if (_showBattlePoses && _battleSprites != null && boss.Alive)
            RefreshTexture(boss);

        bool reviving = visible && boss.CombatEnabled && boss.Phase == BossPhase.Reviving;
        _magicCircle?.Refresh(boss, visible && !reviving);
        _sprite.Visible = !reviving;
        if (reviving)
        {
            _revivalProgress = 1f - boss.ReviveTimer / (float)Math.Max(1, boss.ReviveDuration);
            QueueRedraw();
        }
        else if (_revivalProgress >= 0)
        {
            _revivalProgress = -1f;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_sprite?.Texture is not { } texture)
            return;
        if (_revivalProgress < 0)
        {
            BossSprites.DrawGlow(this, texture, Vector2.Zero, (float)_spriteHeight);
            return;
        }

        const int columns = 6;
        const int rows = 8;
        Vector2 sourceSize = texture.GetSize();
        Vector2 sourceCell = sourceSize / new Vector2(columns, rows);
        Vector2 scale = _sprite.Scale;
        Vector2 cell = sourceCell * scale;
        float spread = Mathf.Sin(Mathf.Pi * Mathf.Pow(_revivalProgress, 0.64f));
        var tint = new Color(1f, 1f - 0.24f * spread, 1f, 1f - 0.55f * spread);
        for (int row = 0; row < rows; row++)
        for (int col = 0; col < columns; col++)
        {
            Vector2 origin = sourceCell * new Vector2(col, row);
            Vector2 offset = (origin + sourceCell / 2 - sourceSize / 2) * scale;
            Vector2 scatter = offset.Normalized() * (36 + (row * 17 + col * 23) % 38);
            DrawTextureRectRegion(texture, new Rect2(offset - cell / 2 + scatter * spread, cell),
                new Rect2(origin, sourceCell), tint);
        }
    }

    /// <summary>
    /// 东方原作风格 Boss 魔法阵：符卡宣言时的收缩聚能环 + 符卡期间持续在 Boss 身后旋转的透视六芒星魔法阵。
    /// </summary>
    private sealed partial class BossMagicCircle : Node2D
    {
        private float _spellAlpha;
        private double _visualTime;
        private bool _bannerActive;
        private float _bannerFrame;
        private Color _bossColor = Colors.White;

        public BossMagicCircle()
        {
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        }

        public void Refresh(BossEntity boss, bool bossVisible)
        {
            bool activeSpell = bossVisible && boss.Alive && boss.Phase == BossPhase.Spell;
            _spellAlpha = activeSpell
                ? Mathf.Min(1f, _spellAlpha + 1f / 14f)
                : Mathf.Max(0f, _spellAlpha - 1f / 18f);

            _visualTime = boss.VisualTime;
            _bannerActive = bossVisible && boss.Alive && boss.SpellBannerActive;
            _bannerFrame = boss.SpellBannerTimer;
            _bossColor = new Color(boss.Color.R / 255f, boss.Color.G / 255f, boss.Color.B / 255f);

            bool show = _spellAlpha > 0.01f || (_bannerActive && _bannerFrame <= 28f);
            Visible = show;
            if (show)
                QueueRedraw();
        }

        public override void _Draw()
        {
            // A. 开符瞬间向 Boss 收缩的聚能光环与光束（0..28 帧）
            if (_bannerActive && _bannerFrame <= 28f)
            {
                DrawContractingRing(_bannerFrame, 22f, 280f, 40f, 0.85f, 2.5f);
                if (_bannerFrame >= 4f)
                    DrawContractingRing(_bannerFrame - 4f, 22f, 230f, 34f, 0.60f, 1.8f);

                if (_bannerFrame <= 20f)
                {
                    float p = Mathf.Clamp(_bannerFrame / 20f, 0f, 1f);
                    float ease = 1f - (1f - p) * (1f - p);
                    float r = Mathf.Lerp(260f, 36f, ease);
                    float streakAlpha = Mathf.Clamp(_bannerFrame / 4f, 0f, 1f) * (1f - p) * 0.65f;
                    var streakColor = new Color(_bossColor.R * 0.5f + 0.5f, _bossColor.G * 0.5f + 0.5f, _bossColor.B * 0.5f + 0.5f, streakAlpha);
                    for (int i = 0; i < 8; i++)
                    {
                        float ang = i * (Mathf.Tau / 8f) + _bannerFrame * 0.03f;
                        var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                        DrawLine(dir * (r + 42f), dir * r, streakColor, 1.6f);
                    }
                }
            }

            // B. 符卡期间 Boss 身后常驻旋转魔法阵
            if (_spellAlpha <= 0.01f)
                return;

            float t = (float)_visualTime;
            float scale;
            float extraSpin = 0f;
            if (_bannerActive && _bannerFrame < 24f)
            {
                float bp = Mathf.Clamp(_bannerFrame / 24f, 0f, 1f);
                float easeOutCubic = 1f - Mathf.Pow(1f - bp, 3f);
                scale = Mathf.Lerp(0.15f, 1.0f, easeOutCubic);
                extraSpin = (1f - easeOutCubic) * 2.4f;
            }
            else
            {
                scale = 1f + 0.03f * Mathf.Sin(t * 2.2f);
            }

            float tiltY = 0.86f + 0.06f * Mathf.Sin(t * 1.4f);
            DrawSetTransform(Vector2.Zero, 0f, new Vector2(scale, scale * tiltY));

            float boost = _bannerActive ? 1f + 0.65f * Mathf.Clamp(1f - _bannerFrame / 32f, 0f, 1f) : 1f;
            float baseAlpha = Mathf.Clamp(_spellAlpha * 0.44f * boost, 0f, 1f);

            var mainColor = new Color(_bossColor.R, _bossColor.G, _bossColor.B, baseAlpha);
            var hiColor = new Color(_bossColor.R * 0.35f + 0.65f, _bossColor.G * 0.35f + 0.65f, _bossColor.B * 0.35f + 0.65f, baseAlpha * 0.85f);

            DrawArc(Vector2.Zero, 88f, 0f, Mathf.Tau, 72, mainColor, 1.8f, true);
            DrawArc(Vector2.Zero, 78f, 0f, Mathf.Tau, 72, hiColor, 1.1f, true);
            DrawArc(Vector2.Zero, 44f, 0f, Mathf.Tau, 48, mainColor, 1.3f, true);

            float rot = t * 0.55f + extraSpin;
            for (int i = 0; i < 24; i++)
            {
                float a = rot + i * (Mathf.Tau / 24f);
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                DrawLine(dir * 78f, dir * 88f, hiColor, 1.2f);
            }

            const float starR = 76f;
            for (int tri = 0; tri < 2; tri++)
            {
                float baseAngle = rot * (tri == 0 ? 1f : -0.7f) + tri * (Mathf.Pi / 3f);
                for (int i = 0; i < 3; i++)
                {
                    float a0 = baseAngle + i * (Mathf.Tau / 3f);
                    float a1 = baseAngle + (i + 1) * (Mathf.Tau / 3f);
                    Vector2 p0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * starR;
                    Vector2 p1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * starR;
                    DrawLine(p0, p1, mainColor, 1.5f);
                    if (tri == 0)
                        DrawCircle(p0, 2.6f, hiColor);
                    else
                        DrawCircle(p0, 2.6f, hiColor);
                }
            }

            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }

        private void DrawContractingRing(float elapsed, float duration, float fromR, float toR, float peakAlpha, float width)
        {
            if (elapsed < 0f || elapsed > duration)
                return;

            float p = Mathf.Clamp(elapsed / duration, 0f, 1f);
            float ease = 1f - (1f - p) * (1f - p);
            float r = Mathf.Lerp(fromR, toR, ease);
            float alpha = Mathf.Clamp(elapsed / 4f, 0f, 1f) * (1f - p) * peakAlpha;
            if (alpha <= 0.01f)
                return;

            DrawArc(Vector2.Zero, r, 0f, Mathf.Tau, 72,
                    new Color(_bossColor.R, _bossColor.G, _bossColor.B, alpha), width, true);
            DrawArc(Vector2.Zero, r, 0f, Mathf.Tau, 72,
                    new Color(1f, 1f, 1f, alpha * 0.55f), Math.Max(1f, width * 0.45f), true);
        }
    }
}

/// <summary>
/// Boss 的 HUD：血条、阶段血环、符卡名、符卡宣言横幅。
///
/// 这几件都在战斗区坐标系里画（血条贴顶、环跟着 Boss 走），
/// 所以不挂在 Boss 节点下面，而是独立一层。
/// </summary>
public sealed partial class BossHud : Node2D
{
    private const float HpBarTop = 10f;
    private const float HpBarHeight = 8f;
    private const float BossNameY = HpBarTop + HpBarHeight + 4f;
    private const float BannerDuration = 100f;
    private const float BannerFlyStart = 54f;
    private const float BannerFlyEnd = 82f;
    private const float HudSpellRightMargin = 8f;
    private const int HudSpellFontSize = 20;

    private static readonly Vector2[] SpellTitleQuad = new Vector2[4];
    private static readonly Color[] SpellTitleColors = new Color[4];

    // 源版 boss.py:RING_ARC_STEP = 4.0 —— 环按 4° 一个扇形分片填充。
    // 源版 `_ring_fill` 的相邻扇形是首尾相接的（b1 = b0 + step），本身没有缝隙；
    // RING_ARC_STEP 只是把弧切成小扇形的粒度。留一个显式的缺口常量，
    // 将来源版要改成带缝时分片规则能一次对上。
    private const double RingArcStepDeg = 4.0;
    private const double RingSectorGapDeg = 0.0;

    private static readonly Color RingBack = new(58 / 255f, 58 / 255f, 68 / 255f);

    // 每个扇形一个四边形；复用同一个数组避免每帧 90 次分配
    private readonly Vector2[] _ringQuad = new Vector2[4];

    private Sprite2D? _bannerSprite;
    private SpellBannerOverlay? _bannerOverlay;
    private string _bannerPath = string.Empty;
    private BossEntity? _boss;
    private bool _bannerVisible;

    private Node2D? _bannerParent;
    internal Vector2 BodyCenter { private get; set; }

    public void Bind(BossEntity boss, string spriteRelative, Node2D? bannerParent = null)
    {
        _boss = boss;
        _bannerPath = spriteRelative;
        _bannerParent = bannerParent;
    }

    public void Refresh()
    {
        if (_boss == null)
            return;

        // 横幅立绘按需创建（高度 648，受战斗区宽度约束）
        if (_boss.SpellBannerActive && _bannerSprite == null && _bannerPath.Length > 0)
        {
            double height = BossSprites.BannerHeight(_bannerPath);
            Texture2D? texture = BossSprites.Texture(_bannerPath);
            if (texture != null)
            {
                float scale = texture.GetHeight() > 0
                    ? (float)(height / texture.GetHeight())
                    : 1f;
                _bannerSprite = new Sprite2D
                {
                    Texture = texture,
                    Centered = true,
                    TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                    Scale = new Vector2(scale, scale),
                    ZIndex = 50,
                };
                (_bannerParent ?? this).AddChild(_bannerSprite);
            }
        }

        // 东方原作符卡展开：背景光带 + 立绘滑入 + 符卡名牌从右下飞往右上 HUD
        if (_boss.SpellBannerActive && _boss.Alive)
        {
            if (_bannerOverlay == null)
            {
                _bannerOverlay = new SpellBannerOverlay { Name = "SpellBannerOverlay", ZIndex = 49 };
                (_bannerParent ?? this).AddChild(_bannerOverlay);
            }
            _bannerOverlay.Sync(_boss);
        }
        else if (_bannerOverlay != null)
        {
            _bannerOverlay.Visible = false;
        }

        _bannerVisible = _boss.SpellBannerActive && _boss.Alive && _bannerSprite != null;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_boss == null)
            return;

        BossEntity boss = _boss;
        UpdateBanner(boss);

        bool drawBar = boss.CombatEnabled && boss.Alive && !boss.IsTimeSpellActive()
                       && !(boss.SmoothEntry && boss.Entering);
        if (drawBar)
        {
            DrawHpBar(boss);
            DrawRing(boss);
        }

        // 二面专属视觉：石守护者的石柱结界/堡垒/震荡环、末影龙的金核光环
        DrawStage2Effects(boss);
        DrawStage3Figures(boss);
        if (drawBar && Stage3Spells.GazeWarning(boss) is double angle)
        {
            var origin = new Vector2((float)boss.X, (float)boss.Y);
            var axis = Vector2.FromAngle((float)angle) * Stage3Spells.GazeLength;
            DrawDashedLine(origin - axis, origin + axis, new Color(.55f, .88f, 1, .75f), 1.4f, 8);
        }
        DrawWatcherExhibitionEffects(boss);
        DrawWatcherAbyssalIrisEffects(boss);
        DrawRevivalEffects(boss);
        DrawDreadlordEffects(boss);
        DrawIllusionEffects(boss);

        if (boss.Phase == BossPhase.Spell && boss.CurrentSpell != null
            && (!boss.SpellBannerActive || boss.SpellBannerTimer >= BannerFlyEnd))
        {
            DrawTouhouSpellTitle(this, boss.CurrentSpell.Name, ToColor(boss.Color),
                                 (float)BossEntity.AreaWidth - HudSpellRightMargin, BossNameY,
                                 1f, 1f, 0f);
        }
    }

    private void DrawStage3Figures(BossEntity boss)
    {
        foreach (Stage3Spells.Figure figure in Stage3Spells.Figures(boss))
        {
            var p = new Vector2((float)figure.X, (float)figure.Y);
            float radius = (float)figure.Height * 0.5f;
            float alpha = (float)figure.Opacity;
            Color color = Color.Color8(figure.Color.R, figure.Color.G, figure.Color.B);
            bool summoning = figure.Phase is Stage3Spells.FigurePhase.Summoning or Stage3Spells.FigurePhase.Reviving;
            if (alpha <= 0 && !summoning)
                continue;

            // 召唤物的光晕走普通混合，透明度沿半径渐隐。
            Texture2D glow = _figureGlow ??= new GradientTexture2D
            {
                Gradient = new Gradient
                {
                    Offsets = new[] { 0f, 0.5f, 1f },
                    Colors = new[] { new Color(1, 1, 1, 0.28f), new Color(1, 1, 1, 0.11f), new Color(1, 1, 1, 0f) },
                },
                Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new Vector2(0.5f, 0.5f),
                FillTo = new Vector2(1f, 0.5f),
            };
            float glowRadius = radius * 1.6f;
            var glowSize = new Vector2(glowRadius * 2, glowRadius * 2);
            DrawTextureRect(glow, new Rect2(p - glowSize / 2, glowSize), false,
                new Color(color, summoning ? 0.6f : alpha));
            if (summoning || figure.Warning)
            {
                Color ring = figure.Warning ? new Color(0.52f, 0.86f, 1, 0.9f) : color;
                float wave = (float)Math.Sin((boss.CurrentSpell?.Timer ?? 0) * 0.16);
                DrawArc(p, radius * (1.15f + wave * 0.12f), 0, Mathf.Tau, 36, ring, 1.5f, true);
                if (summoning)
                    DrawArc(p, radius * (1.45f - alpha * 0.3f), 0, Mathf.Tau, 36, color, 1, true);
            }

            if (figure.Sprite is { } path && BossSprites.Texture(path) is { } texture)
            {
                float width = (float)figure.Height * texture.GetWidth() / texture.GetHeight();
                var size = new Vector2(width, (float)figure.Height);
                DrawTextureRect(texture, new Rect2(p - size / 2, size), false, new Color(1, 1, 1, alpha));
            }
        }
    }

    private static GradientTexture2D? _figureGlow;

    private void DrawWatcherExhibitionEffects(BossEntity boss)
    {
        Stage3Spells.ExhibitionVisual? fx = Stage3Spells.ExhibitionFx(boss);
        if (fx == null)
            return;

        // 1) Watcher 指向本轮激活展品的翠绿注视连线
        foreach (Stage3Spells.ExhibitionTether tether in fx.Tethers)
        {
            float c = (float)tether.Charge;
            Vector2 p0 = new((float)tether.X0, (float)tether.Y0);
            Vector2 p1 = new((float)tether.X1, (float)tether.Y1);
            DrawLine(p0, p1, new Color(0.20f, 0.88f, 0.44f, 0.14f + 0.24f * c), 4.5f, true);
            DrawDashedLine(p0, p1, new Color(0.62f, 1.0f, 0.78f, 0.35f + 0.50f * c), 1.4f, 8f);
        }

        // 2) 四尊亡灵展品画廊座台与立绘
        foreach (Stage3Spells.ExhibitionPedestal ped in fx.Pedestals)
        {
            Vector2 center = new((float)ped.X, (float)ped.Y);
            float charge = (float)ped.Charge;
            float baseAlpha = ped.Active ? 0.96f : 0.48f;
            Color accent = Color.Color8(ped.Accent.R, ped.Accent.G, ped.Accent.B);
            Color emerald = new(0.22f, 0.90f, 0.46f, ped.Active ? 0.45f + 0.45f * charge : 0.22f);

            float frameR = 29f;
            DrawCircle(center, frameR * 1.12f, new Color(accent, ped.Active ? 0.10f + 0.14f * charge : 0.05f), true, -1, true);
            DrawArc(center, frameR, 0, Mathf.Tau, 32, new Color(accent, ped.Active ? 0.55f + 0.38f * charge : 0.24f), ped.Active ? 1.7f : 1.1f, true);
            DrawArc(center, frameR * 0.78f, 0, Mathf.Tau, 24, emerald, 1.0f, true);

            if (ped.Active && charge > 0.01f)
            {
                float shrinkR = Mathf.Lerp(frameR * 1.75f, frameR * 0.95f, charge);
                DrawArc(center, shrinkR, 0, Mathf.Tau, 32, new Color(0.55f, 1.0f, 0.78f, charge * 0.85f), 1.8f, true);
            }

            if (BossSprites.Texture(ped.Sprite) is { } texture)
            {
                float h = 46f;
                float w = h * texture.GetWidth() / Math.Max(1, texture.GetHeight());
                var size = new Vector2(w, h);
                DrawTextureRect(texture, new Rect2(center - size * 0.5f, size), false,
                    new Color(1f, 1f, 1f, baseAlpha));
            }
        }

        // 3) 寒霜长枪延迟折射前的轻盈方向提示线
        foreach (Stage3Spells.ExhibitionFoldHint hint in fx.FoldHints)
        {
            float t = (float)hint.Progress;
            Vector2 p = new((float)hint.X, (float)hint.Y);
            Vector2 dir = new(Mathf.Cos((float)hint.Angle), Mathf.Sin((float)hint.Angle));
            float len = Mathf.Lerp(8f, 24f, t);
            DrawLine(p, p + dir * len, new Color(0.28f, 0.96f, 0.62f, 0.35f + 0.55f * t), 1.5f, true);
        }

        // 4) 中场翠瞳玉蓄爆的缩圈预警
        foreach (Stage3Spells.ExhibitionIrisTelegraph tel in fx.Telegraphs)
        {
            float t = (float)tel.Progress;
            float dim = tel.Safe ? 1f : 0.28f;
            Vector2 center = new((float)tel.X, (float)tel.Y);
            float shrinkR = Mathf.Lerp(44f, 13f, t);

            DrawCircle(center, 24f, new Color(0.86f, 0.16f, 0.24f, (0.08f + 0.14f * t) * dim), true, -1, true);
            DrawArc(center, 24f, 0, Mathf.Tau, 28, new Color(0.94f, 0.26f, 0.34f, (0.30f + 0.50f * t) * dim), 1.4f, true);
            DrawArc(center, shrinkR, 0, Mathf.Tau, 32, new Color(0.26f, 0.94f, 0.50f, (0.45f + 0.50f * t) * dim), 1.9f, true);

            for (int k = 0; k < 4; k++)
            {
                float ang = (float)tel.Spin + k * (Mathf.Pi * 0.5f);
                Vector2 dir = new(Mathf.Cos(ang), Mathf.Sin(ang));
                DrawLine(center + dir * (shrinkR + 6f), center + dir * Math.Max(4f, shrinkR - 4f),
                    new Color(0.98f, 0.92f, 0.92f, (0.40f + 0.50f * t) * dim), 1.4f, true);
            }
        }

        // 5) 折返 / 折射 / 绽放瞬闪环
        foreach (Stage3Spells.ExhibitionFlash flash in fx.Flashes)
        {
            float t = (float)flash.Progress;
            float fade = 1f - t;
            float r = Mathf.Lerp(10f, 38f, 1f - fade * fade);
            Vector2 p = new((float)flash.X, (float)flash.Y);
            Color c = Color.Color8(flash.Color.R, flash.Color.G, flash.Color.B);
            DrawArc(p, r, 0, Mathf.Tau, 24, new Color(c, fade * 0.72f), 1.6f, true);
        }
    }

    private void DrawWatcherAbyssalIrisEffects(BossEntity boss)
    {
        Stage5Spells.AbyssalIrisVisual? fx = Stage5Spells.AbyssalIrisFx(boss);
        if (fx == null)
            return;

        // 巨瞳本体完全由真实弹幕拼合，此处仅画极简环境辅助（血穹裂隙、注视丝线与折射微光）
        float canopyY = (float)fx.CanopyY;
        DrawLine(new Vector2(18f, canopyY), new Vector2((float)BossEntity.AreaWidth - 18f, canopyY),
            new Color(0.92f, 0.16f, 0.24f, 0.14f), 5.0f, true);
        DrawDashedLine(new Vector2(18f, canopyY), new Vector2((float)BossEntity.AreaWidth - 18f, canopyY),
            new Color(0.96f, 0.28f, 0.34f, 0.38f), 1.3f, 10f);

        Vector2 bossPos = new((float)fx.BossX, (float)fx.BossY);
        Vector2 eyeCenter = new((float)fx.EyeX, (float)fx.EyeY);
        Vector2 tetherEnd = eyeCenter + new Vector2(0f, -(float)(fx.Radius * fx.Openness));
        DrawLine(bossPos, tetherEnd, new Color(0.88f, 0.22f, 0.32f, 0.14f), 2.5f, true);
        DrawDashedLine(bossPos, tetherEnd, new Color(0.28f, 0.92f, 0.52f, 0.28f), 1.1f, 8f);

        foreach (Stage5Spells.IrisGlint glint in fx.Glints)
        {
            float t = (float)glint.Progress;
            float fade = 1f - t;
            float r = Mathf.Lerp(8f, 32f, 1f - fade * fade);
            Vector2 p = new((float)glint.X, (float)glint.Y);
            Color c = Color.Color8(glint.Color.R, glint.Color.G, glint.Color.B);
            DrawArc(p, r, 0, Mathf.Tau, 22, new Color(c, fade * 0.62f), 1.4f, true);
        }
    }

    private void DrawRevivalEffects(BossEntity boss)
    {
        Stage3Spells.RevivalVisual? fx = Stage3Spells.RevivalFx(boss);
        if (fx == null)
            return;

        // 1) 落墓魂核的招魂符印与向上升腾预告
        foreach (Stage3Spells.RevivalGrave grave in fx.Graves)
        {
            float t = (float)grave.Progress;
            float dim = grave.Safe ? 1f : 0.28f;
            var center = new Vector2((float)grave.X, (float)grave.Y);
            float shrinkR = Mathf.Lerp(36f, 13f, t);

            Color jade = new(0.24f, 0.92f, 0.48f, (0.30f + 0.55f * t) * dim);
            Color ghost = new(0.26f, 0.92f, 0.88f, (0.35f + 0.55f * t) * dim);

            DrawCircle(center, 22f, new Color(0.14f, 0.58f, 0.34f, (0.10f + 0.14f * t) * dim), true, -1, true);
            DrawArc(center, 22f, 0, Mathf.Tau, 28, jade, 1.3f, true);
            DrawArc(center, shrinkR, 0, Mathf.Tau, 32, ghost, 1.7f, true);

            // 向上升腾的双尖箭纹，直觉提示“破土向上喷泉”
            float lift = t * 14f;
            for (int row = 0; row < 2; row++)
            {
                float yOff = -16f - row * 10f - lift;
                float w = 8f - row * 1.5f;
                Vector2 tip = center + new Vector2(0f, yOff - 5f);
                DrawPolyline(new[]
                {
                    center + new Vector2(-w, yOff),
                    tip,
                    center + new Vector2(w, yOff),
                }, new Color(ghost, (0.35f + 0.50f * t) * (1f - row * 0.25f) * dim), 1.5f, true);
            }
        }

        // 2) 破土复生瞬间的幽绿魂环涟漪
        foreach (Stage3Spells.RevivalBurst burst in fx.Bursts)
        {
            float t = (float)burst.Progress;
            float ease = 1f - (1f - t) * (1f - t);
            float fade = 1f - t;
            var center = new Vector2((float)burst.X, (float)burst.Y);

            DrawArc(center, Mathf.Lerp(14f, 68f, ease), 0, Mathf.Tau, 32,
                new Color(0.24f, 0.92f, 0.48f, fade * 0.72f), 1.8f, true);
            DrawArc(center, Mathf.Lerp(10f, 44f, ease), 0, Mathf.Tau, 24,
                new Color(0.32f, 0.96f, 0.92f, fade * 0.60f), 1.3f, true);
            DrawLine(center + new Vector2(0f, 6f), center + new Vector2(0f, -Mathf.Lerp(18f, 76f, ease)),
                new Color(0.55f, 1.0f, 0.85f, fade * 0.55f), 2.0f, true);
        }
    }

    private void DrawDreadlordEffects(BossEntity boss)
    {
        Stage3Spells.DreadlordVisual? fx = Stage3Spells.DreadlordFx(boss);
        if (fx == null)
            return;

        // 1) 凋灵魔颅的暗影尾迹
        foreach (Stage3Spells.DreadlordTrail trail in fx.Trails)
        {
            float a = (float)trail.Alpha;
            float r = (trail.Heavy ? 10f : 8f) * a;
            var pos = new Vector2((float)trail.X, (float)trail.Y);
            DrawCircle(pos, r, new Color(0.55f, 0.25f, 0.82f, a * 0.30f), true, -1, true);
            DrawCircle(pos, r * 0.45f, new Color(0.32f, 0.88f, 0.96f, a * 0.36f), true, -1, true);
        }

        // 2) Boss 两侧展开的死灵术印
        foreach (Stage3Spells.DreadlordSigil sigil in fx.Sigils)
        {
            float a = (float)sigil.Alpha;
            float charge = (float)sigil.Charge;
            float radius = 24f - charge * 5f;
            var center = new Vector2((float)sigil.X, (float)sigil.Y);
            Color purple = new(0.72f, 0.32f, 0.94f, a * (0.55f + 0.35f * charge));
            Color cyan = new(0.35f, 0.92f, 0.98f, a * (0.35f + 0.55f * charge));

            DrawCircle(center, radius * 1.15f, new Color(0.40f, 0.14f, 0.62f, a * 0.14f), true, -1, true);
            DrawArc(center, radius, 0, Mathf.Tau, 32, purple, 1.6f, true);
            DrawArc(center, radius * 0.62f, 0, Mathf.Tau, 24, cyan, 1.2f, true);

            // 双交错三角（六芒术式）
            for (int tri = 0; tri < 2; tri++)
            {
                float rot = (float)sigil.Rotation + tri * Mathf.Pi / 3f;
                Vector2[] pts = new Vector2[4];
                for (int k = 0; k < 4; k++)
                {
                    float ang = rot + (k % 3) * (Mathf.Tau / 3f);
                    pts[k] = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (radius * 0.94f);
                }
                DrawPolyline(pts, tri == 0 ? purple : cyan, 1.1f, true);
            }

            if (charge > 0.01f)
                DrawArc(center, radius * (1.85f - 0.85f * charge), 0, Mathf.Tau, 28,
                    new Color(0.55f, 0.95f, 1.0f, a * charge * 0.85f), 1.6f, true);
        }

        // 3) 魔颅刹停蓄爆的缩圈预警（清晰、不遮挡弹体）
        foreach (Stage3Spells.DreadlordTelegraph tel in fx.Telegraphs)
        {
            float t = (float)tel.Progress;
            float maxR = tel.Heavy ? 54f : 44f;
            float minR = tel.Heavy ? 15f : 13f;
            float shrinkR = Mathf.Lerp(maxR, minR, t);
            var center = new Vector2((float)tel.X, (float)tel.Y);

            DrawCircle(center, maxR * 0.58f,
                new Color(0.46f, 0.16f, 0.72f, 0.08f + 0.14f * t), true, -1, true);
            DrawArc(center, maxR * 0.58f, 0, Mathf.Tau, 32,
                new Color(0.76f, 0.34f, 0.96f, 0.25f + 0.45f * t), 1.3f, true);
            DrawArc(center, shrinkR, 0, Mathf.Tau, 36,
                new Color(0.45f, 0.94f, 1.0f, 0.45f + 0.55f * t), tel.Heavy ? 2.2f : 1.8f, true);

            for (int k = 0; k < 4; k++)
            {
                float ang = (float)tel.Rotation + k * (Mathf.Pi * 0.5f);
                Vector2 dir = new(Mathf.Cos(ang), Mathf.Sin(ang));
                DrawLine(center + dir * (shrinkR + 7f), center + dir * Math.Max(4f, shrinkR - 4f),
                    new Color(0.95f, 0.85f, 1.0f, 0.45f + 0.50f * t), 1.5f, true);
            }
        }

        // 4) 暗影绽放引爆涟漪
        foreach (Stage3Spells.DreadlordRipple ripple in fx.Ripples)
        {
            float t = (float)ripple.Progress;
            float ease = 1f - (1f - t) * (1f - t);
            float fade = 1f - t;
            float outerR = Mathf.Lerp(16f, ripple.Heavy ? 104f : 84f, ease);
            float innerR = Mathf.Lerp(10f, ripple.Heavy ? 72f : 56f, ease);
            var center = new Vector2((float)ripple.X, (float)ripple.Y);

            DrawArc(center, outerR, 0, Mathf.Tau, 40,
                new Color(0.78f, 0.32f, 0.98f, fade * 0.72f), ripple.Heavy ? 2.4f : 1.9f, true);
            DrawArc(center, innerR, 0, Mathf.Tau, 32,
                new Color(0.38f, 0.94f, 1.0f, fade * 0.62f), 1.4f, true);
        }
    }

    private void DrawIllusionEffects(BossEntity boss)
    {
        Stage3Spells.IllusionVisual? fx = Stage3Spells.IllusionFx(boss);
        if (fx == null)
            return;

        // 1) 极简中轴镜光（仅在齐刹与对折瞬间柔和亮起，平时几乎隐身不抢弹幕视线）
        if (fx.Axis is { } axis)
        {
            float x = (float)axis.X;
            float energy = (float)axis.Energy;
            float pulse = (float)axis.Pulse;
            float alpha = 0.08f + energy * 0.45f + pulse * 0.55f;
            Color accent = Color.Color8(axis.Accent.R, axis.Accent.G, axis.Accent.B);

            DrawLine(new Vector2(x, 0f), new Vector2(x, (float)BossEntity.AreaHeight),
                new Color(accent, alpha * 0.32f), 5f + energy * 6f + pulse * 10f, true);
            DrawLine(new Vector2(x, 0f), new Vector2(x, (float)BossEntity.AreaHeight),
                new Color(1f, 1f, 1f, Math.Min(0.90f, alpha * 0.80f)), 1.2f + energy * 1.0f, true);
        }

        // 2) 左右两尊对称七彩魔术虚影
        Texture2D? bonzoTex = BossSprites.Texture(_bannerPath);
        foreach (Stage3Spells.IllusionPhantom phantom in fx.Phantoms)
        {
            var center = new Vector2((float)phantom.X, (float)phantom.Y);
            float alpha = (float)phantom.Alpha;
            float r = 34f;
            Color accent = Color.Color8(phantom.Accent.R, phantom.Accent.G, phantom.Accent.B);

            DrawCircle(center, r * 1.10f, new Color(accent, alpha * 0.14f), true, -1, true);
            DrawArc(center, r, 0, Mathf.Tau, 32, new Color(accent, alpha * 0.72f), 1.5f, true);

            float rot = (float)phantom.Spin;
            Vector2[] diamond = new Vector2[5];
            for (int k = 0; k < 5; k++)
            {
                float ang = rot + (k % 4) * (Mathf.Pi * 0.5f);
                diamond[k] = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (r * 1.08f);
            }
            DrawPolyline(diamond, new Color(accent, alpha * 0.65f), 1.3f, true);

            if (bonzoTex != null)
            {
                float h = 72f;
                float w = h * bonzoTex.GetWidth() / Math.Max(1, bonzoTex.GetHeight());
                var size = new Vector2(w, h);
                DrawTextureRect(bonzoTex, new Rect2(center - size * 0.5f, size), false,
                    new Color(0.78f + accent.R * 0.22f, 0.78f + accent.G * 0.22f, 0.78f + accent.B * 0.22f, alpha * 0.48f));
            }
        }

        // 3) 齐刹 18 帧期间的极简折向丝线
        foreach (Stage3Spells.IllusionFoldHint hint in fx.FoldHints)
        {
            float t = (float)hint.Progress;
            Vector2 p = new((float)hint.X, (float)hint.Y);
            float len = Mathf.Lerp(8f, 24f, t);
            Color col = Color.Color8(hint.Color.R, hint.Color.G, hint.Color.B);
            Vector2 dir = new(Mathf.Cos((float)hint.Angle), Mathf.Sin((float)hint.Angle));
            DrawLine(p, p + dir * len, new Color(col, 0.35f + 0.55f * t), 1.5f, true);
        }

        // 4) 轻盈七彩瞬闪环
        foreach (Stage3Spells.IllusionFlash flash in fx.Flashes)
        {
            float t = (float)flash.Progress;
            float fade = 1f - t;
            float r = Mathf.Lerp(8f, 22f, 1f - fade * fade);
            var p = new Vector2((float)flash.X, (float)flash.Y);
            Color c = Color.Color8(flash.Color.R, flash.Color.G, flash.Color.B);
            DrawArc(p, r, 0, Mathf.Tau, 18, new Color(c, fade * 0.65f), 1.4f, true);
        }
    }

    // ---- 二面专属视觉（源版 _draw_core_aura）----
    private static readonly Color SuperGold = new(255 / 255f, 220 / 255f, 120 / 255f);
    private static readonly Color SuperGoldDim = new(255 / 255f, 186 / 255f, 72 / 255f);
    private static readonly Color SuperWhite = new(255 / 255f, 252 / 255f, 230 / 255f);

    private void DrawStage2Effects(BossEntity boss)
    {
        double now = Time.GetTicksMsec() / 1000.0;

        // Last Spell：金色龙之核心（脉动金环 + 旋转符文）
        if (boss.IsLastSpellActive() && !boss.IsTimeSpellActive())
        {
            float cx = (float)boss.X;
            float cy = (float)boss.Y;
            double t = now * 3.0;
            (double Radius, float Width, Color Color)[] rings =
            {
                (34.0, 2f, SuperGoldDim),
                (44.0, 1f, SuperGold),
                (54.0, 1f, SuperWhite),
            };
            for (int i = 0; i < rings.Length; i++)
            {
                float rr = (float)(rings[i].Radius + Math.Sin(t + i * 1.4) * 2.0);
                DrawArc(new Vector2(cx, cy), rr, 0f, Mathf.Tau, 48, rings[i].Color, rings[i].Width);
            }
            double a = t * 0.9;
            for (int k = 0; k < 4; k++)
            {
                double ang = a + k * Math.PI / 2.0;
                DrawCircle(new Vector2(cx + (float)Math.Cos(ang) * 30f,
                                       cy + (float)Math.Sin(ang) * 30f), 2f, SuperGold);
            }
        }
    }

    private void DrawHpBar(BossEntity boss)    {
        // 源版：左右各留 hp_bar_inset(30)，四条等分白色分隔线，白 1px 外框
        float inset = boss.HpBarInset;
        float w = (float)BossEntity.AreaWidth - inset * 2f;
        float ratio = (float)Math.Max(0.0, Math.Min(1.0, boss.Hp / boss.MaxHp));

        Color color = ratio > 0.3f ? new Color(1f, 48 / 255f, 48 / 255f)
            : ratio > 0.15f ? new Color(1f, 1f, 48 / 255f)
            : Colors.White;

        DrawRect(new Rect2(inset, HpBarTop, w, HpBarHeight), new Color(48 / 255f, 48 / 255f, 48 / 255f));
        DrawRect(new Rect2(inset, HpBarTop, w * ratio, HpBarHeight), color);
        DrawRect(new Rect2(inset, HpBarTop, w, HpBarHeight), Colors.White, false, 1f);

        for (int i = 1; i < 4; i++)
        {
            float mx = inset + w * i / 4f;
            DrawLine(new Vector2(mx, HpBarTop - 2f), new Vector2(mx, HpBarTop + HpBarHeight + 2f),
                     Colors.White, 1f);
        }

        // Boss 名只保留 ASCII（源版 _english_only）
        string english = OnlyAscii(boss.Name);
        if (english.Length > 0)
        {
            Font font = FontService.Ui;
            DrawString(font, new Vector2(6f, BossNameY + 16f), english,
                       HorizontalAlignment.Left, -1, 16, Colors.White);
        }
    }

    private void DrawRing(BossEntity boss)
    {
        BossRingState? state = boss.RingState();
        if (state is not { } ring)
            return;

        Vector2 center = BodyCenter;
        double radius = ring.Radius;
        double thickness = ring.Thickness;

        // 源版 boss.py::_draw_phase_ring：先整圈铺底（阶段总刻度），
        // 再往上面盖「还剩下的非符段 / 符卡段」——已打掉的部分露出的就是底环色。
        DrawRingSegment(center, radius, thickness, 0.0, 360.0, RingBack);

        double consumed = ring.Consumed;
        double nsSpan = ring.NonSpellSpan;
        double total = nsSpan + ring.SpellSpan;

        // 非符段：[consumed, nsSpan]；符卡段：[max(consumed, nsSpan), 360]
        // 与源版 `_ring_fill` 的两次调用一一对应
        DrawRingSegment(center, radius, thickness, consumed, Math.Min(nsSpan, total),
                        ToColor(ring.BaseColor));
        DrawRingSegment(center, radius, thickness, Math.Max(consumed, nsSpan), total,
                        ToColor(ring.SpellColor));
    }

    /// <summary>
    /// 按源版 boss.py::_ring_fill 画环上 [fromDeg, toDeg] 一段：
    /// 0 度 = 12 点钟方向、顺时针为正；内径 = 半径 - 厚度/2（下限 2），
    /// 外径 = 半径 + 厚度/2；弧长按 RING_ARC_STEP(4°) 切成等宽扇形，
    /// 每片是一个内外径之间的四边形（不用 DrawArc 的粗线近似）。
    /// </summary>
    private void DrawRingSegment(Vector2 center, double radius, double thickness,
                                 double fromDeg, double toDeg, Color color)
    {
        if (toDeg - fromDeg <= 0.01)
            return;

        double outer = radius + thickness * 0.5;
        double inner = Math.Max(2.0, radius - thickness * 0.5);
        if (outer <= inner)
            return;

        int sectors = Math.Max(1, (int)Math.Ceiling((toDeg - fromDeg) / RingArcStepDeg));
        double step = (toDeg - fromDeg) / sectors;
        double inset = RingSectorGapDeg * 0.5;

        for (int i = 0; i < sectors; i++)
        {
            double a0 = fromDeg + step * i + inset;
            double a1 = fromDeg + step * (i + 1) - inset;
            if (a1 - a0 <= 0.001)
                continue;

            _ringQuad[0] = RingPoint(center, inner, a0);
            _ringQuad[1] = RingPoint(center, outer, a0);
            _ringQuad[2] = RingPoint(center, outer, a1);
            _ringQuad[3] = RingPoint(center, inner, a1);
            DrawColoredPolygon(_ringQuad, color);
        }
    }

    /// <summary>环上的点：角度以度计，0 度在 12 点钟方向、顺时针为正（源版 _ring_point）。</summary>
    private static Vector2 RingPoint(Vector2 center, double radius, double angleDeg)
    {
        double rad = angleDeg * Math.PI / 180.0;
        return new Vector2((float)(center.X + Math.Sin(rad) * radius),
                           (float)(center.Y - Math.Cos(rad) * radius));
    }

    public override void _ExitTree()
    {
        // 横幅节点挂在裁剪容器之外（BattleView 的 BannerHost），不随本节点一起释放
        _bannerSprite?.QueueFree();
        _bannerOverlay?.QueueFree();
        _bannerSprite = null;
        _bannerOverlay = null;
    }

    internal static void DrawTouhouSpellTitle(CanvasItem canvas, string name, Color accent,
                                              float rightX, float topY, float scale, float alpha,
                                              float flashIntensity)
    {
        if (name.Length == 0 || alpha <= 0.01f)
            return;

        Font font = FontService.Ui;
        float textW = font.GetStringSize(name, HorizontalAlignment.Left, -1, HudSpellFontSize).X;

        canvas.DrawSetTransform(new Vector2(rightX, topY), 0f, new Vector2(scale, scale));

        // 1. 向左渐隐的半透明暗色底带
        float bgLeft = -textW - 44f;
        const float bgRight = 12f;
        var bgTransparent = new Color(10f / 255f, 14f / 255f, 28f / 255f, 0f);
        var bgSolid = new Color(
            10f / 255f + accent.R * 0.06f,
            14f / 255f + accent.G * 0.06f,
            28f / 255f + accent.B * 0.08f,
            0.56f * alpha);

        SpellTitleQuad[0] = new Vector2(bgLeft, -1f);
        SpellTitleQuad[1] = new Vector2(bgRight, -1f);
        SpellTitleQuad[2] = new Vector2(bgRight, 24f);
        SpellTitleQuad[3] = new Vector2(bgLeft, 24f);
        SpellTitleColors[0] = bgTransparent;
        SpellTitleColors[1] = bgSolid;
        SpellTitleColors[2] = bgSolid;
        SpellTitleColors[3] = bgTransparent;
        canvas.DrawPolygon(SpellTitleQuad, SpellTitleColors);

        // 2. 向左渐隐的亮色底线
        float lineLeft = -textW - 48f;
        var lineTransparent = new Color(accent.R * 0.5f + 0.5f, accent.G * 0.5f + 0.5f, accent.B * 0.5f + 0.5f, 0f);
        var lineSolid = new Color(accent.R * 0.5f + 0.5f, accent.G * 0.5f + 0.5f, accent.B * 0.5f + 0.5f, 0.92f * alpha);

        SpellTitleQuad[0] = new Vector2(lineLeft, 23f);
        SpellTitleQuad[1] = new Vector2(bgRight, 23f);
        SpellTitleQuad[2] = new Vector2(bgRight, 24.8f);
        SpellTitleQuad[3] = new Vector2(lineLeft, 24.8f);
        SpellTitleColors[0] = lineTransparent;
        SpellTitleColors[1] = lineSolid;
        SpellTitleColors[2] = lineSolid;
        SpellTitleColors[3] = lineTransparent;
        canvas.DrawPolygon(SpellTitleQuad, SpellTitleColors);

        // 3. 刚展开时的高亮扫光
        if (flashIntensity > 0.01f)
        {
            var flashClear = new Color(1f, 1f, 1f, 0f);
            var flashSolid = new Color(1f, 1f, 1f, 0.70f * flashIntensity);
            SpellTitleQuad[0] = new Vector2(lineLeft, 22.2f);
            SpellTitleQuad[1] = new Vector2(bgRight, 22.2f);
            SpellTitleQuad[2] = new Vector2(bgRight, 25.6f);
            SpellTitleQuad[3] = new Vector2(lineLeft, 25.6f);
            SpellTitleColors[0] = flashClear;
            SpellTitleColors[1] = flashSolid;
            SpellTitleColors[2] = flashSolid;
            SpellTitleColors[3] = flashClear;
            canvas.DrawPolygon(SpellTitleQuad, SpellTitleColors);
        }

        // 4. 右对齐符卡名：#101018 粗描边 + #fff 填充（对齐 TouhouOnline th128 渲染规格）
        var pos = new Vector2(-textW, 16.5f);
        canvas.DrawStringOutline(font, pos, name, fontSize: HudSpellFontSize, size: 5,
                                 modulate: new Color(16f / 255f, 16f / 255f, 24f / 255f, 0.95f * alpha));
        canvas.DrawString(font, pos, name, fontSize: HudSpellFontSize,
                          modulate: new Color(1f, 1f, 1f, alpha));

        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void UpdateBanner(BossEntity boss)
    {
        if (_bannerSprite == null)
            return;

        if (!boss.SpellBannerActive || !boss.Alive)
        {
            _bannerSprite.Visible = false;
            return;
        }

        float frame = boss.SpellBannerTimer;
        float w = (float)BossEntity.AreaWidth;
        float h = (float)BossEntity.AreaHeight;

        // 沿 -24° 斜轴轨迹滑入（0..16）→ 缓速滑行（16..62）→ 加速滑出（62..96）
        float enter = 1f - Mathf.Pow(1f - Mathf.Clamp(frame / 16f, 0f, 1f), 3f);
        float hold = Mathf.Clamp((frame - 16f) / 46f, 0f, 1f);
        float exit = Mathf.Pow(Mathf.Clamp((frame - 62f) / 34f, 0f, 1f), 2f);

        float startX = w + 150f;
        float holdX = w * 0.58f;
        float startY = h * 0.34f;
        float holdY = h * 0.48f;

        float x = Mathf.Lerp(startX, holdX, enter) - hold * 30f - exit * 180f;
        float y = Mathf.Lerp(startY, holdY, enter) + hold * 13f + exit * 80f;

        float fadeIn = Mathf.Clamp(frame / 8f, 0f, 1f);
        float fadeOut = frame <= 62f ? 1f : Mathf.Clamp(1f - (frame - 62f) / 34f, 0f, 1f);
        float alpha = Mathf.Clamp(fadeIn * fadeOut * 0.86f, 0f, 1f);
        float lum = 1f + 0.32f * Mathf.Clamp(1f - frame / 10f, 0f, 1f);

        _bannerSprite.Position = new Vector2(x, y);
        _bannerSprite.Modulate = new Color(lum, lum, lum, alpha);
        _bannerSprite.Visible = _bannerVisible && alpha > 0.01f;
    }

    /// <summary>
    /// 东方原作风格符卡宣言层：-24° 斜向双向滚动 "Spell Card Attack" 丝带 + 缩放飞升符卡名牌。
    /// 挂在 BannerHost 下，ZIndex 49 画在立绘背后，名牌节点（ZIndex 51）压在立绘之上。
    /// </summary>
    private sealed partial class SpellBannerOverlay : Node2D
    {
        private readonly NameplateNode _nameplate;
        private float _frame;
        private string _spellName = string.Empty;
        private bool _isLastSpell;
        private Color _bossColor = Colors.White;

        public SpellBannerOverlay()
        {
            _nameplate = new NameplateNode(this) { ZIndex = 51 };
            AddChild(_nameplate);
        }

        public void Sync(BossEntity boss)
        {
            _frame = boss.SpellBannerTimer;
            _spellName = boss.SpellBannerName;
            _isLastSpell = boss.LastSpellActive;
            _bossColor = ToColor(boss.Color);
            Visible = true;
            QueueRedraw();
            _nameplate.QueueRedraw();
        }

        public override void _Draw()
        {
            float w = (float)BossEntity.AreaWidth;
            float h = (float)BossEntity.AreaHeight;

            float open = 1f - Mathf.Pow(1f - Mathf.Clamp(_frame / 12f, 0f, 1f), 3f);
            float close = _frame <= 64f ? 1f : 1f - Mathf.Pow(Mathf.Clamp((_frame - 64f) / 28f, 0f, 1f), 2f);
            float scaleY = open * close;

            float fadeIn = Mathf.Clamp(_frame / 6f, 0f, 1f);
            float fadeOut = _frame <= 66f ? 1f : Mathf.Clamp(1f - (_frame - 66f) / 28f, 0f, 1f);
            float alpha = fadeIn * fadeOut;
            if (alpha <= 0.01f || scaleY <= 0.01f)
                return;

            const float tiltRad = -24f * Mathf.Pi / 180f;
            DrawSetTransform(new Vector2(w * 0.5f, h * 0.47f), tiltRad, Vector2.One);

            var edgeColor = new Color(
                _bossColor.R * 0.55f + 0.45f,
                _bossColor.G * 0.55f + 0.45f,
                _bossColor.B * 0.55f + 0.45f,
                0.78f * alpha);

            // 中央斜向暗色 Cut-in 衬带
            float bandH = 148f * scaleY;
            DrawRect(new Rect2(-460f, -bandH * 0.5f, 920f, bandH),
                     new Color(_bossColor.R * 0.16f, _bossColor.G * 0.16f, _bossColor.B * 0.18f, 0.36f * alpha));
            DrawLine(new Vector2(-460f, -bandH * 0.5f), new Vector2(460f, -bandH * 0.5f), edgeColor, 1.5f);
            DrawLine(new Vector2(-460f, bandH * 0.5f), new Vector2(460f, bandH * 0.5f), edgeColor, 1.5f);

            // 上下两条反向循环滚动的 "Spell Card Attack" / "Last Spell Attack" 丝带
            string ribbonText = _isLastSpell ? "Last Spell Attack   " : "Spell Card Attack   ";
            Font font = FontService.Ui;
            const int ribbonFontSize = 14;
            float tileW = font.GetStringSize(ribbonText, HorizontalAlignment.Left, -1, ribbonFontSize).X;
            if (tileW <= 1f)
                tileW = 160f;

            float ribbonH = 22f * scaleY;
            var ribbonBg = new Color(_bossColor.R * 0.28f, _bossColor.G * 0.28f, _bossColor.B * 0.32f, 0.55f * alpha);
            var ribbonLine = new Color(edgeColor.R, edgeColor.G, edgeColor.B, 0.72f * alpha);
            float textAlpha = 0.88f * alpha * Mathf.Clamp((scaleY - 0.15f) / 0.4f, 0f, 1f);
            var textColor = new Color(1f, 1f, 1f, textAlpha);

            float scroll = (_frame * 4.5f) % tileW;
            DrawRibbon(-90f * scaleY, ribbonH, ribbonBg, ribbonLine, font, ribbonText, ribbonFontSize, tileW, scroll, textAlpha, textColor, scaleY);
            DrawRibbon(90f * scaleY, ribbonH, ribbonBg, ribbonLine, font, ribbonText, ribbonFontSize, tileW, -scroll, textAlpha, textColor, scaleY);

            // 外侧装饰细线
            var hairColor = new Color(edgeColor.R, edgeColor.G, edgeColor.B, 0.45f * alpha);
            DrawLine(new Vector2(-460f, -112f * scaleY), new Vector2(460f, -112f * scaleY), hairColor, 1f);
            DrawLine(new Vector2(-460f, 112f * scaleY), new Vector2(460f, 112f * scaleY), hairColor, 1f);

            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }

        private void DrawRibbon(float cy, float h, Color bg, Color line, Font font, string text, int fontSize,
                                float tileW, float offset, float textAlpha, Color textColor, float scaleY)
        {
            float top = cy - h * 0.5f;
            float bottom = cy + h * 0.5f;
            DrawRect(new Rect2(-460f, top, 920f, h), bg);
            DrawLine(new Vector2(-460f, top), new Vector2(460f, top), line, 1f);
            DrawLine(new Vector2(-460f, bottom), new Vector2(460f, bottom), line, 1f);

            if (textAlpha <= 0.01f || scaleY <= 0.25f)
                return;

            float startX = -460f - tileW + offset;
            float baselineY = cy + fontSize * 0.35f * scaleY;
            for (float x = startX; x < 460f; x += tileW)
                DrawString(font, new Vector2(x, baselineY), text, HorizontalAlignment.Left, -1, fontSize, textColor);
        }

        private sealed partial class NameplateNode(SpellBannerOverlay owner) : Node2D
        {
            public override void _Draw()
            {
                if (owner._spellName.Length == 0 || owner._frame >= BannerFlyEnd)
                    return;

                float w = (float)BossEntity.AreaWidth;
                float h = (float)BossEntity.AreaHeight;
                float frame = owner._frame;

                float enter = 1f - Mathf.Pow(1f - Mathf.Clamp(frame / 16f, 0f, 1f), 3f);
                float flyRaw = Mathf.Clamp((frame - BannerFlyStart) / (BannerFlyEnd - BannerFlyStart), 0f, 1f);
                float fly = flyRaw * flyRaw * (3f - 2f * flyRaw);

                float alpha = Mathf.Clamp(frame / 7f, 0f, 1f);
                float startRightX = Mathf.Lerp(w + 60f, w - 10f, enter);
                float rightX = Mathf.Lerp(startRightX, w - HudSpellRightMargin, fly);
                float topY = Mathf.Lerp(h * 0.78f, BossNameY, fly);

                float scale = Mathf.Lerp(Mathf.Lerp(1.85f, 1.18f, enter), 1.0f, fly);
                float flash = frame >= 4f && frame <= 20f
                    ? Math.Max(0f, 1f - Math.Abs(frame - 10f) / 10f)
                    : 0f;

                DrawTouhouSpellTitle(this, owner._spellName, owner._bossColor,
                                     rightX, topY, scale, alpha, flash);
            }
        }
    }

    private static Color ToColor(BulletColor c) => new(c.R / 255f, c.G / 255f, c.B / 255f);

    private static string OnlyAscii(string text)
    {
        var chars = new char[text.Length];
        int n = 0;
        foreach (char ch in text)
        {
            if (ch < 128)
                chars[n++] = ch;
        }

        return new string(chars, 0, n).Trim();
    }
}
