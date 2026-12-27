using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 第三面「地下墓穴 ~ The Catacombs Floor 1」真体素 Minecraft 风 + 东方新作级（TH14–TH20 .STD 管线）3D 背景：
///   • 道中 / 道中 Boss（The Watcher）：The Catacombs —— 32×20×144 循环无缝体素地下城走廊，
///     完整还原 Hypixel SkyBlock Wiki 的 Big Hallway、Spawn Room、Red Pillar Room、Wither Door 与
///     Floor 1 Blood Room（石砖/苔石砖墓壁、三层头骨壁龛、铁栏拱窗、蛛网、垂藤、粗泥+圆石地面、红毯、
///     垂挂破旧红旗、火笼吊灯、Wither/Blood 门廊与 Watcher 血色迷雾氛围）。
///   • 关底 Boss（Bonzo）：Bonzo's Boss Room（1:1 还原 Bonzo_Arena.png）—— 64×38×64 圆形马戏团墓穴竞技场，
///     斑驳沙石圆形地面、环形石砖矮墙与扶壁、7 根黑底红白竖条灰顶可破坏矮柱、红黑破旧条纹马戏团锥顶帐篷与
///     深色橡木尖顶、双座悬吊圆石笼火焰吊灯、以及前后双座地狱砖牛角拱门（后门配双侧火盆与骨角装饰）。
/// </summary>
public partial class Stage3Catacombs3DBackground : Node2D
{
    private const string CatTexDir = "backgrounds/stage3/catacombs3d/";
    private const string Stage1TexDir = "backgrounds/stage1/burrow3d/";
    private const string Stage2TexDir = "backgrounds/stage2/end3d/";

    // The Catacombs periodic voxel grid (6 chunks x 24 blocks = 144)
    private const int CatW = 32;
    private const int CatH = 22;
    private const int CatD = 144;
    private const int ChunkCount = 6;
    private const int ChunkLen = CatD / ChunkCount; // 24
    private const float CatHalfW = CatW * 0.5f;     // 16
    private const float CatBackZ = -114.0f;
    private const float CatFrontZ = CatBackZ + CatD; // +30
    private const float BaseScrollSpeed = 7.4f;

    // Bonzo's Boss Room circular circus tent arena (Bonzo_Arena.png)
    private const int BonzoW = 64;
    private const int BonzoH = 38;
    private const int BonzoD = 64;
    private const int BonzoCX = 32;
    private const int BonzoCZ = 32;
    private const float BonzoDockZ = -62.0f;

    // Two-tone height/distance fog palettes
    private static readonly Color FogCryptLow = new(0.055f, 0.075f, 0.106f, 1.0f);     // #0e131b
    private static readonly Color FogCryptHigh = new(0.098f, 0.133f, 0.180f, 1.0f);    // #19222e
    private static readonly Color FogWatcherLow = new(0.086f, 0.018f, 0.031f, 1.0f);   // #160408
    private static readonly Color FogWatcherHigh = new(0.145f, 0.028f, 0.050f, 1.0f);  // #25070d
    private static readonly Color FogBonzoLow = new(0.078f, 0.031f, 0.047f, 1.0f);     // #14080c
    private static readonly Color FogBonzoHigh = new(0.157f, 0.059f, 0.094f, 1.0f);    // #280f18
    private static readonly Vector2 DefaultFogCrypt = new(26.0f, 84.0f);
    private static readonly Vector2 DefaultFogBonzo = new(34.0f, 92.0f);

    private SubViewport? _viewport;
    private TextureRect? _display;
    private ColorRect? _transitionVeil;
    private ShaderMaterial? _transitionVeilMat;
    private Godot.Environment? _environment;
    private Camera3D? _camera;
    private Node3D? _catacombsRoot;
    private Node3D? _bonzoRoot;
    private ShaderMaterial? _mistMatFar;
    private ShaderMaterial? _mistMatNear;

    private readonly List<Node3D> _catChunks = new();
    private readonly List<FlameHalo> _flameHalos = new();
    private readonly List<DustMote> _dustMotes = new();
    private readonly List<ShaderMaterial> _fogMaterials = new();
    private readonly List<ShaderMaterial> _addMaterials = new();

    private Shader? _opaqueShader;
    private Shader? _alphaShader;
    private Shader? _addShader;

    // Reused Stage 1 & 2 textures
    private Texture2D _texCobble = null!;
    private Texture2D _texCoarseDirt = null!;
    private Texture2D _texCobweb = null!;
    private Texture2D _texMist = null!;
    private Texture2D _texSkull = null!;
    private Texture2D _texStoneBrick = null!;
    private Texture2D _texSmoothStone = null!;
    private Texture2D _texFire = null!;
    private Texture2D _texObsidian = null!;

    // Stage 3 textures
    private Texture2D _texMossyBrick = null!;
    private Texture2D _texChiseledBrick = null!;
    private Texture2D _texSand = null!;
    private Texture2D _texRedWool = null!;
    private Texture2D _texWhiteWool = null!;
    private Texture2D _texBlackWool = null!;
    private Texture2D _texDarkOak = null!;
    private Texture2D _texNetherBrick = null!;
    private Texture2D _texRedTerracotta = null!;
    private Texture2D _texIronBars = null!;
    private Texture2D _texVines = null!;
    private Texture2D _texMossyLeaves = null!;
    private Texture2D _texDarkPrismarine = null!;
    private Texture2D _texGreenWool = null!;

    private double _elapsed;
    private double _scrollZ;
    private double _speedMultiplier = 1.0;
    private double _rampFrom = 1.0;
    private double _rampTarget = 1.0;
    private double _rampT;
    private double _rampDur;

    private bool _midBossMood;
    private float _midBossBlend;

    private bool _inBonzoArena;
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

    public bool InBonzoArena => _inBonzoArena;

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
            Name = "Stage3CatacombsViewport",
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
            Far = 230.0f,
            KeepAspect = Camera3D.KeepAspectEnum.Height,
            Current = true,
        };
        _viewport.AddChild(_camera);

        // Layered drifting dungeon mist ribbons
        _mistMatFar = MakeMistMat(new Color(0.22f, 0.30f, 0.44f), 0.16f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "CryptMistFar",
            Mesh = new QuadMesh { Size = new Vector2(58.0f, 16.0f) },
            MaterialOverride = _mistMatFar,
            Position = new Vector3(0.0f, 1.4f, -38.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _mistMatNear = MakeMistMat(new Color(0.32f, 0.36f, 0.50f), 0.08f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "CryptMistNear",
            Mesh = new QuadMesh { Size = new Vector2(36.0f, 8.5f) },
            MaterialOverride = _mistMatNear,
            Position = new Vector3(0.0f, -2.0f, -20.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _catacombsRoot = new Node3D { Name = "TheCatacombs" };
        _viewport.AddChild(_catacombsRoot);
        BuildCatacombsVoxelWorld();

        _bonzoRoot = new Node3D { Name = "BonzoArena", Visible = false };
        _viewport.AddChild(_bonzoRoot);
        BuildBonzoArenaVoxelWorld();

        _display = new TextureRect
        {
            Name = "Stage3CatacombsDisplay",
            Texture = _viewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = new Vector2(width, height),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_display);

        _transitionVeilMat = VoxelGrid.CreateTransitionMistMaterial(new Color(0.36f, 0.18f, 0.24f));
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

        float moodTarget = _midBossMood && !_inBonzoArena ? 1.0f : 0.0f;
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
                if (_catacombsRoot != null) _catacombsRoot.Visible = true;
                if (_bonzoRoot != null) _bonzoRoot.Visible = false;
                _scrollZ = (_scrollZ + BaseScrollSpeed * Math.Max(1.2, _speedMultiplier) * dt) % CatD;
                for (int i = 0; i < _catChunks.Count; i++)
                {
                    float z = CatBackZ + i * ChunkLen + (float)_scrollZ;
                    while (z >= CatFrontZ)
                        z -= CatD;
                    _catChunks[i].Position = new Vector3(0.0f, 0.0f, z);
                }
            }
            else
            {
                if (_catacombsRoot != null) _catacombsRoot.Visible = false;
                if (_bonzoRoot != null)
                {
                    _bonzoRoot.Visible = true;
                    float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                    float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                    _bonzoRoot.Position = new Vector3(0.0f, 0.0f, Mathf.Lerp(-38.0f, 0.0f, arrive));
                }
            }

            float baseStart = Mathf.Lerp(_transStartFogRange.X, DefaultFogBonzo.X, colorEase);
            float baseEnd = Mathf.Lerp(_transStartFogRange.Y, DefaultFogBonzo.Y, colorEase);
            Color fogLow = _transStartFogLow.Lerp(FogBonzoLow, colorEase);
            Color fogHigh = _transStartFogHigh.Lerp(FogBonzoHigh, colorEase);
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
                _inBonzoArena = true;
                if (_catacombsRoot != null) _catacombsRoot.Visible = false;
                if (_bonzoRoot != null)
                {
                    _bonzoRoot.Visible = true;
                    _bonzoRoot.Position = Vector3.Zero;
                }
                if (_transitionVeil != null) _transitionVeil.Visible = false;
                _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
                ApplyFog(DefaultFogBonzo.X, DefaultFogBonzo.Y, FogBonzoLow, FogBonzoHigh);
            }
        }
        else if (!_inBonzoArena)
        {
            _scrollZ = (_scrollZ + BaseScrollSpeed * _speedMultiplier * dt) % CatD;
            for (int i = 0; i < _catChunks.Count; i++)
            {
                float z = CatBackZ + i * ChunkLen + (float)_scrollZ;
                while (z >= CatFrontZ)
                    z -= CatD;
                _catChunks[i].Position = new Vector3(0.0f, 0.0f, z);
            }

            ApplyFog(
                DefaultFogCrypt.X - _midBossBlend * 2.0f,
                DefaultFogCrypt.Y - _midBossBlend * 10.0f,
                FogCryptLow.Lerp(FogWatcherLow, _midBossBlend),
                FogCryptHigh.Lerp(FogWatcherHigh, _midBossBlend));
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

    public void TransitionToBonzoArena(float seconds)
    {
        if (_inBonzoArena && !_transitioning)
            return;

        if (seconds <= 0.01f)
        {
            _inBonzoArena = true;
            _transitioning = false;
            if (_catacombsRoot != null) _catacombsRoot.Visible = false;
            if (_bonzoRoot != null)
            {
                _bonzoRoot.Visible = true;
                _bonzoRoot.Position = Vector3.Zero;
            }
            if (_transitionVeil != null) _transitionVeil.Visible = false;
            _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
            ApplyFog(DefaultFogBonzo.X, DefaultFogBonzo.Y, FogBonzoLow, FogBonzoHigh);
            UpdateCameraAndEffects();
            return;
        }

        _transitioning = true;
        _transitionT = 0.0f;
        _transitionDuration = seconds;
        _transStartFogRange = _currentFog;
        _transStartFogLow = _currentFogLow;
        _transStartFogHigh = _currentFogHigh;

        if (_bonzoRoot != null)
            _bonzoRoot.Visible = false;

        GetCatacombsCameraPose((float)_elapsed, out _transStartPos, out _transStartTarget, out _);
    }

    public void DisposeViewport()
    {
        _viewport?.QueueFree();
        _viewport = null;
        _display = null;
        _transitionVeil = null;
        _transitionVeilMat = null;
        _camera = null;
        _catacombsRoot = null;
        _bonzoRoot = null;
    }

    // =========================================================================
    // Camera Choreography (Touhou TH14-TH20 Cubic Hermite Spline)
    // =========================================================================

    private void GetCatacombsCameraPose(float t, out Vector3 pos, out Vector3 target, out float roll)
    {
        float dive = 1.0f - Smoothstep(0.0f, 3.4f, t);
        float sway = Mathf.Sin(t * 0.31f) * 1.15f;
        float bob = Mathf.Sin(t * 0.58f) * 0.24f;
        pos = new Vector3(sway, 6.8f + dive * 3.4f + bob, 13.8f - dive * 1.8f);
        target = new Vector3(sway * 0.35f, 3.8f - dive * 0.6f, -18.0f);
        roll = Mathf.Sin(t * 0.31f + 0.5f) * 0.016f;
    }

    private static void GetBonzoCameraPose(float t, out Vector3 pos, out Vector3 target, out float roll)
    {
        // High panoramic framing with slightly wider arena FOV (46°) so the 6:7 portrait playfield
        // captures multiple red-and-white striped pillars, the speckled sand floor, twin hanging fire
        // chandeliers, the horned Nether Brick boss gate, AND the tattered red/black circus tent canopy!
        float angle = Mathf.Sin(t * 0.22f) * 0.20f;
        float radius = 19.6f;
        float x = Mathf.Sin(angle) * radius;
        float z = Mathf.Cos(angle) * radius;
        float y = 14.0f + Mathf.Sin(t * 0.37f) * 0.45f;
        pos = new Vector3(x, y, z);
        target = new Vector3(0.0f, 7.8f, -10.5f);
        roll = Mathf.Sin(t * 0.22f) * 0.008f;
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
                GetCatacombsCameraPose(t, out pos, out target, out roll);
                float lift = Smootherstep(0.0f, swapU, u);
                pos += new Vector3(0.0f, lift * 1.4f, 0.0f);
                target += new Vector3(0.0f, lift * 0.8f, 0.0f);
                _camera.Fov = 36.0f;
            }
            else
            {
                float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                GetBonzoCameraPose(t, out Vector3 endPos, out Vector3 endTarget, out float endRoll);
                Vector3 entryPos = endPos + new Vector3(0.0f, -1.8f, -5.0f);
                Vector3 entryTarget = endTarget + new Vector3(0.0f, 1.0f, 0.0f);
                pos = entryPos.Lerp(endPos, arrive);
                target = entryTarget.Lerp(endTarget, arrive);
                roll = Mathf.Lerp(0.0f, endRoll, arrive);
                _camera.Fov = Mathf.Lerp(42.0f, 48.0f, arrive);
            }
        }
        else if (_inBonzoArena)
        {
            GetBonzoCameraPose(t, out pos, out target, out roll);
            _camera.Fov = 48.0f;
        }
        else
        {
            GetCatacombsCameraPose(t, out pos, out target, out roll);
            _camera.Fov = 36.0f;
        }

        _camera.LookAtFromPosition(pos, target, Vector3.Up);
        _camera.RotateObjectLocal(Vector3.Back, roll);

        // Animate drifting mist ribbons & Watcher Blood-Room tint shift
        float mistTint = _inBonzoArena ? 0.0f : _midBossBlend;
        Color farCol = _inBonzoArena
            ? new Color(0.56f, 0.20f, 0.16f)
            : new Color(0.22f, 0.30f, 0.44f).Lerp(new Color(0.66f, 0.12f, 0.16f), mistTint);
        Color nearCol = _inBonzoArena
            ? new Color(0.68f, 0.26f, 0.18f)
            : new Color(0.32f, 0.36f, 0.50f).Lerp(new Color(0.76f, 0.16f, 0.18f), mistTint);

        if (_mistMatFar != null)
        {
            _mistMatFar.SetShaderParameter("glow_color", farCol);
            _mistMatFar.SetShaderParameter("intensity", _inBonzoArena ? 0.10f : 0.16f + mistTint * 0.10f);
            _mistMatFar.SetShaderParameter("uv_offset", new Vector2(t * 0.025f, t * 0.006f));
        }
        if (_mistMatNear != null)
        {
            _mistMatNear.SetShaderParameter("glow_color", nearCol);
            _mistMatNear.SetShaderParameter("intensity", _inBonzoArena ? 0.05f : 0.08f + mistTint * 0.07f);
            _mistMatNear.SetShaderParameter("uv_offset", new Vector2(-t * 0.042f, t * 0.011f));
        }

        for (int i = 0; i < _flameHalos.Count; i++)
        {
            FlameHalo f = _flameHalos[i];
            float flick = 0.88f + 0.12f * Mathf.Sin(t * 8.2f + f.Phase) + 0.06f * Mathf.Sin(t * 17.3f + f.Phase * 2.1f);
            float boost = _inBonzoArena ? 1.0f : (1.0f + _midBossBlend * 0.35f);
            f.Material.SetShaderParameter("intensity", f.BaseIntensity * flick * boost);
            float s = 0.94f + 0.08f * flick;
            f.Halo.Scale = new Vector3(s, s, s);
        }

        for (int i = 0; i < _dustMotes.Count; i++)
        {
            DustMote m = _dustMotes[i];
            float x = m.BasePos.X + Mathf.Sin(t * 0.85f + m.Phase) * m.SwayAmp;
            float y = m.BasePos.Y + Mathf.Cos(t * 0.62f + m.Phase * 1.3f) * 0.38f;
            float z = m.LoopZ
                ? Mathf.PosMod(m.BasePos.Z + t * m.Speed - m.MinZ, m.SpanZ) + m.MinZ
                : m.BasePos.Z + Mathf.Sin(t * 0.45f + m.Phase * 0.7f) * 0.55f;
            m.Mesh.Position = new Vector3(x, y, z);
        }
    }

    private void ApplyFog(float start, float end, Color low, Color high)
    {
        _currentFog = new Vector2(start, end);
        _currentFogLow = low;
        _currentFogHigh = high;
        if (_environment != null)
            _environment.BackgroundColor = new Color(low.R * 0.55f, low.G * 0.55f, low.B * 0.55f, 1.0f);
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
        // Reused Stage 1 & Stage 2 textures
        _texCobble = LoadPlainTexture(Stage1TexDir + "cobblestone.png");
        _texCoarseDirt = LoadPlainTexture(Stage1TexDir + "coarse_dirt_floor.png");
        _texCobweb = LoadPlainTexture(Stage1TexDir + "cobweb_block.png");
        _texMist = LoadPlainTexture(Stage1TexDir + "cavern_mist.png");
        _texSkull = LoadPlainTexture(CatTexDir + "skeleton_skull.png");
        _texStoneBrick = LoadPlainTexture(Stage2TexDir + "stone_bricks.png");
        _texSmoothStone = LoadPlainTexture(Stage2TexDir + "smooth_stone.png");
        _texFire = LoadPlainTexture(Stage2TexDir + "fire_block.png");
        _texObsidian = LoadPlainTexture(Stage2TexDir + "obsidian.png");

        // Stage 3 textures
        _texMossyBrick = LoadPlainTexture(CatTexDir + "mossy_stone_bricks.png");
        _texChiseledBrick = LoadPlainTexture(CatTexDir + "chiseled_stone_bricks.png");
        _texSand = LoadPlainTexture(CatTexDir + "sand_block.png");
        _texRedWool = LoadPlainTexture(CatTexDir + "red_wool.png");
        _texWhiteWool = LoadPlainTexture(CatTexDir + "white_wool.png");
        _texBlackWool = LoadPlainTexture(CatTexDir + "black_wool.png");
        _texDarkOak = LoadPlainTexture(CatTexDir + "dark_oak_planks.png");
        _texNetherBrick = LoadPlainTexture(CatTexDir + "nether_bricks.png");
        _texRedTerracotta = LoadPlainTexture(CatTexDir + "red_terracotta.png");
        _texIronBars = LoadPlainTexture(CatTexDir + "iron_bars.png");
        _texVines = LoadPlainTexture(CatTexDir + "mossy_vines.png");
        _texMossyLeaves = LoadPlainTexture(CatTexDir + "mossy_leaves.png");
        _texDarkPrismarine = LoadPlainTexture(CatTexDir + "dark_prismarine.png");
        _texGreenWool = LoadPlainTexture(CatTexDir + "green_wool.png");
    }

    private static Texture2D LoadPlainTexture(string relativePath)
    {
        Image? img = AssetLibrary.LoadImage(relativePath);
        if (img == null)
        {
            var fallback = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
            fallback.Fill(new Color(0.28f, 0.28f, 0.32f));
            return ImageTexture.CreateFromImage(fallback);
        }
        if (img.IsCompressed())
            img.Decompress();
        img.Convert(Image.Format.Rgba8);
        if (!img.HasMipmaps())
            img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private Dictionary<VoxelKind, Material> BuildMaterialTable(bool bonzo)
    {
        float f = bonzo ? 1.08f : 1.00f;
        Material matStoneBrick = MakeOpaqueMat(_texStoneBrick, Colors.White, 0.84f * f);
        Material matMossyBrick = MakeOpaqueMat(_texMossyBrick, Colors.White, 0.82f * f);
        Material matChiseled = MakeOpaqueMat(_texChiseledBrick, Colors.White, 0.88f * f);
        Material matSmooth = MakeOpaqueMat(_texSmoothStone, Colors.White, 0.80f * f);
        Material matCobble = MakeOpaqueMat(_texCobble, Colors.White, 0.78f * f);
        Material matCoarseDirt = MakeOpaqueMat(_texCoarseDirt, Colors.White, 0.78f * f);
        Material matObsidian = MakeOpaqueMat(_texObsidian, new Color(0.92f, 0.88f, 1.0f), 0.90f);
        Material matSand = MakeOpaqueMat(_texSand, new Color(1.00f, 0.97f, 0.90f), 0.92f * f);
        Material matRedWool = MakeOpaqueMat(_texRedWool, Colors.White, 0.90f * f);
        Material matWhiteWool = MakeOpaqueMat(_texWhiteWool, Colors.White, 0.92f * f);
        Material matBlackWool = MakeOpaqueMat(_texBlackWool, new Color(1.05f, 1.05f, 1.18f), 1.22f);
        Material matDarkOak = MakeOpaqueMat(_texDarkOak, Colors.White, 0.84f * f);
        Material matNetherBrick = MakeOpaqueMat(_texNetherBrick, Colors.White, 0.92f * f);
        Material matRedClay = MakeOpaqueMat(_texRedTerracotta, Colors.White, 0.86f * f);
        Material matMossyLeaves = MakeOpaqueMat(_texMossyLeaves, Colors.White, 0.88f);
        Material matDarkPrismarine = MakeOpaqueMat(_texDarkPrismarine, Colors.White, 0.88f);
        Material matGreenWool = MakeOpaqueMat(_texGreenWool, Colors.White, 0.90f);
        Material matSkull = MakeOpaqueMat(_texSkull, Colors.White, 1.02f);
        Material matTorch = MakeOpaqueMat(_texDarkOak, new Color(1.25f, 0.98f, 0.62f), 1.05f);

        Material matFire = MakeAlphaMat(_texFire, new Color(1.0f, 0.96f, 0.86f, 1.0f), 1.15f, 0.12f, 0.48f);
        Material matCobweb = MakeAlphaMat(_texCobweb, new Color(0.94f, 0.96f, 1.0f, 1.0f), 0.95f, 0.14f, 0.42f);
        Material matIronBars = MakeAlphaMat(_texIronBars, new Color(0.90f, 0.93f, 0.98f, 1.0f), 0.96f, 0.12f, 0.34f);
        Material matVines = MakeAlphaMat(_texVines, new Color(0.86f, 0.96f, 0.82f, 1.0f), 0.90f, 0.10f, 0.32f);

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
            [VoxelKind.Obsidian] = matObsidian,
            [VoxelKind.Sand] = matSand,
            [VoxelKind.RedWool] = matRedWool,
            [VoxelKind.RedCarpet] = matRedWool,
            [VoxelKind.WhiteWool] = matWhiteWool,
            [VoxelKind.BlackWool] = matBlackWool,
            [VoxelKind.DarkOakPlank] = matDarkOak,
            [VoxelKind.DarkOakPost] = matDarkOak,
            [VoxelKind.NetherBrick] = matNetherBrick,
            [VoxelKind.NetherBrickStairN] = matNetherBrick,
            [VoxelKind.NetherBrickStairS] = matNetherBrick,
            [VoxelKind.NetherBrickStairE] = matNetherBrick,
            [VoxelKind.NetherBrickStairW] = matNetherBrick,
            [VoxelKind.RedTerracotta] = matRedClay,
            [VoxelKind.MossyLeaves] = matMossyLeaves,
            [VoxelKind.DarkPrismarine] = matDarkPrismarine,
            [VoxelKind.GreenWool] = matGreenWool,
            [VoxelKind.CryptSkull] = matSkull,
            [VoxelKind.Torch] = matTorch,
            [VoxelKind.BrazierFire] = matFire,
            [VoxelKind.CrossCobweb] = matCobweb,
            [VoxelKind.IronBarsX] = matIronBars,
            [VoxelKind.IronBarsZ] = matIronBars,
            [VoxelKind.VineCross] = matVines,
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
        mat.SetShaderParameter("fog_height_high", 22.0f);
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
        mat.SetShaderParameter("fog_height_high", 22.0f);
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
        mat.SetShaderParameter("fog_end", 120.0f);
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
    // Subtree A: The Catacombs Authentic SkyBlock Multi-Level Voxel Dungeon
    //   (Big Hallway + Multi-Level Hallway + Spawn Room + Basement Crypts
    //    + Wither Door + Floor 1 Blood Room Threshold)
    // =========================================================================

    private void BuildCatacombsVoxelWorld()
    {
        if (_catacombsRoot == null)
            return;

        var grid = new VoxelGrid(CatW, CatH, CatD, periodicZ: true)
        {
            AmbientWarm = new Color(0.80f, 0.80f, 0.84f),
            AmbientCool = new Color(0.56f, 0.60f, 0.68f),
        };
        var rng = new Random(303101);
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
                chunkHalos[c].Add((new Vector3(x + 0.5f - CatHalfW, y + 0.62f, lz), col, haloSize, intensity * 0.60f, (x + z) * 0.53f));
            }
        }

        // 1) Multi-level base shell: sunken coarse-dirt/cobble pit, raised stone walkways,
        //    crumbling stone/mossy crypt walls, Dark Prismarine ceiling skylight trim
        for (int z = 0; z < CatD; z++)
        {
            bool isBloodZone = z >= 112; // Blood Room (Floor 1) Threshold (z=112..143)
            bool isRibZ = (z % 12) == 0;

            for (int x = 0; x < CatW; x++)
            {
                // Solid foundation & sunken pit floor (y = 0..1, top at y = 2.0)
                grid.Set(x, 0, z, VoxelKind.Cobblestone);

                float n = MathF.Sin(x * 0.62f + z * 0.27f) + MathF.Cos(x * 0.37f - z * 0.41f);
                float n2 = MathF.Sin(x * 1.13f - z * 0.71f);
                VoxelKind floorKind;
                if (isBloodZone)
                {
                    if (n > 0.68f && x >= 8 && x <= 23)
                        floorKind = rng.Next(4) == 0 ? VoxelKind.RedWool : VoxelKind.RedTerracotta;
                    else if (n < -0.60f)
                        floorKind = VoxelKind.MossyStoneBrick;
                    else
                        floorKind = rng.Next(3) == 0 ? VoxelKind.StoneBrick : VoxelKind.Cobblestone;
                }
                else
                {
                    if (n > 0.42f && x >= 9 && x <= 22)
                        floorKind = VoxelKind.CoarseDirt;
                    else if (n < -0.58f)
                        floorKind = VoxelKind.MossyStoneBrick;
                    else if (n2 > 0.55f)
                        floorKind = VoxelKind.StoneBrick;
                    else
                        floorKind = VoxelKind.Cobblestone;
                }
                grid.Set(x, 1, z, floorKind);

                // Raised stepped Stone Brick walkways along both flanks (x=5..9 and x=22..26)
                if (!isBloodZone && ((x >= 5 && x <= 8) || (x >= 23 && x <= 26)))
                {
                    bool mossy = ((x * 5 + z * 7) % 10 == 0);
                    grid.Set(x, 2, z, mossy ? VoxelKind.MossyStoneBrick : (rng.Next(4) == 0 ? VoxelKind.Cobblestone : VoxelKind.StoneBrick));
                }
                else if (!isBloodZone && (x == 9 || x == 22) && (z % 12 is >= 3 and <= 8))
                {
                    // Stepped curbs / broken stone slabs spilling into sunken coarse-dirt pit
                    grid.Set(x, 2, z, rng.Next(3) == 0 ? VoxelKind.StoneBrickSlab : (x == 9 ? VoxelKind.StoneBrickStairW : VoxelKind.StoneBrickStairE));
                }

                // Subtle organic floor cobble/dirt mounds inside the pit (Big_Hallway feel)
                if (!isBloodZone && x >= 11 && x <= 20 && (z % 18 == 7 || z % 18 == 8) && (x == 12 || x == 19))
                {
                    grid.Set(x, 2, z, rng.Next(2) == 0 ? VoxelKind.Cobblestone : VoxelKind.StoneBrickSlab);
                }

                // Side outer crypt walls (x=0..4, x=27..31) up to vaulted ceiling
                if (x <= 4 || x >= 27)
                {
                    for (int y = 2; y <= 18; y++)
                    {
                        bool mossy = ((x * 7 + y * 13 + z * 5) % 8 == 0) || (y <= 5 && rng.Next(5) == 0);
                        bool crackedCobble = (y >= 3 && y <= 10 && rng.Next(9) == 0);
                        grid.Set(x, y, z, crackedCobble ? VoxelKind.Cobblestone : (mossy ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick));
                    }
                }

                // High vaulted ceiling (y=18..21) with recessed Dark Prismarine skylight strips
                int archRise = Math.Clamp((int)(MathF.Abs(x - 15.5f) * 0.36f), 0, 3);
                int ceilY = 19 - archRise;
                for (int y = ceilY; y < CatH; y++)
                {
                    bool skylight = y == ceilY && !isBloodZone && !isRibZ && (x is 10 or 11 or 20 or 21) && (z % 12 is >= 3 and <= 8);
                    bool mossy = (x + y * 3 + z * 2) % 9 == 0;
                    grid.Set(x, y, z, skylight ? VoxelKind.DarkPrismarine : (mossy ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick));
                }
                if (isRibZ && x >= 5 && x <= 26)
                {
                    int ry = Math.Max(16, ceilY - 1);
                    grid.Set(x, ry, z, VoxelKind.StoneBrick);
                    if (x >= 8 && x <= 23 && ry > 16)
                        grid.Set(x, ry - 1, z, VoxelKind.MossyStoneBrick);
                }
            }
        }

        // 2) Chunky 2x2 stepped masonry pillars every 12 blocks + elevated upper balconies (y=9)
        //    + open visible 3-tier Skeleton Skull crypt niches + Iron Bar arched windows + Mossy foliage
        for (int bay = 0; bay < 12; bay++)
        {
            int pz = bay * 12;
            int alcoveZ = pz + 6;
            bool isBloodZone = alcoveZ >= 112;

            for (int side = 0; side < 2; side++)
            {
                int pX0 = side == 0 ? 7 : 23;
                int pX1 = pX0 + 1;
                int wallX = side == 0 ? 4 : 27;
                int recessX = side == 0 ? 5 : 26;
                int backX = side == 0 ? 3 : 28;
                int innerFaceX = side == 0 ? 9 : 22;

                // Chunky 2x2 stepped masonry pillar (x=7..8 or 23..24, z=pz..pz+1)
                for (int dx = 0; dx <= 1; dx++)
                {
                    for (int dz = 0; dz <= 1; dz++)
                    {
                        int px = pX0 + dx;
                        int z = pz + dz;
                        grid.Set(px, 2, z, VoxelKind.StoneBrick);
                        grid.Set(px, 3, z, ((dx + dz + bay) % 2 == 0) ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                        for (int y = 4; y <= 15; y++)
                        {
                            VoxelKind k;
                            if (isBloodZone)
                                k = (dx == 0 && dz == 0) ? VoxelKind.SmoothStone : VoxelKind.StoneBrick;
                            else if (y == 15)
                                k = VoxelKind.StoneBrick;
                            else
                                k = (y % 4 == 0) ? VoxelKind.MossyStoneBrick : (((px + y) % 3 == 0) ? VoxelKind.Cobblestone : VoxelKind.StoneBrick);
                            grid.Set(px, y, z, k);
                        }
                        grid.Set(px, 16, z, VoxelKind.StoneBrick);
                    }
                }

                // Elevated upper dungeon balcony (y=9, between pillars) with CobbleWall railing & Torches
                if (!isBloodZone && bay % 2 == 1)
                {
                    for (int dz = 2; dz <= 10; dz++)
                    {
                        int bz = pz + dz;
                        for (int x = recessX; x != innerFaceX; x += (side == 0 ? 1 : -1))
                            grid.Set(x, 9, bz, (dz + x) % 5 == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                        int railX = side == 0 ? 8 : 23;
                        if (dz % 3 != 0)
                            grid.Set(railX, 10, bz, VoxelKind.CobbleWall);
                        else
                        {
                            grid.Set(railX, 10, bz, VoxelKind.CobbleWall);
                            grid.Set(railX, 11, bz, VoxelKind.Torch);
                            AddLocalLight(railX, 11, bz, new Color(1.0f, 0.72f, 0.34f), 9.0f, 0.70f, haloSize: 1.7f);
                        }
                    }
                }

                // Exposed 3-tier Skeleton Skull burial niches (carved right into visible flank walls!)
                if (bay % 2 == 0)
                {
                    for (int dz = -2; dz <= 2; dz++)
                    {
                        int bz = alcoveZ + dz;
                        for (int y = 3; y <= 10; y++)
                        {
                            grid.Set(recessX, y, bz, VoxelKind.Air);
                            grid.Set(wallX, y, bz, VoxelKind.Air);
                            grid.Set(backX, y, bz, isBloodZone ? VoxelKind.RedTerracotta : VoxelKind.BlackWool);
                        }
                        // Three stone-slab burial shelves clearly open to the camera
                        grid.Set(wallX, 3, bz, VoxelKind.StoneBrickSlab);
                        grid.Set(wallX, 6, bz, VoxelKind.StoneBrickSlab);
                        grid.Set(wallX, 8, bz, VoxelKind.StoneBrickSlab);
                        grid.Set(recessX, 3, bz, VoxelKind.StoneBrickSlab);
                        grid.Set(recessX, 6, bz, VoxelKind.StoneBrickSlab);
                        grid.Set(recessX, 8, bz, VoxelKind.StoneBrickSlab);
                        if (dz == -1 || dz == 1)
                        {
                            grid.Set(recessX, 4, bz, VoxelKind.CryptSkull);
                            grid.Set(recessX, 7, bz, VoxelKind.CryptSkull);
                            if (isBloodZone || dz == -1)
                                grid.Set(recessX, 9, bz, VoxelKind.CryptSkull);
                        }
                        if (dz == 0)
                        {
                            grid.Set(recessX, 4, bz, VoxelKind.CrossCobweb);
                            grid.Set(recessX, 9, bz, VoxelKind.CrossCobweb);
                        }
                    }
                    // Arched Chiseled Stone Brick header
                    grid.Set(recessX, 11, alcoveZ - 2, VoxelKind.StoneBrickStairN);
                    grid.Set(recessX, 11, alcoveZ + 2, VoxelKind.StoneBrickStairS);
                    grid.Set(recessX, 11, alcoveZ, VoxelKind.ChiseledStoneBrick);
                    grid.Set(recessX, 12, alcoveZ, VoxelKind.StoneBrick);
                }
                else
                {
                    // Tall arched Iron Bars dungeon window with cobwebs & overgrown vines (Spawn_Room.png)
                    for (int dz = -2; dz <= 2; dz++)
                    {
                        int bz = alcoveZ + dz;
                        for (int y = 4; y <= 10; y++)
                        {
                            if (y >= 9 && Math.Abs(dz) == 2)
                                continue;
                            grid.Set(recessX, y, bz, VoxelKind.IronBarsZ);
                            grid.Set(wallX, y, bz, isBloodZone ? VoxelKind.RedTerracotta : VoxelKind.BlackWool);
                        }
                    }
                    grid.Set(recessX, 10, alcoveZ - 1, VoxelKind.CrossCobweb);
                    grid.Set(recessX, 10, alcoveZ + 1, VoxelKind.CrossCobweb);
                    grid.Set(side == 0 ? 6 : 25, 11, alcoveZ, VoxelKind.VineCross);
                    grid.Set(side == 0 ? 6 : 25, 10, alcoveZ, VoxelKind.VineCross);
                }

                // Warm bracketed pillar brazier or torch every pillar bay
                if (bay % 2 == 1)
                {
                    grid.Set(innerFaceX, 6, pz, VoxelKind.NetherBrick);
                    grid.Set(innerFaceX, 7, pz, VoxelKind.BrazierFire);
                    Color fireCol = isBloodZone
                        ? new Color(1.00f, 0.34f, 0.22f)
                        : new Color(1.00f, 0.68f, 0.28f);
                    AddLocalLight(innerFaceX, 7, pz, fireCol, 13.0f, 1.08f, haloSize: 2.8f);
                }
                else
                {
                    grid.Set(innerFaceX, 5, pz + 1, VoxelKind.Torch);
                    AddLocalLight(innerFaceX, 5, pz + 1, new Color(1.00f, 0.72f, 0.34f), 10.0f, 0.78f, haloSize: 2.0f);
                }

                // Overgrown chunky 3D MossyLeaves & hanging vines spilling over upper ledges (Big_Hallway feel)
                if (!isBloodZone)
                {
                    int lx = side == 0 ? 8 : 23;
                    if (bay % 3 == 0)
                    {
                        grid.Set(lx, 12, pz + 2, VoxelKind.MossyLeaves);
                        grid.Set(lx, 13, pz + 2, VoxelKind.MossyLeaves);
                        grid.Set(lx, 13, pz + 3, VoxelKind.MossyLeaves);
                        grid.Set(side == 0 ? 9 : 22, 12, pz + 2, VoxelKind.MossyLeaves);
                        grid.Set(side == 0 ? 9 : 22, 11, pz + 2, VoxelKind.VineCross);
                        grid.Set(lx, 11, pz + 3, VoxelKind.VineCross);
                    }
                    else if (bay % 3 == 2)
                    {
                        grid.Set(lx, 3, pz + 4, VoxelKind.MossyLeaves);
                        grid.Set(side == 0 ? 9 : 22, 2, pz + 4, VoxelKind.MossyLeaves);
                        grid.Set(lx, 14, pz + 8, VoxelKind.MossyLeaves);
                        grid.Set(lx, 13, pz + 8, VoxelKind.VineCross);
                    }
                }
            }
        }

        // 3) Landmark Zone 1 (Chunks 0-1, z=0..47): Spawn Room & Big Hallway
        //    - Crumbling overhead Stone Brick bridge at z=20..24, y=12 (camera clears easily below!)
        //    - Stepped Stone Crypt Sarcophagi along side walkways
        PlaceOverheadBridge(grid, zStart: 20, zEnd: 24, bridgeY: 12);
        AddLocalLight(9, 14, 22, new Color(1.0f, 0.72f, 0.34f), 11.0f, 0.85f, haloSize: 2.1f);
        AddLocalLight(22, 14, 22, new Color(1.0f, 0.72f, 0.34f), 11.0f, 0.85f, haloSize: 2.1f);
        PlaceCryptSarcophagus(grid, x: 9, baseY: 2, zStart: 6, faceEast: true);
        PlaceCryptSarcophagus(grid, x: 21, baseY: 2, zStart: 32, faceEast: false);
        AddLocalLight(10, 4, 7, new Color(1.0f, 0.74f, 0.36f), 8.0f, 0.65f, haloSize: 1.6f);
        AddLocalLight(21, 4, 33, new Color(1.0f, 0.74f, 0.36f), 8.0f, 0.65f, haloSize: 1.6f);

        // 4) Landmark Zone 2 (Chunks 2-3, z=48..95): Multi-Level Hallway
        //    - Dark Oak wooden scaffolding & stacked crates (Multi-Level_Hallway / 1x1_Basement_1.png)
        //    - Tattered moss-green wool banners (GreenWool)
        //    - Iconic SkyBlock Wither Door Grand Arch at z=84
        PlaceWoodenScaffolding(grid, x: 9, baseY: 2, zStart: 52);
        PlaceWoodenCrates(grid, x: 21, baseY: 2, zStart: 62);
        PlaceCryptSarcophagus(grid, x: 9, baseY: 2, zStart: 70, faceEast: true);
        // Tattered moss-green hanging banners on pillars (no red carpet/palace banners!)
        int[] greenBannerZs = [48, 60, 72];
        foreach (int gz in greenBannerZs)
        {
            for (int y = 9; y <= 14; y++)
            {
                if (y == 9 && gz == 60) continue;
                grid.Set(9, y, gz, VoxelKind.GreenWool);
                grid.Set(22, y, gz, VoxelKind.GreenWool);
            }
            grid.Set(9, 8, gz, VoxelKind.VineCross);
        }
        PlaceWitherDoorArch(grid, z: 84);
        AddLocalLight(10, 5, 84, new Color(0.84f, 0.56f, 1.00f), 11.0f, 0.80f, haloSize: 2.3f);
        AddLocalLight(21, 5, 84, new Color(0.84f, 0.56f, 1.00f), 11.0f, 0.80f, haloSize: 2.3f);

        // 5) Landmark Zone 3 (Chunks 4-5, z=96..143): Stone-Cage Fire Brazier -> Blood Room Threshold
        PlaceHangingFireCage(grid, 15, 13, 102, ceilY: 18);
        AddLocalLight(15, 14, 102, new Color(1.00f, 0.64f, 0.24f), 16.0f, 1.25f, haloSize: 4.0f);

        // Overhead Dark Oak beams draped with crimson wool tendrils (Blood_Room_(Floor_1).png)
        for (int z = 116; z <= 132; z += 12)
        {
            for (int x = 6; x <= 25; x++)
                grid.Set(x, 15, z, VoxelKind.DarkOakPlank);
            for (int x = 8; x <= 23; x += 5)
            {
                grid.Set(x, 16, z, VoxelKind.DarkOakPost);
                grid.Set(x, 14, z, VoxelKind.RedWool);
                if ((x + z) % 2 == 0)
                    grid.Set(x, 13, z, VoxelKind.RedWool);
            }
        }
        // Blood Door threshold archway at z=138
        PlaceGrandArchway(grid, 138, VoxelKind.NetherBrick, VoxelKind.RedTerracotta, VoxelKind.RedWool);
        AddLocalLight(11, 5, 138, new Color(1.00f, 0.28f, 0.20f), 13.0f, 1.15f, haloSize: 3.0f);
        AddLocalLight(20, 5, 138, new Color(1.00f, 0.28f, 0.20f), 13.0f, 1.15f, haloSize: 3.0f);

        // Slice into 6 seamless scrolling chunks
        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(bonzo: false);
        for (int c = 0; c < ChunkCount; c++)
        {
            var chunk = new Node3D
            {
                Name = $"CatChunk_{c}",
                Position = new Vector3(0.0f, 0.0f, CatBackZ + c * ChunkLen),
            };
            _catacombsRoot.AddChild(chunk);
            grid.BuildSlice(c * ChunkLen, (c + 1) * ChunkLen, chunk, new Vector3(CatHalfW, 0.0f, 0.0f), mats);

            foreach (var h in chunkHalos[c])
                AttachFlameHalo(chunk, h.Pos, h.Col, h.Size, h.Inten, h.Phase);
            _catChunks.Add(chunk);
        }

        // Floating crypt dust & amber embers
        SpawnMotes(_catacombsRoot, 36, 3107, 9.5f, 3.0f, 11.5f, -52.0f, 70.0f, 3.2f, true,
                   new Color(1.0f, 0.78f, 0.42f), 0.42f);
    }

    private static void PlaceOverheadBridge(VoxelGrid grid, int zStart, int zEnd, int bridgeY)
    {
        for (int z = zStart; z <= zEnd; z++)
        {
            for (int x = 5; x <= 26; x++)
            {
                bool edge = z == zStart || z == zEnd;
                bool damaged = z == zStart && (x == 13 || x == 18);
                if (!damaged)
                    grid.Set(x, bridgeY, z, (x + z) % 4 == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                if (edge && !damaged && x >= 7 && x <= 24)
                    grid.Set(x, bridgeY + 1, z, VoxelKind.CobbleWall);
            }
        }
        // Torches perched along bridge battlements
        grid.Set(9, bridgeY + 2, zStart, VoxelKind.Torch);
        grid.Set(22, bridgeY + 2, zStart, VoxelKind.Torch);
        grid.Set(9, bridgeY + 2, zEnd, VoxelKind.Torch);
        grid.Set(22, bridgeY + 2, zEnd, VoxelKind.Torch);
        // Mossy leaves & vines draping ONLY along the flanks so center flight view stays wide open
        for (int x = 6; x <= 10; x++)
        {
            if ((x + zEnd) % 2 == 0)
                grid.Set(x, bridgeY - 1, zEnd, VoxelKind.MossyLeaves);
            else
                grid.Set(x, bridgeY - 1, zEnd, VoxelKind.VineCross);
        }
        for (int x = 21; x <= 25; x++)
        {
            if ((x + zEnd) % 2 == 0)
                grid.Set(x, bridgeY - 1, zEnd, VoxelKind.MossyLeaves);
            else
                grid.Set(x, bridgeY - 1, zEnd, VoxelKind.VineCross);
        }
    }

    private static void PlaceCryptSarcophagus(VoxelGrid grid, int x, int baseY, int zStart, bool faceEast)
    {
        for (int dz = 0; dz < 4; dz++)
        {
            for (int dx = 0; dx < 2; dx++)
            {
                bool cap = dz == 1 || dz == 2;
                grid.Set(x + dx, baseY, zStart + dz, (dx + dz) % 3 == 0 ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                grid.Set(x + dx, baseY + 1, zStart + dz, cap ? VoxelKind.SmoothStoneSlab : VoxelKind.StoneBrickSlab);
            }
        }
        int headX = faceEast ? x + 1 : x;
        grid.Set(headX, baseY + 2, zStart + 1, VoxelKind.CryptSkull);
        grid.Set(headX, baseY + 2, zStart, VoxelKind.Torch);
    }

    private static void PlaceWoodenScaffolding(VoxelGrid grid, int x, int baseY, int zStart)
    {
        // Multi-level Dark Oak timber scaffolding tower inspired by Multi-Level_Hallway
        for (int y = 0; y <= 6; y++)
        {
            grid.Set(x, baseY + y, zStart, VoxelKind.DarkOakPost);
            grid.Set(x + 2, baseY + y, zStart, VoxelKind.DarkOakPost);
            grid.Set(x, baseY + y, zStart + 4, VoxelKind.DarkOakPost);
            grid.Set(x + 2, baseY + y, zStart + 4, VoxelKind.DarkOakPost);
        }
        for (int dx = 0; dx <= 2; dx++)
            for (int dz = 0; dz <= 4; dz++)
                grid.Set(x + dx, baseY + 4, zStart + dz, VoxelKind.DarkOakPlank);
        grid.Set(x + 1, baseY + 5, zStart + 1, VoxelKind.DarkOakPlank);
        grid.Set(x + 1, baseY + 5, zStart + 3, VoxelKind.CryptSkull);
    }

    private static void PlaceWoodenCrates(VoxelGrid grid, int x, int baseY, int zStart)
    {
        // Stacked wooden crates/coffins inspired by 1x1_Basement_1.png
        for (int dz = 0; dz < 3; dz++)
        {
            grid.Set(x, baseY, zStart + dz, VoxelKind.DarkOakPlank);
            grid.Set(x + 1, baseY, zStart + dz, VoxelKind.DarkOakPlank);
        }
        grid.Set(x + 1, baseY + 1, zStart, VoxelKind.DarkOakPlank);
        grid.Set(x + 1, baseY + 1, zStart + 1, VoxelKind.DarkOakPlank);
        grid.Set(x + 1, baseY + 2, zStart, VoxelKind.CryptSkull);
    }

    private static void PlaceWitherDoorArch(VoxelGrid grid, int z)
    {
        // Stepped stone dungeon frame with iconic Obsidian Wither Door jambs & twin skull pedestals
        for (int y = 2; y <= 14; y++)
        {
            for (int x = 5; x <= 10; x++)
                grid.Set(x, y, z, x == 10 ? VoxelKind.Obsidian : (x == 9 ? VoxelKind.ChiseledStoneBrick : VoxelKind.StoneBrick));
            for (int x = 21; x <= 26; x++)
                grid.Set(x, y, z, x == 21 ? VoxelKind.Obsidian : (x == 22 ? VoxelKind.ChiseledStoneBrick : VoxelKind.StoneBrick));
        }
        for (int x = 10; x <= 21; x++)
        {
            grid.Set(x, 12, z, VoxelKind.Obsidian);
            grid.Set(x, 13, z, x % 2 == 0 ? VoxelKind.ChiseledStoneBrick : VoxelKind.StoneBrick);
            grid.Set(x, 14, z, VoxelKind.Obsidian);
        }
        // Iconic flanking Wither Door skull pedestals
        grid.Set(10, 2, z + 1, VoxelKind.StoneBrick);
        grid.Set(10, 3, z + 1, VoxelKind.CobbleWall);
        grid.Set(10, 4, z + 1, VoxelKind.CryptSkull);
        grid.Set(21, 2, z + 1, VoxelKind.StoneBrick);
        grid.Set(21, 3, z + 1, VoxelKind.CobbleWall);
        grid.Set(21, 4, z + 1, VoxelKind.CryptSkull);
    }

    private static void PlaceGrandArchway(VoxelGrid grid, int z, VoxelKind jambKind, VoxelKind lintelKind, VoxelKind accentKind)
    {
        // Wide open central flight passage: x in [10..21], y in [2..12]
        for (int y = 2; y <= 14; y++)
        {
            for (int x = 5; x <= 9; x++)
                grid.Set(x, y, z, x == 9 ? jambKind : VoxelKind.StoneBrick);
            for (int x = 22; x <= 26; x++)
                grid.Set(x, y, z, x == 22 ? jambKind : VoxelKind.StoneBrick);
        }
        for (int x = 9; x <= 22; x++)
        {
            grid.Set(x, 13, z, lintelKind);
            grid.Set(x, 14, z, jambKind);
            if (x is 10 or 21)
                grid.Set(x, 12, z, accentKind);
        }
    }

    private static void PlaceHangingFireCage(VoxelGrid grid, int cx, int baseY, int cz, int ceilY)
    {
        // Hanging vertical chain of CobbleWall posts from ceiling
        for (int y = baseY + 4; y <= ceilY; y++)
            grid.Set(cx, y, cz, VoxelKind.CobbleWall);

        // 3x3 stone-wall cage holding burning NetherBrick + BrazierFire
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                bool corner = Math.Abs(dx) == 1 && Math.Abs(dz) == 1;
                if (dx == 0 && dz == 0)
                {
                    grid.Set(cx, baseY, cz, VoxelKind.NetherBrick);
                    grid.Set(cx, baseY + 1, cz, VoxelKind.BrazierFire);
                }
                else
                {
                    grid.Set(cx + dx, baseY, cz + dz, VoxelKind.StoneBrickSlab);
                    if (corner)
                        grid.Set(cx + dx, baseY + 1, cz + dz, VoxelKind.CobbleWall);
                    grid.Set(cx + dx, baseY + 2, cz + dz, VoxelKind.StoneBrickSlab);
                }
                grid.Set(cx + dx, baseY + 3, cz + dz, (dx == 0 || dz == 0) ? VoxelKind.StoneBrickSlab : VoxelKind.Air);
            }
        }
    }

    // =========================================================================
    // Subtree B: Bonzo's Boss Room (1:1 faithful reconstruction of Bonzo_Arena.png)
    // =========================================================================

    private void BuildBonzoArenaVoxelWorld()
    {
        if (_bonzoRoot == null)
            return;

        var grid = new VoxelGrid(BonzoW, BonzoH, BonzoD, periodicZ: false)
        {
            AmbientWarm = new Color(0.94f, 0.84f, 0.78f),
            AmbientCool = new Color(0.56f, 0.44f, 0.50f),
        };
        var rng = new Random(190202);
        var halos = new List<(Vector3 Pos, Color Col, float Size, float Inten, float Phase)>();

        void AddArenaLight(float wx, float wy, float wz, Color col, float radius, float intensity, float haloSize = 0f)
        {
            grid.Lights.Add(new VoxelPointLight(new Vector3(wx, wy, wz), col, radius, intensity));
            if (haloSize > 0f)
                halos.Add((new Vector3(wx - BonzoCX, wy, wz - BonzoCZ), col, haloSize, intensity * 0.68f, (wx + wz) * 0.41f));
        }

        // 1) Circular sandy arena floor (R = 20.5) speckled with Stone, Cobblestone & Coarse Dirt
        //    + circular StoneBrick retaining wall (r = 20.5..22.8, y = 1..6) with exterior buttress ribs
        //    + towering Red & Black tattered circus tent canopy (y = 6..34) & Dark Oak spire (y = 30..37)
        for (int z = 0; z < BonzoD; z++)
        {
            for (int x = 0; x < BonzoW; x++)
            {
                float dx = x - BonzoCX;
                float dz = z - BonzoCZ;
                float r = MathF.Sqrt(dx * dx + dz * dz);
                float angle = MathF.Atan2(dz, dx); // radians [-PI, PI], +Z is +PI/2

                if (r > 24.5f)
                    continue;

                // Open front (+Z) entrance flight slot so incoming Hermite camera never clips
                bool isFrontOpening = dz > 12.0f && Math.Abs(dx) <= 7.0f;

                // Floor (y = 0..1, top at y = 2.0)
                if (r <= 21.8f)
                {
                    grid.Set(x, 0, z, VoxelKind.Cobblestone);
                    float speck = MathF.Sin(x * 0.55f + z * 0.38f) * MathF.Cos(x * 0.29f - z * 0.61f);
                    int roll = rng.Next(100);
                    VoxelKind fk = VoxelKind.Sand;
                    if (r > 19.2f)
                        fk = roll < 40 ? VoxelKind.Cobblestone : (roll < 70 ? VoxelKind.SmoothStone : VoxelKind.Sand);
                    else if (speck > 0.42f && roll < 52)
                        fk = roll < 22 ? VoxelKind.SmoothStone : (roll < 38 ? VoxelKind.Cobblestone : VoxelKind.CoarseDirt);
                    else if (roll < 8)
                        fk = VoxelKind.CoarseDirt;
                    else if (roll < 15)
                        fk = VoxelKind.SmoothStone;
                    grid.Set(x, 1, z, fk);
                }

                // Stone retaining wall perimeter (y = 1..6)
                if (r >= 20.5f && r <= 23.0f && !isFrontOpening)
                {
                    for (int y = 1; y <= 6; y++)
                    {
                        bool mossy = y >= 5 && rng.Next(5) == 0;
                        bool cobble = y <= 2 && rng.Next(3) == 0;
                        VoxelKind wk = cobble ? VoxelKind.Cobblestone : (mossy ? VoxelKind.MossyStoneBrick : VoxelKind.StoneBrick);
                        grid.Set(x, y, z, wk);
                    }
                    // Alternating exterior vertical buttress rib
                    if (r >= 22.0f && ((int)(MathF.Floor((angle + MathF.PI) / (MathF.PI / 16f))) & 1) == 0)
                    {
                        for (int y = 1; y <= 5; y++)
                            grid.Set(x, y, z, VoxelKind.StoneBrick);
                    }
                }

                // Tattered vertical red & black circus tent walls (y = 7..18) + Dark Oak poles
                if (r >= 20.8f && r <= 22.6f && !isFrontOpening)
                {
                    // 16 alternating stripes around the circumference
                    int sector = (int)MathF.Floor((angle + MathF.PI) / (MathF.Tau / 16.0f));
                    bool isPole = MathF.Abs(((angle + MathF.PI) % (MathF.Tau / 8.0f)) - 0.0f) < 0.045f;
                    int tatterHash = Math.Abs((x * 13 + z * 29) % 7);

                    for (int y = 7; y <= 18; y++)
                    {
                        if (isPole && r <= 21.8f)
                        {
                            grid.Set(x, y, z, VoxelKind.DarkOakPlank);
                        }
                        else if (r >= 21.8f)
                        {
                            // Inner weathered stone masonry behind tattered drapes
                            grid.Set(x, y, z, y % 5 == 0 ? VoxelKind.SmoothStone : VoxelKind.StoneBrick);
                        }
                        else
                        {
                            // Tattered red & black wool stripes with ragged lower openings
                            bool drapeHole = y <= 9 + (tatterHash % 4) && tatterHash >= 4;
                            if (!drapeHole)
                                grid.Set(x, y, z, (sector & 1) == 0 ? VoxelKind.RedWool : VoxelKind.BlackWool);
                        }
                    }
                }
            }
        }

        // 2) Upper Conical Red & Black Circus Tent Canopy (y = 18..33) + Dark Oak Spire (y = 30..37)
        for (int y = 18; y <= 37; y++)
        {
            if (y <= 33)
            {
                float t = (y - 18) / 15.0f;
                float targetR = Mathf.Lerp(21.4f, 1.8f, t);
                int maxOff = (int)MathF.Ceiling(targetR + 1.5f);
                for (int dz = -maxOff; dz <= maxOff; dz++)
                {
                    for (int dx = -maxOff; dx <= maxOff; dx++)
                    {
                        float r = MathF.Sqrt(dx * dx + dz * dz);
                        if (MathF.Abs(r - targetR) > 0.95f)
                            continue;
                        // Keep front camera sightline clear on lower rim
                        if (y <= 21 && dz > 12 && Math.Abs(dx) <= 6)
                            continue;
                        float angle = MathF.Atan2(dz, dx);
                        int sector = (int)MathF.Floor((angle + MathF.PI) / (MathF.Tau / 16.0f));
                        VoxelKind k = y >= 29
                            ? VoxelKind.DarkOakPlank
                            : ((sector & 1) == 0 ? VoxelKind.RedWool : VoxelKind.BlackWool);
                        grid.Set(BonzoCX + dx, y, BonzoCZ + dz, k);
                    }
                }
            }
            if (y >= 30)
            {
                int sr = y >= 35 ? 0 : 1;
                for (int dz = -sr; dz <= sr; dz++)
                    for (int dx = -sr; dx <= sr; dx++)
                        if (Math.Abs(dx) + Math.Abs(dz) <= sr)
                            grid.Set(BonzoCX + dx, y, BonzoCZ + dz, VoxelKind.DarkOakPlank);
            }
        }

        // 3) 7 Short Destructible Red-and-White Circus-Striped Pillars (exact Bonzo_Arena.png layout!)
        //    Ring at R = 11.6, centered so the +Z entrance has a wide open 51.4° view corridor
        const float pillarRingR = 11.6f;
        for (int i = 0; i < 7; i++)
        {
            float theta = MathF.PI * 0.5f + (i + 0.5f) * (MathF.Tau / 7.0f);
            int px = BonzoCX + (int)MathF.Round(MathF.Cos(theta) * pillarRingR);
            int pz = BonzoCZ + (int)MathF.Round(MathF.Sin(theta) * pillarRingR);
            PlaceBonzoStripedPillar(grid, px, 2, pz);
        }

        // 4) Grand Horned Back Boss Gate (unobstructed back arc framed cleanly beside the rear pillars!)
        PlaceBonzoBackGate(grid, BonzoCX + 3, 2, BonzoCZ - 19);
        AddArenaLight(BonzoCX - 0.5f, 3.8f, BonzoCZ - 16.5f, new Color(1.00f, 0.54f, 0.18f), 14.0f, 1.25f, haloSize: 3.2f);
        AddArenaLight(BonzoCX + 6.5f, 3.8f, BonzoCZ - 16.5f, new Color(1.00f, 0.54f, 0.18f), 14.0f, 1.25f, haloSize: 3.2f);

        // 5) Compact Horned Front Entrance Arch Frame (+Z side) flanking the wide-open camera portal
        PlaceBonzoFrontGateFrame(grid, BonzoCX, 2, BonzoCZ + 20);

        // 6) Twin Staggered Hanging Fire-Cage Chandeliers suspended high under the conical tent spire
        PlaceHangingFireCage(grid, BonzoCX - 3, 18, BonzoCZ - 7, ceilY: 31);
        AddArenaLight(BonzoCX - 2.5f, 19.5f, BonzoCZ - 6.5f, new Color(1.00f, 0.68f, 0.28f), 32.0f, 1.45f, haloSize: 4.8f);

        PlaceHangingFireCage(grid, BonzoCX + 3, 15, BonzoCZ - 5, ceilY: 31);
        AddArenaLight(BonzoCX + 3.5f, 16.5f, BonzoCZ - 4.5f, new Color(1.00f, 0.64f, 0.24f), 32.0f, 1.45f, haloSize: 4.6f);

        // Subtle warm ground fill lights so all 7 red-and-white striped pillars pop cleanly against the sand
        AddArenaLight(BonzoCX + 0.5f, 8.5f, BonzoCZ + 6.5f, new Color(1.00f, 0.88f, 0.72f), 28.0f, 0.82f);
        AddArenaLight(BonzoCX - 10.5f, 6.5f, BonzoCZ - 2.5f, new Color(1.00f, 0.72f, 0.52f), 20.0f, 0.62f);
        AddArenaLight(BonzoCX + 10.5f, 6.5f, BonzoCZ - 2.5f, new Color(1.00f, 0.72f, 0.52f), 20.0f, 0.62f);

        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(bonzo: true);
        grid.BuildSlice(0, BonzoD, _bonzoRoot, new Vector3(BonzoCX, 0.0f, BonzoCZ), mats);

        foreach (var h in halos)
            AttachFlameHalo(_bonzoRoot, h.Pos, h.Col, h.Size, h.Inten, h.Phase);

        // Warm golden circus embers floating inside the tent
        SpawnMotes(_bonzoRoot, 36, 4219, 14.0f, 3.2f, 15.0f, -15.0f, 28.0f, 0.0f, false,
                   new Color(1.0f, 0.76f, 0.38f), 0.42f);
    }

    private static void PlaceBonzoStripedPillar(VoxelGrid grid, int cx, int baseY, int cz)
    {
        // Exact 3x3 layered block design from Bonzo_Arena.png:
        // y=base: BlackWool trim, y=base+1..3: White corners + Red center faces, y=base+4: SmoothStone cap, y=base+5: slab accent
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                grid.Set(cx + dx, baseY, cz + dz, VoxelKind.BlackWool);
                for (int y = 1; y <= 3; y++)
                {
                    VoxelKind k = (dx == 0 && dz == 0)
                        ? VoxelKind.StoneBrick
                        : ((dx == 0 || dz == 0) ? VoxelKind.RedWool : VoxelKind.WhiteWool);
                    grid.Set(cx + dx, baseY + y, cz + dz, k);
                }
                grid.Set(cx + dx, baseY + 4, cz + dz, VoxelKind.SmoothStone);
            }
        }
        grid.Set(cx, baseY + 5, cz, VoxelKind.SmoothStoneSlab);
    }

    private static void PlaceBonzoBackGate(VoxelGrid grid, int cx, int baseY, int cz)
    {
        // Grand NetherBrick + RedWool boss archway flanked by twin fire braziers & topped by pale bone horns
        for (int y = 0; y <= 7; y++)
        {
            for (int ox = -4; ox <= 4; ox++)
            {
                bool innerOpening = ox >= -1 && ox <= 1 && y <= 4;
                if (innerOpening)
                {
                    grid.Set(cx + ox, baseY + y, cz - 1, VoxelKind.BlackWool);
                    continue;
                }
                if (Math.Abs(ox) == 2 && y <= 5)
                    grid.Set(cx + ox, baseY + y, cz, VoxelKind.RedWool);
                else if (Math.Abs(ox) == 3 && y <= 6)
                    grid.Set(cx + ox, baseY + y, cz, VoxelKind.NetherBrick);
                else if (y >= 5 && y <= 6 && Math.Abs(ox) <= 3)
                    grid.Set(cx + ox, baseY + y, cz, VoxelKind.NetherBrick);
                else if (y == 7 && Math.Abs(ox) <= 2)
                    grid.Set(cx + ox, baseY + y, cz, Math.Abs(ox) == 2 ? VoxelKind.NetherBrick : VoxelKind.RedTerracotta);
            }
        }
        // Pale bone/sandstone horn tips crowning upper corners (flush with gate jambs)
        grid.Set(cx - 3, baseY + 7, cz, VoxelKind.Sand);
        grid.Set(cx - 3, baseY + 8, cz, VoxelKind.CryptSkull);
        grid.Set(cx + 3, baseY + 7, cz, VoxelKind.Sand);
        grid.Set(cx + 3, baseY + 8, cz, VoxelKind.CryptSkull);

        // Twin flanking ground fire braziers
        grid.Set(cx - 4, baseY, cz + 2, VoxelKind.NetherBrick);
        grid.Set(cx - 4, baseY + 1, cz + 2, VoxelKind.BrazierFire);
        grid.Set(cx + 4, baseY, cz + 2, VoxelKind.NetherBrick);
        grid.Set(cx + 4, baseY + 1, cz + 2, VoxelKind.BrazierFire);
    }

    private static void PlaceBonzoFrontGateFrame(VoxelGrid grid, int cx, int baseY, int cz)
    {
        // Wide open entrance framing sides (x in [cx-7..cx+7] clear for high sweeping camera)
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int y = 0; y <= 6; y++)
            {
                grid.Set(cx + sx * 8, baseY + y, cz, VoxelKind.RedWool);
                grid.Set(cx + sx * 9, baseY + y, cz, VoxelKind.NetherBrick);
            }
            grid.Set(cx + sx * 9, baseY + 7, cz, VoxelKind.NetherBrick);
            grid.Set(cx + sx * 8, baseY + 7, cz, VoxelKind.NetherBrickStairN);
        }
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
                SwayAmp = 0.30f + (float)(rng.NextDouble() * 0.45),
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
