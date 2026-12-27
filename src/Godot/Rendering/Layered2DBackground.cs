using Godot;
using System;
using System.Collections.Generic;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 多层滚动背景，默认使用源版 src/engine/layered2d.py 的竖向平铺。
/// 每层沿滚动轴融合接缝并循环平铺，垂直于滚动轴的方向留出 overscan 供摆动。
/// 速度单位是**逻辑像素/秒**（源版就是用 dt 的，和帧锁定的战斗实体不同）。
/// </summary>
public partial class Layered2DBackground : Node2D
{
    public readonly record struct LayerSpec(
        string Path, float Speed, float Sway, float SwayRate, float Phase, int Alpha,
        bool MirrorHorizontalWrap = false);

    private sealed class Layer
    {
        public Texture2D Texture = null!;
        public float TileExtent;
        public float Speed;
        public float Sway;
        public float SwayRate;
        public float Phase;
        public float Alpha;
        public double Scroll;
        public bool MirrorWrap;
        public readonly List<Sprite2D> Sprites = new();
    }

    private readonly List<Layer> _layers = new();
    private double _elapsed;
    private double _speedMultiplier = 1.0;
    private double _rampFrom = 1.0;
    private double _rampTarget = 1.0;
    private double _rampT;
    private double _rampDur;
    private int _areaWidth = 576;
    private int _areaHeight = 670;
    private int _overscan = 36;
    private bool _horizontal;

    public int LayerCount => _layers.Count;
    public double Elapsed => _elapsed;

    public void Setup(IReadOnlyList<LayerSpec> specs, int width, int height, int overscan = 36, int seamBand = 48,
                      bool horizontal = false)
    {
        _areaWidth = Math.Max(1, width);
        _areaHeight = Math.Max(1, height);
        _overscan = Math.Max(0, overscan);

        _horizontal = horizontal;
        int tiledLength = _horizontal ? _areaWidth : _areaHeight;
        int crossLength = (_horizontal ? _areaHeight : _areaWidth) + _overscan * 2;

        foreach (LayerSpec spec in specs)
        {
            Image? source = AssetLibrary.LoadImage(spec.Path);
            if (source == null)
                continue;

            bool mirrorWrap = _horizontal && spec.MirrorHorizontalWrap;
            Image tileable = mirrorWrap ? source : MakeTileable(source, seamBand, _horizontal);
            int imageLength = _horizontal ? tileable.GetWidth() : tileable.GetHeight();
            int imageCrossLength = _horizontal ? tileable.GetHeight() : tileable.GetWidth();
            int tileExtent = Math.Max(1, Mathf.RoundToInt(crossLength * imageLength / (float)imageCrossLength));
            tileable.Resize(_horizontal ? tileExtent : crossLength,
                _horizontal ? crossLength : tileExtent, Image.Interpolation.Bilinear);
            Texture2D texture = ImageTexture.CreateFromImage(tileable);

            var layer = new Layer
            {
                Texture = texture,
                TileExtent = tileExtent,
                MirrorWrap = mirrorWrap,
                Speed = spec.Speed,
                Sway = spec.Sway,
                SwayRate = spec.SwayRate,
                Phase = spec.Phase,
                Alpha = Mathf.Clamp(spec.Alpha, 0, 255),
            };

            // 多备一张，覆盖负方向滚动时视口末端的补图。
            int copies = Mathf.CeilToInt((tiledLength + tileExtent) / (float)tileExtent) + 1;
            for (int i = 0; i < copies; i++)
            {
                var sprite = new Sprite2D
                {
                    Texture = texture,
                    Centered = false,
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                };
                AddChild(sprite);
                layer.Sprites.Add(sprite);
            }

            _layers.Add(layer);
        }

        ApplyPositions();
    }

    /// <summary>推进一帧。dt 是真实耗时（源版背景用 dt，不按帧）。</summary>
    public void Advance(double dt)
    {
        dt = Math.Max(0.0, dt);
        _elapsed += dt;

        // 速度平滑过渡（源版 ramp_speed：smoothstep，2s 内从当前倍率到目标）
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

        foreach (Layer layer in _layers)
            layer.Scroll += layer.Speed * _speedMultiplier * dt;

        ApplyPositions();
    }

    public void SetSpeedMultiplier(double multiplier)
    {
        _speedMultiplier = Math.Max(0.0, multiplier);
        _rampDur = 0.0;
    }

    /// <summary>变速到目标倍率，用 duration 秒平滑过渡（源版 ramp_speed）。</summary>
    public void RampSpeed(double multiplier, double duration)
    {
        _rampFrom = _speedMultiplier;
        _rampTarget = Math.Max(0.0, multiplier);
        _rampT = 0.0;
        _rampDur = Math.Max(0.0, duration);
        if (_rampDur <= 0.0)
            _speedMultiplier = _rampTarget;
    }

    /// <summary>直接把时间与滚动量摆到某一刻（对拍用，避免依赖累计误差）。</summary>
    public void SetTime(double elapsed)
    {
        _elapsed = elapsed;
        foreach (Layer layer in _layers)
        {
            // 源版是逐帧累加 speed*dt；固定步长下等价于 speed*elapsed
            layer.Scroll = layer.Speed * _speedMultiplier * elapsed;
        }

        ApplyPositions();
    }

    private void ApplyPositions()
    {
        int tiledLength = _horizontal ? _areaWidth : _areaHeight;
        foreach (Layer layer in _layers)
        {
            float sway = layer.Sway * Mathf.Sin((float)(_elapsed * layer.SwayRate + layer.Phase));
            float cross = -_overscan + sway;
            float start = -layer.TileExtent + (float)(layer.Scroll % layer.TileExtent);
            if (layer.MirrorWrap)
            {
                // 两张互为镜像的画面构成一组，左右接缝总是使用同一侧像素。
                float pairWidth = 2 * layer.TileExtent;
                start = (float)(layer.Scroll % pairWidth);
                if (start > 0f)
                    start -= pairWidth;
            }
            float alpha = layer.Alpha / 255f;

            for (int i = 0; i < layer.Sprites.Count; i++)
            {
                Sprite2D sprite = layer.Sprites[i];
                float along = start + i * layer.TileExtent;
                sprite.Position = _horizontal ? new Vector2(along, cross) : new Vector2(cross, along);
                if (layer.MirrorWrap)
                    sprite.FlipH = i % 2 != 0;
                sprite.Modulate = new Color(1f, 1f, 1f, alpha);
                sprite.Visible = along < tiledLength;
            }
        }
    }

    /// <summary>
    /// 沿滚动轴将首尾边缘像素向其平均值靠拢，接缝以外保留原图。
    /// </summary>
    private static Image MakeTileable(Image source, int band, bool horizontal)
    {
        Image image = source.Duplicate() as Image ?? source;
        if (image.IsCompressed())
            image.Decompress();

        image.Convert(Image.Format.Rgba8);
        int width = image.GetWidth();
        int height = image.GetHeight();
        int lines = horizontal ? width : height;
        int pixelsPerLine = horizontal ? height : width;
        band = Math.Min(band, lines / 2);
        if (band <= 1)
            return image;

        byte[] data = image.GetData();
        int stride = width * 4;
        int lineStep = horizontal ? 4 : stride;
        int pixelStep = horizontal ? stride : 4;

        for (int k = 0; k < band; k++)
        {
            float weight = 1f - k / (float)band;
            int hi = k * lineStep;
            int ti = (lines - 1 - k) * lineStep;

            for (int i = 0; i < pixelsPerLine; i++, hi += pixelStep, ti += pixelStep)
            {
                for (int c = 0; c < 4; c++)
                {
                    float head = data[hi + c];
                    float tail = data[ti + c];
                    float avg = (head + tail) * 0.5f;
                    data[hi + c] = (byte)Math.Clamp(head + (avg - head) * weight, 0f, 255f);
                    data[ti + c] = (byte)Math.Clamp(tail + (avg - tail) * weight, 0f, 255f);
                }
            }
        }

        return Image.CreateFromData(width, height, false, Image.Format.Rgba8, data);
    }
}
