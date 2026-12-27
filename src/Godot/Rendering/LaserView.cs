using Godot;
using System.Collections.Generic;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>直射、飞行和反射激光统一取 etama 第一排原色，按实际线段单次绘制。</summary>
internal sealed partial class LaserView : Node2D
{
    private readonly List<BulletEntity> _lasers = [];
    public BulletAtlas Atlas { get; init; } = null!;
    public Stage6Spells.RayState? Ray;

    public LaserView()
    {
        TextureFilter = TextureFilterEnum.Linear;
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://resources/shaders/laser.gdshader") };
    }

    public void Begin()
    {
        _lasers.Clear();
        QueueRedraw();
    }

    public void Add(BulletEntity laser) => _lasers.Add(laser);

    public void ClearRay()
    {
        Ray = null;
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var b in _lasers)
        {
            if (!b.Alive || b.Harmless)
                continue;
            var span = LaserMotion.Segment(b);
            // 被消除时立即失去判定，光迹沿原路径收束。
            double fade = b.CancelTimer > 0 ? LaserMotion.Ease(1 - (b.CancelDuration - b.CancelTimer) / 10.0) : 1;
            string slot = b.Kind == BulletKind.Beam ? b.ResolvedSlot : Atlas.PickColorSlot("g00_00", b.Color);
            DrawStrip(slot, new Vector2((float)span.X, (float)span.Y), b.Angle, span.Length * fade, span.Radius * fade);
        }
        if (Ray is { Active: true } ray)
            foreach (double angle in ray.Angles)
                DrawStrip("g00_02", new Vector2(ray.Origin.X, ray.Origin.Y), angle, ray.Length, ray.HalfWidth);
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawStrip(string slot, Vector2 start, double angle, double length, double radius)
    {
        if (length <= 0 || radius <= 0 || Atlas.Get(slot) is not { } texture)
            return;
        float half = (float)radius * 1.6f;
        DrawSetTransform(start, (float)angle - Mathf.Pi / 2);
        // 碰撞采用点到线段的距离，端点以外也要补上对应的半圆。
        DrawTextureRect(texture, new Rect2(-half, -half, half * 2, (float)length + half * 2), false);
    }

    // 自机技能保留各自的光芯与烟雾，外晕共用透明渐变，避免矩形色带。
    public static GradientTexture2D CreateSkillGlow() => new()
    {
        Width = 128, Height = 1,
        FillFrom = Vector2.Zero, FillTo = Vector2.Right,
        Gradient = new Gradient
        {
            Offsets = [0f, .25f, .45f, .5f, .55f, .75f, 1f],
            Colors = [
                new(1, .12f, .12f, 0), new(1, .12f, .12f, .25f), new(1, .26f, .26f, .75f),
                new(1, .55f, .55f), new(1, .26f, .26f, .75f), new(1, .12f, .12f, .25f), new(1, .12f, .12f, 0)
            ]
        }
    };
}
