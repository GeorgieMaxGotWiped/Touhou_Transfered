using Godot;
using System;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 伪 3D 洞穴背景（战斗区大小的 ColorRect + pseudo3d_floor.gdshader）。
///
/// 参数取自源版 pseudo3d.py 的模块级常量：
///   HORIZON_RATIO 0.39 / SCROLL_SPEED 120 / TUNNEL_WIDTH 1.6 /
///   FAR_OPENING 28 / PERSPECTIVE 1.0 / WALL_DARK_ALPHA 120 /
///   FOG_START 0.35 / FOG_FULL 0.85 / FOG_EXP 1.6
/// 贴图周期取 lcm(地面高, 墙宽)，滚动在周期处回绕，避免换行跳变。
/// </summary>
public partial class Pseudo3DBackground : ColorRect
{
    private const double HorizonRatio = 0.39;
    private const double ScrollSpeed = 120.0;
    private const double TunnelWidth = 1.6;
    private const double FarOpening = 28.0;
    private const double WallDarkAlpha = 120.0;
    private const double FogStart = 0.35;
    private const double FogFull = 0.85;
    private const double FogExp = 1.6;

    private ShaderMaterial? _material;
    private double _scroll;
    private int _period = 1;
    private double _baseHorizon;
    private double _tunnelWidth;
    private double _farOpening;
    private int _width;
    private int _height;
    private double _viewRise;
    private readonly Ramp _speedRamp = new(1);
    private readonly Ramp _viewRamp = new(0);

    public double Scroll => _scroll;

    public void Setup(string floorRelative, string wallRelative, Color background, int width, int height,
                      string? floorTileRelative = null, string? wallTileRelative = null,
                      double horizonRatio = HorizonRatio, double tunnelWidth = TunnelWidth, double farOpening = FarOpening)
    {
        // 优先用源版「接缝修复」后的 tile（tools/reference_floor.py --dump-tiles 导出），
        // 否则直接用原始贴图——两者内容不同，接缝处会有可见差异。
        string floorPath = floorTileRelative != null && AssetLibrary.Exists(floorTileRelative)
            ? floorTileRelative
            : floorRelative;
        string wallPath = wallTileRelative != null && AssetLibrary.Exists(wallTileRelative)
            ? wallTileRelative
            : wallRelative;

        Texture2D? floor = AssetLibrary.LoadTexture(floorPath);
        Texture2D? wall = AssetLibrary.LoadTexture(wallPath);
        if (floor == null || wall == null)
        {
            GD.PushError("[Pseudo3D] 地面/洞壁贴图缺失");
            return;
        }

        Variant shaderVar = GD.Load<Shader>("res://resources/shaders/pseudo3d_floor.gdshader");
        _material = new ShaderMaterial { Shader = (Shader)shaderVar };

        _baseHorizon = Math.Floor(height * horizonRatio);
        _tunnelWidth = tunnelWidth;
        _farOpening = farOpening;
        _width = width;
        _height = height;
        int tileH = floor.GetHeight();
        int wallW = wall.GetWidth();
        _period = Lcm(tileH, wallW);

        _material.SetShaderParameter("floor_tex", floor);
        _material.SetShaderParameter("wall_tex", wall);
        _material.SetShaderParameter("area", new Vector2(width, height));
        _material.SetShaderParameter("floor_size", new Vector2(floor.GetWidth(), tileH));
        _material.SetShaderParameter("wall_size", new Vector2(wallW, wall.GetHeight()));
        SetGeometry(0);
        _material.SetShaderParameter("bg_color", background);
        _material.SetShaderParameter("wall_dark", (float)WallDarkAlpha);
        _material.SetShaderParameter("fog_start", (float)FogStart);
        _material.SetShaderParameter("fog_full", (float)FogFull);
        _material.SetShaderParameter("fog_exp", (float)FogExp);
        _material.SetShaderParameter("scroll", 0f);

        Material = _material;
        Position = new Vector2(DisplayOptions.BattleOffsetX, DisplayOptions.BattleOffsetY);
        Size = new Vector2(width, height);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void SetScroll(double value)
    {
        _scroll = _period <= 0 ? 0 : value % _period;
        _material?.SetShaderParameter("scroll", (float)_scroll);
    }

    public void Advance(double dt, double speedMultiplier = 1.0)
    {
        SetScroll(_scroll + ScrollSpeed * speedMultiplier * _speedRamp.Tick(dt) * dt);
        double rise = _viewRamp.Tick(dt);
        if (rise != _viewRise)
            SetGeometry(rise);
    }

    public void RampSpeed(double multiplier, double seconds) => _speedRamp.Start(multiplier, seconds);
    public void RampViewHeight(double height, double seconds) => _viewRamp.Start(height, seconds);

    private void SetGeometry(double rise)
    {
        _viewRise = rise;
        if (_material == null)
            return;
        double horizon = Math.Round(_baseHorizon - rise);
        double dMax = Math.Max(1, _height - horizon);
        double dWall = dMax / _tunnelWidth;
        double dFar = Math.Min(_farOpening, dWall - 1);
        double drop = Math.Clamp(Math.Round(rise * 1.5), 0, Math.Max(0, dMax - dFar - 2));
        _material.SetShaderParameter("horizon", (float)horizon);
        _material.SetShaderParameter("d_max", (float)dMax);
        _material.SetShaderParameter("d_wall", (float)dWall);
        _material.SetShaderParameter("w_far", (float)Math.Max(1, Math.Round(_width * .5 * dFar / dWall)));
        _material.SetShaderParameter("exit_bottom", (float)(horizon + dFar + drop));
        _material.SetShaderParameter("drop", (float)drop);
    }

    private sealed class Ramp(double initial)
    {
        private double _value = initial;
        private double _from;
        private double _target;
        private double _time;
        private double _duration;

        public void Start(double target, double seconds)
        {
            _from = _value;
            _target = target;
            _time = 0;
            _duration = Math.Max(0, seconds);
            if (_duration == 0)
                _value = target;
        }

        public double Tick(double dt)
        {
            if (_time >= _duration)
                return _value;
            _time = Math.Min(_time + dt, _duration);
            double t = _time / _duration;
            return _value = _from + (_target - _from) * t * t * (3 - 2 * t);
        }
    }

    private static int Lcm(int a, int b)
    {
        int x = a, y = b;
        while (y != 0)
        {
            int t = x % y;
            x = y;
            y = t;
        }

        return Math.Abs(x) == 0 ? 1 : Math.Abs(a / x * b);
    }
}
