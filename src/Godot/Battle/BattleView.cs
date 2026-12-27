using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Assets;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Stage;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Rendering;

namespace TouhouTransfered.Game.Battle;

/// <summary>
/// 战斗画面（只负责「把逻辑状态画出来」）：
///   背景层 / 自机贴图与判定点 / 敌弹与自机弹 / 敌机 / Boss 立绘与血条。
///
/// 从 C3 的试玩场景里抽出来的 —— 试玩与正式关卡本来画的是同一套东西，
/// 抽成一层之后两边只共用一份同步代码，不会出现「试玩对、正式关卡花」的情况。
/// 逻辑（移动 / 开火 / 碰撞）不在这里，全部留在 Core。
/// </summary>
public sealed partial class BattleView
{
    /// <summary>
    /// 源版 PLAYER_SPRITE_HEIGHT_DEFAULT：**裁掉透明边后**的角色可见高度
    /// （占战斗区 8.9%，不是整张 1024×1536 画布的高度）。
    /// </summary>
    public const float SpriteHeight = 60f;

    /// <summary>源版 PLAYER_SPRITE_HITBOX_Y_RATIO_DEFAULT：判定点在贴图高度的 38%。</summary>
    public const float HitboxYRatio = 0.38f;

    private const int DefaultShotSize = 30;    // PLAYER_BULLET_SPRITE_SIZE

    /// <summary>源版 PLAYER_SPRITE_GLOW_RADIUS：柔光圆盘半径 / 光晕外扩量（逻辑像素）。</summary>
    private const float GlowPad = 6f;

    private readonly GameRoot _root;

    private TextureRect? _backdrop;
    private Control? _host;
    private Node2D? _battle;
    private Layered2DBackground? _background;
    private Pseudo3DBackground? _cave;
    private Stage1Burrow3DBackground? _burrow3D;
    private Stage2End3DBackground? _end3D;
    private Stage3Catacombs3DBackground? _catacombs3D;
    private Stage4Sadan3DBackground? _sadan3D;
    private Stage5WitherLords3DBackground? _witherLords3D;
    private Stage6WitherKing3DBackground? _witherKing3D;
    private BridgeDarkness? _bridgeDarkness;

    /// <summary>
    /// 符卡横幅宿主：源版把立绘与符卡名贴到「所有图层之上」那层，**不受战斗区裁剪**
    /// （长符卡名会溢到两侧黑边里）。这里放在裁剪容器之外、跟战斗区同偏移。
    /// </summary>
    private Node2D? _bannerHost;

    /// <summary>第二套背景，用于二面龙巢和四面兵马俑大厅。</summary>
    private Layered2DBackground? _secondBackground;

    /// <summary>背景压暗层（源版 Stage.background_darkness）：纯黑矩形，压在背景上、实体下。</summary>
    private DarkLayer? _darkLayer;

    private float _blendT = -1f;
    private float _blendDuration = 1f;
    private Sprite2D? _playerSprite;
    private Sprite2D? _playerGlow;
    private HitboxMarker? _hitbox;
    private PlayerPassiveView? _passiveView;
    private PlayerOptionsView? _optionsView;
    private CancelFx? _cancelFx;
    private CombatFx? _combatFx;
    private BulletAtlas? _atlas;
    private LaserView? _lasers;
    private BombTintLayer? _bombTint;
    /// <summary>敌弹批渲染（E-01）：正式战斗的敌弹走 MultiMesh，自机弹 / 射线仍是精灵。</summary>
    private BulletRenderer? _bulletRenderer;
    private readonly Dictionary<(string Slot, BulletColor? Tint), int> _slotVisual = new();
    private readonly Dictionary<(string Slot, BulletColor? Tint), int> _additiveSlotVisual = new();
    private int _bulletGlowVisualId = -1;
    private static GradientTexture2D? _bulletGlowTexture;
    private int _nextVisualId;

    private PlayerArt? _idleArt;
    private PlayerArt? _moveArt;
    private PlayerArt? _currentArt;
    private bool _currentFlip;
    private string _defaultShotPath = PlayerCharacterInfo.DefaultBulletSprite;
    private double _bulletAngleRad;
    private string _characterKey = PlayerCharacters.DefaultKey;

    private BossBody? _bossBody;
    private BossHud? _bossHud;
    private Stage4SpellView? _stage4SpellView;
    private Stage5SpellView? _stage5SpellView;
    private bool _witherHall;
    private Stage6View? _stage6View;
    private ExtraSpellView? _extraSpellView;
    private ExtraSpellView? _extraSpellBackdrop;
    private TextureRect? _stage6Scene;
    private TextureRect? _stage6PreviousScene;
    private string? _stage6ScenePath;
    private int _stage6FadeFrames;
    private float _stage6SceneAlpha;
    private SpellBackground? _spellBg;
    private Texture2D? _bossArt;
    private double _bossArtHeight;
    private string _originalBossSprite = "";
    private string _originalBossMask = "";
    private string? _alternateBossBody;
    private double _originalBossHeight;
    private double? _bossSpecialHeight;

    /// <summary>Boss 当前这一面的立绘（击破演出与受击白闪都要用）。</summary>
    public Texture2D? BossArt => _bossArt;
    public double BossArtHeight => _bossArtHeight;

    private readonly Dictionary<BulletEntity, Sprite2D> _sprites = new();
    private readonly Dictionary<BulletEntity, string> _slots = new();
    /// <summary>本帧仍在消弹的弹（喂给 CancelFx；每帧重建，不持有历史）。</summary>
    private readonly List<BulletEntity> _canceling = new();
    private readonly Dictionary<Sprite2D, string> _spriteSlots = new();
    private readonly Dictionary<EnemyEntity, EnemyView> _enemyViews = new();
    private readonly PlayerBulletArt _playerBulletArt = new();

    public BattleView(GameRoot root) => _root = root;

    /// <summary>战斗区根节点（自机、弹幕、敌人都是它的子节点）。</summary>
    public Node2D? Root => _battle;

    public int RaysOnScreen { get; private set; }
    public int EnemyViewCount => _enemyViews.Count;
    internal int OptionSlotCount => _optionsView?.ActiveSlotCount ?? 0;

    // --- 装配 ---

    /// <summary>
    /// 建战斗区容器。裁剪是必须的：背景层有 overscan，不能画到战斗区框外
    /// （源版靠战斗区裁剪做到这一点）。
    /// </summary>
    public void Attach()
    {
        // 源版按整屏铺 bg_0.png，右侧 HUD 的半透明底板叠在这张图上。
        _backdrop = new TextureRect
        {
            Name = "BattleBackdrop",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Texture = AssetLibrary.LoadTexture("backgrounds/bg_0.png"),
            Size = new Vector2(DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _root.Presenter.Viewport.AddChild(_backdrop);

        // 战斗区独立填底，震屏只移动内部节点，框外底图不会从框内露出来。
        _host = new ColorRect
        {
            Name = "BattleHost",
            Color = Colors.Black,
            Position = new Vector2(DisplayOptions.BattleOffsetX, DisplayOptions.BattleOffsetY),
            Size = new Vector2(DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight),
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _root.Presenter.Viewport.AddChild(_host);

        _battle = new Node2D { Name = "Battle" };
        _host.AddChild(_battle);

        _bannerHost = new Node2D
        {
            Name = "BannerHost",
            ZIndex = 50,
        };
        _host.AddChild(_bannerHost);

        // 源版绘制顺序：自机贴图 → 弹幕 → 判定点。判定点必须压在弹幕之上，
        // 否则白点在弹幕/自机贴图下面根本看不见。
        _hitbox = new HitboxMarker { Name = "Hitbox", ZIndex = 3 };
        _battle.AddChild(_hitbox);

        _passiveView = new PlayerPassiveView { Name = "PlayerPassive", ZIndex = 0 };
        _battle.AddChild(_passiveView);

        _optionsView = new PlayerOptionsView { Name = "PlayerOptions", ZIndex = 1 };
        _battle.AddChild(_optionsView);

        // 消弹特效（V-06）：压在弹幕与自机之上、Boss 横幅（ZIndex 50）之下
        _cancelFx = new CancelFx { Name = "CancelFx", ZIndex = 5 };
        _battle.AddChild(_cancelFx);

        // 战斗特效（命中火花 / 目标白闪 / 击破演出 / 清弹涟漪）：源版画在关卡之上、
        // 弹幕与自机之下，所以 ZIndex 1（弹幕批渲染 ZIndex 2）
        _combatFx = new CombatFx { Name = "CombatFx" };
        _battle.AddChild(_combatFx);

        // 敌弹批渲染（E-01）：一批一种贴图，3000 发也只是几次 draw call
        _bulletRenderer = new BulletRenderer(_battle);
        _lasers = new LaserView { Name = "Lasers", Atlas = _atlas ??= new BulletAtlas() };
        _battle.AddChild(_lasers);
    }

    public void SetupBackground(IReadOnlyList<Layered2DBackground.LayerSpec> layers,
                                IReadOnlyList<Layered2DBackground.LayerSpec>? secondLayers = null,
                                int darkness = 0, int catacombsStage = 0)
    {
        if (_battle == null)
            return;

        int index = 0;
        _witherHall = catacombsStage == 5;
        if (catacombsStage == Core.Stage.StageCatalogEx.Number)
        {
            _cave = new Pseudo3DBackground { Name = "RiftTunnel" };
            _cave.Setup("backgrounds/stage_ex/floor.png", "backgrounds/stage_ex/wall.png",
                Color.Color8(10, 5, 22), DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight,
                horizonRatio: .35, tunnelWidth: 1.6, farOpening: 32);
            _battle.AddChild(_cave);
            _battle.MoveChild(_cave, index++);
            _extraSpellBackdrop = new ExtraSpellView { Name = "ExtraSpellBackdrop" };
            _battle.AddChild(_extraSpellBackdrop);
            _extraSpellView = new ExtraSpellView { Name = "ExtraSpellView", Foreground = true, ZIndex = 4 };
            _battle.AddChild(_extraSpellView);
        }
        else if (catacombsStage == 5)
        {
            _witherLords3D = new Stage5WitherLords3DBackground { Name = "WitherLords3D" };
            _witherLords3D.Setup(DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight);
            _battle.AddChild(_witherLords3D);
            _battle.MoveChild(_witherLords3D, index++);
        }
        else if (catacombsStage == 6)
        {
            _witherKing3D = new Stage6WitherKing3DBackground { Name = "WitherKing3D" };
            _witherKing3D.Setup(DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight);
            _battle.AddChild(_witherKing3D);
            _battle.MoveChild(_witherKing3D, index++);
        }
        else if (catacombsStage == 1)
        {
            _burrow3D = new Stage1Burrow3DBackground { Name = "ArachneBurrow3D" };
            _burrow3D.Setup(DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight);
            _battle.AddChild(_burrow3D);
            _battle.MoveChild(_burrow3D, index++);
        }
        else if (catacombsStage == 2)
        {
            _end3D = new Stage2End3DBackground { Name = "TheEnd3D" };
            _end3D.Setup(DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight);
            _battle.AddChild(_end3D);
            _battle.MoveChild(_end3D, index++);
        }
        else if (catacombsStage == 3)
        {
            _catacombs3D = new Stage3Catacombs3DBackground { Name = "Catacombs3D" };
            _catacombs3D.Setup(DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight);
            _battle.AddChild(_catacombs3D);
            _battle.MoveChild(_catacombs3D, index++);
        }
        else if (catacombsStage == 4)
        {
            _sadan3D = new Stage4Sadan3DBackground { Name = "SadanTerracotta3D" };
            _sadan3D.Setup(DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight);
            _battle.AddChild(_sadan3D);
            _battle.MoveChild(_sadan3D, index++);
        }
        else
        {
            _background = new Layered2DBackground { Name = "Bg" };
            _battle.AddChild(_background);
            _battle.MoveChild(_background, index++);
        }

        bool horizontal = catacombsStage is 4 or 5;
        if (catacombsStage == 4)
        {
            _bridgeDarkness = new BridgeDarkness { Name = "BridgeDarkness", ZIndex = 6 };
            _battle.AddChild(_bridgeDarkness);
        }

        // 第二套背景提前滚动，切换房间时淡入（一/二/三/四面 3D 舞台自带无缝飞入过渡）。
        if (secondLayers is { Count: > 0 } && catacombsStage is not (1 or 2 or 3 or 4))
        {
            _secondBackground = new Layered2DBackground
            {
                Name = horizontal ? "BgHall" : "BgNest",
                Modulate = new Color(1f, 1f, 1f, 0f),
                Visible = false,
            };
            _battle.AddChild(_secondBackground);
            _battle.MoveChild(_secondBackground, index++);
            _secondBackground.Setup(secondLayers, DisplayOptions.BattleAreaWidth,
                DisplayOptions.BattleAreaHeight, horizontal: horizontal);
        }

        // 背景压暗：源版每面一个 0-255 的整幅黑罩，画在背景之上、一切实体之下
        if (darkness > 0)
        {
            _darkLayer = new DarkLayer { Name = "BgDark" };
            _darkLayer.Set(darkness / 255f);
            _battle.AddChild(_darkLayer);
            _battle.MoveChild(_darkLayer, index++);
        }

        // Bomb 背景染色（源版 Stage.battle_tint）：只染背景，画在背景之上、
        // 其它一切实体（敌机 / 弹幕 / 自机）之下 —— 后续节点都是动态追加，
        // 永远排在这层后面。
        _bombTint = new BombTintLayer { Name = "BombTint" };
        _battle.AddChild(_bombTint);
        _battle.MoveChild(_bombTint, index);

        _background?.Setup(layers, DisplayOptions.BattleAreaWidth,
            DisplayOptions.BattleAreaHeight, horizontal: horizontal);
        if (catacombsStage == 6)
        {
            _stage6View = new Stage6View { Name = "Stage6View", ZIndex = 4, ArtSet = _root.Config.BossArt };
            _battle.AddChild(_stage6View);
        }
    }

    /// <summary>
    /// 交叉淡入到第二套背景（源版 `SceneBlend2DBackground.transition_to`）。
    /// seconds ≤ 0 立即切换（练习模式 / 直进 Boss 用）。
    /// </summary>
    public void TransitionBackground(float seconds)
    {
        if (_burrow3D != null)
        {
            _burrow3D.TransitionToSanctuary(seconds);
            return;
        }
        if (_end3D != null)
        {
            _end3D.TransitionToNest(seconds);
            return;
        }
        if (_catacombs3D != null)
        {
            _catacombs3D.TransitionToBonzoArena(seconds);
            return;
        }
        if (_sadan3D != null)
        {
            _sadan3D.TransitionToSadanHall(seconds);
            return;
        }
        if (_witherKing3D != null)
        {
            _witherKing3D.TransitionToWitherKingLair(seconds);
            return;
        }
        if (_secondBackground == null)
            return;

        _secondBackground.Visible = true;
        if (seconds <= 0.01f)
        {
            _blendT = -1f;
            ApplyBackgroundBlend(1f);
            return;
        }

        _blendT = 0f;
        _blendDuration = seconds;
    }

    private void ApplyBackgroundBlend(float k)
    {
        if (_background != null)
        {
            _background.Modulate = new Color(1f, 1f, 1f, 1f - k);
            if (k >= 1f)
                _background.Visible = false;
        }
        if (_secondBackground != null)
            _secondBackground.Modulate = new Color(1f, 1f, 1f, k);
    }

    /// <summary>背景压暗层：一整块纯黑，alpha = darkness/255。</summary>
    private sealed partial class DarkLayer : Node2D
    {
        private float _alpha;

        public void Set(float alpha)
        {
            _alpha = Mathf.Clamp(alpha, 0f, 1f);
            Visible = _alpha > 0f;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_alpha <= 0f)
                return;
            DrawRect(new Rect2(0, 0, DisplayOptions.BattleAreaWidth,
                               DisplayOptions.BattleAreaHeight),
                     new Color(0f, 0f, 0f, _alpha));
        }
    }

    /// <summary>
    /// 震屏（源版 battle_shake_off）：战斗区里的东西（背景 / 敌机 / 弹幕 / 自机）
    /// 作为一个整体在框内偏移；Host 裁剪 + 边框 / HUD 不动。
    /// </summary>
    public void SetShake(int sx, int sy)
    {
        if (_battle != null)
            _battle.Position = new Vector2(sx, sy);
    }

    /// <summary>Bomb 背景染色（源版 Stage.battle_tint）：alpha 0 = 原样。</summary>
    public void SetBombTint(Color color, float alpha)
        => _bombTint?.Set(color, alpha);

    /// <summary>Bomb 背景染色层：一片纯色矩形，画在背景之上、实体之下。</summary>
    private sealed partial class BombTintLayer : Node2D
    {
        private Color _color = Colors.Transparent;

        public void Set(Color color, float alpha)
        {
            _color = new Color(color.R, color.G, color.B,
                               Mathf.Clamp(alpha, 0f, 1f));
            Visible = _color.A > 0f;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_color.A <= 0f)
                return;
            DrawRect(new Rect2(0, 0, DisplayOptions.BattleAreaWidth,
                               DisplayOptions.BattleAreaHeight), _color);
        }
    }

    /// <summary>按机体装上站立 / 移动贴图与自机弹贴图，并放好自机节点。</summary>
    internal static void WarmPlayerArt(string path) => PlayerArt.Get(AssetLibrary.LoadTexture(path));

    public void SetPlayer(PlayerCharacterInfo character)
    {
        if (_battle == null)
            return;

        // 重装自机时先收掉旧节点，不然会叠出两层
        _playerGlow?.QueueFree();
        _playerGlow = null;
        _playerSprite?.QueueFree();
        _playerSprite = null;
        _currentArt = null;
        _currentFlip = false;

        _idleArt = PlayerArt.Get(AssetLibrary.LoadTexture(character.IdlePath));
        _moveArt = PlayerArt.Get(AssetLibrary.LoadTexture(character.MovePath));
        _defaultShotPath = character.BulletPath;
        _bulletAngleRad = character.BulletAngle * Math.PI / 180.0;
        _characterKey = character.Key;
        _optionsView?.Reset(character);

        // 低速柔光（源版 player.py::_get_player_glow）：把贴图抠成白色剪影，
        // 按半径 6 的圆盘逐像素叠出「边缘亮、向外淡」的光晕，**始终**垫在
        // 自机贴图下面。源版不是「低速才发光」，高速时也有这层。
        _playerGlow = new Sprite2D
        {
            Name = "PlayerGlow",
            Texture = _idleArt?.Glow,
            Centered = false,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            ZIndex = 0,      // 源版是垫在自机贴图下面的一层
            Visible = _idleArt?.Glow != null,
        };
        _battle.AddChild(_playerGlow);

        _playerSprite = new Sprite2D
        {
            Name = "Player",
            Texture = _idleArt?.Texture,
            Centered = false,
            RegionEnabled = _idleArt != null,
            RegionRect = _idleArt != null ? ToRect2(_idleArt.Region) : new Rect2(),
            Scale = new Vector2(_idleArt?.Scale ?? 1f, _idleArt?.Scale ?? 1f),
            // 原图 1024×1536 缩到 60 逻辑像素，必须走 mipmap 采样，否则细节全丢
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            ZIndex = 1,
        };
        _battle.AddChild(_playerSprite);
        if (_optionsView != null)
            _battle.MoveChild(_optionsView, _playerSprite.GetIndex() + 1);

        ApplyPlayerArt(_idleArt, false);
    }

    /// <summary>
    /// 切换自机当前用的贴图（站立 / 移动 / 左右翻转）。
    /// 源版 `_current_sprite_spec`：只有水平移动才切移动图，且向左时水平翻转；
    /// 只上下移动仍用站立图。
    /// </summary>
    private void ApplyPlayerArt(PlayerArt? art, bool flip)
    {
        if (art == null || _playerSprite == null)
            return;

        if (ReferenceEquals(art, _currentArt) && flip == _currentFlip)
            return;

        _currentArt = art;
        _currentFlip = flip;

        _playerSprite.Texture = art.Texture;
        _playerSprite.RegionEnabled = true;
        _playerSprite.RegionRect = ToRect2(art.Region);
        // 源版向左移动时整张图水平翻转。Sprite2D 的 flip_h 在 centered=false 时会
        // 把图形整体往左挪一个宽度（Godot 的 dst_rect.size.x 取负），这里改用负
        // scale：位置在 UpdatePlayer 里换算成「右边缘」，翻转只镜像、不位移。
        _playerSprite.Scale = new Vector2(flip ? -art.Scale : art.Scale, art.Scale);

        if (_playerGlow != null)
        {
            _playerGlow.Texture = art.Glow;
            // 光晕按 GlowSupersample 倍烘，缩回逻辑尺寸再贴
            _playerGlow.Scale = new Vector2(
                flip ? -art.GlowScale : art.GlowScale, art.GlowScale);
        }
    }

    private static Rect2 ToRect2(Rect2I rect) => new(rect.Position, rect.Size);


    public void AdvanceBackground(double dt)
    {
        _background?.Advance(dt);
        _secondBackground?.Advance(dt);
        _cave?.Advance(dt);
        _burrow3D?.Advance(dt);
        _end3D?.Advance(dt);
        _catacombs3D?.Advance(dt);
        _sadan3D?.Advance(dt);
        _witherLords3D?.Advance(dt);
        _witherKing3D?.Advance(dt);
        AdvanceStage6Scene();

        if (_blendT >= 0f)
        {
            _blendT += (float)dt;
            float k = Mathf.Clamp(_blendT / Mathf.Max(0.01f, _blendDuration), 0f, 1f);
            ApplyBackgroundBlend(k);
            if (k >= 1f)
                _blendT = -1f;
        }
    }

    public void SetBackgroundDarkness(int darkness)
    {
        if (_witherKing3D != null)
        {
            _witherKing3D.SetApproachDarkness(darkness);
            _darkLayer?.Set(0f);
            return;
        }
        _darkLayer?.Set(darkness / 255f);
    }

    internal void RefreshStage6(Stage6Approach? approach, BossEntity? boss, int frame)
    {
        _stage6View?.Refresh(approach, boss, frame);
        if (_lasers != null)
            _lasers.Ray = boss is { Alive: true } ? boss.Stage6Pattern as Stage6Spells.RayState : null;
    }

    public void SetStage6Scene(string? path, int fadeFrames)
    {
        if (_battle == null || _bombTint == null || _stage6ScenePath == path)
            return;
        _stage6ScenePath = path;
        _stage6FadeFrames = fadeFrames;
        if (path == null)
            return;

        Texture2D? texture = AssetLibrary.LoadTexture(path);
        if (texture == null)
            return;
        _stage6PreviousScene?.QueueFree();
        _stage6PreviousScene = _stage6Scene;
        var scene = new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Size = new Vector2(DisplayOptions.BattleAreaWidth, DisplayOptions.BattleAreaHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = new Color(.72f, .72f, .72f, 0),
        };
        _stage6Scene = scene;
        _stage6SceneAlpha = 0;
        _battle.AddChild(scene);
        // 王座对话图在符卡背景之下，开符时会随新背景淡入而退场。
        int index = _spellBg?.GetIndex() ?? _bombTint.GetIndex();
        _battle.MoveChild(scene, index);
    }

    private void AdvanceStage6Scene()
    {
        if (_stage6Scene == null)
            return;
        bool showing = _stage6ScenePath != null;
        _stage6SceneAlpha = Math.Clamp(_stage6SceneAlpha + (showing ? 1f : -1f) / Math.Max(1, _stage6FadeFrames), 0, 1);
        _stage6Scene.Modulate = new Color(.72f, .72f, .72f, _stage6SceneAlpha);
        if (_stage6SceneAlpha >= 1 || !showing)
        {
            _stage6PreviousScene?.QueueFree();
            _stage6PreviousScene = null;
        }
        if (!showing && _stage6SceneAlpha <= 0)
        {
            _stage6Scene.QueueFree();
            _stage6Scene = null;
        }
    }

    public void SetStage5Encounter(string bossName, float transitionSeconds = 3.6f) =>
        _witherLords3D?.SetEncounter(bossName, transitionSeconds);

    public void SetBackgroundSpeed(double multiplier)
    {
        _background?.SetSpeedMultiplier(multiplier);
        _secondBackground?.SetSpeedMultiplier(multiplier);
        _cave?.RampSpeed(multiplier, 0);
        _burrow3D?.SetSpeedMultiplier(multiplier);
        _end3D?.SetSpeedMultiplier(multiplier);
        _catacombs3D?.SetSpeedMultiplier(multiplier);
        _sadan3D?.SetSpeedMultiplier(multiplier);
        _witherLords3D?.SetSpeedMultiplier(multiplier);
        _witherKing3D?.SetSpeedMultiplier(multiplier);
    }

    /// <summary>背景滚动倍率平滑过渡（源版 ramp_speed：Boss 出场 2x、关底 3.5x）。</summary>
    public void RampBackgroundSpeed(double multiplier, double seconds)
    {
        _background?.RampSpeed(multiplier, seconds);
        _secondBackground?.RampSpeed(multiplier, seconds);
        _cave?.RampSpeed(multiplier, seconds);
        _burrow3D?.RampSpeed(multiplier, seconds);
        _end3D?.RampSpeed(multiplier, seconds);
        _catacombs3D?.RampSpeed(multiplier, seconds);
        _sadan3D?.RampSpeed(multiplier, seconds);
        _witherLords3D?.RampSpeed(multiplier, seconds);
        _witherKing3D?.RampSpeed(multiplier, seconds);
    }

    public void SetStage1MidBossMood(bool active)
    {
        _burrow3D?.SetMidBossMood(active);
        _end3D?.SetMidBossMood(active);
        _catacombs3D?.SetMidBossMood(active);
        _sadan3D?.SetMidBossMood(active);
    }

    public void RaiseCatacombsCamera(double height = 118, double seconds = 2.6)
    {
        _cave?.RampViewHeight(height, seconds);
        _witherKing3D?.RampCameraElevation(height, seconds);
    }

    // --- 每帧同步 ---

    public void UpdatePlayer(PlayerState player, int blink, bool syncOptions = true)
    {
        if (_playerSprite == null)
            return;

        // 源版 _current_sprite_spec：水平移动才切移动图；向左移动时整张图水平翻转。
        // 只上下移动（vx=0）仍用站立图。
        bool flip = player.Vx < 0;
        PlayerArt? art = player.Vx != 0 && _moveArt != null ? _moveArt : _idleArt;
        ApplyPlayerArt(art, flip);

        if (art != null)
        {
            float top = (float)player.Y - Mathf.Round(art.DrawSize.Y * HitboxYRatio);
            float left = (float)player.X - art.DrawSize.X / 2f;
            // 负 scale 的 Sprite2D 以 position 为右边缘向左画，翻转时才不会整体位移
            _playerSprite.Position = new Vector2(flip ? left + art.DrawSize.X : left, top);
        }

        // 无敌帧闪烁：源版是整张自机（含柔光 / 判定点）按 invincible % 6 隐藏，
        // 不是半透明。这里照原样做，闪烁期间三样一起收。
        bool blinkHidden = blink > 0 && blink % 6 < 3;
        _playerSprite.Visible = !blinkHidden;
        _playerSprite.Modulate = Colors.White;

        if (_playerGlow != null && art != null)
        {
            _playerGlow.Visible = !blinkHidden && art.Glow != null;
            if (_playerGlow.Visible)
            {
                // 光晕比贴图各向外扩 GlowPad；翻转时以右边缘为锚
                float glowX = flip
                    ? _playerSprite.Position.X + GlowPad
                    : _playerSprite.Position.X - GlowPad;
                _playerGlow.Position = new Vector2(glowX, _playerSprite.Position.Y - GlowPad);
            }
        }

        if (_hitbox != null)
        {
            _hitbox.Position = new Vector2((float)player.X, (float)player.Y);
            // 判定点只在低速显示（源版 draw_hitbox 里红环/绿圈都跟 focused 走；
            // 这里按用户要求把白点也一起收，高速时完全不画）
            _hitbox.Visible = !blinkHidden && player.Focused;
            if (_hitbox.Focused != player.Focused)
            {
                _hitbox.Focused = player.Focused;
                _hitbox.QueueRedraw();   // 低速红环/绿圈随焦点切换重画
            }

            float radius = (float)player.HitboxRadius;
            if (Math.Abs(_hitbox.Radius - radius) > 1e-4f)
            {
                _hitbox.Radius = radius;
                _hitbox.QueueRedraw();
            }
        }

        if (syncOptions)
        {
            _optionsView?.Sync(player, blink, new PlayerOptionInput
            {
                CharacterKey = _characterKey,
                Power = player.Power,
                Focused = player.Focused,
                UseCharacterAbilities = false,
            });
        }
    }

    internal void UpdatePlayerOptions(PlayerState player, int blink, in PlayerOptionInput input, bool advanceAnimation = true)
    {
        _optionsView?.Sync(player, blink, input, advanceAnimation);
    }

    internal void UpdatePlayerPassive(PlayerState player, CharacterAbilityState? abilities)
    {
        _passiveView?.Sync(player, abilities);
    }

    private sealed partial class PlayerPassiveView : Node2D
    {
        private enum ParticleKind { Poof, Firework, Explosion }

        private struct McParticle
        {
            public ParticleKind Kind;
            public float X, Y;
            public float Vx, Vy;
            public float Drag;
            public float SizeStart, SizeEnd;
            public float Rotation, AngularVel;
            public int Age, MaxAge;
            public int FrameOffset;
            public Color Tint;
            public Color RimTint;
            public bool HasRim;
        }

        private readonly List<McParticle> _particles = new(96);
        private readonly Random _rng = new(1337);
        private Texture2D? _poof;
        private GifClip? _firework;
        private Texture2D[]? _explosions;
        private bool _assetsLoaded;

        private string _key = string.Empty;
        private double _px;
        private double _py;
        private bool _focused;
        private bool _stoneShield;
        private int _axeStacks;
        private int _witherShieldFrames;
        private int _archerFocusFrames;
        private int _prevSeismicFrames;
        private double _fbAuraRadius;
        private int _tick;

        public PlayerPassiveView()
        {
            TextureFilter = TextureFilterEnum.Nearest;
        }

        private void EnsureAssets()
        {
            if (_assetsLoaded)
                return;
            _assetsLoaded = true;
            _poof = AssetLibrary.LoadTexture("sprites/bullets/poof.png");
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
            _explosions = list.ToArray();
        }

        public void Sync(PlayerState player, CharacterAbilityState? abilities)
        {
            if (abilities == null)
            {
                Visible = false;
                _particles.Clear();
                return;
            }

            EnsureAssets();
            Visible = true;
            if (_key != abilities.Key)
                _particles.Clear();

            _key = abilities.Key;
            _px = player.X;
            _py = player.Y;
            _focused = player.Focused;
            _stoneShield = abilities.StoneShield;
            _axeStacks = abilities.AxeStacks;
            _witherShieldFrames = abilities.WitherShieldFrames;
            _archerFocusFrames = abilities.ArcherFocusFrames;
            _fbAuraRadius = abilities.AuraRadius;
            _tick++;

            // Tank 破石盾反震（Seismic Wave）：一次性喷发 MC 爆破 + 砂岩烟尘 + 金火星环
            if (abilities.SeismicWaveFrames > _prevSeismicFrames && abilities.SeismicWaveFrames > 0)
                SpawnSeismicBurst((float)abilities.SeismicWaveX, (float)abilities.SeismicWaveY, (float)abilities.SeismicWaveRadius);
            _prevSeismicFrames = abilities.SeismicWaveFrames;

            EmitClassParticles(abilities);
            StepParticles();
            QueueRedraw();
        }

        private void EmitClassParticles(CharacterAbilityState abilities)
        {
            float px = (float)_px;
            float py = (float)_py;

            if (_key == "frozen_blaze" && _fbAuraRadius > 0)
            {
                float r = (float)_fbAuraRadius;
                // 沿光环外缘持续飘出 MC 冰霜雪烟 (poof) 与冰晶星芒 (firework)
                if (_tick % 2 == 0)
                {
                    float a = (float)(_rng.NextDouble() * Math.Tau);
                    float jitter = (float)((_rng.NextDouble() - 0.5) * 10.0);
                    float rr = r + jitter;
                    bool spark = _rng.NextDouble() < 0.45;
                    float tx = -MathF.Sin(a) * 0.42f;
                    float ty = MathF.Cos(a) * 0.42f - 0.45f;
                    Spawn(new McParticle
                    {
                        Kind = spark ? ParticleKind.Firework : ParticleKind.Poof,
                        X = px + MathF.Cos(a) * rr,
                        Y = py + MathF.Sin(a) * rr,
                        Vx = tx + (float)((_rng.NextDouble() - 0.5) * 0.25),
                        Vy = ty + (float)((_rng.NextDouble() - 0.5) * 0.25),
                        Drag = 0.96f,
                        SizeStart = spark ? 11f : 13f,
                        SizeEnd = spark ? 5f : 19f,
                        Rotation = (float)(_rng.NextDouble() * Math.Tau),
                        AngularVel = (float)((_rng.NextDouble() - 0.5) * 0.08),
                        MaxAge = spark ? 26 : 32,
                        FrameOffset = _rng.Next(0, 60),
                        Tint = spark
                            ? new Color(200f / 255f, 244f / 255f, 1f, 0.85f)
                            : new Color(148f / 255f, 222f / 255f, 1f, 0.56f),
                    });
                }

                // 每 12 帧灼烧跳伤节拍：沿光环均匀轻弹 8 枚冰晶火星，直观标示光环边界
                if (abilities.AuraBurnTimer == 0 && _tick > 1)
                {
                    float phase = _tick * 0.09f;
                    for (int i = 0; i < 8; i++)
                    {
                        float a = phase + i * (MathF.Tau / 8f);
                        Spawn(new McParticle
                        {
                            Kind = ParticleKind.Firework,
                            X = px + MathF.Cos(a) * r,
                            Y = py + MathF.Sin(a) * r,
                            Vx = MathF.Cos(a) * 0.55f,
                            Vy = MathF.Sin(a) * 0.55f - 0.35f,
                            Drag = 0.94f,
                            SizeStart = 12f,
                            SizeEnd = 4f,
                            Rotation = a,
                            MaxAge = 18,
                            FrameOffset = i * 5,
                            Tint = new Color(220f / 255f, 246f / 255f, 1f, 0.75f),
                        });
                    }
                }
            }
            else if (_key == "tank")
            {
                // 石盾就绪：护体砂岩尘粒子轻轻漂浮（主体 4 枚环绕石块在 _Draw 里实时跟随绘制）
                if (_stoneShield && _tick % 4 == 0)
                {
                    float a = (float)(_rng.NextDouble() * Math.Tau);
                    Spawn(new McParticle
                    {
                        Kind = _rng.NextDouble() < 0.35 ? ParticleKind.Firework : ParticleKind.Poof,
                        X = px + MathF.Cos(a) * 28f,
                        Y = py + MathF.Sin(a) * 28f,
                        Vx = (float)((_rng.NextDouble() - 0.5) * 0.35),
                        Vy = -0.55f - (float)(_rng.NextDouble() * 0.35),
                        Drag = 0.96f,
                        SizeStart = 11f,
                        SizeEnd = 16f,
                        Rotation = (float)(_rng.NextDouble() * Math.Tau),
                        MaxAge = 24,
                        FrameOffset = _rng.Next(0, 40),
                        Tint = new Color(235f / 255f, 214f / 255f, 152f / 255f, 0.72f),
                        RimTint = new Color(96f / 255f, 84f / 255f, 64f / 255f, 0.52f),
                        HasRim = true,
                    });
                }

                // AOTS 飞斧叠层：3 层起渐强喷出橙金 MC 暴击火星
                if (_axeStacks >= 3)
                {
                    int interval = _axeStacks >= CharacterAbilityState.TankAxeMaxStacks ? 2 : (_axeStacks >= 6 ? 3 : 5);
                    if (_tick % interval == 0)
                    {
                        bool max = _axeStacks >= CharacterAbilityState.TankAxeMaxStacks;
                        float ox = (float)((_rng.NextDouble() - 0.5) * 26.0);
                        float oy = (float)((_rng.NextDouble() - 0.5) * 20.0);
                        Spawn(new McParticle
                        {
                            Kind = ParticleKind.Firework,
                            X = px + ox,
                            Y = py + oy,
                            Vx = (float)((_rng.NextDouble() - 0.5) * 0.5),
                            Vy = -1.0f - (float)(_rng.NextDouble() * 0.8),
                            Drag = 0.95f,
                            SizeStart = max ? 12f : 9f,
                            SizeEnd = 4f,
                            Rotation = (float)(_rng.NextDouble() * Math.Tau),
                            MaxAge = 20,
                            FrameOffset = _rng.Next(0, 40),
                            Tint = max
                                ? new Color(1f, 205f / 255f, 88f / 255f, 0.85f)
                                : new Color(1f, 138f / 255f, 56f / 255f, 0.65f),
                        });
                    }
                }
            }
            else if (_key == "mage")
            {
                // Wither Shield：旋转青白魔导云烟 + 星芒护盾
                if (_witherShieldFrames > 0)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        float a = _tick * 0.24f + i * MathF.PI + (float)((_rng.NextDouble() - 0.5) * 0.5);
                        bool spark = i == 1;
                        Spawn(new McParticle
                        {
                            Kind = spark ? ParticleKind.Firework : ParticleKind.Poof,
                            X = px + MathF.Cos(a) * 23f,
                            Y = py + MathF.Sin(a) * 23f,
                            Vx = -MathF.Sin(a) * 1.1f,
                            Vy = MathF.Cos(a) * 1.1f - 0.25f,
                            Drag = 0.93f,
                            SizeStart = spark ? 12f : 15f,
                            SizeEnd = spark ? 4f : 22f,
                            Rotation = a,
                            MaxAge = 18,
                            FrameOffset = _rng.Next(0, 40),
                            Tint = spark
                                ? new Color(215f / 255f, 250f / 255f, 1f, 0.85f)
                                : new Color(92f / 255f, 224f / 255f, 1f, 0.58f),
                        });
                    }
                }
                // LCM 低速形态：轻盈青金魔导附魔微粒
                else if (_focused && _tick % 5 == 0)
                {
                    float ox = (float)((_rng.NextDouble() - 0.5) * 28.0);
                    Spawn(new McParticle
                    {
                        Kind = ParticleKind.Firework,
                        X = px + ox,
                        Y = py + 8f,
                        Vx = (float)((_rng.NextDouble() - 0.5) * 0.25),
                        Vy = -0.9f - (float)(_rng.NextDouble() * 0.5),
                        Drag = 0.97f,
                        SizeStart = 9f,
                        SizeEnd = 4f,
                        Rotation = 0f,
                        MaxAge = 22,
                        FrameOffset = _rng.Next(0, 40),
                        Tint = new Color(150f / 255f, 232f / 255f, 1f, 0.58f),
                    });
                }
            }
            else if (_key == "archer" && _archerFocusFrames >= 20)
            {
                // 专注狙击：紫粉 MC 暴击星芒随叠层密度上升
                float k = Math.Clamp((_archerFocusFrames - 20f) / (CharacterAbilityState.ArcherFocusMaxFrames - 20f), 0f, 1f);
                int interval = k >= 0.75f ? 2 : (k >= 0.35f ? 3 : 5);
                if (_tick % interval == 0)
                {
                    float side = _rng.NextDouble() < 0.5 ? -1f : 1f;
                    float rx = side * (18f + (float)(_rng.NextDouble() * 14.0));
                    float ry = (float)((_rng.NextDouble() - 0.5) * 22.0);
                    bool full = k >= 0.85f && _rng.NextDouble() < 0.35;
                    Spawn(new McParticle
                    {
                        Kind = full ? ParticleKind.Poof : ParticleKind.Firework,
                        X = px + rx,
                        Y = py + ry,
                        Vx = side * 0.18f,
                        Vy = -1.2f - k * 0.8f,
                        Drag = 0.95f,
                        SizeStart = full ? 14f : 12f + k * 4f,
                        SizeEnd = full ? 19f : 5f,
                        Rotation = (float)(_rng.NextDouble() * Math.Tau),
                        MaxAge = 22,
                        FrameOffset = _rng.Next(0, 40),
                        Tint = full
                            ? new Color(226f / 255f, 128f / 255f, 1f, 0.62f)
                            : new Color(245f / 255f, 155f / 255f, 1f, 0.72f + 0.25f * k),
                    });
                }
            }
        }

        private void SpawnSeismicBurst(float ox, float oy, float radius)
        {
            const int count = 24;
            float baseSpeed = radius / 15f;
            for (int i = 0; i < count; i++)
            {
                float a = i * (MathF.Tau / count) + (float)((_rng.NextDouble() - 0.5) * 0.16);
                float spd = baseSpeed * (0.72f + (float)_rng.NextDouble() * 0.42f);
                ParticleKind kind = (i % 3) switch
                {
                    0 => ParticleKind.Explosion,
                    1 => ParticleKind.Poof,
                    _ => ParticleKind.Firework,
                };
                Spawn(new McParticle
                {
                    Kind = kind,
                    X = ox + MathF.Cos(a) * 14f,
                    Y = oy + MathF.Sin(a) * 14f,
                    Vx = MathF.Cos(a) * spd,
                    Vy = MathF.Sin(a) * spd,
                    Drag = 0.89f,
                    SizeStart = kind == ParticleKind.Explosion ? 24f : (kind == ParticleKind.Poof ? 22f : 16f),
                    SizeEnd = kind == ParticleKind.Firework ? 6f : 34f,
                    Rotation = a,
                    AngularVel = (float)((_rng.NextDouble() - 0.5) * 0.14),
                    MaxAge = 24 + _rng.Next(0, 8),
                    FrameOffset = _rng.Next(0, 20),
                    Tint = kind == ParticleKind.Firework
                        ? new Color(1f, 224f / 255f, 128f / 255f, 0.92f)
                        : new Color(235f / 255f, 204f / 255f, 134f / 255f, 0.85f),
                    RimTint = new Color(90f / 255f, 76f / 255f, 52f / 255f, 0.55f),
                    HasRim = kind == ParticleKind.Poof,
                });
            }
        }

        private void Spawn(in McParticle p)
        {
            if (_particles.Count >= 110)
                _particles.RemoveAt(0);
            _particles.Add(p);
        }

        private void StepParticles()
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                McParticle p = _particles[i];
                p.Age++;
                if (p.Age >= p.MaxAge)
                {
                    _particles.RemoveAt(i);
                    continue;
                }
                p.X += p.Vx;
                p.Y += p.Vy;
                p.Vx *= p.Drag;
                p.Vy *= p.Drag;
                p.Rotation += p.AngularVel;
                _particles[i] = p;
            }
        }

        public override void _Draw()
        {
            // 1) Tank 石盾就绪时的 4 枚环绕 MC 砂岩烟团（紧跟自机，无任何 SVG 线条）
            if (_key == "tank" && _stoneShield && _poof != null)
            {
                var center = new Vector2((float)_px, (float)_py);
                float baseAngle = _tick * 0.055f;
                Color rim = new(96f / 255f, 84f / 255f, 64f / 255f, 0.68f);
                Color stone = new(238f / 255f, 218f / 255f, 158f / 255f, 0.88f);
                for (int k = 0; k < 4; k++)
                {
                    float a = baseAngle + k * (MathF.Tau / 4f);
                    Vector2 pos = center + new Vector2(MathF.Cos(a) * 28f, MathF.Sin(a) * 28f);
                    DrawSpriteCentered(_poof, pos, 17f, a, rim);
                    DrawSpriteCentered(_poof, pos, 14f, a, stone);
                }
            }

            // 2) 绘制所有活跃的 MC 像素粒子
            for (int i = 0; i < _particles.Count; i++)
            {
                McParticle p = _particles[i];
                float t = p.Age / (float)Math.Max(1, p.MaxAge);
                float fade = t < 0.2f ? (t / 0.2f) : MathF.Pow(1f - (t - 0.2f) / 0.8f, 1.15f);
                float size = Mathf.Lerp(p.SizeStart, p.SizeEnd, t);
                Vector2 pos = new(p.X, p.Y);

                Texture2D? tex = p.Kind switch
                {
                    ParticleKind.Poof => _poof,
                    ParticleKind.Firework => _firework?.FrameAt((p.Age + p.FrameOffset) * (1000.0 / 60.0)),
                    ParticleKind.Explosion when _explosions is { Length: > 0 } =>
                        _explosions[Math.Min(_explosions.Length - 1, (int)(t * _explosions.Length))],
                    _ => _poof,
                };
                if (tex == null)
                    continue;

                if (p.HasRim)
                {
                    Color rim = new(p.RimTint.R, p.RimTint.G, p.RimTint.B, p.RimTint.A * fade);
                    DrawSpriteCentered(tex, pos, size + 3f, p.Rotation, rim);
                }
                Color c = new(p.Tint.R, p.Tint.G, p.Tint.B, p.Tint.A * fade);
                DrawSpriteCentered(tex, pos, size, p.Rotation, c);
            }
        }

        private void DrawSpriteCentered(Texture2D tex, Vector2 pos, float size, float rot, Color modulate)
        {
            DrawSetTransform(pos, rot, Vector2.One);
            DrawTextureRect(tex, new Rect2(-size * 0.5f, -size * 0.5f, size, size), false, modulate);
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }


    /// <summary>拆掉自机贴图（Miss 后重上贴图时用）。</summary>
    public void ClearPlayer()
    {
        _playerGlow?.QueueFree();
        _playerGlow = null;
        _playerSprite?.QueueFree();
        _playerSprite = null;
        if (_optionsView != null)
            _optionsView.Visible = false;
    }

    /// <summary>
    /// 把管理器里的弹同步成精灵：新弹建、死弹删（敌弹与自机弹共用一套）。
    /// 敌弹的图集格按弹种默认映射取，个别弹可以用 SetSlot 显式指定（演示场景按序号配色用）。
    /// </summary>
    public void SyncBullets(BulletManager manager)
    {
        RaysOnScreen = 0;
        _atlas ??= new BulletAtlas();
        if (_extraSpellBackdrop != null)
            _extraSpellBackdrop.Atlas = _atlas;
        _canceling.Clear();

        _bulletRenderer?.Begin();
        _lasers?.Begin();
        SyncBulletList(manager.EnemyBullets);
        SyncBulletList(manager.PlayerBullets);
        _bulletRenderer?.End();
        manager.Compact();

        // 消弹特效跟着管理器走：本帧列出来的才是还在消弹的弹，
        // 弹一死这里就把它从特效账本里剔掉（见 CancelFx.Sync）
        _cancelFx?.Sync(_canceling);
    }

    /// <summary>本帧通过批渲染画出的敌弹数（E-01 验收用）。</summary>
    public int BatchedBullets => _bulletRenderer?.RenderedCount ?? 0;

    /// <summary>战斗特效层（命中 / 击破 / 清弹涟漪）。</summary>
    public CombatFx? CombatFx => _combatFx;

    /// <summary>消弹粒子特效层。</summary>
    internal CancelFx? CancelFxLayer => _cancelFx;

    /// <summary>消弹已播完的那一帧，清掉爆炸层账本（通关 / 拆场景用）。</summary>
    public void ClearCancelFx() => _cancelFx?.Clear();

    /// <summary>指定某一发敌弹的图集格（演示场景用；正式弹幕走弹种默认映射）。</summary>
    public void SetSlot(BulletEntity bullet, string slot) => _slots[bullet] = slot;

    private void SyncBulletList(List<BulletEntity> bullets)
    {
        foreach (BulletEntity bullet in bullets)
        {
            if (!bullet.Alive)
            {
                if (_sprites.Remove(bullet, out Sprite2D? dead))
                {
                    _spriteSlots.Remove(dead);
                    dead.QueueFree();
                }

                _slots.Remove(bullet);
                continue;
            }

            if (bullet.DrawnBySpell)
                continue;

            if (!bullet.IsPlayerBullet && (bullet.Kind == BulletKind.Beam ||
                bullet.Kind == BulletKind.Laser && bullet.LaserHalfLength > 0))
            {
                _lasers?.Add(bullet);
                if (bullet.IsRay)
                    RaysOnScreen++;
                continue;
            }

            // 射线（链式贴图、长度可变）与自机弹（贴图各异、数量少）保留独立精灵；
            // 敌弹是大头，走 MultiMesh 批渲染
            if (bullet.IsRay || bullet.IsPlayerBullet || bullet.HasCustomSprite)
                SyncSingleSprite(bullet);
            else
                SyncBatchedEnemyBullet(bullet);
        }
    }

    /// <summary>单颗精灵的同步（自机弹 / 射线）：建、摆、转、染色。</summary>
    private void SyncSingleSprite(BulletEntity bullet)
    {
        int factor = DisplayOptions.RenderScales[_root.Config.RenderScaleIndex];
        if (!_sprites.TryGetValue(bullet, out Sprite2D? sprite))
        {
            sprite = bullet.IsPlayerBullet
                ? CreatePlayerBulletSprite(bullet, factor)
                : bullet.IsRay ? CreateEnemyRaySprite(bullet) : CreateEnemyBulletSprite(bullet);
            _battle!.AddChild(sprite);
            _sprites[bullet] = sprite;
        }

        if (bullet.IsPlayerBullet && sprite.Scale.X != 1f / factor)
            SetPlayerBulletTexture(sprite, bullet, factor);

        if (bullet.IsRay)
        {
            UpdateRaySprite(sprite, bullet);
            RaysOnScreen++;
            return;
        }

        sprite.Position = new Vector2((float)bullet.X, (float)bullet.Y);

        if (bullet.IsPlayerBullet)
        {
            double correction = bullet.SpriteAngle is double angle ? angle * Math.PI / 180.0 : _bulletAngleRad;
            sprite.Rotation = (float)(bullet.Angle + Math.PI / 2.0 - correction);
        }
        else if (bullet.HasCustomSprite && EnemyBulletSprites.RotatesToHeading(bullet.Kind))
        {
            sprite.Rotation = (float)(Math.Atan2(bullet.Vy, bullet.Vx) - Math.PI / 2);
        }

        (bool visible, Color modulate) = CancelSkin(bullet);
        sprite.Visible = visible;
        if (visible)
            sprite.Modulate = modulate;

        if (bullet.CancelTimer > 0)
        {
            if (!bullet.CancelRender)
                return;
            if (bullet.CancelDelay <= 0)
            {
                // 起爆阶段：弹体不画，爆炸帧由 CancelFx 接管
                _canceling.Add(bullet);
                return;
            }
        }
    }

    /// <summary>
    /// 敌弹批渲染（E-01）：同槽位（同贴图）的敌弹塞进同一个 MultiMesh，
    /// 每帧整批重建。位置 / 朝向 / 消弹着色与精灵版完全同一套口径。
    /// </summary>
    private void SyncBatchedEnemyBullet(BulletEntity bullet)
    {
        BulletRenderer renderer = _bulletRenderer!;
        BulletAtlas atlas = _atlas!;

        // 该弹此前若以精灵形式存在（同一颗弹不会在两种路径间切换，
        // 这里只是防御：清掉可能的残留）
        if (_sprites.Remove(bullet, out Sprite2D? stale))
        {
            _spriteSlots.Remove(stale);
            stale.QueueFree();
        }

        // 消弹动画：与精灵版同一套口径（见 CancelSkin）。
        // 注意顺序：起爆阶段的弹必须先记进 _canceling 再 return，
        // 否则爆炸帧永远画不出来（弹凭空消失）—— 之前正是踩了这个坑。
        (bool visible, Color modulate) = CancelSkin(bullet);
        if (bullet.CancelTimer > 0)
        {
            if (!bullet.CancelRender)
                return;
            if (bullet.CancelDelay <= 0)
            {
                _canceling.Add(bullet);
                return;
            }
        }

        if (!visible)
            return;

        // 弹色可以中途变（丝符的蛛网「成网」时由紫转绿）：槽位每帧重算
        string slot = ResolveEnemySlot(bullet);
        var visual = (slot, bullet.SpriteTint);
        if (!_slotVisual.TryGetValue(visual, out int visualId))
        {
            Texture2D? texture = atlas.Get(slot, bullet.SpriteTint);
            if (texture == null)
                return;
            visualId = _nextVisualId++;
            _slotVisual[visual] = visualId;
            renderer.Register(visualId, texture, 16384);
        }

        // MultiMesh 的 QuadMesh 是 3D 口径（UV 的 V 轴朝上），贴到 2D 画布上会被
        // 上下翻一次：同一组角度比 Sprite2D 少转 180°。用方向网格与源版参考图
        // 逐格比对量出来的（8 个方向全部差 180°），所以这里补 π —— 等价于 θ-90°。
        float rotation = bullet.Kind switch
        {
            // 激光贴图的尖端朝左，QuadMesh 的纵向翻转不改变这条横轴。
            BulletKind.Laser => (float)(bullet.Angle + Math.PI),
            _ when EnemyBulletSprites.RotatesToHeading(bullet.Kind) => (float)(bullet.Angle - Math.PI / 2.0),
            _ => 0f,
        };
        // 图集默认按原生尺寸缩放，显式指定短边时单独换算。判定用的 SizeScale 不参与。
        float spriteScale = (float)EnemyBulletSprites.Scale;
        if (bullet.SpriteSize > 0)
        {
            Vector2 size = BulletAtlas.SlotSize(slot);
            spriteScale = bullet.SpriteSize / Mathf.Min(size.X, size.Y);
        }
        renderer.Submit(visualId, (float)bullet.X, (float)bullet.Y, rotation,
                        spriteScale, bullet.ModulateAtlasWithColor
                            ? modulate * ToColor(bullet.Color) : modulate);

        if (bullet.AdditiveGlow && bullet.CancelTimer <= 0)
        {
            if (_bulletGlowVisualId < 0)
            {
                _bulletGlowTexture ??= CreateBulletGlowTexture();
                _bulletGlowVisualId = _nextVisualId++;
                renderer.Register(_bulletGlowVisualId, _bulletGlowTexture, 16384,
                    additive: true, zIndex: 2, smooth: true);
            }
            float haloAlpha = bullet.Kind switch
            {
                BulletKind.BigOrb => 0.62f,
                BulletKind.Big => 0.54f,
                _ => 0.46f,
            };
            float haloScale = (float)(bullet.VisualRadius * 2.55 / 32.0);
            Color haloColor = new(
                Mathf.Max(0.22f, bullet.Color.R / 255f),
                Mathf.Max(0.18f, bullet.Color.G / 255f),
                Mathf.Max(0.12f, bullet.Color.B / 255f),
                haloAlpha);
            renderer.Submit(_bulletGlowVisualId, (float)bullet.X, (float)bullet.Y, 0f,
                haloScale, haloColor);

            if (!_additiveSlotVisual.TryGetValue(visual, out int addId))
            {
                Texture2D? texture = atlas.Get(slot, bullet.SpriteTint);
                if (texture != null)
                {
                    addId = _nextVisualId++;
                    _additiveSlotVisual[visual] = addId;
                    renderer.Register(addId, texture, 16384, additive: true, zIndex: 3, smooth: false);
                }
                else
                {
                    addId = -1;
                }
            }
            if (addId >= 0)
            {
                renderer.Submit(addId, (float)bullet.X, (float)bullet.Y, rotation,
                    spriteScale, new Color(1f, 1f, 1f, 0.90f));
            }
        }

        if (bullet.CancelTimer > 0 && bullet.CancelRender)
            _canceling.Add(bullet);
    }

    private static GradientTexture2D CreateBulletGlowTexture() => new()
    {
        Width = 64,
        Height = 64,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(.5f, .5f),
        FillTo = new Vector2(1, .5f),
        Gradient = new Gradient
        {
            Offsets = [0f, .28f, .62f, 1f],
            Colors =
            [
                new(1f, 1f, 1f, 1f),
                new(1f, 1f, 1f, .68f),
                new(1f, 1f, 1f, .22f),
                new(1f, 1f, 1f, 0f),
            ],
        },
    };

    /// <summary>
    /// 消弹期间**弹体本身**那层的处理（源版 `_draw_cancelled` 开头那几行）：
    ///
    ///   · `cancel_render = false`（满屏清弹时被预算抽样掉的）→ 整帧不画
    ///   · `cancel_delay > 0`（等距离错峰爆开）→ 只留 72/255 的静止残影
    ///   · 起爆阶段 → 弹体完全不画，改由 <see cref="CancelFx"/> 播 explosion.gif
    ///
    /// 早先这里还自己做「白闪→主题色收束」的染色，那是自造的，已按源版口径删掉。
    /// </summary>
    private static (bool Visible, Color Modulate) CancelSkin(BulletEntity bullet)
    {
        if (bullet.CancelTimer <= 0)
            return (true, Colors.White);

        if (!bullet.CancelRender)
            return (false, Colors.White);

        if (bullet.CancelDelay > 0)
            return (true, new Color(1f, 1f, 1f, 72f / 255f));

        return (false, Colors.White);
    }

    private static Color ToColor(BulletColor color) =>
        new(color.R / 255f, color.G / 255f, color.B / 255f);

    /// <summary>敌弹当前应使用的图集槽位（含「按弹色挑色块」）。</summary>
    private string ResolveEnemySlot(BulletEntity bullet)
    {
        // 优先级：弹自带的槽位覆盖（源版 sprite_slot）> 演示场景的显式指定 > 弹种默认
        string slot = bullet.SlotOverride
                      ?? (_slots.TryGetValue(bullet, out string? custom)
                          ? custom
                          : EnemyBulletSprites.SlotFor(bullet.Kind));

        // 再按弹色挑同排最接近的色块（源版 pick_color_slot）
        return _atlas?.PickColorSlot(slot, bullet.Color) ?? slot;
    }

    private Sprite2D CreateEnemyBulletSprite(BulletEntity bullet)
    {
        Texture2D? texture;
        float size = 0f;
        string? enemySlot = null;

        if (bullet is { HasCustomSprite: true, SpritePath: { } path })
        {
            texture = AssetLibrary.LoadTexture(path);
            size = bullet.SpriteSize;
        }
        else
        {
            enemySlot = ResolveEnemySlot(bullet);
            texture = _atlas?.Get(enemySlot);
            // 敌弹按永夜抄同款占屏比例放大：贴图等比 ×1.5（非方形槽位同样只放大 1.5）
            size = 0f;
        }

        var sprite = new Sprite2D
        {
            Texture = texture,
            Centered = true,
            // 弹幕是像素素材，源版给整个图集打了 gl_nearest（bullet_atlas.py），
            // 放大后必须是硬边；线性采样会糊成一团软边
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };

        if (texture != null)
        {
            float scale = enemySlot != null
                ? (float)EnemyBulletSprites.Scale
                : (size > 0f ? size / texture.GetHeight() : 1f);
            sprite.Scale = new Vector2(scale, scale);
            if (bullet is { HasCustomSprite: true, SpriteGlowColor: { } glowColor, SpriteGlowPadding: > 0, SpriteSize: > 0 })
            {
                int factor = DisplayOptions.RenderScales[_root.Config.RenderScaleIndex];
                Texture2D glow = BulletSpriteGlow.Get(texture, bullet.SpriteSize, bullet.SpriteGlowPadding, factor);
                sprite.AddChild(new Sprite2D
                {
                    Texture = glow,
                    Scale = Vector2.One / (scale * factor),
                    SelfModulate = ToColor(glowColor),
                    ShowBehindParent = true,
                });
            }
        }

        if (enemySlot != null)
            _spriteSlots[sprite] = enemySlot;

        return sprite;
    }

    private Sprite2D CreatePlayerBulletSprite(BulletEntity bullet, int factor)
    {
        var sprite = new Sprite2D
        {
            Centered = true,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            // 烟花射线在普通自机弹下方。
            ZIndex = bullet.IsRay ? 0 : 2,
        };
        SetPlayerBulletTexture(sprite, bullet, factor);
        return sprite;
    }

    private void SetPlayerBulletTexture(Sprite2D sprite, BulletEntity bullet, int factor)
    {
        string path = string.IsNullOrEmpty(bullet.SpritePath) ? _defaultShotPath : bullet.SpritePath;
        if (!path.Contains('/'))
            path = $"sprites/bullets/{path}";
        int defaultSize = bullet.IsRay ? 14 : DefaultShotSize;
        int size = bullet.SpriteSize > 0 ? bullet.SpriteSize : defaultSize;
        sprite.Texture = bullet.IsRay
            ? _playerBulletArt.Ray(path, size, Math.Max(1, (int)Math.Round(bullet.RayLength)), factor)
            : _playerBulletArt.Shot(path, size, factor);
        sprite.Scale = Vector2.One / factor;
    }

    /// <summary>
    /// 自机贴图的预处理结果（源版 player.py::_load_player_sprite + _get_player_glow）：
    ///
    ///   · 源版先按 alpha≥8 裁掉透明边，再把内容缩到高 60 —— 所以「60」是**可见角色**
    ///     的高度，不是整张 1024×1536 画布的高度。之前直接按整张图缩，角色实际只有
    ///     56~59px，看起来比原版小一圈；
    ///   · 柔光不是「放大一圈的剪影」，而是把白色剪影按半径 6 的圆盘逐像素偏移叠加，
    ///     每次叠的 alpha = 28·(1 - d/6)，所以轮廓外是一圈真实的距离衰减光晕；
    ///   · 贴图本体保留原始分辨率（Godot 用 mipmap 采样），柔光按 3x 超采样烘、
    ///     绘制时缩回逻辑尺寸，和源版 factor=3 的光晕同口径。
    /// </summary>
    private sealed class PlayerArt
    {
        /// <summary>
        /// 柔光按 3x 超采样烘：源版在 factor=3 时是在 147×216 的真实像素上做圆盘叠加，
        /// 轮廓边缘的峰值更亮、过渡更窄。若只烘 1x（49×72）再交给 GPU 放大，边缘会被
        /// 线性插值摊薄，看起来比源版淡一圈。这里固定烘 3x，绘制时缩回逻辑尺寸。
        /// </summary>
        public const int GlowSupersample = 3;

        private static readonly Dictionary<Texture2D, PlayerArt?> Cache = new();

        public readonly Texture2D Texture;
        public readonly Rect2I Region;
        public readonly float Scale;
        public readonly Vector2 DrawSize;
        public readonly ImageTexture? Glow;
        public readonly float GlowScale;

        private PlayerArt(Texture2D texture, Rect2I region, float scale, Vector2 drawSize,
                          ImageTexture? glow)
        {
            Texture = texture;
            Region = region;
            Scale = scale;
            DrawSize = drawSize;
            Glow = glow;
            GlowScale = 1f / GlowSupersample;
        }

        public static PlayerArt? Get(Texture2D? texture)
        {
            if (texture == null)
                return null;
            if (Cache.TryGetValue(texture, out PlayerArt? cached))
                return cached;

            Image? raw = texture.GetImage();
            if (raw == null)
            {
                Cache[texture] = null;
                return null;
            }

            // 取副本再改：GetImage 有可能是贴图内部那张图，直接改会把原贴图也裁掉
            Image image = raw.Duplicate() as Image ?? raw;
            if (image.IsCompressed())
                image.Decompress();
            if (image.GetFormat() != Image.Format.Rgba8)
                image.Convert(Image.Format.Rgba8);
            if (image.HasMipmaps())
                image.ClearMipmaps();

            Rect2I region = AlphaBounds(image);
            int targetH = Mathf.Max(1, Mathf.RoundToInt(SpriteHeight));
            int targetW = Mathf.Max(1, Mathf.RoundToInt(
                region.Size.X * SpriteHeight / Mathf.Max(1, region.Size.Y)));
            float scale = SpriteHeight / Mathf.Max(1, region.Size.Y);
            var drawSize = new Vector2(region.Size.X * scale, region.Size.Y * scale);

            ImageTexture? glow = BuildGlow(image, region, targetW, targetH);
            var art = new PlayerArt(texture, region, scale, drawSize, glow);
            Cache[texture] = art;
            return art;
        }

        /// <summary>源版 pygame `get_bounding_rect(min_alpha=8)`：alpha≥8 的最小包围盒。</summary>
        private static Rect2I AlphaBounds(Image image)
        {
            int w = image.GetWidth();
            int h = image.GetHeight();
            byte[] pixels = image.GetData();
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * w * 4;
                for (int x = 0; x < w; x++)
                {
                    if (pixels[row + x * 4 + 3] < 8)
                        continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }

            return maxX < 0
                ? new Rect2I(0, 0, w, h)
                : new Rect2I(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        /// <summary>
        /// 源版 `player.py::_get_player_glow`：把缩放后的贴图抠成白色剪影（alpha≥32），
        /// 再以半径 6 的圆盘逐偏移叠到光晕图上。每偏移一次，整张剪影的 alpha 设为
        /// `28·(1 - d/6)`（int 截断），多次叠加后轮廓外形成 0→28 渐隐、轮廓内接近实心。
        ///
        /// 这里按 `GlowSupersample=3` 的超采样尺寸烘（半径同步 ×3），绘制时缩回逻辑
        /// 尺寸；与源版 factor=3 的光晕分辨率一致，边缘亮度不会被线性放大摊薄。
        /// </summary>
        private static ImageTexture? BuildGlow(Image image, Rect2I region, int targetW, int targetH)
        {
            const int factor = GlowSupersample;
            int realW = targetW * factor;
            int realH = targetH * factor;

            Image small = image.GetRegion(region);
            // 26 倍缩小取剪影：Bilinear 只采 2×2，会漏掉发丝这类细结构；
            // Lanczos 做面积式重采样，柔光轮廓才跟得上贴图边缘。
            small.Resize(realW, realH, Image.Interpolation.Lanczos);
            byte[] smallPixels = small.GetData();

            bool[] mask = new bool[realW * realH];
            for (int i = 0; i < mask.Length; i++)
                mask[i] = smallPixels[i * 4 + 3] >= 32;

            int radius = Mathf.Max(1, Mathf.RoundToInt(GlowPad * factor));
            int w = realW + radius * 2;
            int h = realH + radius * 2;
            var alpha = new float[w * h];
            const int maxAlpha = 28;

            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > radius)
                        continue;

                    // 源版是 int(max_alpha * (1 - dist/radius))，截断不四舍五入
                    int a = (int)(maxAlpha * (1.0 - dist / radius));
                    if (a <= 0)
                        continue;
                    float src = a / 255f;

                    for (int y = 0; y < realH; y++)
                    {
                        int srcRow = y * realW;
                        int dstRow = (y + radius + dy) * w + radius + dx;
                        for (int x = 0; x < realW; x++)
                        {
                            if (!mask[srcRow + x])
                                continue;
                            int i = dstRow + x;
                            alpha[i] = src + alpha[i] * (1f - src);
                        }
                    }
                }
            }

            var pixels = new byte[w * h * 4];
            for (int i = 0; i < alpha.Length; i++)
            {
                int a = Mathf.Clamp(Mathf.RoundToInt(alpha[i] * 255f), 0, 255);
                if (a == 0)
                    continue;
                int p = i * 4;
                pixels[p] = 255;
                pixels[p + 1] = 255;
                pixels[p + 2] = 255;
                pixels[p + 3] = (byte)a;
            }

            Image glowImage = Image.CreateFromData(w, h, false, Image.Format.Rgba8, pixels);
            glowImage.GenerateMipmaps();   // 1x/2x 呈现时缩采样不抖
            return ImageTexture.CreateFromImage(glowImage);
        }
    }

    private Sprite2D CreateEnemyRaySprite(BulletEntity bullet)
    {
        Texture2D? beam = _atlas?.Get(bullet.ResolvedSlot);
        if (beam is AtlasTexture atlas && atlas.Region.Size.Y > 2)
        {
            Rect2 region = atlas.Region;
            region.Position += new Vector2(0, 1);
            region.Size -= new Vector2(0, 2);
            beam = new AtlasTexture { Atlas = atlas.Atlas, Region = region, FilterClip = true };
        }
        else if (beam != null && beam.GetHeight() > 2)
        {
            // BulletAtlas.Get 返回的是带 SetSizeOverride 的 ImageTexture，同样裁掉首尾 1px 透明边
            beam = new AtlasTexture
            {
                Atlas = beam,
                Region = new Rect2(0, 1, beam.GetWidth(), beam.GetHeight() - 2),
                FilterClip = true,
            };
        }
        var sprite = new Sprite2D { Texture = beam, Centered = true };
        if (beam != null)
            sprite.Scale = new Vector2((float)EnemyBulletSprites.Scale, (float)bullet.RayLength / beam.GetHeight());
        return sprite;
    }

    private void UpdateRaySprite(Sprite2D sprite, BulletEntity bullet)
    {
        double half = bullet.RayLength * 0.5;
        sprite.Position = new Vector2(
            (float)(bullet.X + Math.Cos(bullet.Angle) * half),
            (float)(bullet.Y + Math.Sin(bullet.Angle) * half));
        sprite.Rotation = (float)(bullet.Angle + Math.PI / 2.0);

        if (!bullet.IsPlayerBullet)
        {
            sprite.Visible = bullet.CancelTimer <= 0;
            return;
        }

        // 源版 ray_alpha：(1 - age/lifetime)^1 * 255，出现几帧就淡掉
        double t = Math.Clamp(bullet.Age / (double)Math.Max(1, bullet.Lifetime), 0.0, 1.0);
        sprite.Modulate = new Color(1f, 1f, 1f, (float)(1.0 - t));
    }

    /// <summary>把在场敌人同步成节点：新出的建、退场的删、剩下的刷位置与血条。</summary>
    public void SyncEnemies(EnemyManager enemies)
    {
        if (_battle == null)
            return;

        List<EnemyEntity> active = enemies.GetActiveEnemies();
        active.RemoveAll(enemy => enemy is KaemanWatchSkull);
        foreach (EnemyEntity enemy in active)
        {
            if (_enemyViews.ContainsKey(enemy))
                continue;
            var view = new EnemyView { Name = $"Enemy{enemy.Id}" };
            _battle.AddChild(view);
            view.Bind(enemy);
            _enemyViews[enemy] = view;
        }

        if (_enemyViews.Count > active.Count)
        {
            var stale = new List<EnemyEntity>();
            foreach (EnemyEntity enemy in _enemyViews.Keys)
            {
                if (!active.Contains(enemy))
                    stale.Add(enemy);
            }

            foreach (EnemyEntity enemy in stale)
            {
                _enemyViews[enemy].QueueFree();
                _enemyViews.Remove(enemy);
            }
        }

        foreach (EnemyView view in _enemyViews.Values)
            view.Refresh();
    }

    public void BindBoss(BossEntity boss, string spritePath, double spriteHeight)
    {
        if (_battle == null)
            return;

        BossBattleSprites? battleSprites = BossBattleSprites.Load(spritePath);
        string maskPath = BossSprites.ResolveMaskPath(spritePath, _root.Config.BossArt);
        spritePath = BossSprites.ResolvePath(spritePath, _root.Config.BossArt);

        // 道中 Boss → 关底 Boss 会连续 Bind 两次；不先收掉旧节点的话，
        // 道中 Boss 的立绘 / 血条 / 横幅会一直留在战斗区里
        ClearBoss();

        _bossBody = new BossBody { Name = "BossBody" };
        _battle.AddChild(_bossBody);
        _bossBody.Bind(boss, spritePath, maskPath, spriteHeight, battleSprites);

        _originalBossSprite = spritePath;
        _originalBossMask = maskPath;
        _alternateBossBody = battleSprites?.AlternateBody;
        _originalBossHeight = spriteHeight;
        _bossSpecialHeight = null;

        if (_bridgeDarkness != null)
        {
            _stage4SpellView = new Stage4SpellView { Name = "Stage4SpellView" };
            _battle.AddChild(_stage4SpellView);
            _battle.MoveChild(_stage4SpellView, _bossBody.GetIndex());
            _stage4SpellView.Refresh(boss);
        }
        if (_witherHall)
        {
            _stage5SpellView = new Stage5SpellView { Name = "Stage5SpellView", ZIndex = 4 };
            _battle.AddChild(_stage5SpellView);
            _battle.MoveChild(_stage5SpellView, _bossBody.GetIndex());
        }

        _bossHud = new BossHud { Name = "BossHud" };
        _battle.AddChild(_bossHud);
        _bossHud.Bind(boss, spritePath, _bannerHost);

        // 符卡背景：压在关卡背景之上、弹幕之下（源版 stage1.draw 的绘制顺序）。
        // 由 BattleView 自己持有，这样 Boss 本体收掉之后它还能把淡出播完。
        if (_spellBg == null)
        {
            _spellBg = new SpellBackground { UseBlackPlaceholder = _stage6View != null };
            _battle.AddChild(_spellBg);
            int at = _bombTint?.GetParent() == _battle ? _bombTint.GetIndex() : 1;
            _battle.MoveChild(_spellBg, Math.Max(0, at));
        }

        _spellBg.Bind(boss);

        RefreshBossBody(boss);
        _bossHud.Refresh();
    }

    private void SetBossFxArt(Texture2D? texture, double spriteHeight)
    {
        _bossArt = texture;
        _bossArtHeight = spriteHeight;
        if (_combatFx != null)
        {
            // 受击白闪与击破演出跟随战斗框里的 Boss 贴图。
            _combatFx.BossArt = _bossArt;
            _combatFx.BossArtHeight = _bossArtHeight;
        }

    }

    private void RefreshBossBody(BossEntity boss, double defeatDialogueDt = 0)
    {
        if (_bossBody == null)
            return;

        if (defeatDialogueDt > 0 && !boss.Alive && _combatFx?.HasDeathEffect(boss) != true)
            _bossBody.RefreshDefeatDialogue(boss, defeatDialogueDt);
        else
            _bossBody.Refresh(boss);
        if (_bossHud != null)
            _bossHud.BodyCenter = _bossBody.Position;
        if (_combatFx != null)
            _combatFx.BossVisual = (boss, _bossBody.Position);

        var pose = _bossBody.DisplayArt;
        double height = pose?.Height ?? 0.0;
        if (pose?.Texture != _bossArt || height != _bossArtHeight)
            SetBossFxArt(pose?.Texture, height);
    }

    /// <summary>Boss 每帧刷新：本体、血条、符卡横幅。</summary>
    public void RefreshBoss(BossEntity boss, double defeatDialogueDt = 0)
    {
        _extraSpellView?.Refresh(boss);
        _extraSpellBackdrop?.Refresh(boss);
        _bridgeDarkness?.SetFront(boss.Stage4Pattern?.DarknessFront);
        _stage4SpellView?.Refresh(boss);
        bool giantOne = boss.Stage4Pattern?.Giants is { Roster.Length: 0 };
        double? specialHeight = boss switch
        {
            _ when giantOne => Stage4Spells.GiantOneHeight,
            { Stage5Pattern: Stage5Spells.LividState } when _stage5SpellView != null => 58,
            { Stage5Pattern: Stage5Spells.TerminalState } when _stage5SpellView != null => 64,
            { ExtraPattern: ExtraSpells.QuadState } when _extraSpellBackdrop != null =>
                Math.Max(64, Math.Truncate(_originalBossHeight * .72)),
            _ => null,
        };
        if (_bossSpecialHeight != specialHeight)
        {
            _bossSpecialHeight = specialHeight;
            string art = giantOne ? _alternateBossBody ?? Stage4Spells.GiantOneSprite : _originalBossSprite;
            string mask = giantOne ? Stage4Spells.GiantOneSprite : _originalBossMask;
            _bossBody?.SetArt(boss, art, mask, _originalBossHeight, specialHeight, showBattlePoses: !giantOne);
        }
        RefreshBossBody(boss, defeatDialogueDt);
        _stage5SpellView?.Refresh(boss, _bossArt);
        if (_bossBody != null && (boss.Stage5Pattern is Stage5Spells.LividState || boss.ExtraPattern is ExtraSpells.BacteState))
            _bossBody.Visible = false;
        _bossHud?.Refresh();
    }

    /// <summary>符卡特殊背景推进一帧（源版 `boss.update` 里的 `spell_bg.update`）。</summary>
    public void TickSpellBackground(double dt) => _spellBg?.Advance(dt);

    /// <summary>战斗特效推进一帧（源版 `battle_fx.update`，暂停时不推）。</summary>
    public void TickCombatFx(double dt) => _combatFx?.Tick(dt);

    /// <summary>
    /// 收起 Boss 本体（源版 `_hide_body_after_death`）：击破演出接管立绘，
    /// 之后本体不再绘制。血条由 HUD 自己的 alive 判断收掉。
    /// </summary>
    public void HideBossBody() => _bossBody?.HideBody();

    /// <summary>
    /// 击破演出（源版 `BattleEffects.spawn_enemy_death`）：小怪的贴图/高度读自己的
    /// 贴图集，Boss 用当前这一面登记的立绘。没有贴图时退化成纯元素特效。
    /// </summary>
    public void SpawnDeathFx(ICombatTarget target)
    {
        if (_combatFx == null)
            return;

        if (target is BossEntity)
        {
            _combatFx.SpawnEnemyDeath(target, _bossArt, _bossArtHeight, true);
            return;
        }

        if (target is Stage4Spells.Giant giant)
        {
            _combatFx.SpawnEnemyDeath(target, AssetLibrary.LoadTexture(giant.Sprite), giant.Height, false);
            return;
        }

        if (target is Stage4Spells.Soldier)
        {
            _combatFx.SpawnEnemyDeath(target, AssetLibrary.LoadTexture("sprites/enemies/stage4/terracotta.png"), 38.0, false, repeatable: true);
            return;
        }

        if (target is Stage4Spells.Golem)
        {
            _combatFx.SpawnEnemyDeath(target, AssetLibrary.LoadTexture("sprites/enemies/stage4/Sleeping_Golem.png"), 68.0, false, repeatable: true);
            return;
        }

        Texture2D? texture = EnemySprites.Texture(target.FxSpriteSet);
        double height = target.FxSpriteHeight > 0
            ? target.FxSpriteHeight
            : texture?.GetHeight() ?? 0.0;
        _combatFx.SpawnEnemyDeath(target, texture, height, false);
    }

    /// <summary>
    /// 收掉全部弹幕精灵（通关时用）。只清管理器里的弹不够 —— 精灵是按弹对象
    /// 现建的，管理器列表一空，同步循环就再也遍历不到它们了。
    /// </summary>
    public void ClearAllBulletSprites()
    {
        _lasers?.Begin();
        _lasers?.ClearRay();
        foreach (Sprite2D sprite in _sprites.Values)
            sprite.QueueFree();

        _sprites.Clear();
        _slots.Clear();
        _spriteSlots.Clear();
        // 弹全没了，还挂着的消弹环/受击环也一并清掉，否则会停在画面上
        _cancelFx?.Clear();
        _canceling.Clear();
    }

    public void ClearBoss()
    {
        _lasers?.ClearRay();
        _bossBody?.QueueFree();
        _bossHud?.QueueFree();
        _stage4SpellView?.QueueFree();
        _stage5SpellView?.QueueFree();
        _bossBody = null;
        _bossHud = null;
        _stage4SpellView = null;
        _stage5SpellView = null;

        if (_spellBg != null)
        {
            _spellBg.QueueFree();
            _spellBg = null;
        }

        _bossArt = null;
        _bossArtHeight = 0.0;
        if (_combatFx != null)
        {
            _combatFx.BossArt = null;
            _combatFx.BossArtHeight = 0.0;
            _combatFx.BossVisual = null;
        }
    }

    /// <summary>只收 HUD（通关时用：立绘与血条消失，符卡背景继续淡出）。</summary>
    public void ClearBossHud()
    {
        _bossHud?.QueueFree();
        _bossHud = null;
    }

    // --- 拆装 ---

    public void Detach()
    {
        _backdrop?.QueueFree();
        _host?.QueueFree();
        _bannerHost?.QueueFree();
        _backdrop = null;
        _host = null;
        _bannerHost = null;
        _battle = null;
        _lasers = null;
        _background = null;
        _cave = null;
        _burrow3D = null;
        _end3D = null;
        _catacombs3D = null;
        _sadan3D = null;
        _witherLords3D = null;
        _witherKing3D = null;
        _bridgeDarkness = null;
        _secondBackground = null;
        _darkLayer = null;
        _playerSprite = null;
        _playerGlow = null;
        _hitbox = null;
        _passiveView = null;
        _optionsView = null;
        _cancelFx = null;
        _bossBody = null;
        _bossHud = null;
        _spellBg = null;
        _stage4SpellView = null;
        _stage5SpellView = null;
        _witherHall = false;
        _stage6View = null;
        _extraSpellView = null;
        _extraSpellBackdrop = null;
        _stage6Scene = _stage6PreviousScene = null;
        _stage6ScenePath = null;
        _stage6SceneAlpha = 0;
        _sprites.Clear();
        _slots.Clear();
        _spriteSlots.Clear();
        _additiveSlotVisual.Clear();
        _bulletGlowVisualId = -1;
        _canceling.Clear();
        foreach (EnemyView view in _enemyViews.Values)
            view.QueueFree();
        _enemyViews.Clear();
    }
}
