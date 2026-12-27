using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 六面「最终进军 ~ 凋灵王的王座」真体素 Minecraft 风 + 东方新作级（TH14–TH20 .STD 管线）3D 背景：
///   • 道中：Catacombs Floor VII — Goldor's Lava Approach Tunnel（1:1 还原 goldor/bg.png）
///     30×22×128 循环无缝体素通道（4 片 × 32 格）：暗沉中世纪地牢明暗对比、8 格宽风化灰石长桥与
///     4×4 凹陷黑陶瓦暗色石垫、宽阔双侧熔岩河与纤细的 1 格宽垂直岩浆瀑布、三联柳叶拱窗凹龛、
///     多层尖顶哥特石拱门与内嵌紧凑凋灵骷髅拱心石及顶部岩浆滴落。
///   • 关底 Boss：Master Mode Floor VII Phase 5 — The Wither King's Lair（1:1 还原 kaeman1.png）
///     68×34×68 巨型暗调明暗对比地下穹顶：深炭灰石地 + 暗红黑蚀刻五芒星魔法阵 + 浅色砂岩高沿与
///     外圈熔岩裂缝；远处金光笼罩的 Kaeman 王座高台（细瘦双尖碑柱 + 哥特镂空栅栏拱门 + 五角深猩红王冠）；
///     五尊从岩壁凌空探出的 16 格巨型弧形圆石雕像龙（弯曲双角、张口龙吻、单格熔岩龙眼、紧凑胸前色章）
///     与各自的末地传送门框圣物祭坛；棋盘暗色基岩/黑曜石穹壁、左上岩崖悬岩与高处透光的圆形落井天井。
///
/// 过渡：4.5s 东方风格三拍式双层 FBM 流云幕布无缝飞入（u = 0.44 雾峰换景 + 立方缓出落座）。
/// </summary>
public partial class Stage6WitherKing3DBackground : Node2D
{
    private const string Stage1TexDir = "backgrounds/stage1/burrow3d/";
    private const string Stage2TexDir = "backgrounds/stage2/end3d/";
    private const string Stage3TexDir = "backgrounds/stage3/catacombs3d/";
    private const string Stage4TexDir = "backgrounds/stage4/sadan3d/";
    private const string Stage6TexDir = "backgrounds/stage6/witherking3d/";

    // Approach Tunnel periodic voxel grid (4 chunks x 32 blocks = 128)
    private const int TunW = 30;
    private const int TunH = 22;
    private const int TunD = 128;
    private const int ChunkCount = 4;
    private const int ChunkLen = TunD / ChunkCount; // 32
    private const float TunHalfW = TunW * 0.5f;     // 15
    private const float TunBackZ = -98.0f;
    private const float TunFrontZ = TunBackZ + TunD; // +30
    private const float BaseScrollSpeed = 8.4f;

    // M7 Phase 5 Wither King's Lair monumental cavern arena
    private const int LairW = 68;
    private const int LairH = 34;
    private const int LairD = 68;
    private const int LairCX = 34;
    private const int LairCZ = 34;

    // Two-tone height/distance fog palettes (dark chiaroscuro faithful to goldor/bg.png & kaeman1.png)
    private static readonly Color FogTunLow = new(0.110f, 0.045f, 0.024f, 1.0f);
    private static readonly Color FogTunHigh = new(0.036f, 0.032f, 0.048f, 1.0f);
    private static readonly Color FogAbyssLow = new(0.068f, 0.022f, 0.092f, 1.0f);
    private static readonly Color FogAbyssHigh = new(0.026f, 0.014f, 0.048f, 1.0f);
    private static readonly Color FogLairLow = new(0.032f, 0.024f, 0.030f, 1.0f);
    private static readonly Color FogLairHigh = new(0.012f, 0.010f, 0.016f, 1.0f);
    private static readonly Vector2 DefaultFogTun = new(24.0f, 84.0f);
    private static readonly Vector2 DefaultFogLair = new(36.0f, 112.0f);

    private SubViewport? _viewport;
    private TextureRect? _display;
    private ColorRect? _transitionVeil;
    private ShaderMaterial? _transitionVeilMat;
    private Godot.Environment? _environment;
    private Camera3D? _camera;
    private Node3D? _tunnelRoot;
    private Node3D? _lairRoot;
    private ShaderMaterial? _mistMatFar;
    private ShaderMaterial? _mistMatNear;
    private ShaderMaterial? _throneAuraMat;

    private readonly List<Node3D> _tunnelChunks = new();
    private readonly List<FlameHalo> _flameHalos = new();
    private readonly List<DustMote> _dustMotes = new();
    private readonly List<ShaderMaterial> _fogMaterials = new();
    private readonly List<ShaderMaterial> _addMaterials = new();

    private Shader? _opaqueShader;
    private Shader? _alphaShader;
    private Shader? _addShader;

    // Reused & Stage 6 voxel textures
    private Texture2D _texCobble = null!;
    private Texture2D _texBlackTerracotta = null!;
    private Texture2D _texEndStone = null!;
    private Texture2D _texQuartz = null!;
    private Texture2D _texMist = null!;
    private Texture2D _texObsidian = null!;
    private Texture2D _texStoneBrick = null!;
    private Texture2D _texSmoothStone = null!;
    private Texture2D _texEndPortalFrame = null!;
    private Texture2D _texFire = null!;
    private Texture2D _texPurpleWool = null!;
    private Texture2D _texMossyBrick = null!;
    private Texture2D _texChiseledBrick = null!;
    private Texture2D _texSand = null!;
    private Texture2D _texRedWool = null!;
    private Texture2D _texWhiteWool = null!;
    private Texture2D _texBlackWool = null!;
    private Texture2D _texNetherBrick = null!;
    private Texture2D _texRedClay = null!;
    private Texture2D _texIronBars = null!;
    private Texture2D _texGreenWool = null!;
    private Texture2D _texGrayWall = null!;
    private Texture2D _texGlowstone = null!;
    private Texture2D _texCyanWool = null!;
    private Texture2D _texLava = null!;
    private Texture2D _texOrangeWool = null!;
    private Texture2D _texBedrockDark = null!;
    private Texture2D _texPaleStone = null!;

    private double _elapsed;
    private double _scrollZ;
    private double _speedMultiplier = 1.0;
    private double _rampFrom = 1.0;
    private double _rampTarget = 1.0;
    private double _rampT;
    private double _rampDur;

    private float _approachMoodTarget;
    private float _approachMood;

    private float _elevFrom;
    private float _elevTarget;
    private float _elevValue;
    private double _elevT;
    private double _elevDur;

    private bool _inLair;
    private bool _transitioning;
    private float _transitionT;
    private float _transitionDuration = 4.5f;
    private Vector3 _transStartPos;
    private Vector3 _transStartTarget;
    private Vector2 _transStartFogRange = DefaultFogTun;
    private Color _transStartFogLow = FogTunLow;
    private Color _transStartFogHigh = FogTunHigh;
    private Vector2 _currentFog = DefaultFogTun;
    private Color _currentFogLow = FogTunLow;
    private Color _currentFogHigh = FogTunHigh;

    public bool InLair => _inLair;

    private sealed class FlameHalo
    {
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
            Name = "Stage6WitherKingViewport",
            Size = new Vector2I(ssWidth, ssHeight),
            OwnWorld3D = true,
            Disable3D = false,
            TransparentBg = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            GuiDisableInput = true,
        };
        AddChild(_viewport);

        _environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = FogTunLow,
        };
        _viewport.AddChild(new WorldEnvironment { Environment = _environment });

        _camera = new Camera3D
        {
            Name = "StageCamera",
            Fov = 38.0f,
            Near = 0.5f,
            Far = 280.0f,
            KeepAspect = Camera3D.KeepAspectEnum.Height,
            Current = true,
        };
        _viewport.AddChild(_camera);

        _mistMatFar = MakeMistMat(new Color(0.42f, 0.18f, 0.10f), 0.10f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "FactoryMistFar",
            Mesh = new QuadMesh { Size = new Vector2(72.0f, 22.0f) },
            MaterialOverride = _mistMatFar,
            Position = new Vector3(0.0f, 1.8f, -46.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _mistMatNear = MakeMistMat(new Color(0.54f, 0.22f, 0.14f), 0.05f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "FactoryMistNear",
            Mesh = new QuadMesh { Size = new Vector2(42.0f, 11.0f) },
            MaterialOverride = _mistMatNear,
            Position = new Vector3(0.0f, -2.2f, -24.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _tunnelRoot = new Node3D { Name = "GoldorLavaTunnel" };
        _viewport.AddChild(_tunnelRoot);
        BuildTunnelVoxelWorld();

        _lairRoot = new Node3D { Name = "WitherKingLair", Visible = false };
        _viewport.AddChild(_lairRoot);
        BuildWitherKingLairVoxelWorld();

        _display = new TextureRect
        {
            Name = "Stage6WitherKingDisplay",
            Texture = _viewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = new Vector2(width, height),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_display);

        _transitionVeilMat = VoxelGrid.CreateTransitionMistMaterial(new Color(0.36f, 0.14f, 0.46f));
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

        ApplyFog(DefaultFogTun.X, DefaultFogTun.Y, FogTunLow, FogTunHigh);
        UpdateCameraAndEffects();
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

        if (_elevDur > 0.0)
        {
            _elevT = Math.Min(_elevT + dt, _elevDur);
            float eu = (float)(_elevT / _elevDur);
            eu = eu * eu * (3.0f - 2.0f * eu);
            _elevValue = Mathf.Lerp(_elevFrom, _elevTarget, eu);
            if (_elevT >= _elevDur)
            {
                _elevValue = _elevTarget;
                _elevDur = 0.0;
            }
        }

        _approachMood = Mathf.MoveToward(_approachMood, _approachMoodTarget, (float)dt * 0.45f);

        if (_transitioning)
        {
            _transitionT += (float)dt;
            float u = Mathf.Clamp(_transitionT / Math.Max(0.01f, _transitionDuration), 0.0f, 1.0f);
            const float swapU = 0.44f;

            float veil = u <= swapU
                ? MathF.Pow(Smootherstep(0.04f, swapU, u), 1.35f)
                : MathF.Pow(1.0f - Smootherstep(swapU, 0.84f, u), 1.45f);
            float colorEase = Smootherstep(0.0f, 1.0f, u);

            if (u < swapU)
            {
                if (_tunnelRoot != null) _tunnelRoot.Visible = true;
                if (_lairRoot != null) _lairRoot.Visible = false;
                _scrollZ = (_scrollZ + BaseScrollSpeed * Math.Max(1.2, _speedMultiplier) * dt) % TunD;
                for (int i = 0; i < _tunnelChunks.Count; i++)
                {
                    float z = TunBackZ + i * ChunkLen + (float)_scrollZ;
                    while (z >= TunFrontZ)
                        z -= TunD;
                    _tunnelChunks[i].Position = new Vector3(0.0f, 0.0f, z);
                }
            }
            else
            {
                if (_tunnelRoot != null) _tunnelRoot.Visible = false;
                if (_lairRoot != null)
                {
                    _lairRoot.Visible = true;
                    float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                    float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                    _lairRoot.Position = new Vector3(0.0f, 0.0f, Mathf.Lerp(-46.0f, 0.0f, arrive));
                }
            }

            float baseStart = Mathf.Lerp(_transStartFogRange.X, DefaultFogLair.X, colorEase);
            float baseEnd = Mathf.Lerp(_transStartFogRange.Y, DefaultFogLair.Y, colorEase);
            Color fogLow = _transStartFogLow.Lerp(FogLairLow, colorEase);
            Color fogHigh = _transStartFogHigh.Lerp(FogLairHigh, colorEase);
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
                _inLair = true;
                if (_tunnelRoot != null) _tunnelRoot.Visible = false;
                if (_lairRoot != null)
                {
                    _lairRoot.Visible = true;
                    _lairRoot.Position = Vector3.Zero;
                }
                if (_transitionVeil != null) _transitionVeil.Visible = false;
                _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
                ApplyFog(DefaultFogLair.X, DefaultFogLair.Y, FogLairLow, FogLairHigh);
            }
        }
        else if (!_inLair)
        {
            _scrollZ = (_scrollZ + BaseScrollSpeed * _speedMultiplier * dt) % TunD;
            for (int i = 0; i < _tunnelChunks.Count; i++)
            {
                float z = TunBackZ + i * ChunkLen + (float)_scrollZ;
                while (z >= TunFrontZ)
                    z -= TunD;
                _tunnelChunks[i].Position = new Vector3(0.0f, 0.0f, z);
            }

            ApplyFog(
                DefaultFogTun.X - _approachMood * 3.0f,
                DefaultFogTun.Y - _approachMood * 10.0f,
                FogTunLow.Lerp(FogAbyssLow, _approachMood),
                FogTunHigh.Lerp(FogAbyssHigh, _approachMood));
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

    public void SetApproachDarkness(int darkness)
    {
        _approachMoodTarget = Mathf.Clamp((darkness - 66) / 112.0f, 0.0f, 1.0f);
    }

    public void RampCameraElevation(double height, double seconds)
    {
        float norm = Mathf.Clamp((float)((height - 40.0) / 82.0), 0.0f, 1.0f);
        _elevFrom = _elevValue;
        _elevTarget = norm;
        _elevT = 0.0;
        _elevDur = Math.Max(0.0, seconds);
        if (_elevDur <= 0.0)
            _elevValue = _elevTarget;
    }

    public void TransitionToWitherKingLair(float seconds)
    {
        if (_inLair && !_transitioning)
            return;

        if (seconds <= 0.01f)
        {
            _inLair = true;
            _transitioning = false;
            if (_tunnelRoot != null) _tunnelRoot.Visible = false;
            if (_lairRoot != null)
            {
                _lairRoot.Visible = true;
                _lairRoot.Position = Vector3.Zero;
            }
            if (_transitionVeil != null) _transitionVeil.Visible = false;
            _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
            ApplyFog(DefaultFogLair.X, DefaultFogLair.Y, FogLairLow, FogLairHigh);
            UpdateCameraAndEffects();
            return;
        }

        _transitioning = true;
        _transitionT = 0.0f;
        _transitionDuration = seconds;
        _transStartFogRange = _currentFog;
        _transStartFogLow = _currentFogLow;
        _transStartFogHigh = _currentFogHigh;

        if (_lairRoot != null)
            _lairRoot.Visible = false;

        GetTunnelCameraPose((float)_elapsed, out _transStartPos, out _transStartTarget, out _);
    }

    public void DisposeViewport()
    {
        _viewport?.QueueFree();
        _viewport = null;
        _display = null;
        _transitionVeil = null;
        _transitionVeilMat = null;
        _camera = null;
        _tunnelRoot = null;
        _lairRoot = null;
    }

    // =========================================================================
    // Camera Choreography
    // =========================================================================

    private void GetTunnelCameraPose(float t, out Vector3 pos, out Vector3 target, out float roll)
    {
        float dive = 1.0f - Smoothstep(0.0f, 3.0f, t);
        float sway = Mathf.Sin(t * 0.25f) * 0.9f;
        float bob = Mathf.Sin(t * 0.52f) * 0.20f;
        float lift = _elevValue * 2.2f;
        pos = new Vector3(sway, 7.6f + lift + dive * 2.8f + bob, 14.4f - dive * 1.4f);
        target = new Vector3(sway * 0.28f, 4.8f + lift * 0.35f - dive * 0.4f, -20.0f);
        roll = Mathf.Sin(t * 0.25f + 0.4f) * 0.010f;
    }

    private static void GetLairCameraPose(float t, out Vector3 pos, out Vector3 target, out float roll)
    {
        // Wide monumental cavern view matching kaeman1.png: dark etched pentagram in foreground,
        // distant golden-lit Throne dead-center, sweeping Red/Orange (+ flanking Green/Blue) dragon
        // statues & relic altars on both sides, glowing circular Drop Shaft high in pitch-black vault.
        float angle = Mathf.Sin(t * 0.16f) * 0.15f;
        float radius = 29.0f;
        float x = Mathf.Sin(angle) * radius;
        float z = Mathf.Cos(angle) * radius;
        float y = 11.8f + Mathf.Sin(t * 0.31f) * 0.35f;
        pos = new Vector3(x, y, z);
        target = new Vector3(0.0f, 8.8f, -18.0f);
        roll = Mathf.Sin(t * 0.16f) * 0.005f;
    }

    private void UpdateCameraAndEffects()
    {
        if (_camera == null)
            return;

        float t = (float)_elapsed;
        Vector3 pos, target;
        float roll;

        if (_transitioning)
        {
            float u = Mathf.Clamp(_transitionT / Math.Max(0.01f, _transitionDuration), 0.0f, 1.0f);
            const float swapU = 0.44f;
            if (u < swapU)
            {
                GetTunnelCameraPose(t, out pos, out target, out roll);
                float lift = Smootherstep(0.0f, swapU, u);
                pos += new Vector3(0.0f, lift * 1.4f, 0.0f);
                target += new Vector3(0.0f, lift * 0.8f, 0.0f);
                _camera.Fov = 38.0f;
            }
            else
            {
                float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                GetLairCameraPose(t, out Vector3 endPos, out Vector3 endTarget, out float endRoll);
                Vector3 entryPos = endPos + new Vector3(0.0f, -1.6f, -4.5f);
                Vector3 entryTarget = endTarget + new Vector3(0.0f, 1.0f, 0.0f);
                pos = entryPos.Lerp(endPos, arrive);
                target = entryTarget.Lerp(endTarget, arrive);
                roll = Mathf.Lerp(0.0f, endRoll, arrive);
                _camera.Fov = Mathf.Lerp(48.0f, 58.0f, arrive);
            }
        }
        else if (_inLair)
        {
            GetLairCameraPose(t, out pos, out target, out roll);
            _camera.Fov = 58.0f;
        }
        else
        {
            GetTunnelCameraPose(t, out pos, out target, out roll);
            _camera.Fov = 38.0f;
        }

        _camera.LookAtFromPosition(pos, target, Vector3.Up);
        _camera.RotateObjectLocal(Vector3.Back, roll);

        float tint = _inLair ? 0.0f : _approachMood;
        Color farCol = _inLair
            ? new Color(0.24f, 0.14f, 0.24f)
            : new Color(0.46f, 0.18f, 0.10f).Lerp(new Color(0.36f, 0.12f, 0.48f), tint);
        Color nearCol = _inLair
            ? new Color(0.32f, 0.18f, 0.22f)
            : new Color(0.56f, 0.22f, 0.14f).Lerp(new Color(0.46f, 0.16f, 0.56f), tint);

        if (_mistMatFar != null)
        {
            _mistMatFar.SetShaderParameter("glow_color", farCol);
            _mistMatFar.SetShaderParameter("intensity", _inLair ? 0.04f : 0.09f + tint * 0.08f);
            _mistMatFar.SetShaderParameter("uv_offset", new Vector2(t * 0.020f, t * 0.005f));
        }
        if (_mistMatNear != null)
        {
            _mistMatNear.SetShaderParameter("glow_color", nearCol);
            _mistMatNear.SetShaderParameter("intensity", _inLair ? 0.02f : 0.05f + tint * 0.05f);
            _mistMatNear.SetShaderParameter("uv_offset", new Vector2(-t * 0.032f, t * 0.008f));
        }
        if (_throneAuraMat != null)
            _throneAuraMat.SetShaderParameter("intensity", 0.22f + 0.04f * Mathf.Sin(t * 1.3f));

        for (int i = 0; i < _flameHalos.Count; i++)
        {
            FlameHalo f = _flameHalos[i];
            float flick = 0.88f + 0.12f * Mathf.Sin(t * 7.8f + f.Phase) + 0.06f * Mathf.Sin(t * 16.9f + f.Phase * 2.1f);
            f.Material.SetShaderParameter("intensity", f.BaseIntensity * flick);
            float s = 0.94f + 0.08f * flick;
            f.Halo.Scale = new Vector3(s, s, s);
        }

        for (int i = 0; i < _dustMotes.Count; i++)
        {
            DustMote m = _dustMotes[i];
            float x = m.BasePos.X + Mathf.Sin(t * 0.78f + m.Phase) * m.SwayAmp;
            float y = m.BasePos.Y + Mathf.Cos(t * 0.56f + m.Phase * 1.1f) * 0.42f;
            float z = m.LoopZ
                ? Mathf.PosMod(m.BasePos.Z + t * m.Speed - m.MinZ, m.SpanZ) + m.MinZ
                : m.BasePos.Z + Mathf.Sin(t * 0.40f + m.Phase * 0.7f) * 0.50f;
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
    // Texture Loading & Scene-Tuned Material Tables
    // =========================================================================

    private void LoadTextures()
    {
        _texCobble = LoadPlainTexture(Stage1TexDir + "cobblestone.png");
        _texBlackTerracotta = LoadPlainTexture(Stage1TexDir + "black_terracotta.png");
        _texEndStone = LoadPlainTexture(Stage1TexDir + "endstone_block.png");
        _texQuartz = LoadPlainTexture(Stage1TexDir + "quartz_inlay.png");
        _texMist = LoadPlainTexture(Stage1TexDir + "cavern_mist.png");
        _texObsidian = LoadPlainTexture(Stage2TexDir + "obsidian.png");
        _texStoneBrick = LoadPlainTexture(Stage2TexDir + "stone_bricks.png");
        _texSmoothStone = LoadPlainTexture(Stage2TexDir + "smooth_stone.png");
        _texEndPortalFrame = LoadPlainTexture(Stage2TexDir + "end_portal_frame.png");
        _texFire = LoadPlainTexture(Stage2TexDir + "fire_block.png");
        _texPurpleWool = LoadPlainTexture(Stage2TexDir + "purple_wool.png");
        _texMossyBrick = LoadPlainTexture(Stage3TexDir + "mossy_stone_bricks.png");
        _texChiseledBrick = LoadPlainTexture(Stage3TexDir + "chiseled_stone_bricks.png");
        _texSand = LoadPlainTexture(Stage3TexDir + "sand_block.png");
        _texRedWool = LoadPlainTexture(Stage3TexDir + "red_wool.png");
        _texWhiteWool = LoadPlainTexture(Stage3TexDir + "white_wool.png");
        _texBlackWool = LoadPlainTexture(Stage3TexDir + "black_wool.png");
        _texNetherBrick = LoadPlainTexture(Stage3TexDir + "nether_bricks.png");
        _texRedClay = LoadPlainTexture(Stage3TexDir + "red_terracotta.png");
        _texIronBars = LoadPlainTexture(Stage3TexDir + "iron_bars.png");
        _texGreenWool = LoadPlainTexture(Stage3TexDir + "green_wool.png");
        _texGrayWall = LoadPlainTexture(Stage4TexDir + "gray_wall.png");
        _texGlowstone = LoadPlainTexture(Stage4TexDir + "glowstone.png");
        _texCyanWool = LoadPlainTexture(Stage4TexDir + "cyan_wool.png");
        _texLava = LoadPlainTexture(Stage6TexDir + "lava_block.png");
        _texOrangeWool = LoadPlainTexture(Stage6TexDir + "orange_wool.png");
        _texBedrockDark = LoadPlainTexture(Stage6TexDir + "bedrock_dark.png");
        _texPaleStone = LoadPlainTexture(Stage6TexDir + "pale_stone.png");
    }

    private static Texture2D LoadPlainTexture(string relativePath)
    {
        Image? img = AssetLibrary.LoadImage(relativePath);
        if (img == null)
        {
            var fallback = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
            fallback.Fill(new Color(0.24f, 0.24f, 0.28f));
            return ImageTexture.CreateFromImage(fallback);
        }
        if (img.IsCompressed())
            img.Decompress();
        img.Convert(Image.Format.Rgba8);
        if (!img.HasMipmaps())
            img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private Dictionary<VoxelKind, Material> BuildMaterialTable(bool lair)
    {
        // Dramatic dark chiaroscuro palette for kaeman1.png vs. weathered medieval stone for goldor/bg.png
        Material matStoneBrick = MakeOpaqueMat(_texStoneBrick, lair ? new Color(0.70f, 0.68f, 0.70f) : new Color(0.76f, 0.74f, 0.72f), lair ? 0.84f : 0.88f);
        Material matMossyBrick = MakeOpaqueMat(_texMossyBrick, new Color(0.74f, 0.74f, 0.70f), 0.82f);
        Material matChiseled = MakeOpaqueMat(_texChiseledBrick, new Color(0.76f, 0.74f, 0.72f), 0.88f);
        Material matSmooth = MakeOpaqueMat(_texSmoothStone, lair ? new Color(0.76f, 0.74f, 0.72f) : new Color(0.78f, 0.76f, 0.74f), lair ? 0.90f : 0.92f);
        Material matCobble = MakeOpaqueMat(_texCobble, lair ? new Color(0.88f, 0.86f, 0.82f) : new Color(0.78f, 0.76f, 0.72f), lair ? 1.00f : 0.86f);
        Material matPaleStone = MakeOpaqueMat(_texPaleStone, lair ? new Color(0.88f, 0.86f, 0.82f) : new Color(0.84f, 0.82f, 0.78f), lair ? 1.02f : 0.94f);
        Material matGrayWall = MakeOpaqueMat(_texGrayWall, lair ? new Color(0.44f, 0.42f, 0.44f) : new Color(0.64f, 0.64f, 0.66f), lair ? 0.92f : 0.88f);
        Material matBedrockDark = MakeOpaqueMat(_texBedrockDark, lair ? new Color(0.68f, 0.68f, 0.72f) : new Color(0.78f, 0.78f, 0.82f), lair ? 0.62f : 0.78f);
        Material matObsidian = MakeOpaqueMat(_texObsidian, lair ? new Color(0.70f, 0.68f, 0.74f) : new Color(0.80f, 0.78f, 0.84f), lair ? 0.70f : 0.82f);
        Material matBlackClay = MakeOpaqueMat(_texBlackTerracotta, lair ? new Color(0.74f, 0.72f, 0.74f) : new Color(0.68f, 0.66f, 0.64f), lair ? 0.76f : 0.78f);
        Material matEndStone = MakeOpaqueMat(_texEndStone, new Color(0.92f, 0.88f, 0.80f), lair ? 0.98f : 0.90f);
        Material matSand = MakeOpaqueMat(_texSand, new Color(0.88f, 0.84f, 0.76f), lair ? 0.94f : 0.88f);
        Material matQuartz = MakeOpaqueMat(_texQuartz, new Color(0.92f, 0.90f, 0.86f), 0.96f);
        Material matNetherBrick = MakeOpaqueMat(_texNetherBrick, lair ? new Color(0.42f, 0.22f, 0.26f) : new Color(0.86f, 0.66f, 0.70f), lair ? 0.78f : 0.88f);
        Material matRedClay = MakeOpaqueMat(_texRedClay, lair ? new Color(0.72f, 0.42f, 0.38f) : new Color(0.86f, 0.68f, 0.64f), lair ? 0.84f : 0.90f);
        Material matRedWool = MakeOpaqueMat(_texRedWool, new Color(0.86f, 0.28f, 0.24f), 0.98f);
        Material matOrangeWool = MakeOpaqueMat(_texOrangeWool, new Color(0.94f, 0.56f, 0.20f), 1.00f);
        Material matGreenWool = MakeOpaqueMat(_texGreenWool, new Color(0.38f, 0.78f, 0.34f), 0.98f);
        Material matCyanWool = MakeOpaqueMat(_texCyanWool, new Color(0.36f, 0.74f, 0.86f), 1.00f);
        Material matPurpleWool = MakeOpaqueMat(_texPurpleWool, new Color(0.76f, 0.42f, 0.90f), 0.98f);
        Material matWhiteWool = MakeOpaqueMat(_texWhiteWool, new Color(0.82f, 0.80f, 0.78f), 0.92f);
        Material matBlackWool = MakeOpaqueMat(_texBlackWool, new Color(0.54f, 0.54f, 0.60f), 0.62f);
        Material matGlowstone = MakeOpaqueMat(_texGlowstone, Colors.White, 1.12f);
        Material matLava = MakeOpaqueMat(_texLava, lair ? new Color(1.00f, 0.72f, 0.48f) : new Color(1.00f, 0.82f, 0.62f), lair ? 0.90f : 1.06f);
        Material matPortal = MakeOpaqueMat(_texEndPortalFrame, Colors.White, 1.00f);

        Material matFire = MakeAlphaMat(_texFire, new Color(1.0f, 0.90f, 0.72f, 1.0f), 1.14f, 0.12f, 0.48f);
        Material matIronBars = MakeAlphaMat(_texIronBars, new Color(0.74f, 0.76f, 0.80f, 1.0f), 0.86f, 0.12f, 0.34f);

        return new Dictionary<VoxelKind, Material>
        {
            [VoxelKind.StoneBrick] = matStoneBrick,
            [VoxelKind.StoneBrickSlab] = matStoneBrick,
            [VoxelKind.MossyStoneBrick] = matMossyBrick,
            [VoxelKind.ChiseledStoneBrick] = matChiseled,
            [VoxelKind.SmoothStone] = matSmooth,
            [VoxelKind.SmoothStoneSlab] = matSmooth,
            [VoxelKind.Cobblestone] = matCobble,
            [VoxelKind.CobbleWall] = matCobble,
            [VoxelKind.PaleStone] = matPaleStone,
            [VoxelKind.GrayWall] = matGrayWall,
            [VoxelKind.BedrockDark] = matBedrockDark,
            [VoxelKind.CeilingRock] = matBedrockDark,
            [VoxelKind.Obsidian] = matObsidian,
            [VoxelKind.BlackTerracotta] = matBlackClay,
            [VoxelKind.EndStone] = matEndStone,
            [VoxelKind.Sand] = matSand,
            [VoxelKind.ChiseledQuartz] = matQuartz,
            [VoxelKind.NetherBrick] = matNetherBrick,
            [VoxelKind.RedTerracotta] = matRedClay,
            [VoxelKind.RedWool] = matRedWool,
            [VoxelKind.OrangeWool] = matOrangeWool,
            [VoxelKind.GreenWool] = matGreenWool,
            [VoxelKind.CyanWool] = matCyanWool,
            [VoxelKind.PurpleWool] = matPurpleWool,
            [VoxelKind.WhiteWool] = matWhiteWool,
            [VoxelKind.BlackWool] = matBlackWool,
            [VoxelKind.Glowstone] = matGlowstone,
            [VoxelKind.Lava] = matLava,
            [VoxelKind.EndPortalFrame] = matPortal,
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
        mat.SetShaderParameter("fog_height_high", 30.0f);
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
        mat.SetShaderParameter("fog_height_high", 30.0f);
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

    // =========================================================================
    // Subtree A: F7 Wither Factory / Goldor's Lava Approach Tunnel
    //            (1:1 faithful to assets/backgrounds/stage5/goldor/bg.png)
    // =========================================================================

    private void BuildTunnelVoxelWorld()
    {
        if (_tunnelRoot == null)
            return;

        // Moody medieval dungeon ambient — lava trenches & braziers provide warm sculptural glow
        var grid = new VoxelGrid(TunW, TunH, TunD, periodicZ: true)
        {
            AmbientWarm = new Color(0.54f, 0.46f, 0.44f),
            AmbientCool = new Color(0.32f, 0.34f, 0.42f),
        };
        var rng = new Random(700701);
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

            // 1) Outer dungeon walls with dark flood-wall footing & mossy stone brick upper courses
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

            // 2) Wide molten Lava rivers flanking the causeway (x=2..10 & x=19..27, y=0)
            for (int x = 2; x <= 10; x++)
                grid.Set(x, 0, z, VoxelKind.Lava);
            for (int x = 19; x <= 27; x++)
                grid.Set(x, 0, z, VoxelKind.Lava);

            // 3) Authentic 8-wide Goldor causeway (x=11..18, y=2) — NO sea lantern squares!
            for (int x = 11; x <= 18; x++)
            {
                grid.Set(x, 0, z, VoxelKind.BedrockDark);
                grid.Set(x, 1, z, x is 11 or 18 ? VoxelKind.GrayWall : VoxelKind.StoneBrick);

                if (x is 11 or 18)
                    grid.Set(x, 2, z, rng.Next(0, 5) == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                else
                    grid.Set(x, 2, z, rng.Next(0, 4) == 0 ? VoxelKind.GrayWall : VoxelKind.StoneBrick);
            }

            // Repeating 4x4 dark recessed central pads bordered by SmoothStoneSlab (exact goldor/bg.png rhythm)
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

            // 4) Stepped Gothic buttress piers & vaulted ribs (every 16 blocks)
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
                // Recessed triple-lancet gothic cobblestone window niches with vertical mullions (goldor/bg.png!)
                bool isMullion = zm16 is 7 or 9;
                int topY = zm16 == 8 ? 14 : 13;
                for (int y = 7; y <= topY; y++)
                {
                    VoxelKind nk = isMullion ? VoxelKind.StoneBrick : VoxelKind.Cobblestone;
                    grid.Set(2, y, z, nk);
                    grid.Set(TunW - 3, y, z, nk);
                }
                // Window sill ledge
                grid.Set(2, 6, z, VoxelKind.StoneBrick);
                grid.Set(TunW - 3, 6, z, VoxelKind.StoneBrick);
            }

            // 5) Slender 1-block-wide vertical pouring Lava falls (x=6 & x=23, every 16 blocks)
            if (zm16 == 4)
            {
                for (int y = 1; y <= 19; y++)
                {
                    grid.Set(6, y, z, VoxelKind.Lava);
                    grid.Set(23, y, z, VoxelKind.Lava);
                }
                AddLocalLight(6, 8, z, new Color(1.00f, 0.44f, 0.14f), 20.0f, 1.00f, 3.6f);
                AddLocalLight(23, 8, z, new Color(1.00f, 0.44f, 0.14f), 20.0f, 1.00f, 3.6f);
                AddLocalLight(6, 2, z, new Color(1.00f, 0.40f, 0.12f), 18.0f, 0.90f);
                AddLocalLight(23, 2, z, new Color(1.00f, 0.40f, 0.12f), 18.0f, 0.90f);
            }

            // 6) Subtle low stone-cup BrazierFire pedestals ONLY flanking the vaulted archways
            if (zm24 == 11)
            {
                grid.Set(11, 3, z, VoxelKind.CobbleWall);
                grid.Set(11, 4, z, VoxelKind.BrazierFire);
                grid.Set(18, 3, z, VoxelKind.CobbleWall);
                grid.Set(18, 4, z, VoxelKind.BrazierFire);
                AddLocalLight(11, 4, z, new Color(1.00f, 0.56f, 0.18f), 16.0f, 1.08f, 2.6f);
                AddLocalLight(18, 4, z, new Color(1.00f, 0.56f, 0.18f), 16.0f, 1.08f, 2.6f);
            }

            // 7) Stepped Gothic Archway & sleek recessed Wither Skull keystone + ceiling lava drip (every 32 blocks)
            if (zm32 == 16)
            {
                // Multi-layered stepped stone-brick pointed arch framing the gateway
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

                // Compact recessed 3x4 skull keystone under the vault (goldor/bg.png!)
                PlaceCompactSkullKeystone(grid, 14, 15, z - 1);

                // Slender 1-block pouring lava drip descending from ceiling keystone above it
                for (int y = 17; y <= 20; y++)
                    grid.Set(14, y, z + 2, VoxelKind.Lava);
                AddLocalLight(14, 15, z + 2, new Color(1.00f, 0.42f, 0.14f), 14.0f, 0.85f, 2.4f);
            }
        }

        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(lair: false);
        for (int c = 0; c < ChunkCount; c++)
        {
            var chunk = new Node3D
            {
                Name = $"TunnelChunk_{c}",
                Position = new Vector3(0.0f, 0.0f, TunBackZ + c * ChunkLen),
            };
            grid.BuildSlice(c * ChunkLen, (c + 1) * ChunkLen, chunk, new Vector3(TunHalfW, 0.0f, 0.0f), mats);
            foreach (var h in chunkHalos[c])
                AttachFlameHalo(chunk, h.Pos, h.Col, h.Size, h.Inten, h.Phase);
            _tunnelRoot.AddChild(chunk);
            _tunnelChunks.Add(chunk);
        }

        SpawnMotes(_tunnelRoot, 28, 7071, 13.0f, 1.8f, 14.5f, -48.0f, 64.0f, 4.8f, true,
                   new Color(1.00f, 0.52f, 0.20f), 0.36f);
    }

    private static void PlaceCompactSkullKeystone(VoxelGrid grid, int cx, int cy, int z)
    {
        // Compact 3x4 recessed bone-pale skull with tiny glowing lava eyes
        string[] mask =
        [
            "PPP",
            "LKL",
            "PKP",
            "KPK",
        ];
        for (int r = 0; r < mask.Length; r++)
        {
            int y = cy + 1 - r;
            for (int col = 0; col < 3; col++)
            {
                VoxelKind k = mask[r][col] switch
                {
                    'P' => VoxelKind.PaleStone,
                    'L' => VoxelKind.Lava,
                    _ => VoxelKind.BlackWool,
                };
                grid.Set(cx - 1 + col, y, z, k);
            }
        }
    }

    // =========================================================================
    // Subtree B: M7 Phase 5 — The Wither King's Lair (Kaeman)
    //            (1:1 chiaroscuro reconstruction of assets/backgrounds/stage6/kaeman1.png)
    // =========================================================================

    private void BuildWitherKingLairVoxelWorld()
    {
        if (_lairRoot == null)
            return;

        // Dramatic chiaroscuro ambient matching kaeman1.png: deep dark cavern shadows carved
        // out by localized golden throne pool, pale altar rim pools, and overhead drop shaft!
        var grid = new VoxelGrid(LairW, LairH, LairD)
        {
            AmbientWarm = new Color(0.42f, 0.39f, 0.40f),
            AmbientCool = new Color(0.18f, 0.18f, 0.24f),
        };
        var rng = new Random(700705);
        var halos = new List<(Vector3 Pos, Color Col, float Size, float Inten, float Phase)>();

        void AddLairLight(float x, float y, float z, Color col, float radius, float intensity, float haloSize = 0f)
        {
            grid.Lights.Add(new VoxelPointLight(new Vector3(x, y, z), col, radius, intensity));
            if (haloSize > 0f)
                halos.Add((new Vector3(x - LairCX, y, z - LairCZ), col, haloSize, intensity * 0.45f, (x + z) * 0.37f));
        }

        // 1) Vast dark circular floor (r<=25), raised pale sandstone rim (r=25..29, y=1..2),
        //    outer lava crevices (r=29..31), checkered dark bedrock dome & overhead Drop Shaft
        for (int z = 0; z < LairD; z++)
        {
            for (int x = 0; x < LairW; x++)
            {
                float dx = x - LairCX;
                float dz = z - LairCZ;
                float r = MathF.Sqrt(dx * dx + dz * dz);

                if (r <= 31.5f)
                {
                    grid.Set(x, 0, z, VoxelKind.BedrockDark);
                    if (r <= 25.0f)
                    {
                        bool crack = ((x * 7 + z * 11) % 43 == 0) && r > 14.5f && r < 24.0f;
                        grid.Set(x, 1, z, crack ? VoxelKind.Obsidian : VoxelKind.GrayWall);
                    }
                    else if (r <= 29.0f)
                    {
                        grid.Set(x, 1, z, VoxelKind.EndStone);
                        grid.Set(x, 2, z, rng.Next(0, 3) == 0 ? VoxelKind.PaleStone : VoxelKind.Sand);
                    }
                    else
                    {
                        grid.Set(x, 1, z, rng.Next(0, 5) == 0 ? VoxelKind.Lava : VoxelKind.Obsidian);
                    }
                }

                // Checkered dark bedrock/obsidian lower perimeter wall & pitch-dark upper dome
                if (r >= 29.5f && r <= 33.2f)
                {
                    int maxWallY = 27 + ((x * 13 + z * 7) % 4);
                    for (int y = 2; y <= maxWallY; y++)
                    {
                        if (r < 31.0f && y > 18 && ((x + z + y) % 3 == 0))
                            continue;
                        VoxelKind wk;
                        if (y <= 10)
                        {
                            // Checkered dark bedrock/cobblestone pattern behind the dragon statues (kaeman1.png!)
                            int pat = (x + y * 2 + z) % 7;
                            wk = pat == 0 ? VoxelKind.Cobblestone
                                : pat % 2 == 0 ? VoxelKind.Obsidian : VoxelKind.BedrockDark;
                        }
                        else
                        {
                            wk = (x + y + z) % 5 == 0 ? VoxelKind.Obsidian
                                : (x + z) % 4 == 0 ? VoxelKind.BlackWool : VoxelKind.BedrockDark;
                        }
                        grid.Set(x, y, z, wk);
                    }
                }

                // Pitch-black domed cavern ceiling with small glowing circular Drop Shaft at (34, 21)
                if (r <= 33.0f)
                {
                    float shaftDist = MathF.Sqrt((x - LairCX) * (x - LairCX) + (z - 21.0f) * (z - 21.0f));
                    int ceilY = 31 - (int)MathF.Floor((r / 33.0f) * (r / 33.0f) * 8.0f);
                    if (shaftDist <= 2.6f)
                    {
                        if (shaftDist >= 1.8f)
                        {
                            for (int y = 28; y <= 33; y++)
                                grid.Set(x, y, z, y == 30 ? VoxelKind.Glowstone : VoxelKind.PaleStone);
                        }
                    }
                    else
                    {
                        for (int y = ceilY; y <= Math.Min(LairH - 1, ceilY + 2); y++)
                            grid.Set(x, y, z, (x + y + z) % 3 == 0 ? VoxelKind.BlackWool : VoxelKind.BedrockDark);

                        if (r > 12.0f && r < 29.0f && ((x * 17 + z * 23) % 31 == 0))
                        {
                            grid.Set(x, ceilY - 1, z, VoxelKind.Obsidian);
                            grid.Set(x, ceilY - 2, z, VoxelKind.BedrockDark);
                        }
                    }
                }
            }
        }

        // Upper-left rocky stalactite overhang echoing kaeman1.png (strictly away from camera lens!)
        for (int x = 18; x <= 25; x++)
        {
            for (int z = 44; z <= 50; z++)
            {
                float d = MathF.Sqrt((x - 20.5f) * (x - 20.5f) + (z - 47.0f) * (z - 47.0f));
                if (d > 4.2f)
                    continue;
                int botY = 22 + (int)MathF.Floor(d * 1.4f);
                for (int y = botY; y <= 29; y++)
                    grid.Set(x, y, z, (x + y + z) % 3 == 0 ? VoxelKind.Cobblestone : VoxelKind.BedrockDark);
            }
        }

        // Soft eerie skylight from the small circular Drop Shaft high overhead
        AddLairLight(LairCX + 0.5f, 28.5f, 21.5f, new Color(0.95f, 0.88f, 0.72f), 22.0f, 1.15f, 5.8f);

        // 2) Giant dark crimson-black Pentagram inlaid cleanly into the dark floor (center 34, 36, r=13.8)
        InlayDarkPentagram(grid, LairCX, 36, 13.8f);
        // Subtle grazing rim lift so pentagram silhouette reads clearly without glowing neon
        AddLairLight(LairCX + 0.5f, 4.0f, 36.5f, new Color(0.56f, 0.48f, 0.54f), 20.0f, 0.55f);

        // 3) Distant Monumental Kaeman Throne (x=34, z=11)
        BuildKaemanThrone(grid, LairCX, 11, AddLairLight);

        // 4) 5 Monumental Sweeping Organic Dragon Statues + ground Relic Altars
        PlaceSweepingDragonStatue(grid, 18, 17, VoxelKind.RedWool, new Color(1.00f, 0.30f, 0.24f), AddLairLight);
        PlaceSweepingDragonStatue(grid, 50, 17, VoxelKind.OrangeWool, new Color(1.00f, 0.56f, 0.20f), AddLairLight);
        PlaceSweepingDragonStatue(grid, 10, 32, VoxelKind.GreenWool, new Color(0.36f, 0.90f, 0.40f), AddLairLight);
        PlaceSweepingDragonStatue(grid, 58, 32, VoxelKind.CyanWool, new Color(0.34f, 0.80f, 1.00f), AddLairLight);
        PlaceSweepingDragonStatue(grid, 18, 48, VoxelKind.PurpleWool, new Color(0.76f, 0.36f, 1.00f), AddLairLight);

        // Subtle warm outer-rim lava bounce lights
        AddLairLight(11.0f, 3.0f, 21.0f, new Color(1.00f, 0.42f, 0.14f), 14.0f, 0.58f);
        AddLairLight(57.0f, 3.0f, 21.0f, new Color(1.00f, 0.42f, 0.14f), 14.0f, 0.58f);

        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(lair: true);
        grid.BuildSlice(0, LairD, _lairRoot, new Vector3(LairCX, 0.0f, LairCZ), mats);

        foreach (var h in halos)
            AttachFlameHalo(_lairRoot, h.Pos, h.Col, h.Size, h.Inten, h.Phase);

        // Soft golden floor-level spotlight pooling beneath Kaeman's Throne (matches kaeman1.png!)
        _throneAuraMat = MakeAddMat(new Color(1.00f, 0.88f, 0.54f), 0.22f, falloff: 2.4f, billboard: true);
        _lairRoot.AddChild(new MeshInstance3D
        {
            Name = "ThroneAura",
            Mesh = new QuadMesh { Size = new Vector2(18.0f, 9.0f) },
            MaterialOverride = _throneAuraMat,
            Position = new Vector3(0.5f, 3.2f, 13.0f - LairCZ),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        SpawnMotes(_lairRoot, 26, 7075, 24.0f, 3.2f, 20.0f, -24.0f, 48.0f, 0.0f, false,
                   new Color(0.84f, 0.62f, 0.92f), 0.24f);
    }

    private static void InlayDarkPentagram(VoxelGrid grid, int cx, int cz, float radius)
    {
        // Crisp 1.5-block-thick outer circle inlaid purely in dark maroon-black NetherBrick
        for (int a = 0; a < 360; a++)
        {
            float rad = a * (MathF.PI / 180.0f);
            for (float dr = -0.65f; dr <= 0.65f; dr += 0.4f)
            {
                int px = (int)MathF.Round(cx + MathF.Cos(rad) * (radius + dr));
                int pz = (int)MathF.Round(cz + MathF.Sin(rad) * (radius + dr));
                grid.Set(px, 1, pz, VoxelKind.NetherBrick);
            }
        }

        // Five straight star chords pointing north toward Kaeman's Throne (-Z)
        var verts = new Vector2[5];
        for (int i = 0; i < 5; i++)
        {
            float ang = -MathF.PI * 0.5f + i * (MathF.Tau / 5.0f);
            verts[i] = new Vector2(cx + MathF.Cos(ang) * (radius - 0.4f), cz + MathF.Sin(ang) * (radius - 0.4f));
        }

        for (int i = 0; i < 5; i++)
        {
            Vector2 a = verts[i];
            Vector2 b = verts[(i + 2) % 5];
            Vector2 dir = (b - a).Normalized();
            Vector2 perp = new(-dir.Y, dir.X);
            int steps = (int)MathF.Ceiling(a.DistanceTo(b) * 2.5f);
            for (int s = 0; s <= steps; s++)
            {
                Vector2 p = a.Lerp(b, s / (float)steps);
                for (float o = -0.4f; o <= 0.4f; o += 0.4f)
                {
                    int px = (int)MathF.Round(p.X + perp.X * o);
                    int pz = (int)MathF.Round(p.Y + perp.Y * o);
                    grid.Set(px, 1, pz, VoxelKind.NetherBrick);
                }
            }
        }
    }

    private static void BuildKaemanThrone(
        VoxelGrid grid, int cx, int cz, Action<float, float, float, Color, float, float, float> addLight)
    {
        // Golden-lit pale EndStone/Sand dais (x=cx-5..cx+5, z=cz-2..cz+4, y=1..2)
        for (int dx = -5; dx <= 5; dx++)
        {
            for (int dz = -2; dz <= 4; dz++)
            {
                if (Math.Abs(dx) == 5 && Math.Abs(dz) == 4)
                    continue;
                bool recessedGlow = (dx is -3 or 0 or 3) && (dz is -1 or 2);
                grid.Set(cx + dx, 1, cz + dz, VoxelKind.EndStone);
                grid.Set(cx + dx, 2, cz + dz, recessedGlow ? VoxelKind.Glowstone : (Math.Abs(dx) <= 2 ? VoxelKind.Sand : VoxelKind.PaleStone));
            }
        }

        // Twin SLIM weathered dark-stone obelisk pillars (x=cx-6 & cx+5, z=cz+2..cz+3)
        foreach (int ox in new[] { -6, 5 })
        {
            for (int y = 2; y <= 17; y++)
            {
                for (int px = 0; px <= 1; px++)
                {
                    bool cross = y is 3 or 4 or 5 && px == 0;
                    grid.Set(cx + ox + px, y, cz + 2, cross ? VoxelKind.BlackWool : (y <= 5 ? VoxelKind.StoneBrick : VoxelKind.GrayWall));
                }
            }
        }

        // Delicate dark-stone Gothic spindle gate screen behind throne (z=cz-4, y=3..15)
        for (int dx = -5; dx <= 5; dx++)
        {
            int archTop = 15 - Math.Abs(dx) / 2;
            grid.Set(cx + dx, archTop, cz - 4, VoxelKind.StoneBrick);
            grid.Set(cx + dx, 3, cz - 4, VoxelKind.StoneBrick);
            grid.Set(cx + dx, 4, cz - 4, VoxelKind.StoneBrick);
            for (int y = 5; y < archTop; y++)
            {
                if (Math.Abs(dx) % 2 == 0)
                    grid.Set(cx + dx, y, cz - 4, VoxelKind.CobbleWall);
                else
                    grid.Set(cx + dx, y, cz - 4, VoxelKind.IronBarsX);
            }
        }

        // Pale quartz front step + dark menacing 5-horned crimson NetherBrick/RedTerracotta throne
        for (int dx = -2; dx <= 2; dx++)
            for (int dz = -1; dz <= 1; dz++)
                grid.Set(cx + dx, 3, cz + dz, VoxelKind.ChiseledQuartz);

        for (int dx = -2; dx <= 2; dx++)
        {
            grid.Set(cx + dx, 4, cz - 1, VoxelKind.NetherBrick);
            grid.Set(cx + dx, 5, cz - 1, Math.Abs(dx) <= 1 ? VoxelKind.RedTerracotta : VoxelKind.NetherBrick);
            grid.Set(cx + dx, 6, cz - 1, VoxelKind.NetherBrick);
        }
        for (int dx = -1; dx <= 1; dx++)
            grid.Set(cx + dx, 4, cz, VoxelKind.RedTerracotta);
        grid.Set(cx - 2, 4, cz, VoxelKind.NetherBrick);
        grid.Set(cx + 2, 4, cz, VoxelKind.NetherBrick);

        // 5-horned spiked dark crimson crown crest (no bright neon wool tips)
        (int ox, int h)[] horns = [(-2, 8), (-1, 7), (0, 9), (1, 7), (2, 8)];
        foreach ((int ox, int h) in horns)
            for (int y = 6; y <= h; y++)
                grid.Set(cx + ox, y, cz - 1, y == h ? VoxelKind.RedTerracotta : VoxelKind.NetherBrick);

        // Strong localized warm golden-cream spotlight pooling across Kaeman's Throne dais
        addLight(cx + 0.5f, 4.2f, cz + 2.5f, new Color(1.00f, 0.90f, 0.58f), 16.0f, 2.15f, 0f);
        addLight(cx + 0.5f, 8.5f, cz - 0.5f, new Color(0.82f, 0.66f, 0.48f), 14.0f, 0.72f, 0f);
    }

    private static void PlaceSweepingDragonStatue(
        VoxelGrid grid, int anchorX, int anchorZ, VoxelKind emblemKind, Color glowColor,
        Action<float, float, float, Color, float, float, float> addLight)
    {
        Vector2 toCenter = new Vector2(LairCX - anchorX, LairCZ - anchorZ).Normalized();
        Vector2 side = new(-toCenter.Y, toCenter.X);

        void SetBlock(float fwd, float lat, int y, VoxelKind kind)
        {
            int wx = (int)MathF.Round(anchorX + toCenter.X * fwd + side.X * lat);
            int wz = (int)MathF.Round(anchorZ + toCenter.Y * fwd + side.Y * lat);
            grid.Set(wx, y, wz, kind);
        }

        // Ground Relic Altar on the pale sandstone rim right in front of the statue
        for (float f = 1.5f; f <= 6.0f; f += 1.0f)
            for (float l = -2.2f; l <= 2.2f; l += 1.0f)
                SetBlock(f, l, 1, MathF.Abs(l) <= 1.2f && f is >= 2.2f and <= 4.8f ? VoxelKind.NetherBrick : VoxelKind.EndStone);

        for (float l = -1.0f; l <= 1.0f; l += 1.0f)
            SetBlock(3.8f, l, 2, VoxelKind.EndPortalFrame);

        // Twin curved 4-block-tall NetherBrick ritual claws flanking the altar
        foreach (float ls in new[] { -2.6f, 2.6f })
        {
            SetBlock(2.8f, ls, 2, VoxelKind.NetherBrick);
            SetBlock(2.6f, ls, 3, VoxelKind.NetherBrick);
            SetBlock(2.2f, ls, 4, VoxelKind.NetherBrick);
            SetBlock(1.6f, ls, 5, VoxelKind.RedTerracotta);
        }

        // Massive 16-block-long sweeping cobblestone & pale-stone organic dragon spine
        // arcing diagonally inward & forward from the upper cavern wall (y=4..23)!
        for (int i = 0; i <= 18; i++)
        {
            float t = i / 18.0f;
            float fwd;
            float cy;
            float rad;
            if (t < 0.45f)
            {
                // Thick muscular root sweeping down-inward from cavern wall shoulder (fwd=-4 -> +3.5)
                float u = t / 0.45f;
                fwd = Mathf.Lerp(-4.0f, 3.5f, u);
                cy = Mathf.Lerp(21.0f, 11.5f, u) - MathF.Sin(u * MathF.PI) * 1.6f;
                rad = Mathf.Lerp(2.8f, 2.2f, u);
            }
            else
            {
                // Sweeping arched neck rising forward to horizontal dragon head (fwd=3.5 -> +12.0)
                float u = (t - 0.45f) / 0.55f;
                fwd = Mathf.Lerp(3.5f, 12.0f, u);
                cy = Mathf.Lerp(11.5f, 14.5f, u) + MathF.Sin(u * MathF.PI) * 1.8f;
                rad = Mathf.Lerp(2.2f, 1.3f, u);
            }

            int ir = (int)MathF.Ceiling(rad);
            for (int dy = -ir; dy <= ir; dy++)
            {
                for (int dl = -ir; dl <= ir; dl++)
                {
                    float ed = (dy * dy + dl * dl) / (rad * rad);
                    if (ed > 1.05f)
                        continue;
                    VoxelKind sk = (i + dy + dl) % 3 == 0 ? VoxelKind.Cobblestone
                        : (dy >= 0 ? VoxelKind.PaleStone : VoxelKind.SmoothStone);
                    SetBlock(fwd, dl, (int)MathF.Round(cy + dy), sk);
                }
            }
        }

        // Sweeping wing/shoulder rock ridges anchoring seamlessly into cavern wall
        for (int w = 0; w <= 5; w++)
        {
            float wf = -3.5f + w * 0.9f;
            int wy = 19 - w * 2;
            foreach (float ls in new[] { -3.0f, 3.0f })
            {
                SetBlock(wf, ls, wy, VoxelKind.Cobblestone);
                SetBlock(wf, ls * 1.15f, wy + 1, VoxelKind.PaleStone);
            }
        }

        // Sculpted lower base pedestal connecting statue cleanly onto the pale rim
        for (int y = 2; y <= 9; y++)
            for (float f = -1.5f; f <= 2.2f; f += 1.0f)
                for (float l = -1.6f; l <= 1.6f; l += 1.0f)
                    if (MathF.Abs(l) < 1.5f || y <= 6)
                        SetBlock(f, l, y, (y + (int)f) % 2 == 0 ? VoxelKind.Cobblestone : VoxelKind.PaleStone);

        // Compact subtle 3x3 T-shaped colored chest emblem scaled to the giant statue (kaeman1.png!)
        SetBlock(2.6f, 0.0f, 6, emblemKind);
        SetBlock(2.6f, 0.0f, 7, emblemKind);
        SetBlock(2.6f, -1.0f, 8, emblemKind);
        SetBlock(2.6f, 0.0f, 8, emblemKind);
        SetBlock(2.6f, 1.0f, 8, emblemKind);

        // Sculpted tapering dragon snout, open lower jaw & hollow mouth cavity
        for (float f = 10.0f; f <= 14.5f; f += 1.0f)
        {
            float taper = (f - 10.0f) / 4.5f;
            SetBlock(f, 0.0f, 15, VoxelKind.PaleStone);
            if (taper < 0.7f)
            {
                SetBlock(f, -1.0f, 15, VoxelKind.Cobblestone);
                SetBlock(f, 1.0f, 15, VoxelKind.Cobblestone);
            }
            if (f <= 13.0f)
                SetBlock(f, 0.0f, 12, VoxelKind.SmoothStone); // lower jaw
        }
        SetBlock(14.5f, 0.0f, 14, VoxelKind.PaleStone);

        // Subtle recessed 1x1 glowing Lava eyes + dark nostrils (no thick glowing bar!)
        SetBlock(10.6f, -1.2f, 15, VoxelKind.Lava);
        SetBlock(10.6f, 1.2f, 15, VoxelKind.Lava);
        SetBlock(13.8f, -0.5f, 15, VoxelKind.Obsidian);
        SetBlock(13.8f, 0.5f, 15, VoxelKind.Obsidian);

        // Sweeping back-curved upper & lower dragon horns (5 blocks arching back from brow)
        foreach (float ls in new[] { -1.3f, 1.3f })
        {
            for (int h = 0; h < 5; h++)
            {
                SetBlock(9.4f - h * 1.1f, ls * (1.0f + h * 0.14f), 16 + h, h % 2 == 0 ? VoxelKind.PaleStone : VoxelKind.Cobblestone);
                if (h < 3)
                    SetBlock(9.0f - h * 1.0f, ls * 1.3f, 12 - h, VoxelKind.Cobblestone);
            }
        }

        // Localized warm altar pool illuminating the pale curb & underside of the dragon head
        float altX = anchorX + toCenter.X * 3.8f + 0.5f;
        float altZ = anchorZ + toCenter.Y * 3.8f + 0.5f;
        addLight(altX, 3.8f, altZ, new Color(0.95f, 0.86f, 0.72f), 14.0f, 1.05f, 0f);
        addLight(altX, 2.8f, altZ, glowColor, 8.0f, 0.45f, 1.8f);

        // Soft grazing rim lights sculpting the sweeping cobblestone dragon necks & horns against the black vault
        float neckX = anchorX + toCenter.X * 6.0f + 0.5f;
        float neckZ = anchorZ + toCenter.Y * 6.0f + 0.5f;
        addLight(neckX, 16.5f, neckZ, new Color(0.92f, 0.86f, 0.80f), 16.0f, 0.92f, 0f);

        // Tiny fiery orange eye glint light on each dragon head
        float eyeX = anchorX + toCenter.X * 10.6f + 0.5f;
        float eyeZ = anchorZ + toCenter.Y * 10.6f + 0.5f;
        addLight(eyeX, 15.2f, eyeZ, new Color(1.00f, 0.44f, 0.12f), 12.0f, 0.72f, 1.5f);
    }

    private void AttachFlameHalo(Node3D parent, Vector3 pos, Color color, float size, float intensity, float phase)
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
        _flameHalos.Add(new FlameHalo { Halo = halo, Material = mat, BaseIntensity = intensity, Phase = phase });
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

    private static float Smoothstep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp((x - edge0) / Math.Max(0.0001f, edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - 2.0f * t);
    }

    private static float Smootherstep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp((x - edge0) / Math.Max(0.0001f, edge1 - edge0), 0.0f, 1.0f);
        return t * t * t * (t * (t * 6.0f - 15.0f) + 10.0f);
    }
}
