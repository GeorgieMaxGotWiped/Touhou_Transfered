using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 第二面「末地最底层 ~ Dragon's Nest」真体素 Minecraft 风 + 东方新作级（TH14–TH20 .STD 管线）3D 背景：
///   • 道中 / 道中 Boss（End Stone Protector）：The End —— 32×20×144 循环无缝体素峡谷，
///     淡黄末地石阶梯地形与紫色陶瓦/紫羊毛蜿蜒主径、巨型黑曜石尖刺与发光紫晶脉、
///     头顶敞开星空虚空天幕、以及石砖+黑曜石烈焰火盆柱。
///   • 关底 Boss（Ender Dragon）：Dragon's Nest —— 56×26×56 凹陷穹顶竞技场，
///     外圈阶梯末地石台地、内圈灰石同心圆地面、6 根黑曜石水晶柱与动态旋转 3D 末影水晶、
///     后排两座淡末地石尖塔、前侧 Dragon's Gate 巨门，以及正中 1:1 还原的 Dragon's Altar：
///     5 格宽三阶 L 形石砖楼梯、双侧发光紫玻璃斜槽、8 枚嵌眼末地传送门框架、
///     四道弧形黑曜石+紫玻璃拱肋与悬浮巨型黑曜石紫晶龙蛋。
/// </summary>
public partial class Stage2End3DBackground : Node2D
{
    private const string EndTexDir = "backgrounds/stage2/end3d/";
    private const string Stage1TexDir = "backgrounds/stage1/burrow3d/";

    // The End periodic voxel grid (6 chunks x 24 blocks = 144)
    private const int EndW = 32;
    private const int EndH = 20;
    private const int EndD = 144;
    private const int ChunkCount = 6;
    private const int ChunkLen = EndD / ChunkCount; // 24
    private const float EndHalfW = EndW * 0.5f;     // 16
    private const float EndBackZ = -114.0f;
    private const float EndFrontZ = EndBackZ + EndD; // +30
    private const float BaseScrollSpeed = 7.6f;

    // Dragon's Nest amphitheater arena (half = 32, keeps radius=26.5 high-angle camera cleanly inside!)
    private const int NestW = 64;
    private const int NestH = 28;
    private const int NestD = 64;
    private const int NestCX = 32;
    private const int NestCZ = 32;
    private const float NestDockZ = -62.0f;

    // Two-tone End cosmic indigo fog
    private static readonly Color FogEndLow = new(0.035f, 0.027f, 0.102f, 1.0f);       // #09071a
    private static readonly Color FogEndHigh = new(0.047f, 0.043f, 0.149f, 1.0f);      // #0c0b26
    private static readonly Color FogMidBossLow = new(0.078f, 0.031f, 0.149f, 1.0f);   // #140826
    private static readonly Color FogMidBossHigh = new(0.118f, 0.047f, 0.220f, 1.0f);  // #1e0c38
    private static readonly Color FogNestLow = new(0.035f, 0.024f, 0.078f, 1.0f);      // #090614
    private static readonly Color FogNestHigh = new(0.075f, 0.031f, 0.141f, 1.0f);     // #130824
    private static readonly Vector2 DefaultFogEnd = new(28.0f, 88.0f);
    private static readonly Vector2 DefaultFogNest = new(32.0f, 86.0f);

    private SubViewport? _viewport;
    private TextureRect? _display;
    private ColorRect? _transitionVeil;
    private ShaderMaterial? _transitionVeilMat;
    private Godot.Environment? _environment;
    private Camera3D? _camera;
    private Node3D? _theEndRoot;
    private Node3D? _nestRoot;
    private MeshInstance3D? _skyBackdrop;
    private ShaderMaterial? _skyMat;
    private ShaderMaterial? _mistMatFar;
    private ShaderMaterial? _mistMatNear;
    private ShaderMaterial? _eggAuraMat;

    private readonly List<Node3D> _endChunks = new();
    private readonly List<FlameHalo> _flameHalos = new();
    private readonly List<EndCrystalNode> _endCrystals = new();
    private readonly List<DustMote> _dustMotes = new();
    private readonly List<ShaderMaterial> _fogMaterials = new();
    private readonly List<ShaderMaterial> _addMaterials = new();

    private Shader? _opaqueShader;
    private Shader? _alphaShader;
    private Shader? _addShader;

    private Texture2D _texEndStone = null!;
    private Texture2D _texEndBricks = null!;
    private Texture2D _texCobble = null!;
    private Texture2D _texObsidian = null!;
    private Texture2D _texPurpleClay = null!;
    private Texture2D _texPurpleWool = null!;
    private Texture2D _texPurpleGlass = null!;
    private Texture2D _texStoneBrick = null!;
    private Texture2D _texSmoothStone = null!;
    private Texture2D _texPortalFrame = null!;
    private Texture2D _texFire = null!;
    private Texture2D _texSky = null!;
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

    private bool _inNest;
    private bool _transitioning;
    private float _transitionT;
    private float _transitionDuration = 4.5f;
    private Vector3 _transStartPos;
    private Vector3 _transStartTarget;
    private Vector2 _transStartFogRange = DefaultFogEnd;
    private Color _transStartFogLow = FogEndLow;
    private Color _transStartFogHigh = FogEndHigh;
    private Vector2 _currentFog = DefaultFogEnd;
    private Color _currentFogLow = FogEndLow;
    private Color _currentFogHigh = FogEndHigh;

    public bool InNest => _inNest;

    private sealed class FlameHalo
    {
        public required MeshInstance3D Halo;
        public required ShaderMaterial Material;
        public float BaseIntensity;
        public float Phase;
    }

    private sealed class EndCrystalNode
    {
        public required Node3D Pivot;
        public required MeshInstance3D Inner;
        public required MeshInstance3D Outer;
        public Vector3 BasePos;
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
            Name = "Stage2EndViewport",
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
            BackgroundColor = FogEndLow,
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

        // Starry cosmic End void sky backdrop (visible through open sky in The End)
        _skyMat = new ShaderMaterial { Shader = _opaqueShader };
        _skyMat.SetShaderParameter("albedo_tex", _texSky);
        _skyMat.SetShaderParameter("tint_color", Colors.White);
        _skyMat.SetShaderParameter("fog_color", FogEndHigh);
        _skyMat.SetShaderParameter("fog_color_high", FogEndHigh);
        _skyMat.SetShaderParameter("fog_start", 250.0f);
        _skyMat.SetShaderParameter("fog_end", 320.0f);
        _skyMat.SetShaderParameter("brightness", 1.00f);
        _skyBackdrop = new MeshInstance3D
        {
            Name = "EndVoidSky",
            Mesh = new QuadMesh { Size = new Vector2(185.0f, 150.0f) },
            MaterialOverride = _skyMat,
            Position = new Vector3(0.0f, 16.0f, -155.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _camera.AddChild(_skyBackdrop);

        // Layered drifting indigo-violet void mist ribbons
        _mistMatFar = MakeMistMat(new Color(0.42f, 0.24f, 0.72f), 0.22f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "EndMistFar",
            Mesh = new QuadMesh { Size = new Vector2(64.0f, 18.0f) },
            MaterialOverride = _mistMatFar,
            Position = new Vector3(0.0f, 2.0f, -42.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _mistMatNear = MakeMistMat(new Color(0.56f, 0.30f, 0.80f), 0.11f);
        _camera.AddChild(new MeshInstance3D
        {
            Name = "EndMistNear",
            Mesh = new QuadMesh { Size = new Vector2(38.0f, 9.5f) },
            MaterialOverride = _mistMatNear,
            Position = new Vector3(0.0f, -2.4f, -22.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _theEndRoot = new Node3D { Name = "TheEnd" };
        _viewport.AddChild(_theEndRoot);
        BuildTheEndVoxelWorld();

        _nestRoot = new Node3D { Name = "DragonsNest", Visible = false };
        _viewport.AddChild(_nestRoot);
        BuildDragonNestVoxelWorld();

        _display = new TextureRect
        {
            Name = "Stage2EndDisplay",
            Texture = _viewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = new Vector2(width, height),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_display);

        _transitionVeilMat = VoxelGrid.CreateTransitionMistMaterial(new Color(0.42f, 0.18f, 0.56f));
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

        ApplyFog(DefaultFogEnd.X, DefaultFogEnd.Y, FogEndLow, FogEndHigh);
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

        float moodTarget = _midBossMood && !_inNest ? 1.0f : 0.0f;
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
                if (_theEndRoot != null) _theEndRoot.Visible = true;
                if (_nestRoot != null) _nestRoot.Visible = false;
                _scrollZ = (_scrollZ + BaseScrollSpeed * Math.Max(1.2, _speedMultiplier) * dt) % EndD;
                for (int i = 0; i < _endChunks.Count; i++)
                {
                    float z = EndBackZ + i * ChunkLen + (float)_scrollZ;
                    while (z >= EndFrontZ)
                        z -= EndD;
                    _endChunks[i].Position = new Vector3(0.0f, 0.0f, z);
                }
            }
            else
            {
                if (_theEndRoot != null) _theEndRoot.Visible = false;
                if (_nestRoot != null)
                {
                    _nestRoot.Visible = true;
                    float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                    float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                    _nestRoot.Position = new Vector3(0.0f, 0.0f, Mathf.Lerp(-38.0f, 0.0f, arrive));
                }
            }

            float baseStart = Mathf.Lerp(_transStartFogRange.X, DefaultFogNest.X, colorEase);
            float baseEnd = Mathf.Lerp(_transStartFogRange.Y, DefaultFogNest.Y, colorEase);
            Color fogLow = _transStartFogLow.Lerp(FogNestLow, colorEase);
            Color fogHigh = _transStartFogHigh.Lerp(FogNestHigh, colorEase);
            ApplyFog(
                Mathf.Lerp(baseStart, 4.0f, veil),
                Mathf.Lerp(baseEnd, 22.0f, veil),
                fogLow, fogHigh);
            _skyMat?.SetShaderParameter("brightness", Mathf.Lerp(1.0f, 0.35f, colorEase));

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
                _inNest = true;
                if (_theEndRoot != null) _theEndRoot.Visible = false;
                if (_nestRoot != null)
                {
                    _nestRoot.Visible = true;
                    _nestRoot.Position = Vector3.Zero;
                }
                if (_transitionVeil != null) _transitionVeil.Visible = false;
                _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
                ApplyFog(DefaultFogNest.X, DefaultFogNest.Y, FogNestLow, FogNestHigh);
            }
        }
        else if (!_inNest)
        {
            _scrollZ = (_scrollZ + BaseScrollSpeed * _speedMultiplier * dt) % EndD;
            for (int i = 0; i < _endChunks.Count; i++)
            {
                float z = EndBackZ + i * ChunkLen + (float)_scrollZ;
                while (z >= EndFrontZ)
                    z -= EndD;
                _endChunks[i].Position = new Vector3(0.0f, 0.0f, z);
            }

            ApplyFog(
                DefaultFogEnd.X - _midBossBlend * 2.0f,
                DefaultFogEnd.Y - _midBossBlend * 8.0f,
                FogEndLow.Lerp(FogMidBossLow, _midBossBlend),
                FogEndHigh.Lerp(FogMidBossHigh, _midBossBlend));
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

    public void TransitionToNest(float seconds)
    {
        if (_inNest && !_transitioning)
            return;

        if (seconds <= 0.01f)
        {
            _inNest = true;
            _transitioning = false;
            if (_theEndRoot != null) _theEndRoot.Visible = false;
            if (_nestRoot != null)
            {
                _nestRoot.Visible = true;
                _nestRoot.Position = Vector3.Zero;
            }
            if (_transitionVeil != null) _transitionVeil.Visible = false;
            _transitionVeilMat?.SetShaderParameter("veil", 0.0f);
            _skyMat?.SetShaderParameter("brightness", 0.35f);
            ApplyFog(DefaultFogNest.X, DefaultFogNest.Y, FogNestLow, FogNestHigh);
            UpdateCameraAndEffects();
            return;
        }

        _transitioning = true;
        _transitionT = 0.0f;
        _transitionDuration = seconds;
        _transStartFogRange = _currentFog;
        _transStartFogLow = _currentFogLow;
        _transStartFogHigh = _currentFogHigh;

        if (_nestRoot != null)
            _nestRoot.Visible = false;

        GetEndCameraPose((float)_elapsed, out _transStartPos, out _transStartTarget, out _);
    }

    private static float CanyonCenterX(float z)
    {
        float p = z * (MathF.Tau / EndD);
        return EndHalfW + 2.2f * MathF.Sin(p * 2.0f) + 0.9f * MathF.Cos(p * 3.0f);
    }

    private void GetEndCameraPose(float t, out Vector3 pos, out Vector3 target, out float roll)
    {
        float gridZ = Mathf.PosMod(15.5f - (float)_scrollZ - EndBackZ, EndD);
        float aheadZ = Mathf.PosMod(gridZ - 24.0f, EndD);
        float trackX = (CanyonCenterX(gridZ) - EndHalfW) * 0.44f;
        float lookX = (CanyonCenterX(aheadZ) - EndHalfW) * 0.56f;

        float diveU = Mathf.Clamp(t / 4.5f, 0.0f, 1.0f);
        Vector3 cruisePos = new(trackX, 9.0f + _midBossBlend * 0.8f, 16.0f);
        Vector3 cruiseTarget = new(lookX, 2.0f + _midBossBlend * 0.5f, -11.5f);

        Vector3 basePos = EvaluateHermite(
            new Vector3(trackX * 0.5f, 12.8f, 18.5f), new Vector3(0.0f, -4.0f, -1.5f),
            cruisePos, Vector3.Zero, diveU);
        Vector3 baseTarget = EvaluateHermite(
            new Vector3(lookX * 0.5f, 3.0f, -14.0f), new Vector3(0.0f, -1.0f, 2.0f),
            cruiseTarget, Vector3.Zero, diveU);

        float weave = Mathf.Sin(t * 0.34f);
        float weaveVel = Mathf.Cos(t * 0.34f);
        float bob = Mathf.Sin(t * 0.68f) * 0.28f;

        pos = basePos + new Vector3(1.1f * weave, bob, 0.0f);
        target = baseTarget + new Vector3(0.4f * weave, 0.0f, 0.0f);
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
                GetEndCameraPose(t, out Vector3 pos, out Vector3 target, out float roll);
                float lift = Smootherstep(0.0f, swapU, u);
                pos += new Vector3(0.0f, lift * 1.4f, 0.0f);
                target += new Vector3(0.0f, lift * 0.8f, 0.0f);
                _camera.LookAtFromPosition(pos, target, new Vector3(Mathf.Sin(roll), Mathf.Cos(roll), 0.0f));
            }
            else
            {
                float v = Mathf.Clamp((u - swapU) / (1.0f - swapU), 0.0f, 1.0f);
                float arrive = 1.0f - MathF.Pow(1.0f - v, 3.0f);
                float orbitAngle = 0.20f * Mathf.Sin(t * 0.20f);
                Vector3 endPos = new(Mathf.Sin(orbitAngle) * 26.5f, 14.8f + 0.35f * Mathf.Sin(t * 0.32f), Mathf.Cos(orbitAngle) * 26.5f);
                Vector3 endTarget = new(0.0f, 5.4f, -2.0f);
                float endRoll = -0.010f * Mathf.Sin(t * 0.26f);

                Vector3 entryPos = endPos + new Vector3(0.0f, -1.8f, -5.0f);
                Vector3 entryTarget = endTarget + new Vector3(0.0f, 1.0f, 0.0f);
                Vector3 pos = entryPos.Lerp(endPos, arrive);
                Vector3 target = entryTarget.Lerp(endTarget, arrive);
                float roll = Mathf.Lerp(0.0f, endRoll, arrive);
                _camera.LookAtFromPosition(pos, target, new Vector3(Mathf.Sin(roll), Mathf.Cos(roll), 0.0f));
            }
        }
        else if (!_inNest)
        {
            GetEndCameraPose(t, out Vector3 pos, out Vector3 target, out float roll);
            _camera.LookAtFromPosition(pos, target, new Vector3(Mathf.Sin(roll), Mathf.Cos(roll), 0.0f));
        }
        else
        {
            float angle = 0.20f * Mathf.Sin(t * 0.20f);
            float radius = 26.5f;
            float y = 14.8f + 0.35f * Mathf.Sin(t * 0.32f);
            Vector3 pos = new(Mathf.Sin(angle) * radius, y, Mathf.Cos(angle) * radius);
            Vector3 target = new(0.0f, 5.4f, -2.0f);
            float roll = -0.010f * Mathf.Sin(t * 0.26f);
            _camera.LookAtFromPosition(pos, target, new Vector3(Mathf.Sin(roll), Mathf.Cos(roll), 0.0f));
        }

        if (_mistMatFar != null)
            _mistMatFar.SetShaderParameter("uv_offset", new Vector2(t * 0.016f, Mathf.Sin(t * 0.22f) * 0.02f));
        if (_mistMatNear != null)
            _mistMatNear.SetShaderParameter("uv_offset", new Vector2(-t * 0.028f, Mathf.Cos(t * 0.27f) * 0.02f));

        for (int i = 0; i < _flameHalos.Count; i++)
        {
            FlameHalo f = _flameHalos[i];
            float flick = 0.88f + 0.12f * Mathf.Sin(t * 7.8f + f.Phase) + 0.06f * Mathf.Sin(t * 16.9f + f.Phase * 2.1f);
            f.Material.SetShaderParameter("intensity", f.BaseIntensity * flick);
            float s = 0.94f + 0.08f * flick;
            f.Halo.Scale = new Vector3(s, s, s);
        }

        // Spinning 3D End Crystals perched atop Obsidian Spikes
        for (int i = 0; i < _endCrystals.Count; i++)
        {
            EndCrystalNode c = _endCrystals[i];
            float bob = Mathf.Sin(t * 2.2f + c.Phase) * 0.32f;
            c.Pivot.Position = c.BasePos + new Vector3(0.0f, bob, 0.0f);
            c.Inner.Rotation = new Vector3(t * 1.1f + c.Phase, t * 1.6f, t * 0.7f);
            c.Outer.Rotation = new Vector3(-t * 0.65f, t * 1.25f + c.Phase, t * 0.45f);
        }

        if (_eggAuraMat != null)
            _eggAuraMat.SetShaderParameter("intensity", 0.38f + 0.12f * Mathf.Sin(t * 1.6f));

        for (int i = 0; i < _dustMotes.Count; i++)
        {
            DustMote m = _dustMotes[i];
            float x = m.BasePos.X + Mathf.Sin(t * 0.8f + m.Phase) * m.SwayAmp;
            float y = m.BasePos.Y + Mathf.Cos(t * 0.6f + m.Phase * 1.3f) * 0.40f;
            float z = m.LoopZ
                ? Mathf.PosMod(m.BasePos.Z + t * m.Speed - m.MinZ, m.SpanZ) + m.MinZ
                : m.BasePos.Z + Mathf.Sin(t * 0.42f + m.Phase * 0.7f) * 0.6f;
            m.Mesh.Position = new Vector3(x, y, z);
        }
    }

    private void ApplyFog(float start, float end, Color low, Color high)
    {
        _currentFog = new Vector2(start, end);
        _currentFogLow = low;
        _currentFogHigh = high;
        if (_environment != null)
            _environment.BackgroundColor = low.Lerp(high, 0.50f);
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
    // Texture Loading (Crisp Single-Block Pixel Art + Mipmaps)
    // =========================================================================

    private void LoadTextures()
    {
        _texEndStone = LoadPlainTexture(Stage1TexDir + "endstone_block.png");
        _texEndBricks = LoadPlainTexture(Stage1TexDir + "endstone_bricks.png");
        _texCobble = LoadPlainTexture(Stage1TexDir + "cobblestone.png");
        _texMist = LoadPlainTexture(Stage1TexDir + "cavern_mist.png");

        _texObsidian = LoadPlainTexture(EndTexDir + "obsidian.png");
        _texPurpleClay = LoadPlainTexture(EndTexDir + "purple_terracotta.png");
        _texPurpleWool = LoadPlainTexture(EndTexDir + "purple_wool.png");
        _texPurpleGlass = LoadPlainTexture(EndTexDir + "purple_glass.png");
        _texStoneBrick = LoadPlainTexture(EndTexDir + "stone_bricks.png");
        _texSmoothStone = LoadPlainTexture(EndTexDir + "smooth_stone.png");
        _texPortalFrame = LoadPlainTexture(EndTexDir + "end_portal_frame.png");
        _texFire = LoadPlainTexture(EndTexDir + "fire_block.png");
        _texSky = LoadPlainTexture(EndTexDir + "end_void_sky.png");
    }

    private static Texture2D LoadPlainTexture(string relativePath)
    {
        Image? img = AssetLibrary.LoadImage(relativePath);
        if (img == null)
        {
            var fallback = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
            fallback.Fill(new Color(0.18f, 0.12f, 0.28f));
            return ImageTexture.CreateFromImage(fallback);
        }
        if (img.IsCompressed())
            img.Decompress();
        img.Convert(Image.Format.Rgba8);
        if (!img.HasMipmaps())
            img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private Dictionary<VoxelKind, Material> BuildMaterialTable(bool nest)
    {
        float f = nest ? 1.05f : 1.00f;
        Material matEnd = MakeOpaqueMat(_texEndStone, new Color(0.98f, 0.99f, 0.86f), 0.72f * f);
        Material matEndBrick = MakeOpaqueMat(_texEndBricks, new Color(0.98f, 0.99f, 0.88f), 0.74f * f);
        Material matObsidian = MakeOpaqueMat(_texObsidian, new Color(0.92f, 0.86f, 1.0f), 0.90f * f);
        Material matPurpleClay = MakeOpaqueMat(_texPurpleClay, Colors.White, 0.76f * f);
        Material matPurpleWool = MakeOpaqueMat(_texPurpleWool, Colors.White, 0.76f * f);
        Material matPurpleGlass = MakeOpaqueMat(_texPurpleGlass, new Color(0.76f, 0.42f, 1.0f), 0.72f);
        Material matMagentaGlass = MakeOpaqueMat(_texPurpleGlass, new Color(0.88f, 0.40f, 1.0f), 0.82f);
        Material matStoneBrick = MakeOpaqueMat(_texStoneBrick, Colors.White, 0.76f * f);
        Material matSmoothStone = MakeOpaqueMat(_texSmoothStone, Colors.White, 0.70f * f);
        Material matCobble = MakeOpaqueMat(_texCobble, Colors.White, 0.70f * f);
        Material matPortal = MakeOpaqueMat(_texPortalFrame, Colors.White, 0.90f);
        Material matFire = MakeAlphaMat(_texFire, new Color(1.0f, 0.96f, 0.86f, 1.0f), 1.12f, 0.12f, 0.48f);

        return new Dictionary<VoxelKind, Material>
        {
            [VoxelKind.EndStone] = matEnd,
            [VoxelKind.EndStoneBrick] = matEndBrick,
            [VoxelKind.Obsidian] = matObsidian,
            [VoxelKind.PurpleTerracotta] = matPurpleClay,
            [VoxelKind.PurpleWool] = matPurpleWool,
            [VoxelKind.PurpleGlass] = matPurpleGlass,
            [VoxelKind.MagentaGlass] = matMagentaGlass,
            [VoxelKind.StoneBrick] = matStoneBrick,
            [VoxelKind.StoneBrickSlab] = matStoneBrick,
            [VoxelKind.StoneBrickStairN] = matStoneBrick,
            [VoxelKind.StoneBrickStairS] = matStoneBrick,
            [VoxelKind.StoneBrickStairE] = matStoneBrick,
            [VoxelKind.StoneBrickStairW] = matStoneBrick,
            [VoxelKind.SmoothStone] = matSmoothStone,
            [VoxelKind.Cobblestone] = matCobble,
            [VoxelKind.EndPortalFrame] = matPortal,
            [VoxelKind.BrazierFire] = matFire,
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
        mat.SetShaderParameter("fog_height_high", 18.0f);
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
        mat.SetShaderParameter("fog_height_high", 18.0f);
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
        mat.SetShaderParameter("fog_end", 145.0f);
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
    // Subtree A: The End (32 x 20 x 144 Periodic Starry Obsidian Valley)
    // =========================================================================

    private void BuildTheEndVoxelWorld()
    {
        if (_theEndRoot == null)
            return;

        var grid = new VoxelGrid(EndW, EndH, EndD, periodicZ: true)
        {
            AmbientWarm = new Color(0.84f, 0.80f, 0.90f),
            AmbientCool = new Color(0.56f, 0.50f, 0.78f),
        };
        var rng = new Random(20262001);
        var floorH = new int[EndW, EndD];

        // 1. Winding End Stone ridges + Purple Terracotta/Wool trails + flanking jagged Obsidian cliffs (open starry sky!)
        for (int z = 0; z < EndD; z++)
        {
            float cx = CanyonCenterX(z);
            float p = z * (MathF.Tau / EndD);
            float halfFloor = 6.8f + 1.1f * MathF.Sin(p * 4.0f);

            for (int x = 0; x < EndW; x++)
            {
                float d = MathF.Abs(x - cx);
                float n = MathF.Sin(x * 0.68f + p * 5.0f) * MathF.Cos(x * 0.44f - p * 3.0f);

                int fh = 1;
                if (d > halfFloor - 1.4f + n * 0.7f) fh = 2;
                if (d > halfFloor + 1.4f + n * 0.7f) fh = 3;
                floorH[x, z] = fh;

                for (int y = 0; y < fh; y++)
                {
                    VoxelKind kind = VoxelKind.EndStone;
                    if (y == fh - 1)
                    {
                        // Signature Hypixel SkyBlock winding purple trail down the center
                        float trailDist = MathF.Abs(x - (cx + 1.1f * MathF.Sin(p * 6.0f)));
                        if (trailDist < 1.35f)
                            kind = ((x + z) % 3 == 0) ? VoxelKind.PurpleWool : VoxelKind.PurpleTerracotta;
                        else if (d > halfFloor + 0.2f && rng.Next(5) == 0)
                            kind = VoxelKind.Obsidian;
                        else if (d < halfFloor && rng.Next(12) == 0)
                            kind = VoxelKind.PurpleTerracotta;
                    }
                    grid.Set(x, y, z, kind);
                }

                // Flanking jagged Obsidian spike walls (open overhead so starry sky shines through!)
                float cliffStart = halfFloor + 2.4f + n * 1.0f;
                if (d > cliffStart)
                {
                    int wallH = Math.Min(EndH - 2, fh + (int)MathF.Round((d - cliffStart) * 2.4f + 2.0f + MathF.Abs(n) * 2.6f));
                    for (int y = fh; y <= wallH; y++)
                    {
                        VoxelKind k = VoxelKind.Obsidian;
                        if (y == wallH && rng.Next(3) == 0)
                            k = VoxelKind.Cobblestone; // rocky spike tips matching The End screenshot
                        else if (y > fh + 1 && rng.Next(18) == 0)
                            k = VoxelKind.PurpleGlass;
                        grid.Set(x, y, z, k);
                    }
                }
            }
        }

        // 2. Towering jagged Obsidian Crystal Spikes leaning dramatically against the starry sky
        for (int i = 0; i < 12; i++)
        {
            int sz = (i * 12 + 5) % EndD;
            int side = i % 2 == 0 ? -1 : 1;
            int sx = Math.Clamp((int)MathF.Round(CanyonCenterX(sz) + side * (7.8f + (i % 3))), 3, EndW - 4);
            int baseH = floorH[sx, sz];
            int spikeH = 10 + (i % 4) * 2;
            PlaceObsidianSpike(grid, sx, baseH, sz, spikeH, leanX: -side * 0.24f, leanZ: 0.0f, withGlass: true, rng);

            if (i % 2 == 0)
            {
                grid.Lights.Add(new VoxelPointLight(
                    new Vector3(sx + 0.5f, baseH + spikeH * 0.55f, sz + 0.5f),
                    new Color(0.76f, 0.26f, 0.98f),
                    Radius: 11.0f,
                    Intensity: 0.72f));
            }
        }

        // 3. 8 Grand Stone Brick + Obsidian Fire Braziers lining the descent to Dragon's Gate
        var brazierPositions = new List<(Vector3 WorldPos, int ChunkIdx)>();
        for (int i = 0; i < 8; i++)
        {
            int bz = (i * 18 + 9) % EndD;
            int side = i % 2 == 0 ? -1 : 1;
            int bx = Math.Clamp((int)MathF.Round(CanyonCenterX(bz) + side * 5.2f), 3, EndW - 4);
            int by = floorH[bx, bz];
            PlaceFireBrazier(grid, bx, by, bz);

            grid.Lights.Add(new VoxelPointLight(
                new Vector3(bx + 0.5f, by + 3.2f, bz + 0.5f),
                new Color(1.0f, 0.58f, 0.18f),
                Radius: 10.5f,
                Intensity: 0.88f));

            int chunkIdx = bz / ChunkLen;
            int localZ = bz % ChunkLen;
            brazierPositions.Add((new Vector3(bx + 0.5f - EndHalfW, by + 2.95f, localZ + 0.5f), chunkIdx));
        }

        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(nest: false);
        for (int c = 0; c < ChunkCount; c++)
        {
            var chunk = new Node3D
            {
                Name = $"EndVoxelChunk_{c}",
                Position = new Vector3(0.0f, 0.0f, EndBackZ + c * ChunkLen),
            };
            _theEndRoot.AddChild(chunk);
            _endChunks.Add(chunk);

            grid.BuildSlice(c * ChunkLen, (c + 1) * ChunkLen, chunk, new Vector3(EndHalfW, 0.0f, 0.0f), mats);

            foreach (var bp in brazierPositions)
            {
                if (bp.ChunkIdx == c)
                    AttachFlameHalo(chunk, bp.WorldPos, new Color(1.0f, 0.58f, 0.20f), 3.8f, 0.82f, (float)(rng.NextDouble() * Math.Tau));
            }
        }

        SpawnMotes(_theEndRoot, count: 48, seed: 20262, xRange: 12.0f, yMin: 1.5f, ySpan: 11.0f,
                   zMin: EndBackZ, zSpan: EndD, speed: 3.6f, loopZ: true,
                   color: new Color(0.82f, 0.42f, 1.0f), intensity: 0.48f);
    }

    // =========================================================================
    // Subtree B: Dragon's Nest (56 x 26 x 56 Sunken Bowl + Dragon's Altar & Egg)
    // =========================================================================

    private void BuildDragonNestVoxelWorld()
    {
        if (_nestRoot == null)
            return;

        var grid = new VoxelGrid(NestW, NestH, NestD, periodicZ: false)
        {
            AmbientWarm = new Color(0.86f, 0.82f, 0.90f),
            AmbientCool = new Color(0.56f, 0.50f, 0.78f),
        };
        var rng = new Random(20262099);

        // 1. Concentric sunken Dragon's Nest arena bowl + enclosing Obsidian cavern dome + Dragon's Gate (+Z)
        for (int z = 0; z < NestD; z++)
        {
            for (int x = 0; x < NestW; x++)
            {
                float dx = x - NestCX;
                float dz = z - NestCZ;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                float ang = MathF.Atan2(dx, dz);
                float noise = MathF.Sin(ang * 5.0f) * 1.1f + MathF.Cos(ang * 8.0f + dist * 0.28f) * 0.7f;

                // Grand wide open Dragon's Gate entrance (+Z) clear of high-angle orbit camera
                bool gateOpen = dz > 14.0f && MathF.Abs(dx) < 12.0f;

                // Floor palette: pale gray Stone/Cobblestone center -> stepped End Stone bowl rim
                if (dist < 10.5f + noise * 0.5f)
                {
                    VoxelKind floorKind = VoxelKind.SmoothStone;
                    if (MathF.Abs(dist - 8.2f) < 0.7f)
                        floorKind = (x + z) % 2 == 0 ? VoxelKind.Obsidian : VoxelKind.PurpleTerracotta;
                    else if (rng.Next(6) == 0)
                        floorKind = VoxelKind.Cobblestone;
                    grid.Set(x, 0, z, floorKind);
                }
                else
                {
                    int stepY = Math.Min(3, (int)((dist - 10.5f) * 0.36f));
                    for (int y = 0; y <= stepY; y++)
                        grid.Set(x, y, z, y == stepY && rng.Next(10) == 0 ? VoxelKind.PurpleTerracotta : VoxelKind.EndStone);
                }

                // Outer enclosing overhanging Obsidian cavern cliffs
                float cliffR = 21.5f + noise;
                if (!gateOpen && dist > cliffR)
                {
                    int h = Math.Min(NestH - 1, 4 + (int)MathF.Round((dist - cliffR) * 2.8f + MathF.Abs(noise) * 1.6f));
                    for (int y = 1; y <= h; y++)
                    {
                        VoxelKind k = VoxelKind.Obsidian;
                        if (rng.Next(26) == 0) k = VoxelKind.PurpleGlass;
                        else if (y < 6 && rng.Next(7) == 0) k = VoxelKind.EndStone;
                        else if (rng.Next(10) == 0) k = VoxelKind.SmoothStone;
                        grid.Set(x, y, z, k);
                    }
                }

                // Overhanging stalactite cavern dome (keeps sky clear inside Dragon's Gate opening)
                if (!gateOpen)
                {
                    int ceilY = 24 - (int)MathF.Max(0, (dist - 12.0f) * 0.42f);
                    for (int y = ceilY; y < NestH; y++)
                    {
                        VoxelKind k = VoxelKind.Obsidian;
                        if (rng.Next(32) == 0) k = VoxelKind.PurpleGlass;
                        else if (rng.Next(9) == 0) k = VoxelKind.EndStone;
                        grid.Set(x, y, z, k);
                    }
                }
                else if (dz > 27.0f)
                {
                    // Dragon's Gate towering Obsidian archway lintel overhead (far behind camera)
                    for (int y = 19; y < NestH; y++)
                        grid.Set(x, y, z, MathF.Abs(dx) > 8.5f ? VoxelKind.EndStone : VoxelKind.Obsidian);
                }
            }
        }

        // 2. 6 Towering Curved Obsidian Crystal Spikes + Spinning 3D End Crystals around the rim
        float[] spikeAngles = [-2.25f, -1.42f, -0.78f, 0.78f, 1.42f, 2.25f];
        var crystalWorldPositions = new List<Vector3>();
        for (int i = 0; i < spikeAngles.Length; i++)
        {
            float a = spikeAngles[i] + MathF.PI;
            float r = 13.5f + (i % 2) * 1.4f;
            int sx = NestCX + (int)MathF.Round(MathF.Sin(a) * r);
            int sz = NestCZ + (int)MathF.Round(MathF.Cos(a) * r);
            int spikeH = 9 + (i % 3) * 2;
            float leanX = -MathF.Sin(a) * 0.22f;
            float leanZ = -MathF.Cos(a) * 0.22f;
            PlaceObsidianSpike(grid, sx, 2, sz, spikeH, leanX, leanZ, withGlass: true, rng);

            float topX = sx + leanX * spikeH;
            float topZ = sz + leanZ * spikeH;
            int topY = 2 + spikeH;
            grid.Lights.Add(new VoxelPointLight(
                new Vector3(topX + 0.5f, topY + 1.4f, topZ + 0.5f),
                new Color(0.92f, 0.34f, 1.0f),
                Radius: 12.0f,
                Intensity: 0.90f));
            crystalWorldPositions.Add(new Vector3(topX - NestCX, topY + 1.3f, topZ - NestCZ));
        }

        // 3. 2 Tall Pale End Stone Spire Towers on rear-left & rear-right (End Spire / Dragon's View)
        int[] towerXs = [NestCX - 13, NestCX + 13];
        foreach (int tx in towerXs)
        {
            int tz = NestCZ - 14;
            for (int y = 1; y <= 14; y++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (Math.Abs(dx) == 1 && Math.Abs(dz) == 1 && y > 9)
                            continue;
                        grid.Set(tx + dx, y, tz + dz, y % 4 == 0 ? VoxelKind.EndStoneBrick : VoxelKind.EndStone);
                    }
                }
            }
        }

        // 4. Twin elevated Fire Braziers flanking the lower Dragon's Gate approach
        (int bx, int bz)[] nestBraziers = [(NestCX - 9, NestCZ + 9), (NestCX + 9, NestCZ + 9)];
        var brazierWorld = new List<Vector3>();
        foreach ((int bx, int bz) in nestBraziers)
        {
            PlaceFireBrazier(grid, bx, 1, bz);
            grid.Lights.Add(new VoxelPointLight(
                new Vector3(bx + 0.5f, 4.2f, bz + 0.5f),
                new Color(1.0f, 0.58f, 0.18f),
                Radius: 11.5f,
                Intensity: 0.92f));
            brazierWorld.Add(new Vector3(bx - NestCX, 2.95f, bz - NestCZ));
        }

        // 5. EXACT CENTERPIECE: Dragon's Altar + 4 Arching Ribs + Giant Floating Dragon Egg
        BuildExactDragonsAltarAndEgg(grid, NestCX, 1, NestCZ);

        // Vibrant magenta-violet ritual light emanating from the Dragon Egg & Altar core
        grid.Lights.Add(new VoxelPointLight(
            new Vector3(NestCX + 0.5f, 12.2f, NestCZ + 0.5f),
            new Color(0.92f, 0.30f, 1.0f),
            Radius: 15.0f,
            Intensity: 1.05f));
        grid.Lights.Add(new VoxelPointLight(
            new Vector3(NestCX + 0.5f, 4.8f, NestCZ + 0.5f),
            new Color(0.76f, 0.32f, 0.98f),
            Radius: 11.0f,
            Intensity: 0.72f));

        Dictionary<VoxelKind, Material> mats = BuildMaterialTable(nest: true);
        grid.BuildSlice(0, NestD, _nestRoot, new Vector3(NestCX + 0.5f, 1.0f, NestCZ + 0.5f), mats);

        // Attach spinning 3D End Crystals atop the 6 Obsidian Spikes
        for (int i = 0; i < crystalWorldPositions.Count; i++)
            AttachEndCrystal(_nestRoot, crystalWorldPositions[i], i * 1.1f);

        for (int i = 0; i < brazierWorld.Count; i++)
            AttachFlameHalo(_nestRoot, brazierWorld[i], new Color(1.0f, 0.58f, 0.20f), 4.0f, 0.85f, i * 1.8f);

        // Pulsing magenta ritual aura halo directly behind the Giant Floating Dragon Egg for crisp separation
        _eggAuraMat = MakeAddMat(new Color(0.84f, 0.28f, 1.0f), 0.56f, falloff: 1.85f, billboard: true);
        _nestRoot.AddChild(new MeshInstance3D
        {
            Name = "DragonEggAura",
            Mesh = new QuadMesh { Size = new Vector2(11.5f, 11.5f) },
            MaterialOverride = _eggAuraMat,
            Position = new Vector3(0.0f, 10.8f, -1.2f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        SpawnMotes(_nestRoot, count: 44, seed: 20269, xRange: 15.0f, yMin: 1.5f, ySpan: 13.0f,
                   zMin: -14.0f, zSpan: 28.0f, speed: 0.0f, loopZ: false,
                   color: new Color(0.88f, 0.44f, 1.0f), intensity: 0.48f);
    }

    /// <summary>逐格还原 Hypixel SkyBlock Dragon's Altar、4 道弧形拱肋与悬浮巨型龙蛋。</summary>
    private static void BuildExactDragonsAltarAndEgg(VoxelGrid grid, int cx, int baseY, int cz)
    {
        // Front (+Z) 5-wide, 3-step real L-shaped Stone Brick staircase ascending north (-Z) toward Altar
        for (int dx = -2; dx <= 2; dx++)
        {
            grid.Set(cx + dx, baseY + 0, cz + 5, VoxelKind.StoneBrickStairN);
            grid.Set(cx + dx, baseY + 0, cz + 4, VoxelKind.StoneBrick);
            grid.Set(cx + dx, baseY + 1, cz + 4, VoxelKind.StoneBrickStairN);
            grid.Set(cx + dx, baseY + 0, cz + 3, VoxelKind.StoneBrick);
            grid.Set(cx + dx, baseY + 1, cz + 3, VoxelKind.StoneBrick);
            grid.Set(cx + dx, baseY + 2, cz + 3, VoxelKind.StoneBrickStairN);
        }

        // Raised 5x5 End Stone top deck (y = baseY..baseY+2) with central glowing MagentaGlass core socket
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                grid.Set(cx + dx, baseY + 0, cz + dz, VoxelKind.StoneBrick);
                grid.Set(cx + dx, baseY + 1, cz + dz, VoxelKind.StoneBrick);
                grid.Set(cx + dx, baseY + 2, cz + dz, (dx == 0 && dz == 0) ? VoxelKind.MagentaGlass : VoxelKind.EndStone);
            }
        }

        // Twin sloping glowing PurpleGlass side channels + stepped StoneBrick walls + Obsidian outer fins
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int dz = -3; dz <= 4; dz++)
            {
                // Inner StoneBrick wall
                int wallH = dz <= 2 ? 2 : 1;
                for (int y = 0; y <= wallH; y++)
                    grid.Set(cx + sx * 3, baseY + y, cz + dz, VoxelKind.StoneBrick);

                // Glowing PurpleGlass sloping side channel
                grid.Set(cx + sx * 4, baseY + 0, cz + dz, VoxelKind.Obsidian);
                grid.Set(cx + sx * 4, baseY + 1, cz + dz, VoxelKind.PurpleGlass);
                if (dz <= 1)
                    grid.Set(cx + sx * 4, baseY + 2, cz + dz, VoxelKind.PurpleGlass);

                // Outer tall stepped Obsidian + PurpleGlass buttress fin
                int finH = dz < -1 ? 6 : (dz <= 1 ? 5 : 3);
                for (int y = 0; y <= finH; y++)
                {
                    bool vein = y == finH - 1 && dz >= -2 && dz <= 2;
                    grid.Set(cx + sx * 5, baseY + y, cz + dz, vein ? VoxelKind.MagentaGlass : VoxelKind.Obsidian);
                }
            }
        }

        // 8 End Portal Frames ringed around the 5x5 End Stone deck (exact SkyBlock 8 Summoning Eyes layout!)
        (int, int)[] eyeFrames =
        [
            (-1, -2), (1, -2), (-1, 2), (1, 2),
            (-2, -1), (-2, 1), (2, -1), (2, 1),
        ];
        foreach ((int ox, int oz) in eyeFrames)
            grid.Set(cx + ox, baseY + 3, cz + oz, VoxelKind.EndPortalFrame);

        // Central vertical Purple/Magenta stained glass column shooting up into the Dragon Egg
        for (int y = 3; y <= 9; y++)
            grid.Set(cx, baseY + y, cz, y % 2 == 0 ? VoxelKind.MagentaGlass : VoxelKind.PurpleGlass);

        // 4 Sweeping diagonal Obsidian + Purple Glass arching ribs converging onto the central spire
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                (int r, int ry)[] rib = [(4, 3), (4, 4), (3, 5), (2, 6), (2, 7), (1, 8)];
                foreach ((int r, int ry) in rib)
                {
                    grid.Set(cx + sx * r, baseY + ry, cz + sz * r,
                             ry % 2 == 0 ? VoxelKind.PurpleGlass : VoxelKind.Obsidian);
                }
            }
        }

        // Giant Floating Voxel Dragon Egg (y = baseY+9..baseY+14 -> centered cleanly in view!)
        int eggBaseY = baseY + 8;
        int[] layerRad = [1, 2, 2, 2, 1, 0];
        for (int ly = 0; ly < layerRad.Length; ly++)
        {
            int r = layerRad[ly];
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    if (r == 2 && Math.Abs(dx) == 2 && Math.Abs(dz) == 2)
                        continue; // rounded oval egg contour
                    bool crack = ((dx * 3 + ly * 5 + dz * 7) & 3) == 0;
                    grid.Set(cx + dx, eggBaseY + ly, cz + dz,
                             crack ? (ly % 2 == 0 ? VoxelKind.MagentaGlass : VoxelKind.PurpleGlass) : VoxelKind.Obsidian);
                }
            }
        }
    }

    // =========================================================================
    // Prop Helpers
    // =========================================================================

    private static void PlaceObsidianSpike(
        VoxelGrid grid, int baseX, int baseY, int baseZ, int height,
        float leanX, float leanZ, bool withGlass, Random rng)
    {
        for (int i = 0; i < height; i++)
        {
            int cx = baseX + (int)MathF.Round(leanX * i);
            int cz = baseZ + (int)MathF.Round(leanZ * i);
            int y = baseY + i;
            int rad = i < height / 3 ? 2 : (i < height * 3 / 4 ? 1 : 0);
            for (int dx = -rad; dx <= rad; dx++)
            {
                for (int dz = -rad; dz <= rad; dz++)
                {
                    if (Math.Abs(dx) + Math.Abs(dz) > rad + (i < 2 ? 1 : 0))
                        continue;
                    VoxelKind k = VoxelKind.Obsidian;
                    if (withGlass && i >= 2 && i <= height - 3 && (dx == 0 || dz == 0) && rng.Next(4) == 0)
                        k = rng.Next(3) == 0 ? VoxelKind.MagentaGlass : VoxelKind.PurpleGlass;
                    else if (i == height - 1 && rng.Next(3) == 0)
                        k = VoxelKind.Cobblestone;
                    grid.Set(cx + dx, y, cz + dz, k);
                }
            }
        }
    }

    private static void PlaceFireBrazier(VoxelGrid grid, int bx, int baseY, int bz)
    {
        grid.Set(bx, baseY, bz, VoxelKind.StoneBrick);
        grid.Set(bx, baseY + 1, bz, VoxelKind.Obsidian);
        grid.Set(bx, baseY + 2, bz, VoxelKind.BrazierFire);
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

    private void AttachEndCrystal(Node3D parent, Vector3 pos, float phase)
    {
        var pivot = new Node3D { Position = pos };
        parent.AddChild(pivot);

        var innerMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1.0f, 0.56f, 1.0f),
        };
        var inner = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.68f, 0.68f, 0.68f) },
            MaterialOverride = innerMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        pivot.AddChild(inner);

        var outerMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.86f, 0.78f, 1.0f, 0.42f),
        };
        var outer = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.12f, 1.12f, 1.12f) },
            MaterialOverride = outerMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        pivot.AddChild(outer);

        AttachFlameHalo(pivot, Vector3.Zero, new Color(0.95f, 0.36f, 1.0f), 3.6f, 0.90f, phase);
        _endCrystals.Add(new EndCrystalNode { Pivot = pivot, Inner = inner, Outer = outer, BasePos = pos, Phase = phase });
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
                Speed = speed + (loopZ ? (float)(rng.NextDouble() * 2.5) : 0.0f),
                Phase = (float)(rng.NextDouble() * Math.Tau),
                SwayAmp = 0.32f + (float)(rng.NextDouble() * 0.50),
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
