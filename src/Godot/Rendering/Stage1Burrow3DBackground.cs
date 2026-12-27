using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 一面「蜘蛛的巢穴」真体素 Minecraft 风 + 东方新作级（TH14–TH20 .STD 管线）3D 背景：
///   • 道中 / 道中 Boss：Arachne's Burrow —— 28×18×144 循环无缝 1×1×1 体素网格（6 片 × 24 格），
///     蜿蜒峡谷中轴、粗泥阶梯等高台地与橡木半砖曲线沿、棕色地毯斑块、黑/棕陶瓦岩壁与有机岩柱石笋、
///     多格 3×3/5×5 巨型棕色蘑菇、悬吊末地石+煤矿卵囊与交叉 X 形白蛛网方块、圆石墙柱火把真点光源、
///     暗处红眼微光与斜射体积雾光柱。
///   • 关底 Boss：Arachne's Sanctuary —— 44×22×44 环状穹顶竞技场，四处交叉 X 蛛网封印洞口、
///     宽敞粗泥+棕色地毯地面、6 株多格巨蘑菇、8 簇悬吊末地石卵囊、6 盏火把柱，以及正中逐格还原的
///     Arachne's Altar（5×5 平台 + 錾制石英十字 + 4 向 L 形末地石砖阶梯 + 4 角上弯末地石獠牙 +
///     4 枚召唤台座 + 三段铁砧 + 柔和祭坛底光）。
///
/// 全部不透明体素走 filter_nearest_mipmap（近看像素锐利、远看无摩尔纹）与双色高度/距离雾；
/// 镜头走三次 Hermite 样条：开场高空俯冲 → 蜿蜒峡谷摆翼巡航 → 道中 Boss 暗紫雾氛围 → 无缝飞入祭坛。
/// </summary>
public partial class Stage1Burrow3DBackground : Node2D
{
    private const string TextureDir = "backgrounds/stage1/burrow3d/";

    // Burrow periodic voxel grid (6 chunks x 24 blocks = 144)
    private const int BurrowW = 28;
    private const int BurrowH = 18;
    private const int BurrowD = 144;
    private const int ChunkCount = 6;
    private const int ChunkLen = BurrowD / ChunkCount; // 24
    private const float BurrowHalfW = BurrowW * 0.5f;  // 14
    private const float BurrowBackZ = -114.0f;
    private const float BurrowFrontZ = BurrowBackZ + BurrowD; // +30
    private const float BaseScrollSpeed = 7.4f;

    // Sanctuary voxel arena
    private const int SancW = 44;
    private const int SancH = 22;
    private const int SancD = 44;
    private const int SancCX = 22;
    private const int SancCZ = 22;
    private const float SanctuaryDockZ = -52.0f;

    // Two-tone Touhou subterranean fog (lower warm umber -> upper spider-indigo gloom)
    private static readonly Color FogBurrowLow = new(0.051f, 0.031f, 0.024f, 1.0f);     // #0d0806
    private static readonly Color FogBurrowHigh = new(0.082f, 0.043f, 0.110f, 1.0f);    // #150b1c
    private static readonly Color FogMidBossLow = new(0.071f, 0.027f, 0.094f, 1.0f);    // #120718
    private static readonly Color FogMidBossHigh = new(0.114f, 0.047f, 0.157f, 1.0f);   // #1d0c28
    private static readonly Color FogSancLow = new(0.051f, 0.031f, 0.035f, 1.0f);       // #0d0809
    private static readonly Color FogSancHigh = new(0.086f, 0.047f, 0.122f, 1.0f);      // #160c1f
    private static readonly Vector2 DefaultFogBurrow = new(22.0f, 78.0f);
    private static readonly Vector2 DefaultFogSanctuary = new(26.0f, 72.0f);

    private SubViewport? _viewport;
    private TextureRect? _display;
    private ColorRect? _transitionVeil;
    private ShaderMaterial? _transitionVeilMat;
    private Godot.Environment? _environment;
    private Camera3D? _camera;
    private Node3D? _burrowRoot;
    private Node3D? _sanctuaryRoot;
    private MeshInstance3D? _abyssGlow;
    private ShaderMaterial? _abyssGlowMat;
    private ShaderMaterial? _mistMatFar;
    private ShaderMaterial? _mistMatNear;
    private ShaderMaterial? _altarAuraMat;

    private readonly List<Node3D> _burrowChunks = new();
    private readonly List<TorchFlame> _torchFlames = new();
    private readonly List<DustMote> _dustMotes = new();
    private readonly List<ShaderMaterial> _fogMaterials = new();
    private readonly List<ShaderMaterial> _addMaterials = new();

    private Shader? _opaqueShader;
    private Shader? _alphaShader;
    private Shader? _addShader;

    private Texture2D _texDirt = null!;
    private Texture2D _texBlackTerracotta = null!;
    private Texture2D _texBrownTerracotta = null!;
    private Texture2D _texCeiling = null!;
    private Texture2D _texWood = null!;
    private Texture2D _texCarpet = null!;
    private Texture2D _texCobble = null!;
    private Texture2D _texMushroomCap = null!;
    private Texture2D _texMushroomStem = null!;
    private Texture2D _texEndStone = null!;
    private Texture2D _texEndBricks = null!;
    private Texture2D _texQuartz = null!;
    private Texture2D _texCobwebBlock = null!;
    private Texture2D _texMist = null!;

    private double _elapsed;
    private double _scrollZ;
    private double _speedMultiplier = 1.0;
    private double _rampFrom = 1.0;
    private double _rampTarget = 1.0;
    private double _rampT;
    private double _rampDur;

    private bool _midBossMood;
    private float _midBossBlend;

    private bool _inSanctuary;
    private bool _transitioning;
    private float _transitionT;
    private float _transitionDuration = 4.5f;
    private Vector3 _transStartPos;
    private Vector3 _transStartTarget;
    private Vector2 _transStartFogRange = DefaultFogBurrow;
    private Color _transStartFogLow = FogBurrowLow;
    private Color _transStartFogHigh = FogBurrowHigh;
    private Vector2 _currentFog = DefaultFogBurrow;
    private Color _currentFogLow = FogBurrowLow;
    private Color _currentFogHigh = FogBurrowHigh;

    public bool InSanctuary => _inSanctuary;

    private sealed class TorchFlame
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
            Name = "Stage1BurrowViewport",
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
            BackgroundColor = FogBurrowLow,
        };
        _viewport.AddChild(new WorldEnvironment { Environment = _environment });

        _camera = new Camera3D
        {
            Name = "StageCamera",
            Fov = 36.0f,
            Near = 0.5f,
            Far = 190.0f,
            KeepAspect = Camera3D.KeepAspectEnum.Height,
            Current = true,
        };
        _viewport.AddChild(_camera);

        // Far-plane subterranean abyss horizon glow (modern Touhou multi-layer hybrid depth)
        _abyssGlowMat = MakeAddMat(new Color(0.46f, 0.25f, 0.42f), 0.34f, falloff: 1.55f, billboard: false);
        _abyssGlowMat.SetShaderParameter("fog_start", 120.0f);
        _abyssGlowMat.SetShaderParameter("fog_end", 185.0f);
        _abyssGlow = new MeshInstance3D
        {
            Name = "AbyssHorizonGlow",
            Mesh = new QuadMesh { Size = new Vector2(92.0f, 46.0f) },
            MaterialOverride = _abyssGlowMat,
            Position = new Vector3(0.0f, 2.8f, -72.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _camera.AddChild(_abyssGlow);

        // Smooth additive drifting cavern mist / spider-silk haze ribbons
        _mistMatFar = MakeMistMat(new Color(0.56f, 0.42f, 0.62f), 0.20f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "CavernMistFar",
            Mesh = new QuadMesh { Size = new Vector2(58.0f, 16.0f) },
            MaterialOverride = _mistMatFar,
            Position = new Vector3(0.0f, 0.8f, -38.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _mistMatNear = MakeMistMat(new Color(0.68f, 0.52f, 0.44f), 0.12f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "CavernMistNear",
            Mesh = new QuadMesh { Size = new Vector2(36.0f, 9.0f) },
            MaterialOverride = _mistMatNear,
            Position = new Vector3(0.0f, -2.5f, -20.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _burrowRoot = new Node3D { Name = "ArachnesBurrow" };
        _viewport.AddChild(_burrowRoot);
        BuildBurrowVoxelWorld();

        _sanctuaryRoot = new Node3D { Name = "ArachnesSanctuary", Visible = false };
        _viewport.AddChild(_sanctuaryRoot);
        BuildSanctuaryVoxelWorld();

        _display = new TextureRect
        {
            Name = "Stage1BurrowDisplay",
            Texture = _viewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = new Vector2(width, height),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_display);

        _transitionVeilMat = VoxelGrid.CreateTransitionMistMaterial(new Color(0.28f, 0.16f, 0.34f));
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

        ApplyFog(DefaultFogBurrow.X, DefaultFogBurrow.Y, FogBurrowLow, FogBurrowHigh);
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

        float moodTarget = _midBossMood && !_inSanctuary ? 1.0f : 0.0f;
        _midBossBlend = Mathf.MoveToward(_midBossBlend, moodTarget, (float)dt * 0.65f);

        if (_transitioning)
        {
            _transitionT += (float)dt;
            float u = Mathf.Clamp(_transitionT / Math.Max(0.01f, _transitionDuration), 0.0f, 1.0f);
            const float swapU = 0.44f;

            // Smooth bell-shaped mist veil peaking cleanly at swapU (zero pop-in / zero Z-fighting)
            float veil = u <= swapU
                ? MathF.Pow(Smootherstep(0.04f, swapU, u), 1.35f)
                : MathF.Pow(1.0f - Smootherstep(swapU, 0.84f, u), 1.45f);
            float colorEase = Smootherstep(0.0f, 1.0f, u);

            if (u < swapU)
            {
                if (_burrowRoot != null) _burrowRoot.Visible = true;
                if (_sanctuaryRoot != null) _sanctuaryRoot.Visible = false;
                _scrollZ = (_scrollZ + BaseScrollSpeed * Math.Max(1.2, _speedMultiplier) * dt) % BurrowD;
                for (int i = 0; i < _burrowChunks.Count; i++)
                {
                    float z = BurrowBackZ + i * ChunkLen + (float)_scrollZ;
                    while (z >= BurrowFrontZ)
                        z -= BurrowD;
                    _burrowChunks[i].Position = new Vector3(0.0f, 0.0f, z);
                }
            }
            else
            {
                if (_burrowRoot != null) _burrowRoot.Visible = false;
                if (_sanctuaryRoot != null)
                {
                    _sanctuaryRoot.Visible = true;
                    float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                    float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                    _sanctuaryRoot.Position = new Vector3(0.0f, 0.0f, Mathf.Lerp(-32.0f, 0.0f, arrive));
                }
            }

            float baseStart = Mathf.Lerp(_transStartFogRange.X, DefaultFogSanctuary.X, colorEase);
            float baseEnd = Mathf.Lerp(_transStartFogRange.Y, DefaultFogSanctuary.Y, colorEase);
            Color fogLow = _transStartFogLow.Lerp(FogSancLow, colorEase);
            Color fogHigh = _transStartFogHigh.Lerp(FogSancHigh, colorEase);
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
                _inSanctuary = true;
                if (_burrowRoot != null) _burrowRoot.Visible = false;
                if (_sanctuaryRoot != null)
                {
                    _sanctuaryRoot.Visible = true;
                    _sanctuaryRoot.Position = Vector3.Zero;
                }
                if (_transitionVeil != null) _transitionVeil.Visible = false;
                _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
                ApplyFog(DefaultFogSanctuary.X, DefaultFogSanctuary.Y, FogSancLow, FogSancHigh);
            }
        }
        else if (!_inSanctuary)
        {
            _scrollZ = (_scrollZ + BaseScrollSpeed * _speedMultiplier * dt) % BurrowD;
            for (int i = 0; i < _burrowChunks.Count; i++)
            {
                float z = BurrowBackZ + i * ChunkLen + (float)_scrollZ;
                while (z >= BurrowFrontZ)
                    z -= BurrowD;
                _burrowChunks[i].Position = new Vector3(0.0f, 0.0f, z);
            }

            ApplyFog(
                DefaultFogBurrow.X - _midBossBlend * 2.0f,
                DefaultFogBurrow.Y - _midBossBlend * 8.0f,
                FogBurrowLow.Lerp(FogMidBossLow, _midBossBlend),
                FogBurrowHigh.Lerp(FogMidBossHigh, _midBossBlend));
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

    public void TransitionToSanctuary(float seconds)
    {
        if (_inSanctuary && !_transitioning)
            return;

        if (seconds <= 0.01f)
        {
            _inSanctuary = true;
            _transitioning = false;
            if (_burrowRoot != null) _burrowRoot.Visible = false;
            if (_sanctuaryRoot != null)
            {
                _sanctuaryRoot.Visible = true;
                _sanctuaryRoot.Position = Vector3.Zero;
            }
            if (_transitionVeil != null) _transitionVeil.Visible = false;
            _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
            ApplyFog(DefaultFogSanctuary.X, DefaultFogSanctuary.Y, FogSancLow, FogSancHigh);
            UpdateCameraAndEffects();
            return;
        }

        _transitioning = true;
        _transitionT = 0.0f;
        _transitionDuration = seconds;
        _transStartFogRange = _currentFog;
        _transStartFogLow = _currentFogLow;
        _transStartFogHigh = _currentFogHigh;

        if (_sanctuaryRoot != null)
            _sanctuaryRoot.Visible = false;

        GetBurrowCameraPose((float)_elapsed, out _transStartPos, out _transStartTarget, out _);
    }

    // Periodic winding canyon centerline in grid X (0..28)
    private static float CanyonCenterX(float z)
    {
        float p = z * (MathF.Tau / BurrowD);
        return BurrowHalfW + 1.9f * MathF.Sin(p * 2.0f) + 0.8f * MathF.Cos(p * 3.0f);
    }

    private void GetBurrowCameraPose(float t, out Vector3 pos, out Vector3 target, out float roll)
    {
        // Map camera Z (world ~14) back into scrolling voxel coordinate for smooth canyon tracking
        float gridZ = Mathf.PosMod(14.5f - (float)_scrollZ - BurrowBackZ, BurrowD);
        float aheadZ = Mathf.PosMod(gridZ - 22.0f, BurrowD);
        float trackX = (CanyonCenterX(gridZ) - BurrowHalfW) * 0.42f;
        float lookX = (CanyonCenterX(aheadZ) - BurrowHalfW) * 0.55f;

        // Touhou .STD opening dive (0s -> 4.5s) via Cubic Hermite Spline
        float diveU = Mathf.Clamp(t / 4.5f, 0.0f, 1.0f);
        Vector3 cruisePos = new(trackX, 8.6f + _midBossBlend * 0.7f, 15.2f);
        Vector3 cruiseTarget = new(lookX, 1.4f + _midBossBlend * 0.4f, -10.5f);

        Vector3 basePos = EvaluateHermite(
            new Vector3(trackX * 0.5f, 11.4f, 17.5f), new Vector3(0.0f, -3.5f, -1.5f),
            cruisePos, Vector3.Zero, diveU);
        Vector3 baseTarget = EvaluateHermite(
            new Vector3(lookX * 0.5f, 2.2f, -13.0f), new Vector3(0.0f, -0.8f, 2.0f),
            cruiseTarget, Vector3.Zero, diveU);

        float weave = Mathf.Sin(t * 0.36f);
        float weaveVel = Mathf.Cos(t * 0.36f);
        float bob = Mathf.Sin(t * 0.70f) * 0.24f;

        pos = basePos + new Vector3(0.95f * weave, bob, 0.0f);
        target = baseTarget + new Vector3(0.35f * weave, 0.0f, 0.0f);
        roll = -0.020f * weaveVel;
    }

    private void UpdateCameraAndEffects()
    {
        if (_camera == null)
            return;

        float t = (float)_elapsed;

        if (_transitioning)
        {
            float u = Mathf.Clamp(_transitionT / Math.Max(0.01f, _transitionDuration), 0.0f, 1.0f);
            const float swapU = 0.44f;
            if (u < swapU)
            {
                GetBurrowCameraPose(t, out Vector3 pos, out Vector3 target, out float roll);
                float lift = Smootherstep(0.0f, swapU, u);
                pos += new Vector3(0.0f, lift * 1.4f, 0.0f);
                target += new Vector3(0.0f, lift * 0.8f, 0.0f);
                _camera.LookAtFromPosition(pos, target, new Vector3(Mathf.Sin(roll), Mathf.Cos(roll), 0.0f));
            }
            else
            {
                float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                float orbitAngle = 0.24f * Mathf.Sin(t * 0.22f);
                Vector3 endPos = new(Mathf.Sin(orbitAngle) * 22.4f, 11.4f + 0.30f * Mathf.Sin(t * 0.35f), Mathf.Cos(orbitAngle) * 22.4f);
                Vector3 endTarget = new(0.0f, 2.8f, -1.6f);
                float endRoll = -0.010f * Mathf.Sin(t * 0.28f);

                Vector3 entryPos = endPos + new Vector3(0.0f, -1.6f, -5.0f);
                Vector3 entryTarget = endTarget + new Vector3(0.0f, 0.9f, 0.0f);
                Vector3 pos = entryPos.Lerp(endPos, arrive);
                Vector3 target = entryTarget.Lerp(endTarget, arrive);
                float roll = Mathf.Lerp(0.0f, endRoll, arrive);
                _camera.LookAtFromPosition(pos, target, new Vector3(Mathf.Sin(roll), Mathf.Cos(roll), 0.0f));
            }
        }
        else if (!_inSanctuary)
        {
            GetBurrowCameraPose(t, out Vector3 pos, out Vector3 target, out float roll);
            _camera.LookAtFromPosition(pos, target, new Vector3(Mathf.Sin(roll), Mathf.Cos(roll), 0.0f));
        }
        else
        {
            float angle = 0.24f * Mathf.Sin(t * 0.22f);
            float radius = 22.4f;
            float y = 11.4f + 0.30f * Mathf.Sin(t * 0.35f);
            Vector3 pos = new(Mathf.Sin(angle) * radius, y, Mathf.Cos(angle) * radius);
            Vector3 target = new(0.0f, 2.8f, -1.6f);
            float roll = -0.010f * Mathf.Sin(t * 0.28f);
            _camera.LookAtFromPosition(pos, target, new Vector3(Mathf.Sin(roll), Mathf.Cos(roll), 0.0f));
        }

        if (_mistMatFar != null)
            _mistMatFar.SetShaderParameter("uv_offset", new Vector2(t * 0.018f, Mathf.Sin(t * 0.24f) * 0.02f));
        if (_mistMatNear != null)
            _mistMatNear.SetShaderParameter("uv_offset", new Vector2(-t * 0.032f, Mathf.Cos(t * 0.29f) * 0.02f));
        if (_abyssGlowMat != null)
        {
            Color col = _inSanctuary
                ? new Color(0.50f, 0.34f, 0.36f)
                : new Color(0.46f, 0.25f, 0.42f).Lerp(new Color(0.52f, 0.20f, 0.62f), _midBossBlend);
            _abyssGlowMat.SetShaderParameter("glow_color", col);
            _abyssGlowMat.SetShaderParameter("intensity", 0.34f + 0.06f * Mathf.Sin(t * 0.7f));
        }

        for (int i = 0; i < _torchFlames.Count; i++)
        {
            TorchFlame f = _torchFlames[i];
            float flick = 0.88f + 0.12f * Mathf.Sin(t * 7.5f + f.Phase) + 0.06f * Mathf.Sin(t * 17.3f + f.Phase * 2.1f);
            f.Material.SetShaderParameter("intensity", f.BaseIntensity * flick);
            float s = 0.94f + 0.08f * flick;
            f.Halo.Scale = new Vector3(s, s, s);
        }

        if (_altarAuraMat != null)
            _altarAuraMat.SetShaderParameter("intensity", 0.24f + 0.07f * Mathf.Sin(t * 1.4f));

        for (int i = 0; i < _dustMotes.Count; i++)
        {
            DustMote m = _dustMotes[i];
            float x = m.BasePos.X + Mathf.Sin(t * 0.8f + m.Phase) * m.SwayAmp;
            float y = m.BasePos.Y + Mathf.Cos(t * 0.6f + m.Phase * 1.3f) * 0.35f;
            float z = m.LoopZ
                ? Mathf.PosMod(m.BasePos.Z + t * m.Speed - m.MinZ, m.SpanZ) + m.MinZ
                : m.BasePos.Z + Mathf.Sin(t * 0.45f + m.Phase * 0.7f) * 0.6f;
            m.Mesh.Position = new Vector3(x, y, z);
        }
    }

    private void ApplyFog(float start, float end, Color low, Color high)
    {
        _currentFog = new Vector2(start, end);
        _currentFogLow = low;
        _currentFogHigh = high;
        if (_environment != null)
            _environment.BackgroundColor = low.Lerp(high, 0.45f);
        for (int i = 0; i < _fogMaterials.Count; i++)
        {
            _fogMaterials[i].SetShaderParameter("fog_start", start);
            _fogMaterials[i].SetShaderParameter("fog_end", end);
            _fogMaterials[i].SetShaderParameter("fog_color", low);
            _fogMaterials[i].SetShaderParameter("fog_color_high", high);
        }
        for (int i = 0; i < _addMaterials.Count; i++)
        {
            if (_addMaterials[i] == _abyssGlowMat)
                continue;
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
    // Texture Loading (Crisp Single-Block Pixel Art + Mipmaps)
    // =========================================================================

    private void LoadTextures()
    {
        _texDirt = LoadPlainTexture("coarse_dirt_floor.png");
        _texBlackTerracotta = LoadPlainTexture("black_terracotta.png");
        _texBrownTerracotta = LoadPlainTexture("brown_terracotta.png");
        _texCeiling = LoadPlainTexture("cavern_ceiling.png");
        _texWood = LoadPlainTexture("wood_slab_trim.png");
        _texCarpet = LoadPlainTexture("brown_carpet.png");
        _texCobble = LoadPlainTexture("cobblestone.png");
        _texMushroomCap = LoadPlainTexture("brown_mushroom_cap.png");
        _texMushroomStem = LoadPlainTexture("mushroom_stem.png");
        _texEndStone = LoadPlainTexture("endstone_block.png");
        _texEndBricks = LoadPlainTexture("endstone_bricks.png");
        _texQuartz = LoadPlainTexture("quartz_inlay.png");
        _texCobwebBlock = LoadPlainTexture("cobweb_block.png");
        _texMist = LoadPlainTexture("cavern_mist.png");
    }

    private static Texture2D LoadPlainTexture(string fileName)
    {
        Image? img = AssetLibrary.LoadImage(TextureDir + fileName);
        if (img == null)
        {
            var fallback = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
            fallback.Fill(new Color(0.28f, 0.20f, 0.14f));
            return ImageTexture.CreateFromImage(fallback);
        }
        if (img.IsCompressed())
            img.Decompress();
        img.Convert(Image.Format.Rgba8);
        if (!img.HasMipmaps())
            img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private Dictionary<VoxelKind, Material> BuildMaterialTable(bool sanctuary)
    {
        float f = sanctuary ? 1.04f : 1.00f;
        Material matDirt = MakeOpaqueMat(_texDirt, Colors.White, 0.72f * f);
        Material matBlack = MakeOpaqueMat(_texBlackTerracotta, Colors.White, 0.88f * f);
        Material matBrown = MakeOpaqueMat(_texBrownTerracotta, Colors.White, 0.76f * f);
        Material matCeiling = MakeOpaqueMat(_texCeiling, Colors.White, 0.62f * f);
        Material matWood = MakeOpaqueMat(_texWood, new Color(0.96f, 0.88f, 0.78f), 0.72f * f);
        Material matCarpet = MakeOpaqueMat(_texCarpet, Colors.White, 0.72f * f);
        Material matCobble = MakeOpaqueMat(_texCobble, Colors.White, 0.76f * f);
        Material matMushCap = MakeOpaqueMat(_texMushroomCap, Colors.White, 0.80f * f);
        Material matMushStem = MakeOpaqueMat(_texMushroomStem, Colors.White, 0.78f * f);
        Material matEnd = MakeOpaqueMat(_texEndStone, new Color(0.98f, 1.0f, 0.86f), sanctuary ? 0.88f : 0.80f);
        Material matCoal = MakeOpaqueMat(_texCeiling, new Color(0.30f, 0.30f, 0.34f), 0.56f);
        Material matEndBrick = MakeOpaqueMat(_texEndBricks, new Color(0.98f, 1.0f, 0.88f), sanctuary ? 0.84f : 0.78f);
        Material matQuartz = MakeOpaqueMat(_texQuartz, Colors.White, 0.88f);
        Material matTorch = MakeOpaqueMat(_texWood, new Color(1.0f, 0.82f, 0.44f), 1.45f);
        Material matAnvil = MakeOpaqueMat(_texCobble, new Color(0.58f, 0.58f, 0.66f), 0.90f);
        Material matWeb = MakeCobwebMat(new Color(0.96f, 0.97f, 1.0f, 0.94f), 0.94f);

        return new Dictionary<VoxelKind, Material>
        {
            [VoxelKind.CoarseDirt] = matDirt,
            [VoxelKind.BlackTerracotta] = matBlack,
            [VoxelKind.BrownTerracotta] = matBrown,
            [VoxelKind.CeilingRock] = matCeiling,
            [VoxelKind.OakSlab] = matWood,
            [VoxelKind.BrownCarpet] = matCarpet,
            [VoxelKind.Cobblestone] = matCobble,
            [VoxelKind.CobbleWall] = matCobble,
            [VoxelKind.CobbleStairN] = matCobble,
            [VoxelKind.CobbleStairS] = matCobble,
            [VoxelKind.CobbleStairE] = matCobble,
            [VoxelKind.CobbleStairW] = matCobble,
            [VoxelKind.MushroomCap] = matMushCap,
            [VoxelKind.MushroomStem] = matMushStem,
            [VoxelKind.EndStone] = matEnd,
            [VoxelKind.CoalOre] = matCoal,
            [VoxelKind.EndStoneBrick] = matEndBrick,
            [VoxelKind.EndBrickStairN] = matEndBrick,
            [VoxelKind.EndBrickStairS] = matEndBrick,
            [VoxelKind.EndBrickStairE] = matEndBrick,
            [VoxelKind.EndBrickStairW] = matEndBrick,
            [VoxelKind.ChiseledQuartz] = matQuartz,
            [VoxelKind.CrossCobweb] = matWeb,
            [VoxelKind.Torch] = matTorch,
            [VoxelKind.Pedestal] = matQuartz,
            [VoxelKind.Anvil] = matAnvil,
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
        mat.SetShaderParameter("fog_height_high", 14.0f);
        mat.SetShaderParameter("fog_start", _currentFog.X);
        mat.SetShaderParameter("fog_end", _currentFog.Y);
        mat.SetShaderParameter("brightness", brightness);
        _fogMaterials.Add(mat);
        return mat;
    }

    private ShaderMaterial MakeCobwebMat(Color tint, float brightness)
    {
        var mat = new ShaderMaterial { Shader = _alphaShader };
        mat.SetShaderParameter("albedo_tex", _texCobwebBlock);
        mat.SetShaderParameter("tint_color", tint);
        mat.SetShaderParameter("fog_color", _currentFogLow);
        mat.SetShaderParameter("fog_color_high", _currentFogHigh);
        mat.SetShaderParameter("fog_height_low", 1.0f);
        mat.SetShaderParameter("fog_height_high", 14.0f);
        mat.SetShaderParameter("fog_start", _currentFog.X);
        mat.SetShaderParameter("fog_end", _currentFog.Y);
        mat.SetShaderParameter("brightness", brightness);
        mat.SetShaderParameter("use_luma_alpha", true);
        mat.SetShaderParameter("luma_low", 0.16f);
        mat.SetShaderParameter("luma_high", 0.56f);
        _fogMaterials.Add(mat);
        return mat;
    }

    private ShaderMaterial MakeMistMat(Color glowColor, float intensity)
    {
        var mat = new ShaderMaterial { Shader = _addShader };
        mat.SetShaderParameter("mask_tex", _texMist);
        mat.SetShaderParameter("glow_color", glowColor);
        mat.SetShaderParameter("intensity", intensity);
        mat.SetShaderParameter("fog_start", 52.0f);
        mat.SetShaderParameter("fog_end", 130.0f);
        mat.SetShaderParameter("billboard", false);
        mat.SetShaderParameter("radial_mask", false);
        return mat;
    }

    private ShaderMaterial MakeAddMat(Color color, float intensity, float falloff = 2.2f, bool billboard = true)
    {
        var mat = new ShaderMaterial { Shader = _addShader };
        mat.SetShaderParameter("glow_color", color);
        mat.SetShaderParameter("intensity", intensity);
        mat.SetShaderParameter("falloff", falloff);
        mat.SetShaderParameter("fog_start", _currentFog.X);
        mat.SetShaderParameter("fog_end", _currentFog.Y);
        mat.SetShaderParameter("billboard", billboard);
        mat.SetShaderParameter("radial_mask", true);
        _addMaterials.Add(mat);
        return mat;
    }

    // =========================================================================
    // Subtree A: True Voxel Arachne's Burrow (28 x 18 x 144 Periodic)
    // =========================================================================

    private void BuildBurrowVoxelWorld()
    {
        if (_burrowRoot == null)
            return;

        var grid = new VoxelGrid(BurrowW, BurrowH, BurrowD, periodicZ: true)
        {
            AmbientWarm = new Color(0.92f, 0.84f, 0.76f),
            AmbientCool = new Color(0.56f, 0.54f, 0.72f),
        };
        var rng = new Random(20261223);
        var floorH = new int[BurrowW, BurrowD];

        // 1. Sculpt organic winding terraced Coarse Dirt floor + Black/Brown Terracotta cliffs + vaulted ceiling
        for (int z = 0; z < BurrowD; z++)
        {
            float cx = CanyonCenterX(z);
            float p = z * (MathF.Tau / BurrowD);
            float halfFloor = 6.2f + 1.0f * MathF.Sin(p * 4.0f);

            for (int x = 0; x < BurrowW; x++)
            {
                float d = MathF.Abs(x - cx);
                float n = MathF.Sin(x * 0.73f + p * 5.0f) * MathF.Cos(x * 0.41f - p * 3.0f);

                // Stepped discrete floor elevation (0 -> 1 -> 2 -> 3)
                int fh = 1;
                if (d > halfFloor - 1.2f + n * 0.8f) fh = 2;
                if (d > halfFloor + 1.2f + n * 0.7f) fh = 3;
                if (d > halfFloor + 3.0f + n * 0.6f) fh = 4;
                floorH[x, z] = fh;

                for (int y = 0; y < fh; y++)
                    grid.Set(x, y, z, VoxelKind.CoarseDirt);

                // Outer stepped Black/Brown Terracotta cliffs curving into vaulted ceiling
                float cliffStart = halfFloor + 2.4f + n * 1.1f;
                if (d > cliffStart)
                {
                    int wallH = Math.Min(BurrowH - 1, fh + (int)MathF.Round((d - cliffStart) * 2.8f + 2.0f + MathF.Abs(n) * 2.0f));
                    // Carve occasional elevated mid-cliff Coarse Dirt balcony ledge (y = 5..6)
                    bool balcony = d < cliffStart + 2.4f && MathF.Sin(p * 6.0f + (x < cx ? 0 : 2.1f)) > 0.38f;
                    if (balcony)
                    {
                        for (int y = fh; y < 5; y++)
                            grid.Set(x, y, z, PickClay(x, y, z, rng));
                        grid.Set(x, 5, z, VoxelKind.CoarseDirt);
                    }
                    else
                    {
                        for (int y = fh; y <= wallH; y++)
                            grid.Set(x, y, z, PickClay(x, y, z, rng));
                    }
                }

                // Vaulted dark cavern ceiling (leaves wide open clearance over center path)
                int ceilY = 14 + (d < 4.5f ? 2 : 0) + (n > 0.35f ? 1 : 0);
                if (d > 6.5f) ceilY = Math.Min(ceilY, 13 + (int)(MathF.Max(0, 10 - d) * 0.5f));
                for (int y = ceilY; y < BurrowH; y++)
                {
                    bool soulOrBedrock = ((x * 7 + y * 13 + z * 5) & 7) < 3;
                    grid.Set(x, y, z, soulOrBedrock ? VoxelKind.CeilingRock : VoxelKind.BlackTerracotta);
                }
            }
        }

        // 2. Organic Oak/Spruce Wood Slab contour borders along discrete terrace lips!
        for (int z = 0; z < BurrowD; z++)
        {
            for (int x = 1; x < BurrowW - 1; x++)
            {
                int h = floorH[x, z];
                if (h >= 1 && h <= 3 && grid.Get(x, h, z) == VoxelKind.Air && grid.Get(x, h - 1, z) == VoxelKind.CoarseDirt)
                {
                    bool nearHigher = floorH[x - 1, z] > h || floorH[x + 1, z] > h ||
                                      floorH[x, (z + 1) % BurrowD] > h || floorH[x, (z + BurrowD - 1) % BurrowD] > h;
                    if (nearHigher)
                        grid.Set(x, h, z, VoxelKind.OakSlab);
                }
            }
        }

        // Scatter authentic irregular 1-3 block Brown Carpet patches on valley floor
        for (int i = 0; i < 28; i++)
        {
            int pz = rng.Next(BurrowD);
            int px = Math.Clamp((int)MathF.Round(CanyonCenterX(pz) + (float)(rng.NextDouble() * 8.0 - 4.0)), 2, BurrowW - 3);
            int py = floorH[px, pz];
            if (grid.Get(px, py, pz) == VoxelKind.Air && grid.Get(px, py - 1, pz) == VoxelKind.CoarseDirt)
            {
                grid.Set(px, py, pz, VoxelKind.BrownCarpet);
                if (rng.Next(2) == 0 && grid.Get(px + 1, py, pz) == VoxelKind.Air && grid.Get(px + 1, py - 1, pz) == VoxelKind.CoarseDirt)
                    grid.Set(px + 1, py, pz, VoxelKind.BrownCarpet);
                if (rng.Next(3) == 0 && grid.Get(px, py, pz + 1) == VoxelKind.Air && grid.Get(px, py - 1, pz + 1) == VoxelKind.CoarseDirt)
                    grid.Set(px, py, pz + 1, VoxelKind.BrownCarpet);
            }
        }

        // 3. Asymmetric natural Black/Brown Terracotta stalagmite rock pillars framing the canyon flanks
        int[] pillarZs = [16, 52, 88, 124];
        for (int i = 0; i < pillarZs.Length; i++)
        {
            int pz = pillarZs[i];
            int side = i % 2 == 0 ? -1 : 1;
            int px = Math.Clamp((int)MathF.Round(CanyonCenterX(pz) + side * 6.0f), 3, BurrowW - 4);
            int baseH = floorH[px, pz];
            int maxH = baseH + 5 + (i % 2);
            for (int y = baseH; y < maxH; y++)
            {
                int rad = y < baseH + 2 ? 1 : 0;
                for (int dx = -rad; dx <= rad; dx++)
                {
                    for (int dz = -rad; dz <= rad; dz++)
                    {
                        if (Math.Abs(dx) + Math.Abs(dz) <= rad + (y == baseH ? 1 : 0))
                            grid.Set(px + dx, y, pz + dz, PickClay(px + dx, y, pz + dz, rng));
                    }
                }
            }
            // Giant Brown Mushroom sprouting from the pillar flank without blocking center corridor
            PlaceGiantMushroom(grid, px - side, baseH + 2, pz, large: false);
        }

        // 4. Multi-block Giant Brown Mushrooms (3x3 & 5x5) jutting from dark cliff ledges
        for (int i = 0; i < 14; i++)
        {
            int mz = (i * 10 + 6) % BurrowD;
            int side = i % 2 == 0 ? -1 : 1;
            int mx = Math.Clamp((int)MathF.Round(CanyonCenterX(mz) + side * 6.8f), 3, BurrowW - 4);
            int my = 3 + (i % 3) * 2;
            PlaceGiantMushroom(grid, mx, my, mz, large: i % 3 == 0);
        }

        // 5. Suspended End Stone + Coal Ore egg-sac clusters wrapped in crossed-X Minecraft Cobweb blocks!
        for (int i = 0; i < 14; i++)
        {
            int ez = (i * 10 + 11) % BurrowD;
            int side = i % 2 == 0 ? 1 : -1;
            int ex = Math.Clamp((int)MathF.Round(CanyonCenterX(ez) + side * 6.0f), 3, BurrowW - 4);
            int ey = 9 + (i % 3);
            PlaceEggSacCluster(grid, ex, ey, ez, rng);
        }

        // 6. Cobblestone Wall Torch Posts + Real Warm Point Lights (cast smooth golden pools onto floor & cliffs!)
        var torchGridPositions = new List<(Vector3 WorldPos, int ChunkIdx, int LocalZ)>();
        for (int i = 0; i < 10; i++)
        {
            int tz = (i * 14 + 8) % BurrowD;
            int side = i % 2 == 0 ? -1 : 1;
            int tx = Math.Clamp((int)MathF.Round(CanyonCenterX(tz) + side * 5.8f), 3, BurrowW - 4);
            int ty = floorH[tx, tz];
            grid.Set(tx, ty, tz, VoxelKind.Cobblestone);
            grid.Set(tx, ty + 1, tz, VoxelKind.CobbleWall);
            grid.Set(tx, ty + 2, tz, VoxelKind.Torch);
            // Adjacent decorative CobbleStair step
            int sx = tx - side;
            if (grid.Get(sx, ty, tz) == VoxelKind.Air)
                grid.Set(sx, ty, tz, side < 0 ? VoxelKind.CobbleStairE : VoxelKind.CobbleStairW);

            grid.Lights.Add(new VoxelPointLight(
                new Vector3(tx + 0.5f, ty + 2.7f, tz + 0.5f),
                new Color(1.0f, 0.56f, 0.18f),
                Radius: 10.5f,
                Intensity: 0.92f));

            int chunkIdx = tz / ChunkLen;
            int localZ = tz % ChunkLen;
            torchGridPositions.Add((new Vector3(tx + 0.5f - BurrowHalfW, ty + 2.55f, localZ + 0.5f), chunkIdx, localZ));
        }

        // Mesh all 6 seamless periodic Z-slices into chunks
        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(sanctuary: false);
        for (int c = 0; c < ChunkCount; c++)
        {
            var chunk = new Node3D
            {
                Name = $"BurrowVoxelChunk_{c}",
                Position = new Vector3(0.0f, 0.0f, BurrowBackZ + c * ChunkLen),
            };
            _burrowRoot.AddChild(chunk);
            _burrowChunks.Add(chunk);

            grid.BuildSlice(c * ChunkLen, (c + 1) * ChunkLen, chunk, new Vector3(BurrowHalfW, 0.0f, 0.0f), mats);

            // Attach flickering billboarded torch halos inside chunk
            foreach (var tp in torchGridPositions)
            {
                if (tp.ChunkIdx == c)
                    AttachTorchHalo(chunk, tp.WorldPos, (float)(rng.NextDouble() * Math.Tau));
            }

            // Subtle dim crimson spider-eye pair deep inside outer dark cliff alcove
            int eyeSide = c % 2 == 0 ? -1 : 1;
            float eyeX = CanyonCenterX(c * ChunkLen + 12) + eyeSide * 8.4f - BurrowHalfW;
            AttachSpiderEyes(chunk, new Vector3(eyeX, 3.6f, 12.0f));

            // Soft slanted volumetric cavern light shaft angling down into the valley
            if (c % 2 == 0)
            {
                ShaderMaterial beamMat = MakeMistMat(new Color(0.76f, 0.58f, 0.44f), 0.10f);
                chunk.AddChild(new MeshInstance3D
                {
                    Name = "LightShaft",
                    Mesh = new QuadMesh { Size = new Vector2(5.2f, 16.0f) },
                    MaterialOverride = beamMat,
                    Position = new Vector3(eyeSide * -2.2f, 7.6f, 10.0f),
                    RotationDegrees = new Vector3(0.0f, 0.0f, eyeSide * 18.0f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
            }
        }

        SpawnMotes(_burrowRoot, count: 44, seed: 9001, xRange: 10.5f, yMin: 1.5f, ySpan: 9.0f,
                   zMin: BurrowBackZ, zSpan: BurrowD, speed: 3.4f, loopZ: true,
                   color: new Color(1.0f, 0.90f, 0.72f), intensity: 0.42f);
    }

    // =========================================================================
    // Subtree B: True Voxel Arachne's Sanctuary + Exact Arachne's Altar
    // =========================================================================

    private void BuildSanctuaryVoxelWorld()
    {
        if (_sanctuaryRoot == null)
            return;

        var grid = new VoxelGrid(SancW, SancH, SancD, periodicZ: false)
        {
            AmbientWarm = new Color(0.94f, 0.86f, 0.78f),
            AmbientCool = new Color(0.58f, 0.56f, 0.74f),
        };
        var rng = new Random(42069);

        // 1. Sculpt organic circular amphitheater cavern (radius 15..19) + vaulted ceiling
        for (int z = 0; z < SancD; z++)
        {
            for (int x = 0; x < SancW; x++)
            {
                float dx = x - SancCX;
                float dz = z - SancCZ;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                float ang = MathF.Atan2(dx, dz);
                float noise = MathF.Sin(ang * 5.0f) * 0.9f + MathF.Cos(ang * 9.0f + dist * 0.35f) * 0.6f;

                // Front entrance archway on +Z (wide open clear of pulled-back orbit camera)
                bool frontOpen = dz > 9.0f && MathF.Abs(dx) < 8.6f;

                // Coarse Dirt arena floor (y = 0)
                grid.Set(x, 0, z, VoxelKind.CoarseDirt);

                // 4 diagonal cobweb-sealed tunnel alcoves carved into outer cliffs
                bool alcove = !frontOpen && dist > 14.5f && dist < 20.5f &&
                    (MathF.Abs(MathF.Abs(ang) - 1.15f) < 0.22f || MathF.Abs(MathF.Abs(ang) - 2.35f) < 0.22f);

                if (alcove)
                {
                    if (dist >= 15.2f && dist <= 16.4f)
                    {
                        for (int y = 1; y <= 6; y++)
                            grid.Set(x, y, z, VoxelKind.CrossCobweb);
                    }
                    for (int y = 7; y < SancH; y++)
                        grid.Set(x, y, z, PickClay(x, y, z, rng));
                    continue;
                }

                float cliffR = 14.8f + noise;
                if (!frontOpen && dist > cliffR)
                {
                    int h = Math.Min(SancH - 1, 2 + (int)MathF.Round((dist - cliffR) * 3.0f + MathF.Abs(noise) * 1.4f));
                    // Elevated perimeter cliff balcony (y = 4..5)
                    if (dist < cliffR + 2.2f && MathF.Sin(ang * 4.0f) > 0.25f)
                    {
                        for (int y = 1; y <= 4; y++)
                            grid.Set(x, y, z, PickClay(x, y, z, rng));
                        grid.Set(x, 5, z, VoxelKind.CoarseDirt);
                    }
                    else
                    {
                        for (int y = 1; y <= h; y++)
                            grid.Set(x, y, z, PickClay(x, y, z, rng));
                    }
                }

                // Vaulted dark cavern ceiling (higher over center, clear over front archway entrance)
                if (!frontOpen)
                {
                    int ceilY = 18 - (int)MathF.Max(0, (dist - 10.0f) * 0.45f);
                    for (int y = ceilY; y < SancH; y++)
                        grid.Set(x, y, z, ((x * 5 + y * 11 + z * 3) & 7) < 3 ? VoxelKind.CeilingRock : VoxelKind.BlackTerracotta);
                }
                else if (dz > 18.0f)
                {
                    // Front tunnel archway lintel overhead (y >= 14)
                    for (int y = 14; y < SancH; y++)
                        grid.Set(x, y, z, PickClay(x, y, z, rng));
                }
            }
        }

        // Drape CrossCobweb blocks only on outer archway shoulders (never blocking the orbit camera at z ~ 22)
        for (int dx = -8; dx <= 8; dx++)
        {
            if (Math.Abs(dx) < 6)
                continue;
            int drop = 2 + (Math.Abs(dx) - 6);
            for (int y = 13; y >= 13 - drop; y--)
                grid.Set(SancCX + dx, y, SancD - 2, VoxelKind.CrossCobweb);
        }

        // 2. Authentic irregular 1-4 block Brown Carpet patches dotted across the Sanctuary arena floor
        (int ox, int oz)[] carpetSpots =
        [
            (-7, 5), (-4, 8), (3, 7), (7, 4), (-9, -1), (8, -2), (-6, -7), (6, -6),
            (-2, -9), (3, -9), (-10, 3), (10, 2), (-5, 2), (5, 2), (0, 10), (-8, -4), (4, -4), (-4, -4),
        ];
        foreach ((int ox, int oz) in carpetSpots)
        {
            int cx = SancCX + ox;
            int cz = SancCZ + oz;
            if (grid.Get(cx, 1, cz) == VoxelKind.Air)
                grid.Set(cx, 1, cz, VoxelKind.BrownCarpet);
            int ex = rng.Next(2) == 0 ? 1 : -1;
            if (grid.Get(cx + ex, 1, cz) == VoxelKind.Air)
                grid.Set(cx + ex, 1, cz, VoxelKind.BrownCarpet);
            if (rng.Next(2) == 0)
            {
                int ez = rng.Next(2) == 0 ? 1 : -1;
                if (grid.Get(cx, 1, cz + ez) == VoxelKind.Air)
                    grid.Set(cx, 1, cz + ez, VoxelKind.BrownCarpet);
            }
        }

        // 3. 6 Multi-block Giant Brown Mushrooms around the Sanctuary cliffs
        float[] mushAngles = [-2.40f, -1.65f, -0.95f, 0.95f, 1.65f, 2.40f];
        for (int i = 0; i < mushAngles.Length; i++)
        {
            float a = mushAngles[i] + MathF.PI;
            int mx = SancCX + (int)MathF.Round(MathF.Sin(a) * 12.6f);
            int mz = SancCZ + (int)MathF.Round(MathF.Cos(a) * 12.6f);
            int my = 5 + (i % 3) * 2;
            PlaceGiantMushroom(grid, mx, my, mz, large: i % 2 == 0);
        }

        // 4. 8 Suspended End Stone + Coal Ore + CrossCobweb egg-sac clusters
        for (int i = 0; i < 8; i++)
        {
            float a = MathF.PI + (-2.6f + i * (5.2f / 7.0f));
            int ex = SancCX + (int)MathF.Round(MathF.Sin(a) * 12.2f);
            int ez = SancCZ + (int)MathF.Round(MathF.Cos(a) * 12.2f);
            PlaceEggSacCluster(grid, ex, 10 + (i % 3), ez, rng);
        }

        // 5. 6 Cobblestone Wall Torch Posts around the Sanctuary arena perimeter
        (int tx, int tz)[] torches =
        [
            (-10, 6), (10, 6), (-11, -3), (11, -3), (-7, -10), (7, -10),
        ];
        var torchWorld = new List<Vector3>();
        foreach ((int ox, int oz) in torches)
        {
            int tx = SancCX + ox;
            int tz = SancCZ + oz;
            grid.Set(tx, 1, tz, VoxelKind.Cobblestone);
            grid.Set(tx, 2, tz, VoxelKind.CobbleWall);
            grid.Set(tx, 3, tz, VoxelKind.Torch);
            grid.Lights.Add(new VoxelPointLight(
                new Vector3(tx + 0.5f, 3.7f, tz + 0.5f),
                new Color(1.0f, 0.56f, 0.18f),
                Radius: 11.5f,
                Intensity: 0.90f));
            torchWorld.Add(new Vector3(ox + 0.5f, 3.55f, oz + 0.5f));
        }

        // 6. EXACT Block-for-Block Arachne's Altar centered at (SancCX, 1, SancCZ) -> world (0, 1, 0)
        BuildExactArachnesAltar(grid, SancCX, 1, SancCZ);

        // Gentle warm-pale ritual underglow above the Altar deck
        grid.Lights.Add(new VoxelPointLight(
            new Vector3(SancCX + 0.5f, 4.2f, SancCZ + 0.5f),
            new Color(0.95f, 0.92f, 0.65f),
            Radius: 9.5f,
            Intensity: 0.44f));

        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(sanctuary: true);
        grid.BuildSlice(0, SancD, _sanctuaryRoot, new Vector3(SancCX + 0.5f, 1.0f, SancCZ + 0.5f), mats);

        for (int i = 0; i < torchWorld.Count; i++)
            AttachTorchHalo(_sanctuaryRoot, torchWorld[i], i * 1.6f);

        // Subtle volumetric light beam angling gently onto Arachne's Altar
        ShaderMaterial altarBeamMat = MakeMistMat(new Color(0.96f, 0.88f, 0.66f), 0.11f);
        _sanctuaryRoot.AddChild(new MeshInstance3D
        {
            Name = "AltarLightShaft",
            Mesh = new QuadMesh { Size = new Vector2(7.0f, 17.0f) },
            MaterialOverride = altarBeamMat,
            Position = new Vector3(-0.8f, 8.2f, -0.4f),
            RotationDegrees = new Vector3(0.0f, 0.0f, 14.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _altarAuraMat = MakeAddMat(new Color(0.98f, 0.92f, 0.62f), 0.24f, falloff: 2.0f, billboard: false);
        _sanctuaryRoot.AddChild(new MeshInstance3D
        {
            Name = "AltarAura",
            Mesh = new QuadMesh { Size = new Vector2(7.5f, 7.5f) },
            MaterialOverride = _altarAuraMat,
            Position = new Vector3(0.0f, 2.08f, 0.0f),
            RotationDegrees = new Vector3(-90.0f, 0.0f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        SpawnMotes(_sanctuaryRoot, count: 36, seed: 7777, xRange: 13.0f, yMin: 1.4f, ySpan: 9.0f,
                   zMin: -12.0f, zSpan: 22.0f, speed: 0.0f, loopZ: false,
                   color: new Color(1.0f, 0.93f, 0.78f), intensity: 0.44f);
    }

    /// <summary>逐格还原 hypixelskyblock.minecraft.wiki 的 Arachne's Altar 结构。</summary>
    private static void BuildExactArachnesAltar(VoxelGrid grid, int cx, int baseY, int cz)
    {
        // 5x5 raised deck (y = baseY, baseY + 1) with Chiseled Quartz cross inlay
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                bool isCross = dx == 0 || dz == 0;
                grid.Set(cx + dx, baseY, cz + dz, VoxelKind.EndStoneBrick);
                grid.Set(cx + dx, baseY + 1, cz + dz, isCross ? VoxelKind.ChiseledQuartz : VoxelKind.EndStoneBrick);
            }
        }

        // 4 cardinal 3-wide, 2-step real L-shaped End Stone Brick staircases
        for (int d = -1; d <= 1; d++)
        {
            // South (+Z) and North (-Z)
            grid.Set(cx + d, baseY, cz + 4, VoxelKind.EndBrickStairN);
            grid.Set(cx + d, baseY, cz + 3, VoxelKind.EndStoneBrick);
            grid.Set(cx + d, baseY + 1, cz + 3, VoxelKind.EndBrickStairN);

            grid.Set(cx + d, baseY, cz - 4, VoxelKind.EndBrickStairS);
            grid.Set(cx + d, baseY, cz - 3, VoxelKind.EndStoneBrick);
            grid.Set(cx + d, baseY + 1, cz - 3, VoxelKind.EndBrickStairS);

            // East (+X) and West (-X)
            grid.Set(cx + 4, baseY, cz + d, VoxelKind.EndBrickStairW);
            grid.Set(cx + 3, baseY, cz + d, VoxelKind.EndStoneBrick);
            grid.Set(cx + 3, baseY + 1, cz + d, VoxelKind.EndBrickStairW);

            grid.Set(cx - 4, baseY, cz + d, VoxelKind.EndBrickStairE);
            grid.Set(cx - 3, baseY, cz + d, VoxelKind.EndStoneBrick);
            grid.Set(cx - 3, baseY + 1, cz + d, VoxelKind.EndBrickStairE);
        }

        // Tight sculpted 4 upturned diagonal End Stone corner fangs (matches File:Arachne_Altar.png)
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                // y = 0: solid corner base
                grid.Set(cx + sx * 2, baseY + 0, cz + sz * 3, VoxelKind.EndStone);
                grid.Set(cx + sx * 3, baseY + 0, cz + sz * 2, VoxelKind.EndStone);
                grid.Set(cx + sx * 3, baseY + 0, cz + sz * 3, VoxelKind.EndStone);

                // y = 1: leave authentic 1-block notch at (3, 3)
                grid.Set(cx + sx * 2, baseY + 1, cz + sz * 3, VoxelKind.EndStone);
                grid.Set(cx + sx * 3, baseY + 1, cz + sz * 2, VoxelKind.EndStone);

                // y = 2: wide claw collar
                grid.Set(cx + sx * 2, baseY + 2, cz + sz * 2, VoxelKind.EndStone);
                grid.Set(cx + sx * 2, baseY + 2, cz + sz * 3, VoxelKind.EndStone);
                grid.Set(cx + sx * 3, baseY + 2, cz + sz * 2, VoxelKind.EndStone);
                grid.Set(cx + sx * 3, baseY + 2, cz + sz * 3, VoxelKind.EndStone);

                // y = 3: tapered fang shoulder
                grid.Set(cx + sx * 2, baseY + 3, cz + sz * 3, VoxelKind.EndStone);
                grid.Set(cx + sx * 3, baseY + 3, cz + sz * 2, VoxelKind.EndStone);
                grid.Set(cx + sx * 3, baseY + 3, cz + sz * 3, VoxelKind.EndStone);

                // y = 4..6: proud upward corner fang tip
                grid.Set(cx + sx * 3, baseY + 4, cz + sz * 3, VoxelKind.EndStone);
                grid.Set(cx + sx * 3, baseY + 5, cz + sz * 3, VoxelKind.EndStone);
                grid.Set(cx + sx * 3, baseY + 6, cz + sz * 3, VoxelKind.EndStone);
            }
        }

        // 4 small pale square summoning pedestals + central dark metallic Anvil
        grid.Set(cx, baseY + 2, cz - 2, VoxelKind.Pedestal);
        grid.Set(cx, baseY + 2, cz + 2, VoxelKind.Pedestal);
        grid.Set(cx - 2, baseY + 2, cz, VoxelKind.Pedestal);
        grid.Set(cx + 2, baseY + 2, cz, VoxelKind.Pedestal);
        grid.Set(cx, baseY + 2, cz, VoxelKind.Anvil);
    }

    // =========================================================================
    // Voxel Prop Helpers
    // =========================================================================

    private static VoxelKind PickClay(int x, int y, int z, Random rng)
    {
        int h = (x * 73856093 ^ y * 19349663 ^ z * 83492791) & 255;
        return h < 68 ? VoxelKind.BrownTerracotta : VoxelKind.BlackTerracotta;
    }

    private static void PlaceGiantMushroom(VoxelGrid grid, int cx, int capY, int cz, bool large)
    {
        // Pale 1x1 mushroom stem column underneath
        grid.Set(cx, capY - 2, cz, VoxelKind.MushroomStem);
        grid.Set(cx, capY - 1, cz, VoxelKind.MushroomStem);

        int r = large ? 2 : 1;
        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                if (large && Math.Abs(dx) == 2 && Math.Abs(dz) == 2)
                    continue; // rounded corners for 5x5 Minecraft Giant Brown Mushroom
                grid.Set(cx + dx, capY, cz + dz, VoxelKind.MushroomCap);
            }
        }
    }

    private static void PlaceEggSacCluster(VoxelGrid grid, int cx, int cy, int cz, Random rng)
    {
        // Irregular pale yellowish-green End Stone cluster + occasional Coal Ore speckle
        grid.Set(cx, cy, cz, VoxelKind.EndStone);
        grid.Set(cx, cy + 1, cz, VoxelKind.EndStone);
        grid.Set(cx + 1, cy, cz, VoxelKind.EndStone);
        grid.Set(cx - 1, cy + 1, cz, rng.Next(4) == 0 ? VoxelKind.CoalOre : VoxelKind.EndStone);
        grid.Set(cx, cy, cz + 1, VoxelKind.EndStone);
        if (rng.Next(2) == 0)
            grid.Set(cx, cy - 1, cz, VoxelKind.EndStone);

        // Wrap underneath and beside with authentic crossed-X Minecraft Cobweb voxel blocks
        grid.Set(cx, cy - 2, cz, VoxelKind.CrossCobweb);
        grid.Set(cx + 1, cy - 1, cz, VoxelKind.CrossCobweb);
        grid.Set(cx - 1, cy, cz, VoxelKind.CrossCobweb);
        grid.Set(cx, cy - 1, cz + 1, VoxelKind.CrossCobweb);
        if (rng.Next(2) == 0)
            grid.Set(cx + 1, cy - 2, cz, VoxelKind.CrossCobweb);
        if (rng.Next(2) == 0)
            grid.Set(cx, cy - 3, cz, VoxelKind.CrossCobweb);
    }

    private void AttachTorchHalo(Node3D parent, Vector3 pos, float phase)
    {
        ShaderMaterial mat = MakeAddMat(new Color(1.0f, 0.56f, 0.18f), 0.92f, falloff: 2.2f, billboard: true);
        var halo = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(4.2f, 4.2f) },
            MaterialOverride = mat,
            Position = pos,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(halo);
        _torchFlames.Add(new TorchFlame
        {
            Halo = halo,
            Material = mat,
            BaseIntensity = 0.92f,
            Phase = phase,
        });
    }

    private void AttachSpiderEyes(Node3D parent, Vector3 pos)
    {
        ShaderMaterial eyeMat = MakeAddMat(new Color(1.0f, 0.12f, 0.10f), 0.65f, falloff: 2.6f, billboard: true);
        var q = new QuadMesh { Size = new Vector2(0.18f, 0.18f) };
        parent.AddChild(new MeshInstance3D { Mesh = q, MaterialOverride = eyeMat, Position = pos + new Vector3(-0.18f, 0, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        parent.AddChild(new MeshInstance3D { Mesh = q, MaterialOverride = eyeMat, Position = pos + new Vector3(0.18f, 0, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private void SpawnMotes(
        Node3D parent, int count, int seed, float xRange, float yMin, float ySpan,
        float zMin, float zSpan, float speed, bool loopZ, Color color, float intensity)
    {
        var rng = new Random(seed);
        var quad = new QuadMesh { Size = new Vector2(0.20f, 0.20f) };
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
                Speed = speed + (loopZ ? (float)(rng.NextDouble() * 2.4) : 0.0f),
                Phase = (float)(rng.NextDouble() * Math.Tau),
                SwayAmp = 0.30f + (float)(rng.NextDouble() * 0.50),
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
