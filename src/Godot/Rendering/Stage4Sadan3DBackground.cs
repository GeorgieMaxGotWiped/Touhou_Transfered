using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 第四面「地下墓穴深处 ~ Scarf (Floor II) → Sadan (Floor VI)」1:1 实机还原真体素 3D 背景：
///   • 道中 / 道中 Boss（Scarf）：严格依据 Hypixel SkyBlock F2 实机截图（step_44_shot_2 / shot_1）——
///     灰圆石与石砖大厅、地面散落不规则血色红毯斑块、两侧垫高一层云杉木翼台并铺设皇家蓝地毯条、
///     粗壮苔石砖柱与壁面铁盆火把、二层铁栏拱窗与橙火壁龛、垂绿藤蔓、深紫/洋红传送门祭坛拱廊；
///     Scarf 出场时切换至紫红死灵迷雾氛围。
///   • 关底 Boss（Sadan）：严格依据 Hypixel SkyBlock F6 实机截图（step_61_shot_2 / step_61 / step_66 / step_51）——
///     宽阔深色橡木地板、中央 5 格宽皇家红地毯大道、4 座对称 5×5 石半砖+萤石+地狱砖方阵地垫、
///     中央海晶灯+石半砖巨人深坑竖井（内衬雕纹石砖与铁栏）、两侧抬高粗泥玫瑰花圃与兵马俑列阵、
///     金合欢原木巨柱分隔的白→浅灰锯齿渐变高墙、远处带双侧烈火铁窗与暗红恶魔角纹章的 Sadan 阳台、
///     以及高悬于暗地狱砖拱顶下的浅灰石砖铁栏巨人囚笼！
/// </summary>
public partial class Stage4Sadan3DBackground : Node2D
{
    private const string SadanTexDir = "backgrounds/stage4/sadan3d/";
    private const string Stage1TexDir = "backgrounds/stage1/burrow3d/";
    private const string Stage2TexDir = "backgrounds/stage2/end3d/";
    private const string Stage3TexDir = "backgrounds/stage3/catacombs3d/";

    // Floor II Scarf's Crypt periodic voxel grid (6 chunks x 24 blocks = 144)
    private const int CatW = 32;
    private const int CatH = 22;
    private const int CatD = 144;
    private const int ChunkCount = 6;
    private const int ChunkLen = CatD / ChunkCount; // 24
    private const float CatHalfW = CatW * 0.5f;     // 16
    private const float CatBackZ = -114.0f;
    private const float CatFrontZ = CatBackZ + CatD; // +30
    private const float BaseScrollSpeed = 7.6f;

    // Floor VI Sadan's Boss Room (exact in-game proportions)
    private const int HallW = 64;
    private const int HallH = 34;
    private const int HallD = 72;
    private const int HallCX = 32;
    private const int HallCZ = 36;
    private const float HallDockZ = -68.0f;

    // Two-tone height/distance fog palettes
    private static readonly Color FogCryptLow = new(0.051f, 0.071f, 0.094f, 1.0f);     // #0d1218
    private static readonly Color FogCryptHigh = new(0.098f, 0.133f, 0.173f, 1.0f);    // #19222c
    private static readonly Color FogScarfLow = new(0.086f, 0.031f, 0.133f, 1.0f);     // #160822
    private static readonly Color FogScarfHigh = new(0.173f, 0.063f, 0.251f, 1.0f);    // #2c1040
    private static readonly Color FogSadanLow = new(0.078f, 0.067f, 0.078f, 1.0f);     // #141114
    private static readonly Color FogSadanHigh = new(0.133f, 0.110f, 0.125f, 1.0f);    // #221c20
    private static readonly Vector2 DefaultFogCrypt = new(28.0f, 88.0f);
    private static readonly Vector2 DefaultFogSadan = new(38.0f, 108.0f);

    private SubViewport? _viewport;
    private TextureRect? _display;
    private ColorRect? _transitionVeil;
    private ShaderMaterial? _transitionVeilMat;
    private Godot.Environment? _environment;
    private Camera3D? _camera;
    private Node3D? _cryptRoot;
    private Node3D? _hallRoot;
    private ShaderMaterial? _mistMatFar;
    private ShaderMaterial? _mistMatNear;

    private readonly List<Node3D> _cryptChunks = new();
    private readonly List<FlameHalo> _flameHalos = new();
    private readonly List<DustMote> _dustMotes = new();
    private readonly List<ShaderMaterial> _fogMaterials = new();
    private readonly List<ShaderMaterial> _addMaterials = new();

    private Shader? _opaqueShader;
    private Shader? _alphaShader;
    private Shader? _addShader;

    // Reused Stage 1/2/3 textures
    private Texture2D _texCobble = null!;
    private Texture2D _texCoarseDirt = null!;
    private Texture2D _texBrownClay = null!;
    private Texture2D _texWoodPlank = null!;
    private Texture2D _texMist = null!;
    private Texture2D _texStoneBrick = null!;
    private Texture2D _texSmoothStone = null!;
    private Texture2D _texFire = null!;
    private Texture2D _texPurpleWool = null!;
    private Texture2D _texPurpleGlass = null!;
    private Texture2D _texMossyBrick = null!;
    private Texture2D _texChiseledBrick = null!;
    private Texture2D _texRedWool = null!;
    private Texture2D _texWhiteWool = null!;
    private Texture2D _texBlackWool = null!;
    private Texture2D _texDarkOak = null!;
    private Texture2D _texNetherBrick = null!;
    private Texture2D _texRedClay = null!;
    private Texture2D _texIronBars = null!;
    private Texture2D _texVines = null!;
    private Texture2D _texMossyLeaves = null!;

    // Stage 4 textures
    private Texture2D _texTerracottaClay = null!;
    private Texture2D _texAcaciaLog = null!;
    private Texture2D _texGrayWall = null!;
    private Texture2D _texGlowstone = null!;
    private Texture2D _texSeaLantern = null!;
    private Texture2D _texBlueWool = null!;
    private Texture2D _texRedRose = null!;

    private double _elapsed;
    private double _scrollZ;
    private double _speedMultiplier = 1.0;
    private double _rampFrom = 1.0;
    private double _rampTarget = 1.0;
    private double _rampT;
    private double _rampDur;

    private bool _midBossMood;
    private float _midBossBlend;

    private bool _inSadanHall;
    private bool _transitioning;
    private float _transitionT;
    private float _transitionDuration = 4.5f;
    private Vector3 _transStartPos;
    private Vector3 _transStartTarget;
    private Vector2 _transStartFogRange = DefaultFogCrypt;
    private Color _transStartFogLow = FogCryptLow;
    private Color _transStartFogHigh = FogCryptHigh;
    private Vector2 _currentFog = DefaultFogCrypt;
    private Color _currentFogLow = FogCryptLow;
    private Color _currentFogHigh = FogCryptHigh;

    public bool InSadanHall => _inSadanHall;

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
            Name = "Stage4SadanViewport",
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
            BackgroundColor = FogCryptLow,
        };
        _viewport.AddChild(new WorldEnvironment { Environment = _environment });

        _camera = new Camera3D
        {
            Name = "StageCamera",
            Fov = 36.0f,
            Near = 0.5f,
            Far = 240.0f,
            KeepAspect = Camera3D.KeepAspectEnum.Height,
            Current = true,
        };
        _viewport.AddChild(_camera);

        _mistMatFar = MakeMistMat(new Color(0.20f, 0.26f, 0.34f), 0.10f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "CryptMistFar",
            Mesh = new QuadMesh { Size = new Vector2(62.0f, 18.0f) },
            MaterialOverride = _mistMatFar,
            Position = new Vector3(0.0f, 1.4f, -42.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _mistMatNear = MakeMistMat(new Color(0.26f, 0.30f, 0.40f), 0.05f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "CryptMistNear",
            Mesh = new QuadMesh { Size = new Vector2(38.0f, 9.0f) },
            MaterialOverride = _mistMatNear,
            Position = new Vector3(0.0f, -2.0f, -22.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _cryptRoot = new Node3D { Name = "ScarfFloor2Crypt" };
        _viewport.AddChild(_cryptRoot);
        BuildScarfCryptVoxelWorld();

        _hallRoot = new Node3D { Name = "SadanFloor6Hall", Visible = false };
        _viewport.AddChild(_hallRoot);
        BuildSadanHallVoxelWorld();

        _display = new TextureRect
        {
            Name = "Stage4SadanDisplay",
            Texture = _viewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = new Vector2(width, height),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_display);

        _transitionVeilMat = VoxelGrid.CreateTransitionMistMaterial(new Color(0.34f, 0.16f, 0.38f));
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

        ApplyFog(DefaultFogCrypt.X, DefaultFogCrypt.Y, FogCryptLow, FogCryptHigh);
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

        float moodTarget = _midBossMood && !_inSadanHall ? 1.0f : 0.0f;
        _midBossBlend = Mathf.MoveToward(_midBossBlend, moodTarget, (float)dt * 0.65f);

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
                if (_cryptRoot != null) _cryptRoot.Visible = true;
                if (_hallRoot != null) _hallRoot.Visible = false;
                _scrollZ = (_scrollZ + BaseScrollSpeed * Math.Max(1.2, _speedMultiplier) * dt) % CatD;
                for (int i = 0; i < _cryptChunks.Count; i++)
                {
                    float z = CatBackZ + i * ChunkLen + (float)_scrollZ;
                    while (z >= CatFrontZ)
                        z -= CatD;
                    _cryptChunks[i].Position = new Vector3(0.0f, 0.0f, z);
                }
            }
            else
            {
                if (_cryptRoot != null) _cryptRoot.Visible = false;
                if (_hallRoot != null)
                {
                    _hallRoot.Visible = true;
                    float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                    float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                    _hallRoot.Position = new Vector3(0.0f, 0.0f, Mathf.Lerp(-40.0f, 0.0f, arrive));
                }
            }

            float baseStart = Mathf.Lerp(_transStartFogRange.X, DefaultFogSadan.X, colorEase);
            float baseEnd = Mathf.Lerp(_transStartFogRange.Y, DefaultFogSadan.Y, colorEase);
            Color fogLow = _transStartFogLow.Lerp(FogSadanLow, colorEase);
            Color fogHigh = _transStartFogHigh.Lerp(FogSadanHigh, colorEase);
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
                _inSadanHall = true;
                if (_cryptRoot != null) _cryptRoot.Visible = false;
                if (_hallRoot != null)
                {
                    _hallRoot.Visible = true;
                    _hallRoot.Position = Vector3.Zero;
                }
                if (_transitionVeil != null) _transitionVeil.Visible = false;
                _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
                ApplyFog(DefaultFogSadan.X, DefaultFogSadan.Y, FogSadanLow, FogSadanHigh);
            }
        }
        else if (!_inSadanHall)
        {
            _scrollZ = (_scrollZ + BaseScrollSpeed * _speedMultiplier * dt) % CatD;
            for (int i = 0; i < _cryptChunks.Count; i++)
            {
                float z = CatBackZ + i * ChunkLen + (float)_scrollZ;
                while (z >= CatFrontZ)
                    z -= CatD;
                _cryptChunks[i].Position = new Vector3(0.0f, 0.0f, z);
            }

            ApplyFog(
                DefaultFogCrypt.X - _midBossBlend * 2.0f,
                DefaultFogCrypt.Y - _midBossBlend * 10.0f,
                FogCryptLow.Lerp(FogScarfLow, _midBossBlend),
                FogCryptHigh.Lerp(FogScarfHigh, _midBossBlend));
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

    public void SetMidBossMood(bool active) => _midBossMood = active;

    public void TransitionToSadanHall(float seconds)
    {
        if (_inSadanHall && !_transitioning)
            return;

        if (seconds <= 0.01f)
        {
            _inSadanHall = true;
            _transitioning = false;
            if (_cryptRoot != null) _cryptRoot.Visible = false;
            if (_hallRoot != null)
            {
                _hallRoot.Visible = true;
                _hallRoot.Position = Vector3.Zero;
            }
            if (_transitionVeil != null) _transitionVeil.Visible = false;
            _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
            ApplyFog(DefaultFogSadan.X, DefaultFogSadan.Y, FogSadanLow, FogSadanHigh);
            UpdateCameraAndEffects();
            return;
        }

        _transitioning = true;
        _transitionT = 0.0f;
        _transitionDuration = seconds;
        _transStartFogRange = _currentFog;
        _transStartFogLow = _currentFogLow;
        _transStartFogHigh = _currentFogHigh;

        if (_hallRoot != null)
            _hallRoot.Visible = false;

        GetCryptCameraPose((float)_elapsed, out _transStartPos, out _transStartTarget, out _);
    }

    public void DisposeViewport()
    {
        _viewport?.QueueFree();
        _viewport = null;
        _display = null;
        _transitionVeil = null;
        _transitionVeilMat = null;
        _camera = null;
        _cryptRoot = null;
        _hallRoot = null;
    }

    // =========================================================================
    // Camera Choreography (Touhou TH14-TH20 Cubic Hermite Spline)
    // =========================================================================

    private void GetCryptCameraPose(float t, out Vector3 pos, out Vector3 target, out float roll)
    {
        float dive = 1.0f - Smoothstep(0.0f, 3.2f, t);
        float sway = Mathf.Sin(t * 0.29f) * 1.15f;
        float bob = Mathf.Sin(t * 0.56f) * 0.22f;
        pos = new Vector3(sway, 7.2f + dive * 3.0f + bob, 14.2f - dive * 1.6f);
        target = new Vector3(sway * 0.32f, 4.2f - dive * 0.5f, -18.0f);
        roll = Mathf.Sin(t * 0.29f + 0.5f) * 0.012f;
    }

    private static void GetSadanCameraPose(float t, out Vector3 pos, out Vector3 target, out float roll)
    {
        // Classic in-game F6 perspective (step_61_shot_2.png): looking down the Red Carpet across
        // Dark Oak plank floor, 5x5 Glowstone pads, Sea-Lantern Giant Pit, Rose Terraces &
        // Terracottas, Acacia Log / White-Gray jagged walls, Stone-Brick Giant Cages, straight onto
        // Sadan's Twin-Fire-Window Balcony & Crimson-Horned Nether Brick crest!
        float angle = Mathf.Sin(t * 0.20f) * 0.14f;
        float radius = 23.4f;
        float x = Mathf.Sin(angle) * radius;
        float z = Mathf.Cos(angle) * radius;
        float y = 11.4f + Mathf.Sin(t * 0.35f) * 0.45f;
        pos = new Vector3(x, y, z);
        target = new Vector3(0.0f, 8.6f, -16.0f);
        roll = Mathf.Sin(t * 0.20f) * 0.006f;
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
                GetCryptCameraPose(t, out pos, out target, out roll);
                float lift = Smootherstep(0.0f, swapU, u);
                pos += new Vector3(0.0f, lift * 1.4f, 0.0f);
                target += new Vector3(0.0f, lift * 0.8f, 0.0f);
                _camera.Fov = 36.0f;
            }
            else
            {
                float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                GetSadanCameraPose(t, out Vector3 endPos, out Vector3 endTarget, out float endRoll);
                Vector3 entryPos = endPos + new Vector3(0.0f, -1.8f, -5.0f);
                Vector3 entryTarget = endTarget + new Vector3(0.0f, 1.0f, 0.0f);
                pos = entryPos.Lerp(endPos, arrive);
                target = entryTarget.Lerp(endTarget, arrive);
                roll = Mathf.Lerp(0.0f, endRoll, arrive);
                _camera.Fov = Mathf.Lerp(42.0f, 48.0f, arrive);
            }
        }
        else if (_inSadanHall)
        {
            GetSadanCameraPose(t, out pos, out target, out roll);
            _camera.Fov = 48.0f;
        }
        else
        {
            GetCryptCameraPose(t, out pos, out target, out roll);
            _camera.Fov = 36.0f;
        }

        _camera.LookAtFromPosition(pos, target, Vector3.Up);
        _camera.RotateObjectLocal(Vector3.Back, roll);

        float mistTint = _inSadanHall ? 0.0f : _midBossBlend;
        Color farCol = _inSadanHall
            ? new Color(0.46f, 0.34f, 0.28f)
            : new Color(0.20f, 0.26f, 0.34f).Lerp(new Color(0.54f, 0.22f, 0.72f), mistTint);
        Color nearCol = _inSadanHall
            ? new Color(0.52f, 0.38f, 0.32f)
            : new Color(0.26f, 0.30f, 0.40f).Lerp(new Color(0.62f, 0.26f, 0.84f), mistTint);

        if (_mistMatFar != null)
        {
            _mistMatFar.SetShaderParameter("glow_color", farCol);
            _mistMatFar.SetShaderParameter("intensity", _inSadanHall ? 0.06f : 0.10f + mistTint * 0.10f);
            _mistMatFar.SetShaderParameter("uv_offset", new Vector2(t * 0.024f, t * 0.006f));
        }
        if (_mistMatNear != null)
        {
            _mistMatNear.SetShaderParameter("glow_color", nearCol);
            _mistMatNear.SetShaderParameter("intensity", _inSadanHall ? 0.03f : 0.05f + mistTint * 0.06f);
            _mistMatNear.SetShaderParameter("uv_offset", new Vector2(-t * 0.040f, t * 0.010f));
        }

        for (int i = 0; i < _flameHalos.Count; i++)
        {
            FlameHalo f = _flameHalos[i];
            float flick = 0.88f + 0.12f * Mathf.Sin(t * 7.9f + f.Phase) + 0.06f * Mathf.Sin(t * 16.5f + f.Phase * 2.0f);
            float boost = _inSadanHall ? 1.0f : (1.0f + _midBossBlend * 0.30f);
            f.Material.SetShaderParameter("intensity", f.BaseIntensity * flick * boost);
            float s = 0.94f + 0.08f * flick;
            f.Halo.Scale = new Vector3(s, s, s);
        }

        for (int i = 0; i < _dustMotes.Count; i++)
        {
            DustMote m = _dustMotes[i];
            float x = m.BasePos.X + Mathf.Sin(t * 0.80f + m.Phase) * m.SwayAmp;
            float y = m.BasePos.Y + Mathf.Cos(t * 0.58f + m.Phase * 1.2f) * 0.38f;
            float z = m.LoopZ
                ? Mathf.PosMod(m.BasePos.Z + t * m.Speed - m.MinZ, m.SpanZ) + m.MinZ
                : m.BasePos.Z + Mathf.Sin(t * 0.42f + m.Phase * 0.7f) * 0.55f;
            m.Mesh.Position = new Vector3(x, y, z);
        }
    }

    private void ApplyFog(float start, float end, Color low, Color high)
    {
        _currentFog = new Vector2(start, end);
        _currentFogLow = low;
        _currentFogHigh = high;
        if (_environment != null)
            _environment.BackgroundColor = new Color(low.R * 0.65f, low.G * 0.65f, low.B * 0.65f, 1.0f);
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

    private static Vector3 EvaluateHermite(Vector3 p0, Vector3 m0, Vector3 p1, Vector3 m1, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return (2f * t3 - 3f * t2 + 1f) * p0
             + (t3 - 2f * t2 + t) * m0
             + (-2f * t3 + 3f * t2) * p1
             + (t3 - t2) * m1;
    }

    // =========================================================================
    // Texture Loading & Material Table
    // =========================================================================

    private void LoadTextures()
    {
        _texCobble = LoadPlainTexture(Stage1TexDir + "cobblestone.png");
        _texCoarseDirt = LoadPlainTexture(Stage1TexDir + "coarse_dirt_floor.png");
        _texBrownClay = LoadPlainTexture(Stage1TexDir + "brown_terracotta.png");
        _texWoodPlank = LoadPlainTexture(Stage1TexDir + "wood_slab_trim.png");
        _texMist = LoadPlainTexture(Stage1TexDir + "cavern_mist.png");
        _texStoneBrick = LoadPlainTexture(Stage2TexDir + "stone_bricks.png");
        _texSmoothStone = LoadPlainTexture(Stage2TexDir + "smooth_stone.png");
        _texFire = LoadPlainTexture(Stage2TexDir + "fire_block.png");
        _texPurpleWool = LoadPlainTexture(Stage2TexDir + "purple_wool.png");
        _texPurpleGlass = LoadPlainTexture(Stage2TexDir + "purple_glass.png");
        _texMossyBrick = LoadPlainTexture(Stage3TexDir + "mossy_stone_bricks.png");
        _texChiseledBrick = LoadPlainTexture(Stage3TexDir + "chiseled_stone_bricks.png");
        _texRedWool = LoadPlainTexture(Stage3TexDir + "red_wool.png");
        _texWhiteWool = LoadPlainTexture(Stage3TexDir + "white_wool.png");
        _texBlackWool = LoadPlainTexture(Stage3TexDir + "black_wool.png");
        _texDarkOak = LoadPlainTexture(Stage3TexDir + "dark_oak_planks.png");
        _texNetherBrick = LoadPlainTexture(Stage3TexDir + "nether_bricks.png");
        _texRedClay = LoadPlainTexture(Stage3TexDir + "red_terracotta.png");
        _texIronBars = LoadPlainTexture(Stage3TexDir + "iron_bars.png");
        _texVines = LoadPlainTexture(Stage3TexDir + "mossy_vines.png");
        _texMossyLeaves = LoadPlainTexture(Stage3TexDir + "mossy_leaves.png");

        _texTerracottaClay = LoadPlainTexture(SadanTexDir + "terracotta_clay.png");
        _texAcaciaLog = LoadPlainTexture(SadanTexDir + "acacia_log.png");
        _texGrayWall = LoadPlainTexture(SadanTexDir + "gray_wall.png");
        _texGlowstone = LoadPlainTexture(SadanTexDir + "glowstone.png");
        _texSeaLantern = LoadPlainTexture(SadanTexDir + "sea_lantern.png");
        _texBlueWool = LoadPlainTexture(SadanTexDir + "blue_wool.png");
        _texRedRose = LoadPlainTexture(SadanTexDir + "red_rose.png");
    }

    private static Texture2D LoadPlainTexture(string relativePath)
    {
        Image? img = AssetLibrary.LoadImage(relativePath);
        if (img == null)
        {
            var fallback = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
            fallback.Fill(new Color(0.32f, 0.32f, 0.36f));
            return ImageTexture.CreateFromImage(fallback);
        }
        if (img.IsCompressed())
            img.Decompress();
        img.Convert(Image.Format.Rgba8);
        if (!img.HasMipmaps())
            img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private Dictionary<VoxelKind, Material> BuildMaterialTable(bool hall)
    {
        float f = hall ? 1.04f : 1.00f;
        Material matStoneBrick = MakeOpaqueMat(_texStoneBrick, Colors.White, 0.90f * f);
        Material matMossyBrick = MakeOpaqueMat(_texMossyBrick, Colors.White, 0.88f * f);
        Material matChiseled = MakeOpaqueMat(_texChiseledBrick, Colors.White, 0.92f * f);
        Material matSmooth = MakeOpaqueMat(_texSmoothStone, new Color(1.04f, 1.04f, 1.04f), 0.98f * f);
        Material matCobble = MakeOpaqueMat(_texCobble, Colors.White, 0.88f * f);
        Material matCoarseDirt = MakeOpaqueMat(_texCoarseDirt, Colors.White, 0.86f * f);
        Material matSpruce = MakeOpaqueMat(_texWoodPlank, new Color(0.92f, 0.82f, 0.72f), 0.92f);
        Material matDarkOak = MakeOpaqueMat(_texDarkOak, new Color(1.06f, 0.96f, 0.88f), 0.94f * f);
        Material matRedWool = MakeOpaqueMat(_texRedWool, Colors.White, 0.96f * f);
        Material matBlueWool = MakeOpaqueMat(_texBlueWool, Colors.White, 0.96f);
        Material matWhiteWool = MakeOpaqueMat(_texWhiteWool, new Color(0.96f, 0.96f, 0.98f), 0.94f);
        Material matGrayWall = MakeOpaqueMat(_texGrayWall, Colors.White, 0.94f);
        Material matBlackWool = MakeOpaqueMat(_texBlackWool, new Color(1.05f, 1.05f, 1.15f), 1.15f);
        Material matPurpleWool = MakeOpaqueMat(_texPurpleWool, new Color(1.08f, 0.82f, 1.15f), 0.96f);
        Material matMagentaGlass = MakeOpaqueMat(_texPurpleGlass, new Color(0.92f, 0.42f, 1.0f), 0.92f);
        Material matNetherBrick = MakeOpaqueMat(_texNetherBrick, new Color(1.06f, 0.92f, 0.96f), 0.96f * f);
        Material matRedClay = MakeOpaqueMat(_texRedClay, Colors.White, 0.92f * f);
        Material matBrownClay = MakeOpaqueMat(_texBrownClay, Colors.White, 0.90f * f);
        Material matTerracotta = MakeOpaqueMat(_texTerracottaClay, new Color(1.04f, 0.98f, 0.94f), 0.98f * f);
        Material matAcaciaLog = MakeOpaqueMat(_texAcaciaLog, Colors.White, 0.94f);
        Material matGlowstone = MakeOpaqueMat(_texGlowstone, Colors.White, 1.14f);
        Material matSeaLantern = MakeOpaqueMat(_texSeaLantern, Colors.White, 1.12f);
        Material matMossyLeaves = MakeOpaqueMat(_texMossyLeaves, Colors.White, 0.88f);
        Material matTorch = MakeOpaqueMat(_texDarkOak, new Color(1.25f, 0.98f, 0.62f), 1.05f);

        Material matFire = MakeAlphaMat(_texFire, new Color(1.0f, 0.96f, 0.86f, 1.0f), 1.18f, 0.12f, 0.48f);
        Material matIronBars = MakeAlphaMat(_texIronBars, new Color(0.92f, 0.94f, 0.98f, 1.0f), 1.02f, 0.12f, 0.34f);
        Material matVines = MakeAlphaMat(_texVines, new Color(0.86f, 0.98f, 0.82f, 1.0f), 0.92f, 0.10f, 0.32f);
        Material matRose = MakeAlphaMat(_texRedRose, new Color(1.0f, 0.96f, 0.96f, 1.0f), 1.08f, 0.08f, 0.28f);

        return new Dictionary<VoxelKind, Material>
        {
            [VoxelKind.StoneBrick] = matStoneBrick,
            [VoxelKind.StoneBrickSlab] = matStoneBrick,
            [VoxelKind.StoneBrickStairN] = matStoneBrick,
            [VoxelKind.StoneBrickStairS] = matStoneBrick,
            [VoxelKind.StoneBrickStairE] = matStoneBrick,
            [VoxelKind.StoneBrickStairW] = matStoneBrick,
            [VoxelKind.MossyStoneBrick] = matMossyBrick,
            [VoxelKind.ChiseledStoneBrick] = matChiseled,
            [VoxelKind.SmoothStone] = matSmooth,
            [VoxelKind.SmoothStoneSlab] = matSmooth,
            [VoxelKind.Cobblestone] = matCobble,
            [VoxelKind.CobbleWall] = matCobble,
            [VoxelKind.CoarseDirt] = matCoarseDirt,
            [VoxelKind.SprucePlank] = matSpruce,
            [VoxelKind.DarkOakPlank] = matDarkOak,
            [VoxelKind.DarkOakPost] = matDarkOak,
            [VoxelKind.RedWool] = matRedWool,
            [VoxelKind.RedCarpet] = matRedWool,
            [VoxelKind.BlueWool] = matBlueWool,
            [VoxelKind.BlueCarpet] = matBlueWool,
            [VoxelKind.WhiteWool] = matWhiteWool,
            [VoxelKind.GrayWall] = matGrayWall,
            [VoxelKind.BlackWool] = matBlackWool,
            [VoxelKind.PurpleWool] = matPurpleWool,
            [VoxelKind.MagentaGlass] = matMagentaGlass,
            [VoxelKind.NetherBrick] = matNetherBrick,
            [VoxelKind.NetherBrickStairN] = matNetherBrick,
            [VoxelKind.NetherBrickStairS] = matNetherBrick,
            [VoxelKind.NetherBrickStairE] = matNetherBrick,
            [VoxelKind.NetherBrickStairW] = matNetherBrick,
            [VoxelKind.RedTerracotta] = matRedClay,
            [VoxelKind.BrownTerracotta] = matBrownClay,
            [VoxelKind.TerracottaClay] = matTerracotta,
            [VoxelKind.TerracottaHead] = matTerracotta,
            [VoxelKind.AcaciaLog] = matAcaciaLog,
            [VoxelKind.Glowstone] = matGlowstone,
            [VoxelKind.SeaLantern] = matSeaLantern,
            [VoxelKind.MossyLeaves] = matMossyLeaves,
            [VoxelKind.Torch] = matTorch,
            [VoxelKind.BrazierFire] = matFire,
            [VoxelKind.IronBarsX] = matIronBars,
            [VoxelKind.IronBarsZ] = matIronBars,
            [VoxelKind.VineCross] = matVines,
            [VoxelKind.RedRose] = matRose,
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
        mat.SetShaderParameter("fog_height_high", 26.0f);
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
        mat.SetShaderParameter("fog_height_high", 26.0f);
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
        mat.SetShaderParameter("fog_end", 125.0f);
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
    // Subtree A: Real Catacombs Floor II — Scarf's Boss Room & Crypts
    //            (Literal reconstruction of step_44_shot_2.png & shot_1.png)
    // =========================================================================

    private void BuildScarfCryptVoxelWorld()
    {
        if (_cryptRoot == null)
            return;

        var grid = new VoxelGrid(CatW, CatH, CatD, periodicZ: true)
        {
            AmbientWarm = new Color(0.86f, 0.84f, 0.82f),
            AmbientCool = new Color(0.62f, 0.64f, 0.70f),
        };
        var rng = new Random(202402);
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
                chunkHalos[c].Add((new Vector3(x + 0.5f - CatHalfW, y + 0.62f, lz), col, haloSize, intensity * 0.58f, (x + z) * 0.47f));
            }
        }

        // 1) Central cobble/stone floor with irregular Red Carpet blood splatters,
        //    raised Spruce/Oak wood side wings (x=5..8 & x=23..26) with Royal Blue Carpet strips,
        //    and high vaulted Stone Brick ceiling with hanging vines
        for (int z = 0; z < CatD; z++)
        {
            bool isRibZ = (z % 12) == 0;
            for (int x = 0; x < CatW; x++)
            {
                grid.Set(x, 0, z, VoxelKind.Cobblestone);
                float n = MathF.Sin(x * 0.55f + z * 0.25f) + MathF.Cos(x * 0.35f - z * 0.45f);
                VoxelKind floorKind = n > 0.35f ? VoxelKind.StoneBrick : (n < -0.55f ? VoxelKind.MossyStoneBrick : VoxelKind.Cobblestone);
                grid.Set(x, 1, z, floorKind);

                // Irregular flat blood-red carpet pools scattered on central stone floor (step_44_shot_2.png)
                if (x >= 11 && x <= 20)
                {
                    float pool = MathF.Sin((x - 15.5f) * 0.9f) * MathF.Cos(z * 0.34f);
                    if (pool > 0.66f)
                        grid.Set(x, 2, z, VoxelKind.RedCarpet);
                }

                // Raised wooden side wings (SprucePlank) + Royal Blue Carpet strip (step_44_shot_2.png signature!)
                if (x is >= 5 and <= 8 or >= 23 and <= 26)
                {
                    bool gap = (z % 12 == 5 || z % 12 == 6) && (x == 8 || x == 23);
                    if (!gap)
                    {
                        grid.Set(x, 2, z, VoxelKind.SprucePlank);
                        if (x == 7 || x == 24)
                            grid.Set(x, 3, z, VoxelKind.BlueCarpet);
                    }
                }

                // Stone/Mossy perimeter walls
                if (x <= 4 || x >= 27)
                {
                    for (int y = 2; y <= 18; y++)
                    {
                        bool mossy = ((x * 7 + y * 11 + z * 5) % 8 == 0);
                        grid.Set(x, y, z, mossy ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                    }
                }

                // Vaulted stone ceiling with diagonal rib arches (step_44_shot_1.png)
                int archRise = Math.Clamp((int)(MathF.Abs(x - 15.5f) * 0.34f), 0, 3);
                int ceilY = 19 - archRise;
                for (int y = ceilY; y < CatH; y++)
                    grid.Set(x, y, z, (x + y + z) % 9 == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                if (isRibZ && x >= 5 && x <= 26)
                    grid.Set(x, Math.Max(16, ceilY - 1), z, VoxelKind.StoneBrick);
            }
        }

        // 2) Thick mossy colonnade pillars + dark NetherBrick/Anvil fire sconces
        //    + upper second-story iron-barred fire clerestory + draped green vines!
        for (int bay = 0; bay < 12; bay++)
        {
            int pz = bay * 12;
            int winZ = pz + 6;
            for (int side = 0; side < 2; side++)
            {
                int px = side == 0 ? 7 : 23;
                int wallX = side == 0 ? 4 : 27;
                int barX = side == 0 ? 5 : 26;
                int faceX = side == 0 ? 9 : 22;

                // Thick 2x2 Mossy Stone Brick pillar with overhanging slab capital (step_44_shot_2.png)
                for (int dx = 0; dx <= 1; dx++)
                {
                    for (int dz = 0; dz <= 1; dz++)
                    {
                        for (int y = 3; y <= 15; y++)
                        {
                            bool mossy = (y + dx + dz + bay) % 4 == 0;
                            grid.Set(px + dx, y, pz + dz, mossy ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                        }
                        grid.Set(px + dx, 16, pz + dz, VoxelKind.StoneBrick);
                    }
                }
                // Dark bracketed fire sconce projecting from inner pillar face (step_44_shot_1.png)
                grid.Set(faceX, 6, pz, VoxelKind.NetherBrick);
                grid.Set(faceX, 7, pz, VoxelKind.BrazierFire);
                AddLocalLight(faceX, 7, pz, new Color(1.00f, 0.64f, 0.24f), 14.0f, 1.05f, haloSize: 2.8f);

                // Recessed arched side crypt doorway on lower wall (y=3..7)
                for (int dz = -1; dz <= 1; dz++)
                    for (int y = 3; y <= 7; y++)
                        grid.Set(wallX, y, winZ + dz, VoxelKind.Air);
                grid.Set(side == 0 ? 3 : 28, 3, winZ, VoxelKind.BlackWool);

                // Second-story Iron-Barred Fire Clerestory (y=11..15, step_44_shot_2.png upper right!)
                for (int dz = -2; dz <= 2; dz++)
                {
                    int wz = winZ + dz;
                    grid.Set(wallX, 11, wz, VoxelKind.NetherBrick);
                    grid.Set(wallX, 12, wz, VoxelKind.BrazierFire);
                    grid.Set(wallX, 13, wz, VoxelKind.BlackWool);
                    grid.Set(wallX, 14, wz, VoxelKind.BlackWool);
                    for (int y = 12; y <= 15; y++)
                        grid.Set(barX, y, wz, VoxelKind.IronBarsZ);
                }
                AddLocalLight(barX, 13, winZ, new Color(1.00f, 0.56f, 0.20f), 14.0f, 1.00f, haloSize: 2.9f);

                // Olive/dark-green spandrels + hanging green Vines (step_44_shot_2.png)
                grid.Set(side == 0 ? 6 : 25, 16, winZ - 1, VoxelKind.MossyLeaves);
                grid.Set(side == 0 ? 6 : 25, 15, winZ - 1, VoxelKind.VineCross);
                grid.Set(side == 0 ? 6 : 25, 14, winZ - 1, VoxelKind.VineCross);
                if (bay % 2 == 0)
                {
                    grid.Set(side == 0 ? 6 : 25, 16, winZ + 1, VoxelKind.VineCross);
                    grid.Set(side == 0 ? 6 : 25, 15, winZ + 1, VoxelKind.VineCross);
                }
                // Small red NetherBrick cross accent on upper wall (step_44_shot_2.png upper left)
                if (bay % 3 == 1)
                {
                    grid.Set(barX, 14, pz + 3, VoxelKind.NetherBrick);
                    grid.Set(barX, 13, pz + 3, VoxelKind.NetherBrick);
                    grid.Set(barX, 12, pz + 3, VoxelKind.NetherBrick);
                }
            }
        }

        // 3) Iconic Scarf Purple Portal Altar Archways (z=44, z=92, z=138, step_44_shot_2.png right-center!)
        int[] altarZs = [44, 92, 138];
        foreach (int az in altarZs)
        {
            for (int y = 2; y <= 14; y++)
            {
                for (int x = 5; x <= 10; x++)
                    grid.Set(x, y, az, x == 10 ? VoxelKind.MagentaGlass : (x == 9 ? VoxelKind.PurpleWool : ((y + x) % 4 == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick)));
                for (int x = 21; x <= 26; x++)
                    grid.Set(x, y, az, x == 21 ? VoxelKind.MagentaGlass : (x == 22 ? VoxelKind.PurpleWool : ((y + x) % 4 == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick)));
            }
            for (int x = 10; x <= 21; x++)
            {
                grid.Set(x, 12, az, VoxelKind.PurpleWool);
                grid.Set(x, 13, az, VoxelKind.SprucePlank);
                grid.Set(x, 14, az, VoxelKind.StoneBrick);
            }
            AddLocalLight(10, 6, az, new Color(0.84f, 0.36f, 0.96f), 14.0f, 1.00f, haloSize: 3.0f);
            AddLocalLight(21, 6, az, new Color(0.84f, 0.36f, 0.96f), 14.0f, 1.00f, haloSize: 3.0f);
        }

        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(hall: false);
        for (int c = 0; c < ChunkCount; c++)
        {
            var chunk = new Node3D
            {
                Name = $"ScarfChunk_{c}",
                Position = new Vector3(0.0f, 0.0f, CatBackZ + c * ChunkLen),
            };
            _cryptRoot.AddChild(chunk);
            grid.BuildSlice(c * ChunkLen, (c + 1) * ChunkLen, chunk, new Vector3(CatHalfW, 0.0f, 0.0f), mats);

            foreach (var h in chunkHalos[c])
                AttachFlameHalo(chunk, h.Pos, h.Col, h.Size, h.Inten, h.Phase);
            _cryptChunks.Add(chunk);
        }

        SpawnMotes(_cryptRoot, 32, 2029, 9.5f, 3.0f, 11.0f, -52.0f, 70.0f, 3.0f, true,
                   new Color(0.92f, 0.68f, 1.00f), 0.38f);
    }

    // =========================================================================
    // Subtree B: Real Catacombs Floor VI — Sadan's Boss Room
    //            (Literal 1:1 reconstruction of step_61_shot_2, step_61,
    //             step_66_shot_1, and step_51_shot_1!)
    // =========================================================================

    private void BuildSadanHallVoxelWorld()
    {
        if (_hallRoot == null)
            return;

        var grid = new VoxelGrid(HallW, HallH, HallD, periodicZ: false)
        {
            AmbientWarm = new Color(0.96f, 0.92f, 0.86f),
            AmbientCool = new Color(0.76f, 0.76f, 0.80f),
        };
        var halos = new List<(Vector3 Pos, Color Col, float Size, float Inten, float Phase)>();

        void AddHallLight(float wx, float wy, float wz, Color col, float radius, float intensity, float haloSize = 0f)
        {
            grid.Lights.Add(new VoxelPointLight(new Vector3(wx, wy, wz), col, radius, intensity));
            if (haloSize > 0f)
                halos.Add((new Vector3(wx - HallCX, wy, wz - HallCZ), col, haloSize, intensity * 0.62f, (wx + wz) * 0.37f));
        }

        // 1) Broad DARK OAK PLANK floor (x=11..53, z=10..64), central 5-wide RED CARPET,
        //    side raised Stone Brick rose terraces, vertical ACACIA LOG pillars &
        //    WHITE -> GRAY jagged ombre walls!
        for (int z = 8; z <= 65; z++)
        {
            for (int x = 10; x <= 54; x++)
            {
                float pdx = x - HallCX;
                float pdz = z - (HallCZ - 2);
                float pr = MathF.Sqrt(pdx * pdx + pdz * pdz);
                bool inPitHole = pr <= 3.6f;
                bool inPitInnerRim = !inPitHole && pr <= 4.7f;
                bool inPitOuterStep = !inPitHole && !inPitInnerRim && pr <= 5.6f;
                bool isFrontOpen = z >= 57 && Math.Abs(x - HallCX) <= 11;

                // Floor (top at y = 2.0) — Dark Oak Planks across the entire hall (step_61_shot_2.png!)
                if (inPitHole)
                {
                    grid.Set(x, 0, z, VoxelKind.BlackWool);
                    if (pr >= 2.6f)
                        grid.Set(x, 1, z, VoxelKind.SeaLantern);
                }
                else
                {
                    grid.Set(x, 0, z, VoxelKind.Cobblestone);
                    grid.Set(x, 1, z, inPitInnerRim ? VoxelKind.SeaLantern : VoxelKind.DarkOakPlank);
                    if (inPitInnerRim)
                        grid.Set(x, 2, z, VoxelKind.SmoothStoneSlab);
                    else if (inPitOuterStep)
                        grid.Set(x, 2, z, VoxelKind.StoneBrickSlab);
                }

                // Long central 5-block-wide RED CARPET (step_61_shot_2.png & step_61.png!)
                if (!inPitHole && !inPitInnerRim && !inPitOuterStep && z >= 12 && z <= 65 && Math.Abs(x - HallCX) <= 2)
                    grid.Set(x, 2, z, VoxelKind.RedCarpet);

                // Raised side terraces enclosing Coarse Dirt rose beds (step_66_shot_1.png!)
                if ((x is >= 11 and <= 18 or >= 46 and <= 53) && z >= 13 && z <= 58)
                {
                    bool outerCurb = x == 18 || x == 46 || z == 13 || z == 58;
                    bool inRoseBed = (x is >= 13 and <= 16 or >= 48 and <= 51) && z >= 16 && z <= 54 && (z % 10 != 0);
                    if (outerCurb)
                        grid.Set(x, 2, z, VoxelKind.StoneBrick);
                    else if (inRoseBed)
                    {
                        grid.Set(x, 2, z, VoxelKind.CoarseDirt);
                        if (((x * 3 + z * 7) % 4) == 0)
                            grid.Set(x, 3, z, VoxelKind.RedRose);
                    }
                    else
                    {
                        grid.Set(x, 2, z, VoxelKind.StoneBrick);
                    }
                }

                // ICONIC F6 High-Contrast Walls: StoneBrick wainscot -> jagged Gray -> crisp White upper wall!
                if (x <= 11 || x >= 53 || z <= 10)
                {
                    int jagged = Math.Abs((x * 7 + z * 13) % 5);
                    for (int y = 2; y <= 27; y++)
                    {
                        VoxelKind wk;
                        if (y <= 4)
                            wk = VoxelKind.StoneBrick;
                        else if (y <= 8 + (jagged % 4))
                            wk = VoxelKind.GrayWall;
                        else if (y <= 11 + (jagged % 3) && jagged >= 2)
                            wk = VoxelKind.GrayWall;
                        else
                            wk = VoxelKind.WhiteWool;
                        grid.Set(x, y, z, wk);
                    }
                }

                // Vaulted pale-gray ceiling (y=27..29) spanned by dark NetherBrick cross arches (step_61.png!)
                if (!isFrontOpen && z <= 59)
                {
                    bool nbArch = (z % 10 == 0) || Math.Abs(x - HallCX) >= 19;
                    grid.Set(x, 27, z, nbArch ? VoxelKind.NetherBrick : VoxelKind.GrayWall);
                    grid.Set(x, 28, z, VoxelKind.StoneBrick);
                }
            }
        }

        // 2) Four Symmetrical 5x5 Floor Pads: Smooth Stone corners + 4 Glowstone + 3x3 Nether Brick center
        //    (Exact match to step_66_shot_1.png & step_61_shot_2.png!)
        (int px, int pz)[] pads =
        [
            (HallCX - 9, HallCZ + 9), (HallCX + 9, HallCZ + 9),
            (HallCX - 9, HallCZ - 13), (HallCX + 9, HallCZ - 13),
        ];
        foreach ((int px, int pz) in pads)
        {
            PlaceF6FloorPad(grid, px, pz);
            AddHallLight(px + 0.5f, 3.0f, pz + 0.5f, new Color(1.00f, 0.84f, 0.44f), 12.0f, 0.85f);
        }

        // 3) Tall vertical GRAY ACACIA LOG Columns along walls on stepped StoneBrick bases (step_61_shot_2.png!)
        int[] colZs = [16, 24, 32, 40, 48, 56];
        foreach (int cz in colZs)
        {
            PlaceAcaciaColumn(grid, 11, 2, cz);
            PlaceAcaciaColumn(grid, 52, 2, cz);
        }
        // Dark bracketed wall fire sconces mounted on side columns (step_61.png upper right!)
        foreach (int sz in (int[])[24, 40])
        {
            grid.Set(13, 14, sz, VoxelKind.NetherBrick);
            grid.Set(13, 15, sz, VoxelKind.BrazierFire);
            grid.Set(50, 14, sz, VoxelKind.NetherBrick);
            grid.Set(50, 15, sz, VoxelKind.BrazierFire);
            AddHallLight(13.5f, 15.8f, sz + 0.5f, new Color(1.00f, 0.62f, 0.22f), 18.0f, 0.90f, haloSize: 3.0f);
            AddHallLight(50.5f, 15.8f, sz + 0.5f, new Color(1.00f, 0.62f, 0.22f), 18.0f, 0.90f, haloSize: 3.0f);
        }

        // 4) Dormant Terracotta Army Statues standing along left & right rose terraces!
        int[] terrZs = [18, 23, 28, 33, 38, 43, 48, 53];
        foreach (int tz in terrZs)
        {
            PlaceTerracottaWarrior(grid, 17, 3, tz);
            PlaceTerracottaWarrior(grid, 47, 3, tz);
        }

        // 5) Central Giant Pit interior aqua Sea-Lantern glow (step_51_shot_1.png!)
        AddHallLight(HallCX + 0.5f, 2.2f, HallCZ - 1.5f, new Color(0.56f, 0.96f, 0.92f), 16.0f, 1.05f, haloSize: 4.8f);

        // 6) SADAN'S ICONIC FAR-WALL FACADE (z=10..13, step_61_shot_2.png 1:1!)
        BuildSadanBalconyFacade(grid, HallCX, 11, AddHallLight);

        // 7) Hanging Light-Gray Stone-Brick & Iron-Bar Giant Cages + ceiling NetherBrick diamond crest (step_61.png!)
        PlaceStoneGiantCage(grid, HallCX - 11, 16, HallCZ - 10, VoxelKind.BlueWool, new Color(0.28f, 0.92f, 1.00f), AddHallLight);
        PlaceStoneGiantCage(grid, HallCX + 11, 16, HallCZ - 10, VoxelKind.RedWool, new Color(1.00f, 0.28f, 0.24f), AddHallLight);
        PlaceStoneGiantCage(grid, HallCX - 11, 16, HallCZ + 4, VoxelKind.PurpleWool, new Color(1.00f, 0.40f, 0.86f), AddHallLight);
        PlaceStoneGiantCage(grid, HallCX + 11, 16, HallCZ + 4, VoxelKind.TerracottaClay, new Color(1.00f, 0.78f, 0.36f), AddHallLight);

        // Hanging NetherBrick diamond crest directly beneath ceiling arch (step_61.png upper center!)
        for (int dy = 0; dy < 4; dy++)
        {
            int w = dy is 1 or 2 ? 2 : 0;
            for (int ox = -w; ox <= w; ox++)
                grid.Set(HallCX + ox, 25 - dy, HallCZ - 15, VoxelKind.NetherBrick);
        }

        // Broad neutral warm illumination so White/Gray walls, Dark Oak planks & Red Carpet read crisply
        AddHallLight(HallCX + 0.5f, 15.0f, HallCZ + 10.0f, new Color(1.00f, 0.96f, 0.92f), 42.0f, 0.70f);
        AddHallLight(HallCX + 0.5f, 16.0f, HallCZ - 14.0f, new Color(1.00f, 0.90f, 0.80f), 34.0f, 0.65f);

        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(hall: true);
        grid.BuildSlice(0, HallD, _hallRoot, new Vector3(HallCX, 0.0f, HallCZ), mats);

        foreach (var h in halos)
            AttachFlameHalo(_hallRoot, h.Pos, h.Col, h.Size, h.Inten, h.Phase);

        SpawnMotes(_hallRoot, 30, 6109, 18.0f, 3.8f, 19.0f, -20.0f, 38.0f, 0.0f, false,
                   new Color(1.00f, 0.82f, 0.52f), 0.34f);
    }

    // =========================================================================
    // Prop Helpers (Exact SkyBlock F6 Geometry)
    // =========================================================================

    private static void PlaceF6FloorPad(VoxelGrid grid, int cx, int cz)
    {
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                bool outer = Math.Abs(dx) == 2 || Math.Abs(dz) == 2;
                bool cardinalCenter = outer && (dx == 0 || dz == 0);
                if (cardinalCenter)
                    grid.Set(cx + dx, 1, cz + dz, VoxelKind.Glowstone);
                else if (outer)
                    grid.Set(cx + dx, 1, cz + dz, VoxelKind.SmoothStone);
                else
                    grid.Set(cx + dx, 1, cz + dz, VoxelKind.NetherBrick);
            }
        }
    }

    private static void PlaceAcaciaColumn(VoxelGrid grid, int x0, int baseY, int z0)
    {
        for (int dx = 0; dx <= 1; dx++)
        {
            for (int dz = 0; dz <= 1; dz++)
            {
                grid.Set(x0 + dx, baseY, z0 + dz, VoxelKind.StoneBrick);
                grid.Set(x0 + dx, baseY + 1, z0 + dz, VoxelKind.StoneBrick);
                grid.Set(x0 + dx, baseY + 2, z0 + dz, VoxelKind.StoneBrickSlab);
                for (int y = 3; y <= 25; y++)
                    grid.Set(x0 + dx, baseY + y, z0 + dz, VoxelKind.AcaciaLog);
            }
        }
    }

    private static void BuildSadanBalconyFacade(
        VoxelGrid grid, int cx, int z, Action<float, float, float, Color, float, float, float> addLight)
    {
        // Tall gothic NetherBrick tower backdrop (y=2..26, x=cx-8..cx+8)
        for (int y = 2; y <= 26; y++)
        {
            for (int ox = -8; ox <= 8; ox++)
            {
                bool lowerDoor = y <= 8 && ox >= -2 && ox <= 2;
                bool balconyAlcove = y >= 10 && y <= 15 && ox >= -2 && ox <= 2;
                bool fireWin = y >= 10 && y <= 15 && (ox is >= -6 and <= -4 or >= 4 and <= 6);
                bool pillarEdge = Math.Abs(ox) == 8;

                if (pillarEdge)
                    grid.Set(cx + ox, y, z, y <= 4 ? VoxelKind.StoneBrick : VoxelKind.AcaciaLog);
                else if (lowerDoor)
                    grid.Set(cx + ox, y, z - 1, VoxelKind.BlackWool);
                else if (balconyAlcove)
                    grid.Set(cx + ox, y, z - 1, VoxelKind.WhiteWool);
                else if (fireWin)
                {
                    grid.Set(cx + ox, y, z, VoxelKind.IronBarsX);
                    if (y <= 12)
                        grid.Set(cx + ox, y, z - 1, VoxelKind.BrazierFire);
                    else
                        grid.Set(cx + ox, y, z - 1, VoxelKind.BlackWool);
                }
                else
                    grid.Set(cx + ox, y, z, VoxelKind.NetherBrick);
            }
        }

        // Stone Brick parapet balcony ledge where Sadan stands (y=9..10)
        for (int ox = -3; ox <= 3; ox++)
        {
            grid.Set(cx + ox, 9, z + 1, VoxelKind.StoneBrick);
            grid.Set(cx + ox, 10, z + 1, VoxelKind.SmoothStoneSlab);
        }

        // Iconic Red Wool horned demon/crown emblem inlaid on upper NetherBrick facade (step_61_shot_2.png!)
        (int ox, int y)[] crest =
        [
            (-4, 24), (-4, 23), (-3, 22), (-3, 21), (-2, 20), (-1, 19),
            (4, 24), (4, 23), (3, 22), (3, 21), (2, 20), (1, 19),
            (-2, 22), (-1, 21), (0, 20), (1, 21), (2, 22),
            (-5, 19), (-4, 18), (5, 19), (4, 18), (0, 18), (0, 17),
            (-3, 17), (3, 17),
        ];
        foreach ((int ox, int y) in crest)
            grid.Set(cx + ox, y, z, VoxelKind.RedWool);

        // Twin fiery window lights & crimson doorway glow
        addLight(cx - 5.0f, 12.2f, z + 1.5f, new Color(1.00f, 0.56f, 0.16f), 20.0f, 1.35f, 4.4f);
        addLight(cx + 5.0f, 12.2f, z + 1.5f, new Color(1.00f, 0.56f, 0.16f), 20.0f, 1.35f, 4.4f);
        addLight(cx + 0.5f, 4.2f, z + 0.8f, new Color(0.95f, 0.22f, 0.16f), 12.0f, 0.90f, 3.0f);
    }

    private static void PlaceTerracottaWarrior(VoxelGrid grid, int x, int baseY, int z)
    {
        grid.Set(x, baseY, z, VoxelKind.SmoothStoneSlab);
        grid.Set(x, baseY + 1, z, VoxelKind.BrownTerracotta);
        grid.Set(x, baseY + 2, z, VoxelKind.RedTerracotta);
        grid.Set(x, baseY + 3, z, VoxelKind.TerracottaClay);
        grid.Set(x, baseY + 4, z, VoxelKind.TerracottaHead);
    }

    private static void PlaceStoneGiantCage(
        VoxelGrid grid, int cx, int baseY, int cz, VoxelKind coreKind, Color glowColor,
        Action<float, float, float, Color, float, float, float> addLight)
    {
        // Iron-bar suspension chain up to vaulted ceiling (y=26)
        for (int y = baseY + 5; y <= 26; y++)
            grid.Set(cx, y, cz, VoxelKind.IronBarsX);

        // Light-gray StoneBrick & StoneBrickSlab hanging cage (exact match to step_61.png top-left!)
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                bool edgeX = Math.Abs(dx) == 2;
                bool edgeZ = Math.Abs(dz) == 2;
                grid.Set(cx + dx, baseY, cz + dz, (edgeX || edgeZ) ? VoxelKind.StoneBrickSlab : VoxelKind.StoneBrick);
                grid.Set(cx + dx, baseY + 4, cz + dz, VoxelKind.StoneBrickSlab);

                if (edgeX || edgeZ)
                {
                    for (int y = 1; y <= 3; y++)
                    {
                        if (edgeX && edgeZ)
                            grid.Set(cx + dx, baseY + y, cz + dz, VoxelKind.StoneBrick);
                        else
                            grid.Set(cx + dx, baseY + y, cz + dz, edgeX ? VoxelKind.IronBarsZ : VoxelKind.IronBarsX);
                    }
                }
            }
        }
        grid.Set(cx, baseY + 1, cz, coreKind);
        grid.Set(cx, baseY + 2, cz, coreKind);
        addLight(cx + 0.5f, baseY + 2.2f, cz + 0.5f, glowColor, 16.0f, 0.72f, 3.4f);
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
                Speed = speed + (loopZ ? (float)(rng.NextDouble() * 2.2) : 0.0f),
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
