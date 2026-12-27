using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 五面「凋零之厅 ~ The Wither Lords」专用 **Boss Rush 驱动的五场域惰性加载 3D 体素背景**：
///   与其他面（道中滚动 → 单次换景）不同，五面是连续 8 场 Boss Rush，本组件按当前登场 Boss 名称
///   实时切换并惰性构建五座 1:1 还原 Hypixel SkyBlock F7 的独立真体素 3D 场域：
///     1. BloodRoom      （The Watcher / Professor / Thorn / Livid）：血房祭坛，随四位收藏品平滑切换色温与传送门光色
///     2. MaxorFactory   （Maxor）：1:1 还原 maxor/bg.png —— 海晶灯跑道、悬垂巨石链、火盆壁灯、金色激光高拱门
///     3. StormPillars   （Storm）：1:1 还原 storm/bg.png —— 熔岩巨坑中央石台与黄/绿/红/紫四色巨型碾压柱及熔岩瀑布
///     4. GoldorTunnel   （Goldor）：1:1 还原 goldor/bg.png —— 循环滚动暗黑中世纪熔岩通道、4×4 暗石垫、三联拱窗、骷髅拱心石
///     5. NecronLava     （Necron）：1:1 还原 NecronP.png —— 圆形熔岩反应炉、八辐悬浮星台、断裂外环步道、八根暗肋巨柱、青光竖槽与陶瓦高廊
///
/// 切换新场域时复用 3.6s 东方风格三拍式双层 FBM 流云幕布（Maxor → Storm 时镜头额外自高处坠落呼应陷阱门剧情）。
/// </summary>
public partial class Stage5WitherLords3DBackground : Node2D
{
    private const string Stage1TexDir = "backgrounds/stage1/burrow3d/";
    private const string Stage2TexDir = "backgrounds/stage2/end3d/";
    private const string Stage3TexDir = "backgrounds/stage3/catacombs3d/";
    private const string Stage4TexDir = "backgrounds/stage4/sadan3d/";
    private const string Stage6TexDir = "backgrounds/stage6/witherking3d/";

    // Goldor scrolling tunnel constants (exact match to Stage 6)
    private const int TunW = 30;
    private const int TunH = 22;
    private const int TunD = 128;
    private const int ChunkCount = 4;
    private const int ChunkLen = TunD / ChunkCount; // 32
    private const float TunHalfW = TunW * 0.5f;     // 15
    private const float TunBackZ = -98.0f;
    private const float TunFrontZ = TunBackZ + TunD; // +30
    private const float BaseScrollSpeed = 8.4f;

    public enum Stage5Arena
    {
        BloodRoom = 0,
        MaxorFactory = 1,
        StormPillars = 2,
        GoldorTunnel = 3,
        NecronLava = 4,
    }

    private SubViewport? _viewport;
    private TextureRect? _display;
    private ColorRect? _transitionVeil;
    private ShaderMaterial? _transitionVeilMat;
    private Godot.Environment? _environment;
    private Camera3D? _camera;
    private ShaderMaterial? _mistMatFar;
    private ShaderMaterial? _mistMatNear;
    private ShaderMaterial? _bloodPortalMat;
    private ShaderMaterial? _maxorLaserMat;

    private readonly Dictionary<Stage5Arena, Node3D> _arenaRoots = new();
    private readonly List<Node3D> _goldorChunks = new();
    private readonly List<FlameHalo> _flameHalos = new();
    private readonly List<DustMote> _dustMotes = new();
    private readonly List<ShaderMaterial> _fogMaterials = new();
    private readonly List<ShaderMaterial> _addMaterials = new();

    private Shader? _opaqueShader;
    private Shader? _alphaShader;
    private Shader? _addShader;

    // Shared voxel textures
    private Texture2D _texCobble = null!;
    private Texture2D _texBlackTerracotta = null!;
    private Texture2D _texMist = null!;
    private Texture2D _texObsidian = null!;
    private Texture2D _texStoneBrick = null!;
    private Texture2D _texSmoothStone = null!;
    private Texture2D _texFire = null!;
    private Texture2D _texPurpleWool = null!;
    private Texture2D _texMossyBrick = null!;
    private Texture2D _texChiseledBrick = null!;
    private Texture2D _texSand = null!;
    private Texture2D _texRedWool = null!;
    private Texture2D _texWhiteWool = null!;
    private Texture2D _texBlackWool = null!;
    private Texture2D _texDarkOak = null!;
    private Texture2D _texNetherBrick = null!;
    private Texture2D _texRedClay = null!;
    private Texture2D _texIronBars = null!;
    private Texture2D _texSkull = null!;
    private Texture2D _texGreenWool = null!;
    private Texture2D _texTerracottaClay = null!;
    private Texture2D _texGoldBlock = null!;
    private Texture2D _texGrayWall = null!;
    private Texture2D _texGlowstone = null!;
    private Texture2D _texSeaLantern = null!;
    private Texture2D _texAcaciaLog = null!;
    private Texture2D _texCyanWool = null!;
    private Texture2D _texBlueWool = null!;
    private Texture2D _texLava = null!;
    private Texture2D _texBedrockDark = null!;
    private Texture2D _texPaleStone = null!;

    private double _elapsed;
    private double _scrollZ;
    private double _speedMultiplier = 1.0;
    private double _rampFrom = 1.0;
    private double _rampTarget = 1.0;
    private double _rampT;
    private double _rampDur;

    private bool _initialized;
    private Stage5Arena _currentArena = Stage5Arena.BloodRoom;
    private Stage5Arena _fromArena = Stage5Arena.BloodRoom;
    private Stage5Arena _targetArena = Stage5Arena.BloodRoom;

    private Color _bloodMood = new(0.86f, 0.16f, 0.22f);
    private Color _bloodMoodTarget = new(0.86f, 0.16f, 0.22f);

    private bool _transitioning;
    private bool _fallingDropTransition;
    private float _transitionT;
    private float _transitionDuration = 3.6f;
    private Vector2 _transStartFogRange = new(24.0f, 80.0f);
    private Color _transStartFogLow = new(0.08f, 0.02f, 0.04f);
    private Color _transStartFogHigh = new(0.04f, 0.02f, 0.04f);
    private Vector2 _currentFog = new(24.0f, 80.0f);
    private Color _currentFogLow = new(0.08f, 0.02f, 0.04f);
    private Color _currentFogHigh = new(0.04f, 0.02f, 0.04f);

    private sealed class FlameHalo
    {
        public required Stage5Arena Arena;
        public required MeshInstance3D Halo;
        public required ShaderMaterial Material;
        public float BaseIntensity;
        public float Phase;
    }

    private sealed class DustMote
    {
        public required MeshInstance3D Mesh;
        public Vector3 BasePos;
        public float Speed;
        public float Phase;
        public float SwayAmp;
        public bool LoopZ;
        public float MinZ;
        public float SpanZ;
    }

    private readonly record struct ArenaPalette(
        Color FogLow, Color FogHigh, Vector2 FogRange, Color MistAccent, float Fov);

    private static ArenaPalette GetPalette(Stage5Arena arena) => arena switch
    {
        Stage5Arena.BloodRoom => new(
            new(0.068f, 0.028f, 0.036f), new(0.032f, 0.024f, 0.038f),
            new(24.0f, 82.0f), new(0.46f, 0.14f, 0.22f), 52.0f),
        Stage5Arena.MaxorFactory => new(
            new(0.072f, 0.056f, 0.048f), new(0.032f, 0.030f, 0.040f),
            new(32.0f, 108.0f), new(0.52f, 0.28f, 0.14f), 58.0f),
        Stage5Arena.StormPillars => new(
            new(0.118f, 0.058f, 0.036f), new(0.036f, 0.038f, 0.064f),
            new(36.0f, 126.0f), new(0.24f, 0.42f, 0.62f), 58.0f),
        Stage5Arena.GoldorTunnel => new(
            new(0.110f, 0.045f, 0.024f), new(0.036f, 0.032f, 0.048f),
            new(24.0f, 84.0f), new(0.56f, 0.24f, 0.12f), 38.0f),
        Stage5Arena.NecronLava => new(
            new(0.140f, 0.052f, 0.024f), new(0.040f, 0.032f, 0.052f),
            new(38.0f, 134.0f), new(0.62f, 0.22f, 0.12f), 62.0f),
        _ => new(
            new(0.072f, 0.024f, 0.032f), new(0.036f, 0.022f, 0.038f),
            new(24.0f, 82.0f), new(0.46f, 0.14f, 0.22f), 48.0f),
    };

    public static (Stage5Arena Arena, Color Mood) ResolveEncounter(string bossName) => bossName switch
    {
        "The Watcher" => (Stage5Arena.BloodRoom, new Color(0.90f, 0.16f, 0.22f)),
        "The Professor" => (Stage5Arena.BloodRoom, new Color(0.24f, 0.88f, 0.64f)),
        "Thorn" => (Stage5Arena.BloodRoom, new Color(0.86f, 0.86f, 0.78f)),
        "Livid" => (Stage5Arena.BloodRoom, new Color(0.68f, 0.26f, 0.92f)),
        "Maxor" => (Stage5Arena.MaxorFactory, new Color(0.96f, 0.54f, 0.22f)),
        "Storm" => (Stage5Arena.StormPillars, new Color(0.38f, 0.76f, 1.00f)),
        "Goldor" => (Stage5Arena.GoldorTunnel, new Color(1.00f, 0.72f, 0.24f)),
        "Necron" => (Stage5Arena.NecronLava, new Color(1.00f, 0.36f, 0.14f)),
        _ => (Stage5Arena.BloodRoom, new Color(0.90f, 0.16f, 0.22f)),
    };

    public void Setup(int width, int height)
    {
        if (_viewport != null)
            return;

        _opaqueShader = GD.Load<Shader>("res://resources/shaders/touhou_stage3d.gdshader");
        _alphaShader = GD.Load<Shader>("res://resources/shaders/touhou_stage3d_alpha.gdshader");
        _addShader = GD.Load<Shader>("res://resources/shaders/touhou_stage3d_add.gdshader");

        LoadTextures();

        int ssWidth = Math.Max(1, width * 2);
        int ssHeight = Math.Max(1, height * 2);

        _viewport = new SubViewport
        {
            Name = "Stage5WitherLordsViewport",
            Size = new Vector2I(ssWidth, ssHeight),
            OwnWorld3D = true,
            Disable3D = false,
            TransparentBg = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            GuiDisableInput = true,
        };
        AddChild(_viewport);

        ArenaPalette initPal = GetPalette(Stage5Arena.BloodRoom);
        _environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = initPal.FogLow,
        };
        _viewport.AddChild(new WorldEnvironment { Environment = _environment });

        _camera = new Camera3D
        {
            Name = "StageCamera",
            Fov = initPal.Fov,
            Near = 0.5f,
            Far = 280.0f,
            KeepAspect = Camera3D.KeepAspectEnum.Height,
            Current = true,
        };
        _viewport.AddChild(_camera);

        _mistMatFar = MakeMistMat(initPal.MistAccent, 0.08f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "S5MistFar",
            Mesh = new QuadMesh { Size = new Vector2(72.0f, 22.0f) },
            MaterialOverride = _mistMatFar,
            Position = new Vector3(0.0f, 1.8f, -46.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _mistMatNear = MakeMistMat(initPal.MistAccent, 0.04f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "S5MistNear",
            Mesh = new QuadMesh { Size = new Vector2(42.0f, 11.0f) },
            MaterialOverride = _mistMatNear,
            Position = new Vector3(0.0f, -2.2f, -24.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _display = new TextureRect
        {
            Name = "Stage5WitherLordsDisplay",
            Texture = _viewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = new Vector2(width, height),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_display);

        _transitionVeilMat = VoxelGrid.CreateTransitionMistMaterial(initPal.MistAccent);
        _transitionVeil = new ColorRect
        {
            Name = "TransitionMistVeil",
            Size = new Vector2(width, height),
            Color = Colors.White,
            Material = _transitionVeilMat,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_transitionVeil);

        // Pre-apply initial fog before lazy arena creation
        ApplyFog(initPal.FogRange.X, initPal.FogRange.Y, initPal.FogLow, initPal.FogHigh);
    }

    public void SetEncounter(string bossName, float transitionSeconds = 3.6f)
    {
        if (_viewport == null)
            return;

        (Stage5Arena target, Color mood) = ResolveEncounter(bossName);
        _bloodMoodTarget = mood;
        EnsureArenaBuilt(target);

        if (!_initialized || transitionSeconds <= 0.01f)
        {
            _initialized = true;
            _currentArena = target;
            _fromArena = target;
            _targetArena = target;
            _transitioning = false;
            _fallingDropTransition = false;
            _bloodMood = mood;

            foreach (var kv in _arenaRoots)
            {
                kv.Value.Visible = kv.Key == target;
                kv.Value.Position = Vector3.Zero;
            }
            if (_transitionVeil != null)
                _transitionVeil.Visible = false;
            _transitionVeilMat?.SetShaderParameter("veil", 0.0f);

            ArenaPalette pal = GetPalette(target);
            ApplyFog(pal.FogRange.X, pal.FogRange.Y, pal.FogLow, pal.FogHigh);
            UpdateCameraAndEffects();
            return;
        }

        if (target == _currentArena && !_transitioning)
            return;
        if (_transitioning && target == _targetArena)
            return;

        _fromArena = _currentArena;
        _targetArena = target;
        _transitioning = true;
        _fallingDropTransition = _fromArena == Stage5Arena.MaxorFactory && target == Stage5Arena.StormPillars;
        _transitionT = 0.0f;
        _transitionDuration = transitionSeconds;
        _transStartFogRange = _currentFog;
        _transStartFogLow = _currentFogLow;
        _transStartFogHigh = _currentFogHigh;

        Color accent = GetPalette(target).MistAccent;
        _transitionVeilMat?.SetShaderParameter("accent_color", new Vector3(accent.R, accent.G, accent.B));

        foreach (var kv in _arenaRoots)
            kv.Value.Visible = kv.Key == _fromArena;
    }

    public void Advance(double dt)
    {
        dt = Math.Max(0.0, dt);
        _elapsed += dt;

        if (_rampDur > 0.0)
        {
            _rampT = Math.Min(_rampT + dt, _rampDur);
            double u = _rampT / _rampDur;
            u = u * u * (3.0 - 2.0 * u);
            _speedMultiplier = _rampFrom + (_rampTarget - _rampFrom) * u;
            if (_rampT >= _rampDur)
            {
                _speedMultiplier = _rampTarget;
                _rampDur = 0.0;
            }
        }

        _bloodMood = _bloodMood.Lerp(_bloodMoodTarget, Mathf.Clamp((float)dt * 1.4f, 0.0f, 1.0f));

        // Scroll Goldor tunnel chunks whenever active (or departing during beat 1)
        bool scrollGoldor = (_currentArena == Stage5Arena.GoldorTunnel && !_transitioning)
            || (_transitioning && ((_fromArena == Stage5Arena.GoldorTunnel && _transitionT < _transitionDuration * 0.44f)
                || (_targetArena == Stage5Arena.GoldorTunnel && _transitionT >= _transitionDuration * 0.44f)));
        if (scrollGoldor && _goldorChunks.Count > 0)
        {
            double mult = _transitioning ? Math.Max(1.2, _speedMultiplier) : _speedMultiplier;
            _scrollZ = (_scrollZ + BaseScrollSpeed * mult * dt) % TunD;
            for (int i = 0; i < _goldorChunks.Count; i++)
            {
                float z = TunBackZ + i * ChunkLen + (float)_scrollZ;
                while (z >= TunFrontZ)
                    z -= TunD;
                _goldorChunks[i].Position = new Vector3(0.0f, 0.0f, z);
            }
        }

        if (_transitioning)
        {
            _transitionT += (float)dt;
            float u = Mathf.Clamp(_transitionT / Math.Max(0.01f, _transitionDuration), 0.0f, 1.0f);
            const float swapU = 0.44f;

            float veil = u <= swapU
                ? MathF.Pow(Smootherstep(0.04f, swapU, u), 1.35f)
                : MathF.Pow(1.0f - Smootherstep(swapU, 0.84f, u), 1.45f);
            float colorEase = Smootherstep(0.0f, 1.0f, u);

            Stage5Arena shown = u < swapU ? _fromArena : _targetArena;
            foreach (var kv in _arenaRoots)
                kv.Value.Visible = kv.Key == shown;

            if (u >= swapU && _arenaRoots.TryGetValue(_targetArena, out Node3D? nextRoot))
            {
                float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                nextRoot.Position = _targetArena == Stage5Arena.GoldorTunnel
                    ? Vector3.Zero
                    : new Vector3(0.0f, 0.0f, Mathf.Lerp(-26.0f, 0.0f, arrive));
            }

            ArenaPalette dstPal = GetPalette(_targetArena);
            float baseStart = Mathf.Lerp(_transStartFogRange.X, dstPal.FogRange.X, colorEase);
            float baseEnd = Mathf.Lerp(_transStartFogRange.Y, dstPal.FogRange.Y, colorEase);
            Color fogLow = _transStartFogLow.Lerp(dstPal.FogLow, colorEase);
            Color fogHigh = _transStartFogHigh.Lerp(dstPal.FogHigh, colorEase);
            ApplyFog(
                Mathf.Lerp(baseStart, 4.0f, veil),
                Mathf.Lerp(baseEnd, 22.0f, veil),
                fogLow, fogHigh);

            if (_transitionVeil != null && _transitionVeilMat != null)
            {
                _transitionVeil.Visible = veil > 0.002f;
                _transitionVeilMat.SetShaderParameter("fog_low", new Vector3(fogLow.R, fogLow.G, fogLow.B));
                _transitionVeilMat.SetShaderParameter("fog_high", new Vector3(fogHigh.R, fogHigh.G, fogHigh.B));
                _transitionVeilMat.SetShaderParameter("veil", veil);
                _transitionVeilMat.SetShaderParameter("time_sec", (float)_elapsed);
            }

            if (u >= 1.0f)
            {
                _transitioning = false;
                _fallingDropTransition = false;
                _currentArena = _targetArena;
                foreach (var kv in _arenaRoots)
                {
                    kv.Value.Visible = kv.Key == _currentArena;
                    kv.Value.Position = Vector3.Zero;
                }
                if (_transitionVeil != null)
                    _transitionVeil.Visible = false;
                _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
                ApplyFog(dstPal.FogRange.X, dstPal.FogRange.Y, dstPal.FogLow, dstPal.FogHigh);
            }
        }
        else if (_currentArena == Stage5Arena.BloodRoom)
        {
            ArenaPalette pal = GetPalette(Stage5Arena.BloodRoom);
            Color tintedLow = pal.FogLow.Lerp(new Color(_bloodMood.R * 0.14f, _bloodMood.G * 0.14f, _bloodMood.B * 0.14f), 0.55f);
            ApplyFog(pal.FogRange.X, pal.FogRange.Y, tintedLow, pal.FogHigh);
        }

        UpdateCameraAndEffects();
    }

    public void SetSpeedMultiplier(double multiplier)
    {
        _speedMultiplier = Math.Max(0.0, multiplier);
        _rampDur = 0.0;
    }

    public void RampSpeed(double multiplier, double seconds)
    {
        _rampFrom = _speedMultiplier;
        _rampTarget = Math.Max(0.0, multiplier);
        _rampT = 0.0;
        _rampDur = Math.Max(0.0, seconds);
        if (_rampDur <= 0.0)
            _speedMultiplier = _rampTarget;
    }

    public void DisposeViewport()
    {
        _viewport?.QueueFree();
        _viewport = null;
        _display = null;
        _transitionVeil = null;
        _transitionVeilMat = null;
        _camera = null;
        _arenaRoots.Clear();
        _goldorChunks.Clear();
    }

    // =========================================================================
    // Camera Choreography (Per-Arena)
    // =========================================================================

    private void GetArenaCameraPose(Stage5Arena arena, float t, out Vector3 pos, out Vector3 target, out float roll, out float fov)
    {
        switch (arena)
        {
            case Stage5Arena.BloodRoom:
            {
                float angle = Mathf.Sin(t * 0.22f) * 0.14f;
                pos = new Vector3(Mathf.Sin(angle) * 13.0f, 8.4f + Mathf.Sin(t * 0.36f) * 0.28f, Mathf.Cos(angle) * 13.0f);
                target = new Vector3(0.0f, 5.4f, -13.5f);
                roll = Mathf.Sin(t * 0.22f) * 0.005f;
                fov = 52.0f;
                break;
            }
            case Stage5Arena.MaxorFactory:
            {
                float sway = Mathf.Sin(t * 0.18f) * 2.0f;
                pos = new Vector3(sway, 5.8f + Mathf.Sin(t * 0.34f) * 0.22f, 22.5f);
                target = new Vector3(sway * 0.15f, 9.6f, -20.0f);
                roll = Mathf.Sin(t * 0.18f) * 0.005f;
                fov = 58.0f;
                break;
            }
            case Stage5Arena.StormPillars:
            {
                float sway = Mathf.Sin(t * 0.16f) * 3.5f;
                pos = new Vector3(15.5f + sway, 19.5f + Mathf.Sin(t * 0.29f) * 0.35f, 23.5f);
                target = new Vector3(-2.0f, 9.0f, -8.0f);
                roll = Mathf.Sin(t * 0.16f) * 0.005f;
                fov = 58.0f;
                break;
            }
            case Stage5Arena.GoldorTunnel:
            {
                float sway = Mathf.Sin(t * 0.25f) * 0.9f;
                float bob = Mathf.Sin(t * 0.52f) * 0.20f;
                pos = new Vector3(sway, 7.6f + bob, 14.4f);
                target = new Vector3(sway * 0.28f, 4.8f, -20.0f);
                roll = Mathf.Sin(t * 0.25f + 0.4f) * 0.010f;
                fov = 38.0f;
                break;
            }
            default: // NecronLava
            {
                float angle = Mathf.Sin(t * 0.15f) * 0.18f;
                float radius = 27.0f;
                pos = new Vector3(Mathf.Sin(angle) * radius, 22.8f + Mathf.Sin(t * 0.31f) * 0.40f, Mathf.Cos(angle) * radius);
                target = new Vector3(0.0f, 3.8f, -2.5f);
                roll = Mathf.Sin(t * 0.15f) * 0.005f;
                fov = 62.0f;
                break;
            }
        }
    }

    private void UpdateCameraAndEffects()
    {
        if (_camera == null)
            return;

        float t = (float)_elapsed;
        Vector3 pos, target;
        float roll, fov;

        if (_transitioning)
        {
            float u = Mathf.Clamp(_transitionT / Math.Max(0.01f, _transitionDuration), 0.0f, 1.0f);
            const float swapU = 0.44f;
            if (u < swapU)
            {
                GetArenaCameraPose(_fromArena, t, out pos, out target, out roll, out fov);
                float lift = Smootherstep(0.0f, swapU, u);
                pos += new Vector3(0.0f, _fallingDropTransition ? -lift * 1.8f : lift * 1.4f, 0.0f);
            }
            else
            {
                float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                GetArenaCameraPose(_targetArena, t, out Vector3 endPos, out Vector3 endTarget, out float endRoll, out float endFov);
                Vector3 entryPos = _fallingDropTransition
                    ? endPos + new Vector3(0.0f, 4.8f, -2.5f) // falling through trapdoor into Storm!
                    : endPos + new Vector3(0.0f, -1.6f, -4.5f);
                pos = entryPos.Lerp(endPos, arrive);
                target = (endTarget + new Vector3(0.0f, 0.8f, 0.0f)).Lerp(endTarget, arrive);
                roll = Mathf.Lerp(0.0f, endRoll, arrive);
                fov = Mathf.Lerp(endFov - 6.0f, endFov, arrive);
            }
        }
        else
        {
            GetArenaCameraPose(_currentArena, t, out pos, out target, out roll, out fov);
        }

        _camera.Fov = fov;
        _camera.LookAtFromPosition(pos, target, Vector3.Up);
        _camera.RotateObjectLocal(Vector3.Back, roll);

        Stage5Arena active = _transitioning && _transitionT >= _transitionDuration * 0.44f ? _targetArena : _currentArena;
        Color mistCol = active == Stage5Arena.BloodRoom ? _bloodMood : GetPalette(active).MistAccent;
        if (_mistMatFar != null)
        {
            _mistMatFar.SetShaderParameter("glow_color", mistCol);
            _mistMatFar.SetShaderParameter("intensity", active == Stage5Arena.NecronLava ? 0.06f : 0.09f);
            _mistMatFar.SetShaderParameter("uv_offset", new Vector2(t * 0.020f, t * 0.005f));
        }
        if (_mistMatNear != null)
        {
            _mistMatNear.SetShaderParameter("glow_color", mistCol);
            _mistMatNear.SetShaderParameter("intensity", active == Stage5Arena.NecronLava ? 0.03f : 0.05f);
            _mistMatNear.SetShaderParameter("uv_offset", new Vector2(-t * 0.032f, t * 0.008f));
        }

        if (_bloodPortalMat != null)
        {
            _bloodPortalMat.SetShaderParameter("glow_color", _bloodMood);
            _bloodPortalMat.SetShaderParameter("intensity", 0.56f + 0.14f * Mathf.Sin(t * 2.2f));
        }
        if (_maxorLaserMat != null)
            _maxorLaserMat.SetShaderParameter("intensity", 1.15f + 0.22f * Mathf.Sin(t * 5.0f));

        for (int i = 0; i < _flameHalos.Count; i++)
        {
            FlameHalo f = _flameHalos[i];
            if (f.Arena != active)
                continue;
            float flick = 0.88f + 0.12f * Mathf.Sin(t * 7.8f + f.Phase) + 0.06f * Mathf.Sin(t * 16.9f + f.Phase * 2.1f);
            f.Material.SetShaderParameter("intensity", f.BaseIntensity * flick);
            float s = 0.94f + 0.08f * flick;
            f.Halo.Scale = new Vector3(s, s, s);
        }

        for (int i = 0; i < _dustMotes.Count; i++)
        {
            DustMote m = _dustMotes[i];
            float x = m.BasePos.X + Mathf.Sin(t * 0.78f + m.Phase) * m.SwayAmp;
            float y = m.BasePos.Y + Mathf.Cos(t * 0.56f + m.Phase * 1.1f) * 0.38f;
            float z = m.LoopZ
                ? Mathf.PosMod(m.BasePos.Z + t * m.Speed - m.MinZ, m.SpanZ) + m.MinZ
                : m.BasePos.Z + Mathf.Sin(t * 0.40f + m.Phase * 0.7f) * 0.45f;
            m.Mesh.Position = new Vector3(x, y, z);
        }
    }

    private void ApplyFog(float start, float end, Color low, Color high)
    {
        _currentFog = new Vector2(start, end);
        _currentFogLow = low;
        _currentFogHigh = high;
        if (_environment != null)
            _environment.BackgroundColor = new Color(low.R * 0.60f, low.G * 0.60f, low.B * 0.60f, 1.0f);
        for (int i = 0; i < _fogMaterials.Count; i++)
        {
            _fogMaterials[i].SetShaderParameter("fog_start", start);
            _fogMaterials[i].SetShaderParameter("fog_end", end);
            _fogMaterials[i].SetShaderParameter("fog_color", low);
            _fogMaterials[i].SetShaderParameter("fog_color_high", high);
        }
        for (int i = 0; i < _addMaterials.Count; i++)
        {
            _addMaterials[i].SetShaderParameter("fog_start", start);
            _addMaterials[i].SetShaderParameter("fog_end", end);
        }
    }

    // =========================================================================
    // Lazy Arena Construction
    // =========================================================================

    private void EnsureArenaBuilt(Stage5Arena arena)
    {
        if (_viewport == null || _arenaRoots.ContainsKey(arena))
            return;

        var root = new Node3D { Name = $"Arena_{arena}", Visible = false };
        _viewport.AddChild(root);
        _arenaRoots[arena] = root;

        switch (arena)
        {
            case Stage5Arena.BloodRoom:
                BuildBloodRoom(root);
                break;
            case Stage5Arena.MaxorFactory:
                BuildMaxorFactory(root);
                break;
            case Stage5Arena.StormPillars:
                BuildStormPillars(root);
                break;
            case Stage5Arena.GoldorTunnel:
                BuildGoldorTunnel(root);
                break;
            case Stage5Arena.NecronLava:
                BuildNecronLava(root);
                break;
        }
    }

    // =========================================================================
    // Arena 1: Authentic Catacombs Blood Room (44×24×44)
    // =========================================================================

    private void BuildBloodRoom(Node3D root)
    {
        const int W = 44, H = 24, D = 44, CX = 22, CZ = 22;
        var grid = new VoxelGrid(W, H, D)
        {
            AmbientWarm = new Color(0.48f, 0.44f, 0.46f),
            AmbientCool = new Color(0.26f, 0.28f, 0.34f),
        };
        var rng = new Random(5001);
        var halos = new List<(Vector3 Pos, Color Col, float Size, float Inten, float Phase)>();

        void AddLight(float x, float y, float z, Color col, float radius, float intensity, float halo = 0f)
        {
            grid.Lights.Add(new VoxelPointLight(new Vector3(x, y, z), col, radius, intensity));
            if (halo > 0f)
                halos.Add((new Vector3(x - CX, y, z - CZ), col, halo, intensity * 0.44f, (x + z) * 0.41f));
        }

        for (int z = 6; z <= 38; z++)
        {
            for (int x = 6; x <= 38; x++)
            {
                bool edge = x is 6 or 38 || z is 6 or 38;
                grid.Set(x, 0, z, VoxelKind.BedrockDark);
                if (!edge)
                {
                    // Flush inlaid dark crimson blood stains on weathered crypt stone (no lumpy carpets!)
                    int dx = x - CX, dz = z - 20;
                    bool bloodVein = dx * dx + dz * dz <= 22 && rng.Next(0, 3) == 0;
                    bool bloodTrail = Math.Abs(dx) <= 1 && z is >= 9 and <= 26 && rng.Next(0, 3) != 0;
                    VoxelKind fk = bloodVein || bloodTrail
                        ? (rng.Next(0, 3) == 0 ? VoxelKind.RedTerracotta : VoxelKind.NetherBrick)
                        : (rng.Next(0, 6) == 0 ? VoxelKind.MossyStoneBrick
                            : rng.Next(0, 4) == 0 ? VoxelKind.Cobblestone : VoxelKind.StoneBrick);
                    grid.Set(x, 1, z, fk);
                }

                // Timber-beamed crypt ceiling
                bool beam = z % 6 == 0 || x % 8 == 0;
                grid.Set(x, 20, z, beam ? VoxelKind.DarkOakPlank : VoxelKind.BedrockDark);

                if (edge)
                {
                    for (int y = 1; y <= 19; y++)
                    {
                        bool cell = y is >= 4 and <= 8 && ((x + z) % 8 is 3 or 4);
                        if (cell && (x is 6 or 38))
                        {
                            grid.Set(x, y, z, VoxelKind.IronBarsZ);
                            if (y == 4)
                                grid.Set(x == 6 ? x + 1 : x - 1, 4, z, VoxelKind.CryptSkull);
                        }
                        else
                        {
                            grid.Set(x, y, z, y <= 3 ? VoxelKind.GrayWall
                                : (y % 5 == 0 ? VoxelKind.ChiseledStoneBrick
                                    : rng.Next(0, 5) == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick));
                        }
                    }
                }
            }
        }

        // Flanking gothic stone piers, wall skulls & low brazier cups
        foreach (int px in new[] { 12, 32 })
        {
            foreach (int pz in new[] { 12, 22, 32 })
            {
                for (int y = 2; y <= 19; y++)
                    grid.Set(px, y, pz, y % 4 == 0 ? VoxelKind.ChiseledStoneBrick : VoxelKind.StoneBrick);
                int bx = px < CX ? px + 1 : px - 1;
                grid.Set(bx, 2, pz, VoxelKind.CobbleWall);
                grid.Set(bx, 3, pz, VoxelKind.BrazierFire);
                AddLight(bx + 0.5f, 3.6f, pz + 0.5f, new Color(1.00f, 0.56f, 0.22f), 14.0f, 1.00f, 2.4f);
            }
        }

        // Compact authentic recessed Boss Portal Archway (5 wide × 7 tall, dark void core!)
        for (int dx = -4; dx <= 4; dx++)
        {
            for (int y = 2; y <= 12; y++)
            {
                bool opening = Math.Abs(dx) <= 2 && y <= 8 - (Math.Abs(dx) == 2 ? 1 : 0);
                if (opening)
                    grid.Set(CX + dx, y, 7, (dx + y) % 2 == 0 ? VoxelKind.Obsidian : VoxelKind.BlackWool);
                else
                    grid.Set(CX + dx, y, 8, Math.Abs(dx) == 4 || y >= 10 ? VoxelKind.ChiseledStoneBrick
                        : (Math.Abs(dx) == 3 ? VoxelKind.Obsidian : VoxelKind.NetherBrick));
            }
        }
        // Mounted crypt skulls flanking the portal hood
        grid.Set(CX - 3, 9, 9, VoxelKind.CryptSkull);
        grid.Set(CX + 3, 9, 9, VoxelKind.CryptSkull);
        grid.Set(CX, 10, 9, VoxelKind.CryptSkull);
        // Subtle step leading into the portal
        for (int dx = -2; dx <= 2; dx++)
            grid.Set(CX + dx, 1, 9, VoxelKind.ChiseledStoneBrick);

        AddLight(CX + 0.5f, 5.2f, 10.5f, new Color(0.88f, 0.22f, 0.28f), 16.0f, 1.15f, 3.8f);

        grid.BuildSlice(0, D, root, new Vector3(CX, 0.0f, CZ), BuildMaterialTable(Stage5Arena.BloodRoom));
        foreach (var h in halos)
            AttachFlameHalo(Stage5Arena.BloodRoom, root, h.Pos, h.Col, h.Size, h.Inten, h.Phase);

        _bloodPortalMat = MakeAddMat(_bloodMood, 0.42f, falloff: 2.2f, billboard: false);
        root.AddChild(new MeshInstance3D
        {
            Name = "BloodPortalAura",
            Mesh = new QuadMesh { Size = new Vector2(5.2f, 6.8f) },
            MaterialOverride = _bloodPortalMat,
            Position = new Vector3(0.5f, 5.2f, 8.2f - CZ),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        SpawnMotes(root, 20, 5011, 14.0f, 2.8f, 13.0f, -14.0f, 28.0f, 0.0f, false,
                   new Color(0.92f, 0.36f, 0.44f), 0.24f);
    }

    // =========================================================================
    // Arena 2: Maxor's Wither Factory (56×28×56 — 1:1 to maxor/bg.png)
    // =========================================================================

    private void BuildMaxorFactory(Node3D root)
    {
        const int W = 56, H = 28, D = 56, CX = 28, CZ = 28;
        var grid = new VoxelGrid(W, H, D)
        {
            AmbientWarm = new Color(0.62f, 0.58f, 0.54f),
            AmbientCool = new Color(0.34f, 0.36f, 0.42f),
        };
        var rng = new Random(5002);
        var halos = new List<(Vector3 Pos, Color Col, float Size, float Inten, float Phase)>();

        void AddLight(float x, float y, float z, Color col, float radius, float intensity, float halo = 0f)
        {
            grid.Lights.Add(new VoxelPointLight(new Vector3(x, y, z), col, radius, intensity));
            if (halo > 0f)
                halos.Add((new Vector3(x - CX, y, z - CZ), col, halo, intensity * 0.48f, (x + z) * 0.37f));
        }

        // 1) Wide open central runway (x=22..34, y=2) with recessed alternating SeaLantern channels
        for (int z = 6; z <= 50; z++)
        {
            for (int x = 6; x <= 50; x++)
            {
                grid.Set(x, 0, z, VoxelKind.BedrockDark);
                if (x is >= 22 and <= 34)
                {
                    grid.Set(x, 1, z, VoxelKind.StoneBrick);
                    bool seaChan = (x is 23 or 33) && (z % 2 == 0);
                    bool curb = x is 22 or 34;
                    VoxelKind rk = seaChan ? VoxelKind.SeaLantern
                        : (x is 23 or 33 ? VoxelKind.GrayWall
                            : (curb ? VoxelKind.SmoothStone
                                : (rng.Next(0, 8) == 0 ? VoxelKind.Cobblestone : VoxelKind.StoneBrick)));
                    grid.Set(x, 2, z, rk);
                }
                else
                {
                    // Open multi-tier dark conveyor pits with distant glowing orange lava chutes
                    bool lavaChute = (x is <= 9 or >= 47) && (z % 12 is 5 or 6);
                    grid.Set(x, 1, z, lavaChute ? VoxelKind.Lava : VoxelKind.Obsidian);
                }
            }
            // High vaulted cathedral ceiling
            for (int x = 6; x <= 50; x++)
                grid.Set(x, 26, z, z % 10 == 0 ? VoxelKind.ChiseledStoneBrick : VoxelKind.BedrockDark);
        }

        // 2) Colossal fluted AcaciaLog piers (x=18..20 & 36..38) + PaleStone bays + fiery sconces
        foreach (int pz in new[] { 12, 22, 32, 42 })
        {
            foreach (int px in new[] { 19, 37 })
            {
                // Thick stepped stone pedestal base (y=1..6)
                for (int y = 1; y <= 6; y++)
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                            grid.Set(px + dx, y, pz + dz, y == 4 || y == 6 ? VoxelKind.ChiseledStoneBrick : VoxelKind.StoneBrick);

                // Tall warm-brown fluted AcaciaLog columns rising to the vault (y=7..24)
                for (int y = 7; y <= 24; y++)
                {
                    grid.Set(px, y, pz, VoxelKind.AcaciaLog);
                    grid.Set(px, y, pz + 1, VoxelKind.AcaciaLog);
                    int bayX = px < CX ? px - 1 : px + 1;
                    grid.Set(bayX, y, pz, y % 2 == 0 ? VoxelKind.PaleStone : VoxelKind.Cobblestone);
                    grid.Set(bayX, y, pz + 1, VoxelKind.PaleStone);
                }

                // Dark iron sconce cups at y=12 topped by roaring BrazierFire
                int sx = px < CX ? px + 1 : px - 1;
                grid.Set(sx, 11, pz + 1, VoxelKind.GrayWall);
                grid.Set(sx, 12, pz + 1, VoxelKind.BrazierFire);
                AddLight(sx + 0.5f, 12.6f, pz + 1.5f, new Color(1.00f, 0.58f, 0.22f), 18.0f, 1.25f, 3.6f);
            }

            // Soaring vaulted Gothic arch rib connecting left/right piers
            for (int x = 20; x <= 36; x++)
            {
                int archY = 25 - Math.Abs(x - CX) / 2;
                grid.Set(x, archY, pz, VoxelKind.StoneBrick);
                grid.Set(x, archY - 1, pz, VoxelKind.ChiseledStoneBrick);
            }
        }

        // Distant side walls with glowing orange Lava chutes peeking through arches
        for (int z = 6; z <= 50; z++)
        {
            for (int y = 2; y <= 25; y++)
            {
                bool chute = y is >= 3 and <= 15 && z % 12 is 5 or 6;
                if (!chute)
                {
                    grid.Set(6, y, z, y % 5 == 0 ? VoxelKind.GrayWall : VoxelKind.StoneBrick);
                    grid.Set(50, y, z, y % 5 == 0 ? VoxelKind.GrayWall : VoxelKind.StoneBrick);
                }
                else
                {
                    grid.Set(8, y, z, VoxelKind.Lava);
                    grid.Set(48, y, z, VoxelKind.Lava);
                }
            }
        }

        // Two glowing Purple Crystal Pedestals perched on mid-back ledges (maxor/bg.png!)
        foreach (int cx in new[] { 20, 36 })
        {
            grid.Set(cx, 11, 18, VoxelKind.ChiseledStoneBrick);
            grid.Set(cx, 12, 18, VoxelKind.PurpleWool);
            grid.Set(cx, 13, 18, VoxelKind.Glowstone);
            AddLight(cx + 0.5f, 13.0f, 18.5f, new Color(0.84f, 0.36f, 1.00f), 14.0f, 0.90f, 3.2f);
        }

        // 3) Genuine hollow 3D interlocking oval stone chains hanging from ceiling (maxor/bg.png!)
        PlaceHollowStoneChain(grid, 25, 22, 15, 25);
        PlaceHollowStoneChain(grid, 31, 20, 14, 25);
        PlaceHollowStoneChain(grid, 28, 30, 16, 25);

        // 4) Distant Tall Arched Laser Gate (x=28, z=8) with RAZOR-THIN golden laser beam!
        for (int s = 0; s < 3; s++)
            for (int x = 23; x <= 33; x++)
                grid.Set(x, 2 + s, 11 - s, VoxelKind.SmoothStone);

        for (int x = 18; x <= 38; x++)
        {
            for (int y = 2; y <= 25; y++)
            {
                bool portal = Math.Abs(x - CX) <= 3 && y is >= 5 and <= 15;
                if (portal)
                    grid.Set(x, y, 7, VoxelKind.BlackWool);
                else if (Math.Abs(x - CX) >= 5 || y >= 17)
                    grid.Set(x, y, 8, y % 4 == 0 ? VoxelKind.ChiseledStoneBrick : VoxelKind.StoneBrick);
                else
                    grid.Set(x, y, 8, VoxelKind.PaleStone);
            }
        }
        // 3-wide pale SeaLantern receiver console at y=5 inside the dark portal
        grid.Set(CX - 1, 5, 8, VoxelKind.SeaLantern);
        grid.Set(CX, 5, 8, VoxelKind.SmoothStone);
        grid.Set(CX + 1, 5, 8, VoxelKind.SeaLantern);

        // Sculpted pale-stone Factory Skull/Mask Archway crowning the laser gate (y=15..20)
        for (int dx = -3; dx <= 3; dx++)
            for (int y = 16; y <= 20; y++)
                if (!(y == 17 && (dx is -1 or 1)) && !(y == 20 && Math.Abs(dx) == 3))
                    grid.Set(CX + dx, y, 9, VoxelKind.PaleStone);
        grid.Set(CX - 1, 17, 9, VoxelKind.BlackWool);
        grid.Set(CX + 1, 17, 9, VoxelKind.BlackWool);
        grid.Set(CX, 16, 9, VoxelKind.Cobblestone);

        AddLight(CX + 0.5f, 9.5f, 9.5f, new Color(1.00f, 0.92f, 0.34f), 20.0f, 1.35f, 0f);
        AddLight(CX + 0.5f, 6.0f, 26.0f, new Color(0.72f, 0.88f, 0.96f), 26.0f, 0.78f, 0f);

        grid.BuildSlice(0, D, root, new Vector3(CX, 0.0f, CZ), BuildMaterialTable(Stage5Arena.MaxorFactory));
        foreach (var h in halos)
            AttachFlameHalo(Stage5Arena.MaxorFactory, root, h.Pos, h.Col, h.Size, h.Inten, h.Phase);

        // Razor-thin vertical golden-yellow Laser Beam splitting the dark arched portal (no chunky GoldBlock!)
        _maxorLaserMat = MakeAddMat(new Color(1.00f, 0.94f, 0.32f), 1.15f, falloff: 0.25f, billboard: false);
        root.AddChild(new MeshInstance3D
        {
            Name = "MaxorLaserBeam",
            Mesh = new QuadMesh { Size = new Vector2(0.28f, 8.8f) },
            MaterialOverride = _maxorLaserMat,
            Position = new Vector3(0.5f, 9.8f, 8.2f - CZ),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        SpawnMotes(root, 26, 5022, 18.0f, 3.0f, 20.0f, -20.0f, 40.0f, 0.0f, false,
                   new Color(1.00f, 0.74f, 0.36f), 0.28f);
    }

    private static void PlaceHollowStoneChain(VoxelGrid grid, int cx, int cz, int botY, int topY)
    {
        bool xPlane = true;
        for (int y = botY; y <= topY; y += 3)
        {
            for (int dy = 0; dy <= 3 && y + dy <= topY; dy++)
            {
                bool cap = dy is 0 or 3;
                VoxelKind ck = (y + dy) % 2 == 0 ? VoxelKind.PaleStone : VoxelKind.Cobblestone;
                if (xPlane)
                {
                    if (cap)
                        grid.Set(cx, y + dy, cz, ck);
                    else
                    {
                        grid.Set(cx - 1, y + dy, cz, ck);
                        grid.Set(cx + 1, y + dy, cz, ck);
                    }
                }
                else
                {
                    if (cap)
                        grid.Set(cx, y + dy, cz, ck);
                    else
                    {
                        grid.Set(cx, y + dy, cz - 1, ck);
                        grid.Set(cx, y + dy, cz + 1, ck);
                    }
                }
            }
            xPlane = !xPlane;
        }
    }

    // =========================================================================
    // Arena 3: Storm's 4-Pillar Crusher Factory (64×32×64 — 1:1 to storm/bg.png)
    // =========================================================================

    private void BuildStormPillars(Node3D root)
    {
        const int W = 64, H = 32, D = 64, CX = 32, CZ = 32;
        var grid = new VoxelGrid(W, H, D)
        {
            AmbientWarm = new Color(0.62f, 0.56f, 0.50f),
            AmbientCool = new Color(0.34f, 0.38f, 0.48f),
        };
        var halos = new List<(Vector3 Pos, Color Col, float Size, float Inten, float Phase)>();

        void AddLight(float x, float y, float z, Color col, float radius, float intensity, float halo = 0f)
        {
            grid.Lights.Add(new VoxelPointLight(new Vector3(x, y, z), col, radius, intensity));
            if (halo > 0f)
                halos.Add((new Vector3(x - CX, y, z - CZ), col, halo, intensity * 0.46f, (x + z) * 0.35f));
        }

        // 1) Giant bright molten Lava basin (y=0) + tall Gothic lattice outer walls
        for (int z = 3; z <= 60; z++)
        {
            for (int x = 3; x <= 60; x++)
            {
                grid.Set(x, 0, z, VoxelKind.Lava);
                bool wall = x is 3 or 60 || z is 3 or 60;
                if (wall)
                {
                    for (int y = 1; y <= 30; y++)
                    {
                        bool buttress = (x + z) % 10 is 0 or 1;
                        bool lattice = !buttress && y is >= 14 and <= 26 && ((x + z + y) % 5 == 0);
                        grid.Set(x, y, z, buttress ? VoxelKind.ChiseledStoneBrick
                            : (lattice ? VoxelKind.PaleStone
                                : (y % 6 == 0 ? VoxelKind.GrayWall : VoxelKind.StoneBrick)));
                    }
                }
            }
        }

        // 2) Elevated Multi-Zone Stone Platforms (y=4..5) leaving a wide diagonal Lava River exposed!
        void BuildDeck(int x0, int x1, int z0, int z1)
        {
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    bool edge = x == x0 || x == x1 || z == z0 || z == z1;
                    grid.Set(x, 3, z, VoxelKind.GrayWall);
                    grid.Set(x, 4, z, edge ? VoxelKind.ChiseledStoneBrick : VoxelKind.StoneBrick);
                    grid.Set(x, 5, z, edge ? VoxelKind.GrayWall : VoxelKind.SmoothStone);
                }
            }
        }

        // Foreground-left Yellow Pillar Deck
        BuildDeck(12, 28, 28, 44);
        // Central Arena Deck with sunken circular drop-hole pit at (33, 21)
        BuildDeck(24, 40, 14, 32);
        for (int z = 18; z <= 24; z++)
            for (int x = 30; x <= 36; x++)
                if ((x - 33) * (x - 33) + (z - 21) * (z - 21) <= 6)
                {
                    grid.Set(x, 3, z, VoxelKind.Air);
                    grid.Set(x, 4, z, VoxelKind.Air);
                    grid.Set(x, 5, z, VoxelKind.Air);
                    grid.Set(x, 1, z, VoxelKind.BedrockDark);
                }
        // Lower-right Outer Factory Walkway across the wide Lava River
        BuildDeck(38, 56, 34, 54);

        // Short dark angled Obsidian/NetherBrick crusher fins lining platform edges (storm/bg.png!)
        (int fx, int fz)[] fins = [(14, 30), (14, 38), (27, 29), (26, 20), (38, 16), (38, 27)];
        foreach ((int fx, int fz) in fins)
        {
            for (int y = 6; y <= 9; y++)
            {
                grid.Set(fx, y, fz, VoxelKind.Obsidian);
                if (y <= 7)
                    grid.Set(fx, y, fz + 1, VoxelKind.NetherBrick);
            }
        }

        // Dark NetherBrick angled bridge ramps spanning the lava river
        foreach (int rz in new[] { 34, 44 })
            for (int step = 0; step < 6; step++)
            {
                grid.Set(34 + step, 3 + (step % 2), rz, VoxelKind.NetherBrick);
                grid.Set(34 + step, 4, rz + 1, VoxelKind.NetherBrick);
            }

        // Warm orange Terracotta/Acacia factory crates on lower-right walkway (storm/bg.png!)
        foreach (int cz in new[] { 38, 45 })
        {
            for (int dx = 0; dx <= 2; dx++)
                for (int dz = 0; dz <= 1; dz++)
                {
                    grid.Set(42 + dx, 6, cz + dz, VoxelKind.TerracottaClay);
                    grid.Set(42 + dx, 7, cz + dz, dx == 1 && dz == 0 ? VoxelKind.GoldBlock : VoxelKind.AcaciaLog);
                }
        }

        // 3) 4 Monumental Rounded 5×5 Crusher Pillars with double-ring collars & SeaLantern lamps
        PlaceRoundedCrusherPillar(grid, 20, 36, 5, 29, VoxelKind.GoldBlock, new Color(1.00f, 0.84f, 0.24f), floorRing: true, AddLight);
        PlaceRoundedCrusherPillar(grid, 33, 12, 11, 29, VoxelKind.RedWool, new Color(1.00f, 0.28f, 0.24f), floorRing: false, AddLight);
        PlaceRoundedCrusherPillar(grid, 44, 24, 5, 29, VoxelKind.PurpleWool, new Color(0.76f, 0.32f, 1.00f), floorRing: true, AddLight);
        PlaceRoundedCrusherPillar(grid, 10, 20, 5, 29, VoxelKind.GreenWool, new Color(0.32f, 0.90f, 0.38f), floorRing: true, AddLight);

        // Tall glowing vertical colored wall banners (Green left, Red far-back, Purple far-right)
        for (int y = 6; y <= 23; y++)
        {
            for (int s = -2; s <= 2; s++)
            {
                grid.Set(5, y, 20 + s, VoxelKind.GreenWool);
                grid.Set(33 + s, y, 5, VoxelKind.RedWool);
                grid.Set(58, y, 24 + s, VoxelKind.PurpleWool);
            }
        }

        // 4) Wide 3-block pouring orange Lava waterfalls along outer walls (storm/bg.png!)
        foreach (int wx in new[] { 17, 46 })
        {
            for (int y = 1; y <= 27; y++)
                for (int dx = -1; dx <= 1; dx++)
                    grid.Set(wx + dx, y, 5, VoxelKind.Lava);
            AddLight(wx + 0.5f, 13.0f, 7.5f, new Color(1.00f, 0.48f, 0.14f), 22.0f, 1.15f, 4.2f);
        }
        for (int y = 1; y <= 27; y++)
            for (int dz = -1; dz <= 1; dz++)
                grid.Set(58, y, 42 + dz, VoxelKind.Lava);

        AddLight(32.0f, 3.0f, 38.0f, new Color(1.00f, 0.48f, 0.14f), 28.0f, 1.25f);
        AddLight(32.0f, 15.0f, 24.0f, new Color(0.76f, 0.86f, 1.00f), 30.0f, 0.92f);

        grid.BuildSlice(0, D, root, new Vector3(CX, 0.0f, CZ), BuildMaterialTable(Stage5Arena.StormPillars));
        foreach (var h in halos)
            AttachFlameHalo(Stage5Arena.StormPillars, root, h.Pos, h.Col, h.Size, h.Inten, h.Phase);

        SpawnMotes(root, 28, 5033, 24.0f, 5.0f, 20.0f, -24.0f, 48.0f, 0.0f, false,
                   new Color(0.56f, 0.82f, 1.00f), 0.28f);
    }

    private static void PlaceRoundedCrusherPillar(
        VoxelGrid grid, int px, int pz, int baseY, int topY, VoxelKind band, Color glow, bool floorRing,
        Action<float, float, float, Color, float, float, float> addLight)
    {
        // Octagonal colored floor ring inlaid around base on deck y=5
        if (floorRing)
        {
            for (int dx = -3; dx <= 3; dx++)
                for (int dz = -3; dz <= 3; dz++)
                {
                    int ad = Math.Abs(dx) + Math.Abs(dz);
                    if (ad is 4 or 5 && Math.Abs(dx) <= 3 && Math.Abs(dz) <= 3)
                        grid.Set(px + dx, 5, pz + dz, (dx == 0 || dz == 0) ? VoxelKind.SeaLantern : band);
                }
        }

        // Rounded 5×5 shaft with dark Obsidian vertical corner flutes & overhanging double-ring collar
        for (int y = baseY; y <= topY; y++)
        {
            bool collar = y is 19 or 21;
            bool collarGap = y == 20;
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    int ax = Math.Abs(dx), az = Math.Abs(dz);
                    if (collar)
                    {
                        if (ax == 2 && az == 2)
                            continue;
                        bool lamp = (ax == 0 && az == 2) || (az == 0 && ax == 2);
                        grid.Set(px + dx, y, pz + dz, lamp ? VoxelKind.SeaLantern : band);
                    }
                    else if (collarGap)
                    {
                        if (ax == 2 && az == 2)
                            continue;
                        grid.Set(px + dx, y, pz + dz, (ax == 2 || az == 2) ? VoxelKind.Obsidian : band);
                    }
                    else
                    {
                        if (ax == 2 && az == 2)
                            continue; // rounded octagon!
                        bool flute = (ax == 1 && az == 2) || (ax == 2 && az == 1);
                        grid.Set(px + dx, y, pz + dz, flute ? VoxelKind.Obsidian
                            : (y % 4 == 0 ? VoxelKind.PaleStone : VoxelKind.StoneBrick));
                    }
                }
            }
        }
        addLight(px + 0.5f, 20.0f, pz + 2.8f, glow, 22.0f, 1.35f, 4.4f);
        addLight(px + 0.5f, baseY + 2.0f, pz + 0.5f, glow, 14.0f, 0.78f, 0f);
    }

    // =========================================================================
    // Arena 4: Goldor's Scrolling Lava Tunnel (30×22×128 — 1:1 to goldor/bg.png)
    // =========================================================================

    private void BuildGoldorTunnel(Node3D root)
    {
        var grid = new VoxelGrid(TunW, TunH, TunD, periodicZ: true)
        {
            AmbientWarm = new Color(0.54f, 0.46f, 0.44f),
            AmbientCool = new Color(0.32f, 0.34f, 0.42f),
        };
        var rng = new Random(5004);
        var chunkHalos = new List<(Vector3 Pos, Color Col, float Size, float Inten, float Phase)>[ChunkCount];
        for (int c = 0; c < ChunkCount; c++)
            chunkHalos[c] = new();

        void AddLocalLight(int x, int y, int z, Color col, float radius, float intensity, float haloSize = 0f)
        {
            grid.Lights.Add(new VoxelPointLight(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), col, radius, intensity));
            if (haloSize > 0f)
            {
                int c = Math.Clamp(z / ChunkLen, 0, ChunkCount - 1);
                float lz = z - c * ChunkLen + 0.5f;
                chunkHalos[c].Add((new Vector3(x + 0.5f - TunHalfW, y + 0.6f, lz), col, haloSize, intensity * 0.45f, (x + z) * 0.43f));
            }
        }

        for (int z = 0; z < TunD; z++)
        {
            int zm12 = z % 12;
            int zm16 = z % 16;
            int zm24 = z % 24;
            int zm32 = z % 32;

            for (int y = 0; y < TunH; y++)
            {
                VoxelKind wallMat = y <= 5
                    ? (y <= 1 ? VoxelKind.BedrockDark : VoxelKind.GrayWall)
                    : (y == 6 || y == 15 ? VoxelKind.ChiseledStoneBrick
                        : rng.Next(0, 6) == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                grid.Set(0, y, z, wallMat);
                grid.Set(1, y, z, wallMat);
                grid.Set(TunW - 1, y, z, wallMat);
                grid.Set(TunW - 2, y, z, wallMat);
            }
            for (int x = 0; x < TunW; x++)
                grid.Set(x, TunH - 1, z, x is >= 11 and <= 18 ? VoxelKind.GrayWall : VoxelKind.BedrockDark);

            for (int x = 2; x <= 10; x++)
                grid.Set(x, 0, z, VoxelKind.Lava);
            for (int x = 19; x <= 27; x++)
                grid.Set(x, 0, z, VoxelKind.Lava);

            for (int x = 11; x <= 18; x++)
            {
                grid.Set(x, 0, z, VoxelKind.BedrockDark);
                grid.Set(x, 1, z, x is 11 or 18 ? VoxelKind.GrayWall : VoxelKind.StoneBrick);
                grid.Set(x, 2, z, (x is 11 or 18)
                    ? (rng.Next(0, 5) == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick)
                    : (rng.Next(0, 4) == 0 ? VoxelKind.GrayWall : VoxelKind.StoneBrick));
            }

            if (zm12 is >= 3 and <= 8)
            {
                for (int x = 12; x <= 17; x++)
                {
                    bool innerPad = zm12 is >= 4 and <= 7 && x is >= 13 and <= 16;
                    bool padBorder = !innerPad && ((zm12 is 3 or 8 && x is >= 13 and <= 16) || (zm12 is >= 4 and <= 7 && x is 12 or 17));
                    if (innerPad)
                        grid.Set(x, 2, z, (x + z) % 5 == 0 ? VoxelKind.Obsidian : VoxelKind.BlackTerracotta);
                    else if (padBorder)
                        grid.Set(x, 2, z, VoxelKind.SmoothStone);
                }
            }

            if (zm16 is 0 or 1 or 15)
            {
                for (int y = 1; y <= 20; y++)
                {
                    VoxelKind pk = y % 5 == 0 ? VoxelKind.ChiseledStoneBrick
                        : (y <= 5 ? VoxelKind.GrayWall : (rng.Next(0, 6) == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick));
                    for (int px = 2; px <= 3; px++)
                    {
                        grid.Set(px, y, z, pk);
                        grid.Set(TunW - 1 - px, y, z, pk);
                    }
                    if (y >= 15)
                    {
                        int span = y - 14;
                        for (int ox = 0; ox < span * 2; ox++)
                        {
                            grid.Set(4 + ox, y, z, VoxelKind.StoneBrick);
                            grid.Set(TunW - 5 - ox, y, z, VoxelKind.StoneBrick);
                        }
                    }
                }
            }
            else if (zm16 is >= 5 and <= 11)
            {
                bool isMullion = zm16 is 7 or 9;
                int topY = zm16 == 8 ? 14 : 13;
                for (int y = 7; y <= topY; y++)
                {
                    VoxelKind nk = isMullion ? VoxelKind.StoneBrick : VoxelKind.Cobblestone;
                    grid.Set(2, y, z, nk);
                    grid.Set(TunW - 3, y, z, nk);
                }
                grid.Set(2, 6, z, VoxelKind.StoneBrick);
                grid.Set(TunW - 3, 6, z, VoxelKind.StoneBrick);
            }

            if (zm16 == 4)
            {
                for (int y = 1; y <= 19; y++)
                {
                    grid.Set(6, y, z, VoxelKind.Lava);
                    grid.Set(23, y, z, VoxelKind.Lava);
                }
                AddLocalLight(6, 8, z, new Color(1.00f, 0.44f, 0.14f), 20.0f, 1.00f, 3.6f);
                AddLocalLight(23, 8, z, new Color(1.00f, 0.44f, 0.14f), 20.0f, 1.00f, 3.6f);
            }

            if (zm24 == 11)
            {
                grid.Set(11, 3, z, VoxelKind.CobbleWall);
                grid.Set(11, 4, z, VoxelKind.BrazierFire);
                grid.Set(18, 3, z, VoxelKind.CobbleWall);
                grid.Set(18, 4, z, VoxelKind.BrazierFire);
                AddLocalLight(11, 4, z, new Color(1.00f, 0.56f, 0.18f), 16.0f, 1.08f, 2.6f);
                AddLocalLight(18, 4, z, new Color(1.00f, 0.56f, 0.18f), 16.0f, 1.08f, 2.6f);
            }

            if (zm32 == 16)
            {
                for (int x = 3; x <= TunW - 4; x++)
                {
                    int dist = Math.Abs(x - 14);
                    int archBottom = dist >= 5 ? 10 + (10 - Math.Min(10, dist)) / 2 : 16 - Math.Max(0, dist - 2);
                    for (int y = Math.Max(10, archBottom); y <= 20; y++)
                    {
                        VoxelKind ak = y == archBottom ? VoxelKind.ChiseledStoneBrick
                            : (rng.Next(0, 6) == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                        grid.Set(x, y, z, ak);
                        if (dist >= 4 && y >= archBottom + 1)
                            grid.Set(x, y, z - 1, VoxelKind.StoneBrick);
                    }
                }
                string[] mask = ["PPP", "LKL", "PKP", "KPK"];
                for (int r = 0; r < mask.Length; r++)
                    for (int col = 0; col < 3; col++)
                        grid.Set(13 + col, 16 - r, z - 1, mask[r][col] switch
                        {
                            'P' => VoxelKind.PaleStone,
                            'L' => VoxelKind.Lava,
                            _ => VoxelKind.BlackWool,
                        });
                for (int y = 17; y <= 20; y++)
                    grid.Set(14, y, z + 2, VoxelKind.Lava);
                AddLocalLight(14, 15, z + 2, new Color(1.00f, 0.42f, 0.14f), 14.0f, 0.85f, 2.4f);
            }
        }

        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(Stage5Arena.GoldorTunnel);
        for (int c = 0; c < ChunkCount; c++)
        {
            var chunk = new Node3D
            {
                Name = $"GoldorChunk_{c}",
                Position = new Vector3(0.0f, 0.0f, TunBackZ + c * ChunkLen),
            };
            grid.BuildSlice(c * ChunkLen, (c + 1) * ChunkLen, chunk, new Vector3(TunHalfW, 0.0f, 0.0f), mats);
            foreach (var h in chunkHalos[c])
                AttachFlameHalo(Stage5Arena.GoldorTunnel, chunk, h.Pos, h.Col, h.Size, h.Inten, h.Phase);
            root.AddChild(chunk);
            _goldorChunks.Add(chunk);
        }

        SpawnMotes(root, 24, 5044, 13.0f, 1.8f, 14.5f, -48.0f, 64.0f, 4.8f, true,
                   new Color(1.00f, 0.56f, 0.22f), 0.34f);
    }

    // =========================================================================
    // Arena 5: Necron's Lava Reactor Rotunda (72×32×72 — 1:1 to NecronP.png)
    // =========================================================================

    private void BuildNecronLava(Node3D root)
    {
        const int W = 72, H = 32, D = 72, CX = 36, CZ = 36;
        var grid = new VoxelGrid(W, H, D)
        {
            AmbientWarm = new Color(0.72f, 0.56f, 0.46f),
            AmbientCool = new Color(0.34f, 0.36f, 0.46f),
        };
        var halos = new List<(Vector3 Pos, Color Col, float Size, float Inten, float Phase)>();

        void AddLight(float x, float y, float z, Color col, float radius, float intensity, float halo = 0f)
        {
            grid.Lights.Add(new VoxelPointLight(new Vector3(x, y, z), col, radius, intensity));
            if (halo > 0f)
                halos.Add((new Vector3(x - CX, y, z - CZ), col, halo, intensity * 0.42f, (x + z) * 0.39f));
        }

        for (int z = 0; z < D; z++)
        {
            for (int x = 0; x < W; x++)
            {
                float dx = x - CX;
                float dz = z - CZ;
                float r = MathF.Sqrt(dx * dx + dz * dz);
                float ang = MathF.Atan2(dz, dx);

                // 1) Vast molten Lava Sea (y=0, r<=33)
                if (r <= 33.5f)
                    grid.Set(x, 0, z, VoxelKind.Lava);

                // 2) Compact crisp Central 8-Spoke Wheel Platform (r<=5.2, y=2..3)
                if (r <= 5.2f)
                {
                    grid.Set(x, 2, z, r > 4.2f ? VoxelKind.GrayWall : VoxelKind.StoneBrick);
                    float spoke = MathF.Abs(MathF.Sin(ang * 4.0f));
                    bool isSpoke = spoke < 0.20f || r < 1.3f;
                    bool isOuterBumper = r >= 4.2f && spoke > 0.34f;
                    grid.Set(x, 3, z, isSpoke ? VoxelKind.TerracottaClay
                        : (isOuterBumper ? VoxelKind.RedTerracotta : VoxelKind.SmoothStone));
                }

                // 3) Thick Curved Broken Outer Stone Ring Walkway (r=16..27, y=4..6)
                if (r >= 16.0f && r <= 27.5f)
                {
                    // Two wide dramatic lava channel gaps (front-right & back-left, matching NecronP.png!)
                    float gapA = MathF.Abs(MathF.Sin(ang - 0.65f));
                    if (gapA > 0.22f)
                    {
                        bool cliffLip = r < 17.5f;
                        bool radialBand = MathF.Abs(MathF.Sin(ang * 4.0f)) < 0.08f;
                        grid.Set(x, 4, z, VoxelKind.GrayWall);
                        grid.Set(x, 5, z, cliffLip ? VoxelKind.GrayWall : VoxelKind.StoneBrick);
                        grid.Set(x, 6, z, cliffLip || radialBand ? VoxelKind.GrayWall
                            : ((x + z) % 3 == 0 ? VoxelKind.Sand : VoxelKind.PaleStone));
                    }
                }

                // 4) Cylindrical Outer Rotunda Wall (r=29..34, y=1..30) with vertical Cyan/Blue conduits,
                //    protruding warm Terracotta upper catwalk ring (y=17..19) & dark gallery windows
                if (r >= 29.0f && r <= 34.5f)
                {
                    float normAng = (ang + MathF.PI) / MathF.Tau;
                    float sector = MathF.Abs(MathF.Sin(normAng * MathF.Tau * 8.0f));
                    bool conduit = r < 30.8f && sector < 0.11f;
                    bool galleryWin = r < 30.8f && sector > 0.42f && sector < 0.88f;

                    for (int y = 1; y <= 30; y++)
                    {
                        if (conduit && y is >= 2 and <= 24)
                            grid.Set(x, y, z, y % 4 == 0 ? VoxelKind.SeaLantern : (y % 2 == 0 ? VoxelKind.CyanWool : VoxelKind.BlueWool));
                        else if (y is >= 17 and <= 19 && r < 31.2f)
                            grid.Set(x, y, z, y == 17 ? VoxelKind.BedrockDark : (y == 18 ? VoxelKind.RedTerracotta : VoxelKind.TerracottaClay));
                        else if (galleryWin && y is >= 20 and <= 26 && r < 30.8f)
                            grid.Set(x, y, z, VoxelKind.BedrockDark);
                        else
                            grid.Set(x, y, z, y % 6 == 0 ? VoxelKind.ChiseledStoneBrick : (r < 30.6f ? VoxelKind.PaleStone : VoxelKind.StoneBrick));
                    }
                }
            }
        }

        // 5) 8 Monumental Dark Ribbed Pillars (offset by Tau/16 so +Z camera looks cleanly between two!)
        for (int i = 0; i < 8; i++)
        {
            float a = i * (MathF.Tau / 8.0f) + MathF.Tau / 16.0f;
            int px = (int)MathF.Round(CX + MathF.Cos(a) * 18.5f);
            int pz = (int)MathF.Round(CZ + MathF.Sin(a) * 18.5f);
            for (int y = 1; y <= 28; y++)
            {
                if (y <= 5)
                {
                    // Pale base emerging from lava/ring
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                            grid.Set(px + dx, y, pz + dz, y <= 3 ? VoxelKind.PaleStone : VoxelKind.Cobblestone);
                }
                else if (y <= 23)
                {
                    // Tall notched 3×3 pitch-black ribbed shaft (alternating square & plus-cross)
                    bool plus = (y / 2) % 2 == 0;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                            if (!plus || Math.Abs(dx) + Math.Abs(dz) <= 1)
                                grid.Set(px + dx, y, pz + dz, y % 2 == 0 ? VoxelKind.BedrockDark : VoxelKind.Obsidian);
                }
                else
                {
                    // Flared 5×5 stepped cobblestone mushroom capital
                    int rad = y >= 26 ? 2 : 1;
                    for (int dx = -rad; dx <= rad; dx++)
                        for (int dz = -rad; dz <= rad; dz++)
                            if (Math.Abs(dx) + Math.Abs(dz) <= rad + 1)
                                grid.Set(px + dx, y, pz + dz, y % 2 == 0 ? VoxelKind.Cobblestone : VoxelKind.StoneBrick);
                }
            }
            float wx = CX + MathF.Cos(a) * 28.5f;
            float wz = CZ + MathF.Sin(a) * 28.5f;
            AddLight(wx, 12.0f, wz, new Color(0.28f, 0.74f, 1.00f), 18.0f, 0.96f, 0f);
        }

        // Rich molten lava sea glow bouncing onto dark pillars & underside of central 8-spoke wheel
        AddLight(CX + 0.5f, 3.0f, CZ + 0.5f, new Color(1.00f, 0.52f, 0.16f), 28.0f, 1.45f, 0f);
        AddLight(CX - 14.0f, 2.5f, CZ - 12.0f, new Color(1.00f, 0.44f, 0.12f), 24.0f, 1.35f, 0f);
        AddLight(CX + 14.0f, 2.5f, CZ - 12.0f, new Color(1.00f, 0.44f, 0.12f), 24.0f, 1.35f, 0f);
        AddLight(CX - 14.0f, 2.5f, CZ + 14.0f, new Color(1.00f, 0.44f, 0.12f), 24.0f, 1.35f, 0f);
        AddLight(CX + 14.0f, 2.5f, CZ + 14.0f, new Color(1.00f, 0.44f, 0.12f), 24.0f, 1.35f, 0f);

        grid.BuildSlice(0, D, root, new Vector3(CX, 0.0f, CZ), BuildMaterialTable(Stage5Arena.NecronLava));
        foreach (var h in halos)
            AttachFlameHalo(Stage5Arena.NecronLava, root, h.Pos, h.Col, h.Size, h.Inten, h.Phase);

        SpawnMotes(root, 32, 5055, 24.0f, 2.5f, 22.0f, -24.0f, 48.0f, 0.0f, false,
                   new Color(1.00f, 0.48f, 0.18f), 0.34f);
    }

    // =========================================================================
    // Texture Loading & Material Table
    // =========================================================================

    private void LoadTextures()
    {
        _texCobble = LoadPlainTexture(Stage1TexDir + "cobblestone.png");
        _texBlackTerracotta = LoadPlainTexture(Stage1TexDir + "black_terracotta.png");
        _texMist = LoadPlainTexture(Stage1TexDir + "cavern_mist.png");
        _texObsidian = LoadPlainTexture(Stage2TexDir + "obsidian.png");
        _texStoneBrick = LoadPlainTexture(Stage2TexDir + "stone_bricks.png");
        _texSmoothStone = LoadPlainTexture(Stage2TexDir + "smooth_stone.png");
        _texFire = LoadPlainTexture(Stage2TexDir + "fire_block.png");
        _texPurpleWool = LoadPlainTexture(Stage2TexDir + "purple_wool.png");
        _texMossyBrick = LoadPlainTexture(Stage3TexDir + "mossy_stone_bricks.png");
        _texChiseledBrick = LoadPlainTexture(Stage3TexDir + "chiseled_stone_bricks.png");
        _texSand = LoadPlainTexture(Stage3TexDir + "sand_block.png");
        _texRedWool = LoadPlainTexture(Stage3TexDir + "red_wool.png");
        _texWhiteWool = LoadPlainTexture(Stage3TexDir + "white_wool.png");
        _texBlackWool = LoadPlainTexture(Stage3TexDir + "black_wool.png");
        _texDarkOak = LoadPlainTexture(Stage3TexDir + "dark_oak_planks.png");
        _texNetherBrick = LoadPlainTexture(Stage3TexDir + "nether_bricks.png");
        _texRedClay = LoadPlainTexture(Stage3TexDir + "red_terracotta.png");
        _texIronBars = LoadPlainTexture(Stage3TexDir + "iron_bars.png");
        _texSkull = LoadPlainTexture(Stage3TexDir + "skeleton_skull.png");
        _texGreenWool = LoadPlainTexture(Stage3TexDir + "green_wool.png");
        _texTerracottaClay = LoadPlainTexture(Stage4TexDir + "terracotta_clay.png");
        _texGoldBlock = LoadPlainTexture(Stage4TexDir + "gold_block.png");
        _texGrayWall = LoadPlainTexture(Stage4TexDir + "gray_wall.png");
        _texGlowstone = LoadPlainTexture(Stage4TexDir + "glowstone.png");
        _texSeaLantern = LoadPlainTexture(Stage4TexDir + "sea_lantern.png");
        _texAcaciaLog = LoadPlainTexture(Stage4TexDir + "acacia_log.png");
        _texCyanWool = LoadPlainTexture(Stage4TexDir + "cyan_wool.png");
        _texBlueWool = LoadPlainTexture(Stage4TexDir + "blue_wool.png");
        _texLava = LoadPlainTexture(Stage6TexDir + "lava_block.png");
        _texBedrockDark = LoadPlainTexture(Stage6TexDir + "bedrock_dark.png");
        _texPaleStone = LoadPlainTexture(Stage6TexDir + "pale_stone.png");
    }

    private static Texture2D LoadPlainTexture(string relativePath)
    {
        Image? img = AssetLibrary.LoadImage(relativePath);
        if (img == null)
        {
            var fallback = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
            fallback.Fill(new Color(0.28f, 0.28f, 0.34f));
            return ImageTexture.CreateFromImage(fallback);
        }
        if (img.IsCompressed())
            img.Decompress();
        img.Convert(Image.Format.Rgba8);
        if (!img.HasMipmaps())
            img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private Dictionary<VoxelKind, Material> BuildMaterialTable(Stage5Arena arena)
    {
        bool goldor = arena == Stage5Arena.GoldorTunnel;
        Material matStoneBrick = MakeOpaqueMat(_texStoneBrick, goldor ? new Color(0.76f, 0.74f, 0.72f) : new Color(0.84f, 0.82f, 0.80f), goldor ? 0.88f : 0.92f);
        Material matMossyBrick = MakeOpaqueMat(_texMossyBrick, new Color(0.76f, 0.76f, 0.72f), 0.84f);
        Material matChiseled = MakeOpaqueMat(_texChiseledBrick, new Color(0.80f, 0.78f, 0.76f), 0.90f);
        Material matSmooth = MakeOpaqueMat(_texSmoothStone, new Color(0.84f, 0.82f, 0.80f), 0.94f);
        Material matCobble = MakeOpaqueMat(_texCobble, new Color(0.82f, 0.80f, 0.76f), 0.90f);
        Material matPaleStone = MakeOpaqueMat(_texPaleStone, new Color(0.88f, 0.86f, 0.82f), 0.98f);
        Material matGrayWall = MakeOpaqueMat(_texGrayWall, new Color(0.64f, 0.64f, 0.68f), 0.88f);
        Material matBedrockDark = MakeOpaqueMat(_texBedrockDark, new Color(0.76f, 0.76f, 0.82f), 0.72f);
        Material matObsidian = MakeOpaqueMat(_texObsidian, new Color(0.78f, 0.76f, 0.84f), 0.78f);
        Material matBlackClay = MakeOpaqueMat(_texBlackTerracotta, new Color(0.68f, 0.66f, 0.64f), 0.78f);
        Material matSand = MakeOpaqueMat(_texSand, new Color(0.90f, 0.86f, 0.78f), 0.92f);
        Material matDarkOak = MakeOpaqueMat(_texDarkOak, Colors.White, 0.92f);
        Material matNetherBrick = MakeOpaqueMat(_texNetherBrick, new Color(0.86f, 0.68f, 0.72f), 0.88f);
        Material matRedClay = MakeOpaqueMat(_texRedClay, Colors.White, 0.92f);
        Material matTerracotta = MakeOpaqueMat(_texTerracottaClay, new Color(1.04f, 0.94f, 0.86f), 0.98f);
        Material matRedWool = MakeOpaqueMat(_texRedWool, Colors.White, 1.00f);
        Material matGreenWool = MakeOpaqueMat(_texGreenWool, Colors.White, 1.00f);
        Material matPurpleWool = MakeOpaqueMat(_texPurpleWool, Colors.White, 1.02f);
        Material matCyanWool = MakeOpaqueMat(_texCyanWool, new Color(0.56f, 0.88f, 1.04f), 1.04f);
        Material matBlueWool = MakeOpaqueMat(_texBlueWool, Colors.White, 1.00f);
        Material matWhiteWool = MakeOpaqueMat(_texWhiteWool, new Color(0.88f, 0.86f, 0.84f), 0.94f);
        Material matBlackWool = MakeOpaqueMat(_texBlackWool, new Color(0.56f, 0.56f, 0.62f), 0.66f);
        Material matGoldBlock = MakeOpaqueMat(_texGoldBlock, Colors.White, 1.08f);
        Material matGlowstone = MakeOpaqueMat(_texGlowstone, Colors.White, 1.16f);
        Material matSeaLantern = MakeOpaqueMat(_texSeaLantern, Colors.White, 1.14f);
        Material matAcaciaLog = MakeOpaqueMat(_texAcaciaLog, new Color(0.88f, 0.78f, 0.70f), 0.90f);
        Material matLava = MakeOpaqueMat(_texLava, new Color(1.00f, 0.82f, 0.60f), 1.06f);
        Material matSkull = MakeOpaqueMat(_texSkull, Colors.White, 0.98f);

        Material matFire = MakeAlphaMat(_texFire, new Color(1.0f, 0.92f, 0.76f, 1.0f), 1.18f, 0.12f, 0.48f);
        Material matIronBars = MakeAlphaMat(_texIronBars, new Color(0.84f, 0.86f, 0.90f, 1.0f), 0.94f, 0.12f, 0.34f);

        return new Dictionary<VoxelKind, Material>
        {
            [VoxelKind.StoneBrick] = matStoneBrick,
            [VoxelKind.MossyStoneBrick] = matMossyBrick,
            [VoxelKind.ChiseledStoneBrick] = matChiseled,
            [VoxelKind.SmoothStone] = matSmooth,
            [VoxelKind.Cobblestone] = matCobble,
            [VoxelKind.CobbleWall] = matCobble,
            [VoxelKind.PaleStone] = matPaleStone,
            [VoxelKind.GrayWall] = matGrayWall,
            [VoxelKind.BedrockDark] = matBedrockDark,
            [VoxelKind.Obsidian] = matObsidian,
            [VoxelKind.BlackTerracotta] = matBlackClay,
            [VoxelKind.Sand] = matSand,
            [VoxelKind.DarkOakPlank] = matDarkOak,
            [VoxelKind.NetherBrick] = matNetherBrick,
            [VoxelKind.RedTerracotta] = matRedClay,
            [VoxelKind.TerracottaClay] = matTerracotta,
            [VoxelKind.RedWool] = matRedWool,
            [VoxelKind.RedCarpet] = matRedWool,
            [VoxelKind.GreenWool] = matGreenWool,
            [VoxelKind.PurpleWool] = matPurpleWool,
            [VoxelKind.CyanWool] = matCyanWool,
            [VoxelKind.BlueWool] = matBlueWool,
            [VoxelKind.WhiteWool] = matWhiteWool,
            [VoxelKind.BlackWool] = matBlackWool,
            [VoxelKind.GoldBlock] = matGoldBlock,
            [VoxelKind.Glowstone] = matGlowstone,
            [VoxelKind.SeaLantern] = matSeaLantern,
            [VoxelKind.AcaciaLog] = matAcaciaLog,
            [VoxelKind.Lava] = matLava,
            [VoxelKind.CryptSkull] = matSkull,
            [VoxelKind.BrazierFire] = matFire,
            [VoxelKind.IronBarsX] = matIronBars,
            [VoxelKind.IronBarsZ] = matIronBars,
        };
    }

    private ShaderMaterial MakeOpaqueMat(Texture2D tex, Color tint, float brightness)
    {
        var mat = new ShaderMaterial { Shader = _opaqueShader };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("tint_color", tint);
        mat.SetShaderParameter("fog_color", _currentFogLow);
        mat.SetShaderParameter("fog_color_high", _currentFogHigh);
        mat.SetShaderParameter("fog_height_low", 1.0f);
        mat.SetShaderParameter("fog_height_high", 28.0f);
        mat.SetShaderParameter("fog_start", _currentFog.X);
        mat.SetShaderParameter("fog_end", _currentFog.Y);
        mat.SetShaderParameter("brightness", brightness);
        _fogMaterials.Add(mat);
        return mat;
    }

    private ShaderMaterial MakeAlphaMat(Texture2D tex, Color tint, float brightness, float lo, float hi)
    {
        var mat = new ShaderMaterial { Shader = _alphaShader };
        mat.SetShaderParameter("albedo_tex", tex);
        mat.SetShaderParameter("tint_color", tint);
        mat.SetShaderParameter("fog_color", _currentFogLow);
        mat.SetShaderParameter("fog_color_high", _currentFogHigh);
        mat.SetShaderParameter("fog_height_low", 1.0f);
        mat.SetShaderParameter("fog_height_high", 28.0f);
        mat.SetShaderParameter("fog_start", _currentFog.X);
        mat.SetShaderParameter("fog_end", _currentFog.Y);
        mat.SetShaderParameter("brightness", brightness);
        mat.SetShaderParameter("use_luma_alpha", true);
        mat.SetShaderParameter("luma_low", lo);
        mat.SetShaderParameter("luma_high", hi);
        _fogMaterials.Add(mat);
        return mat;
    }

    private ShaderMaterial MakeMistMat(Color glowColor, float intensity)
    {
        var mat = new ShaderMaterial { Shader = _addShader };
        mat.SetShaderParameter("mask_tex", _texMist);
        mat.SetShaderParameter("glow_color", glowColor);
        mat.SetShaderParameter("intensity", intensity);
        mat.SetShaderParameter("fog_start", 56.0f);
        mat.SetShaderParameter("fog_end", 132.0f);
        mat.SetShaderParameter("radial_mask", false);
        mat.SetShaderParameter("billboard", false);
        mat.SetShaderParameter("uv_scale", new Vector2(2.2f, 1.0f));
        mat.SetShaderParameter("uv_offset", Vector2.Zero);
        return mat;
    }

    private ShaderMaterial MakeAddMat(Color glowColor, float intensity, float falloff, bool billboard)
    {
        var mat = new ShaderMaterial { Shader = _addShader };
        mat.SetShaderParameter("glow_color", glowColor);
        mat.SetShaderParameter("intensity", intensity);
        mat.SetShaderParameter("falloff", falloff);
        mat.SetShaderParameter("radial_mask", true);
        mat.SetShaderParameter("billboard", billboard);
        mat.SetShaderParameter("fog_start", _currentFog.X);
        mat.SetShaderParameter("fog_end", _currentFog.Y);
        _addMaterials.Add(mat);
        return mat;
    }

    private void AttachFlameHalo(Stage5Arena arena, Node3D parent, Vector3 pos, Color color, float size, float intensity, float phase)
    {
        ShaderMaterial mat = MakeAddMat(color, intensity, falloff: 2.2f, billboard: true);
        var halo = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(size, size) },
            MaterialOverride = mat,
            Position = pos,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(halo);
        _flameHalos.Add(new FlameHalo { Arena = arena, Halo = halo, Material = mat, BaseIntensity = intensity, Phase = phase });
    }

    private void SpawnMotes(
        Node3D parent, int count, int seed, float xRange, float yMin, float ySpan,
        float zMin, float zSpan, float speed, bool loopZ, Color color, float intensity)
    {
        var rng = new Random(seed);
        var quad = new QuadMesh { Size = new Vector2(0.22f, 0.22f) };
        ShaderMaterial mat = MakeAddMat(color, intensity, falloff: 1.85f, billboard: true);
        for (int i = 0; i < count; i++)
        {
            var basePos = new Vector3(
                (float)(rng.NextDouble() * 2.0 - 1.0) * xRange,
                yMin + (float)(rng.NextDouble() * ySpan),
                zMin + (float)(rng.NextDouble() * zSpan));
            var mesh = new MeshInstance3D
            {
                Mesh = quad,
                MaterialOverride = mat,
                Position = basePos,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            parent.AddChild(mesh);
            _dustMotes.Add(new DustMote
            {
                Mesh = mesh,
                BasePos = basePos,
                Speed = speed + (loopZ ? (float)(rng.NextDouble() * 2.0) : 0.0f),
                Phase = (float)(rng.NextDouble() * Math.Tau),
                SwayAmp = 0.28f + (float)(rng.NextDouble() * 0.42),
                LoopZ = loopZ,
                MinZ = zMin,
                SpanZ = zSpan,
            });
        }
    }

    private static float Smootherstep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp((x - edge0) / Math.Max(0.0001f, edge1 - edge0), 0.0f, 1.0f);
        return t * t * t * (t * (t * 6.0f - 15.0f) + 10.0f);
    }
}
