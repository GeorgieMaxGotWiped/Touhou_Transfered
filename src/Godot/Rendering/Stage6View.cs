using System;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Stage;
using TouhouTransfered.Game.Assets;
using static TouhouTransfered.Core.Boss.Stage6Spells;
using Point = System.Numerics.Vector2;

namespace TouhouTransfered.Game.Rendering;

internal sealed partial class Stage6View : Node2D
{
    private const string Art = "backgrounds/stage6/";
    private static readonly string[] Relics = ["red", "orange", "green", "blue", "purple"];
    private const string DragonArt = "sprites/enemies/stage6/wither_king_dragon/Dragon";
    private Stage6Approach? _approach;
    private BossEntity? _boss;
    private int _frame;

    public string ArtSet { get; init; } = "new";

    public void Refresh(Stage6Approach? approach, BossEntity? boss, int frame)
    {
        _approach = approach;
        _boss = boss;
        _frame = frame;
        QueueRedraw();
    }

    private static Vector2 V(Point point) => new(point.X, point.Y);
    private static Color Tint(BulletColor color, float alpha = 1) => new(color.R / 255f, color.G / 255f, color.B / 255f, alpha);

    public override void _Draw()
    {
        if (_approach is { } approach)
            DrawApproach(approach);
        if (_boss is not { Alive: true } boss)
            return;
        var center = new Vector2((float)boss.X, (float)boss.Y);
        switch (boss.Stage6Pattern)
        {
            case DominionState dominion:
                DrawDominion(center, dominion);
                break;
            case RelicState relics:
                DrawRelics(relics);
                break;
            case DragonState dragon:
                DrawDragon(center, dragon);
                break;
            case SlashState slash:
                DrawSlash(center, slash);
                break;
            case RayState ray:
                DrawRay(ray);
                break;
            case SlumberState slumber:
                DrawSlumber(center, slumber);
                break;
        }
    }

    private void DrawApproach(Stage6Approach approach)
    {
        if (_frame > StageCatalog6.MarchEnd)
            for (int i = 0; i < 32; i++)
            {
                float age = (_frame + i * 41) % 224 / 224f;
                Vector2 p = new((i * 113 % 576) + 36 * Mathf.Sin(age * 4 + i), 695 - age * (132 + i % 7 * 17));
                DrawCircle(p, 17 + i % 7 * 7, new Color(.15f, .05f, .23f, .045f * Mathf.Sin(age * Mathf.Pi)));
            }
        if (approach.CurrentGhost is { } ghost)
        {
            int age = approach.GhostAge;
            float alpha = Math.Min(1, Math.Min((age + 1) / 32f, (ghost.Duration - age) / 45f));
            var center = V(ghost.PositionAt(age));
            const float outerR = 78f;
            const float innerR = 52f;
            float spin = _frame * 0.012f;
            DrawCircle(center, 70, Tint(ghost.Glow, .12f * alpha));
            DrawArc(center, outerR, 0, Mathf.Tau, 64, Tint(ghost.Glow, 0.28f * alpha), 1.4f, true);
            DrawArc(center, innerR, 0, Mathf.Tau, 48, Tint(ghost.Glow, 0.20f * alpha), 1.0f, true);
            Color starCol = Tint(ghost.Glow, 0.28f * alpha);
            for (int i = 0; i < 6; i++)
            {
                float a0 = spin + i * Mathf.Tau / 6f;
                float a1 = spin + ((i + 2) % 6) * Mathf.Tau / 6f;
                Vector2 p0 = center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * (outerR - 2f);
                Vector2 p1 = center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * (outerR - 2f);
                DrawLine(p0, p1, starCol, 1.2f, true);
            }
            ArtAt(BossSprites.Texture(BossSprites.ResolvePath(ghost.Sprite, ArtSet)), center, 190, new Color(1, 1, 1, alpha * .8f));
        }
        foreach (var wisp in approach.Energy)
        {
            var p = V(wisp.Position);
            DrawCircle(p, 15, new Color(.31f, .07f, .50f, .23f));
            DrawArc(p, 16f + 2f * Mathf.Sin((_frame + wisp.Age) * 0.12f), 0, Mathf.Tau, 24,
                new Color(.75f, .42f, 1f, .32f), 1.0f, true);
            ArtAt(AssetLibrary.LoadTexture(Art + "Dark_Orb.png"), p, 27, new Color(.8f, .55f, 1, .63f));
        }
        if (approach.Skull is not { Alive: true } skull)
            return;
        int t = skull.Age;
        float opacity = t < Stage6Approach.Watch
            ? Math.Min(1, t / 32f)
            : Math.Max(0, 1 - (t - Stage6Approach.Watch - Stage6Approach.Lock) / (float)Stage6Approach.Fade);
        var head = new Vector2((float)skull.X, (float)skull.Y);
        ArtAt(AssetLibrary.LoadTexture(KaemanWatchSkull.Sprite), head, 118, new Color(.85f, .65f, 1, Math.Clamp(opacity, 0, 1)));
        if (skull.Hp < skull.MaxHp)
            DrawRect(new Rect2(head + new Vector2(-33, 53), new Vector2(66 * (float)(skull.Hp / skull.MaxHp), 3)),
                new Color(.8f, .45f, 1, Math.Clamp(opacity, 0, 1)));
        int lockAge = t - Stage6Approach.Watch;
        if (lockAge is >= 0 and < Stage6Approach.Lock)
        {
            Vector2 target = V(approach.Locked);
            float f = lockAge / (float)Stage6Approach.Lock;
            float pulse = f > 0.72f ? 0.55f + 0.45f * Mathf.Sin(lockAge * 0.9f) : 1.0f;
            float sealR = Mathf.Lerp(58f, 18f, f);
            float spin = _frame * 0.04f;
            var purple = new Color(.79f, .31f, .96f, (.55f + .35f * f) * pulse);
            var sealColor = f > 0.72f
                ? new Color(1f, .42f, .86f, 0.85f * pulse)
                : new Color(.78f, .36f, 1f, 0.42f + 0.32f * f);
            DrawLine(head, target, new Color(.48f, .19f, .70f, .45f + (f > 0.72f ? .30f * pulse : 0f)),
                f > 0.72f ? 2.2f : 1.5f, true);
            DrawArc(target, Mathf.Lerp(62, 18, f), 0, Mathf.Tau, 64, purple, 2, true);
            DrawArc(target, 20, 0, Mathf.Tau, 48, purple, 1, true);
            for (int i = 0; i < 6; i++)
            {
                float a0 = spin + i * Mathf.Tau / 6f;
                float a1 = spin + ((i + 2) % 6) * Mathf.Tau / 6f;
                Vector2 p0 = target + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * sealR;
                Vector2 p1 = target + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * sealR;
                DrawLine(p0, p1, sealColor, f > 0.72f ? 1.8f : 1.2f, true);
            }
            ArtAt(AssetLibrary.LoadTexture(Art + "watchful_eyes.png"), target, 17, new Color(1, .72f, 1, .7f));
        }
    }

    private void DrawDominion(Vector2 origin, DominionState state)
    {
        DrawArc(origin, (float)state.Radius, 0, Mathf.Tau, 180, new Color(.72f, .42f, 1, .4f), 2, true);
        DrawArc(origin, (float)state.Radius - 12, 0, Mathf.Tau, 140, new Color(.72f, .42f, 1, .17f), 1, true);
        for (int branch = 0; branch < 3; branch++)
        {
            Vector2 forward = V(Direction(state.Angle + branch * Math.Tau / 3));
            Vector2 side = new(-forward.Y, forward.X);
            for (int i = 1; i <= 10; i++)
            {
                if (i is > 4 and <= 7)
                    continue;
                Vector2 At(int k) => origin + forward * (float)(state.Radius * k / 10) +
                    side * (float)(Math.Sin(branch * 12.73 + k * 2.41) * k * 2.6);
                DrawLine(At(i - 1), At(i), new Color(.27f, .08f, .48f, .58f), 8, true);
                DrawLine(At(i - 1), At(i), new Color(.78f, .52f, 1, .61f), 1.5f, true);
            }
        }
    }

    private void DrawRelics(RelicState relics)
    {
        for (int i = 0; i < relics.Points.Length; i++)
        {
            Vector2 p = V(relics.Points[i]);
            Vector2 next = V(relics.Points[(i + 1) % relics.Points.Length]);
            DrawLine(p, next, Tint(RelicColors[i], .4f), 2.4f, true);
            DrawCircle(p, 40, Tint(RelicColors[i], .14f));
            DrawArc(p, 34, 0, Mathf.Tau, 48, Tint(RelicColors[i], .55f), 1.5f, true);
            ArtAt(AssetLibrary.LoadTexture($"sprites/enemies/stage6/wither_king_relic/{Relics[i]}.png"), p, 70, Colors.White);
        }
    }

    private void DrawDragon(Vector2 throne, DragonState state)
    {
        BulletColor activeColor = DragonColors[state.Statue];
        float pulse = 0.5f + 0.5f * Mathf.Sin(_frame * 0.14f);
        float warnBoost = state.Warning > 0 ? 0.16f : 0f;

        // 1) 王座苍穹神圣几何星阵（薄透六芒星 / 二段八芒星，极致克制、纯粹几何美感）
        float outerR = (state.WavePhase2 ? 82f : 72f) + pulse * 3f;
        float innerR = outerR * 0.64f;
        DrawArc(throne, outerR, 0, Mathf.Tau, 64, Tint(activeColor, 0.34f + warnBoost), 1.4f, true);
        DrawArc(throne, innerR, 0, Mathf.Tau, 48, Tint(activeColor, 0.22f + warnBoost * 0.6f), 1.0f, true);

        int starPoints = state.WavePhase2 ? 8 : 6;
        int starStep = state.WavePhase2 ? 3 : 2;
        Color starCol = Tint(activeColor, 0.28f + warnBoost);
        for (int i = 0; i < starPoints; i++)
        {
            float a0 = state.AuraSpin + i * Mathf.Tau / starPoints;
            float a1 = state.AuraSpin + ((i + starStep) % starPoints) * Mathf.Tau / starPoints;
            Vector2 p0 = throne + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * (outerR - 2f);
            Vector2 p1 = throne + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * (outerR - 2f);
            DrawLine(p0, p1, starCol, 1.1f, true);
        }

        // 2) 星阵绽放波纹（24 帧单层精细双环扩散）
        foreach (var ring in state.ShockRings)
        {
            float t = ring.Age / 24f;
            float fade = 1f - t;
            float ease = 1f - fade * fade;
            float r = Mathf.Lerp(16f, ring.MaxRadius, ease);
            Vector2 p = V(ring.Pos);
            DrawArc(p, r, 0, Mathf.Tau, 48, Tint(ring.Color, fade * 0.55f), 1.6f, true);
            DrawArc(p, r * 0.86f, 0, Mathf.Tau, 40, new Color(1f, 1f, 1f, fade * 0.32f), 1.0f, true);
        }

        // 3) 圣殿龙枪弹串 · 简洁几何引导射线（单条高对比光丝 + 发射点星芒印记，干脆利落不杂乱）
        foreach (var guide in state.SpearGuides)
        {
            float t = Math.Clamp(guide.Progress, 0f, 1f);
            Vector2 a = V(guide.Origin);
            Vector2 b = V(guide.End);
            float flash = t > 0.78f ? (0.72f + 0.28f * Mathf.Sin(t * 72f)) : 1f;

            // 外晕细光带 + 居中白芯引导线
            DrawLine(a, b, Tint(guide.Color, (0.20f + 0.36f * t) * flash), Mathf.Lerp(5.5f, 2.6f, t), true);
            DrawLine(a, b, new Color(1f, 1f, 1f, (0.30f + 0.58f * t) * flash), Mathf.Lerp(1.0f, 1.8f, t), true);

            // 发射原点旋转收束星芒
            float r = Mathf.Lerp(18f, 7f, t);
            float spin = _frame * 0.08f;
            for (int k = 0; k < 2; k++)
            {
                float ang = spin + k * Mathf.Pi * 0.5f;
                Vector2 d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                DrawLine(a - d, a + d, new Color(1f, 1f, 1f, (0.45f + 0.45f * t) * flash), 1.4f, true);
            }
            DrawArc(a, r * 0.72f, 0, Mathf.Tau, 24, Tint(guide.Color, (0.48f + 0.44f * t) * flash), 1.3f, true);
        }

        // 4) 凋灵古龙真灵（威严盘旋于王座苍穹之上，俯冲时掠过中轴绽放星阵）
        var texture = AssetLibrary.LoadGif(DragonArt)?.FrameAt(_frame * (1000.0 / 60)) ??
            AssetLibrary.LoadTexture(DragonArt + ".png");
        if (texture != null)
        {
            Vector2 pos = V(state.Position);
            DrawCircle(pos, state.Dive > 0 ? 48f : 36f, Tint(activeColor, state.Dive > 0 ? 0.14f : 0.09f));
            DrawSetTransform(pos, (float)state.Heading,
                new Vector2(1, Math.Cos(state.Heading) < 0 ? -1 : 1));
            ArtAt(texture, Vector2.Zero, state.Dive > 0 ? 122 : 104, new Color(1f, 1f, 1f, 0.88f));
            DrawSetTransform(Vector2.Zero);
        }
    }

    private void DrawSlash(Vector2 boss, SlashState state)
    {
        DrawArc(boss, 104, 0, Mathf.Tau, 60, new Color(.9f, .14f, .30f, state.TentacleFrame > 0 ? .5f : .24f), 1.5f, true);
        foreach (var crack in state.Cracks)
        {
            bool warning = crack.Age < SlashWarning;
            float progress = warning ? crack.Age / (float)SlashWarning
                : Math.Clamp((crack.Age - SlashWarning) / (float)SlashExtend, 0, 1);
            float remaining = crack.Length * progress;
            float alpha = 1 - Math.Clamp((crack.Age - SlashWarning - SlashExtend - 30) / 20f, 0, 1);
            foreach (var path in crack.Paths)
            {
                float distance = Math.Clamp(remaining, 0, path.Length);
                remaining -= path.Length;
                if (warning)
                {
                    for (float d = 0; d < path.Length; d += 18)
                        DrawCircle(V(path.At(d)), d < distance ? 2.2f : 1.5f,
                            new Color(1f, .31f, .36f, d < distance ? .74f : .36f), true);
                    continue;
                }

                for (int i = 1; i < path.Points.Length && path.Distances[i - 1] < distance; i++)
                {
                    var from = V(path.Points[i - 1]);
                    var to = V(path.At(Math.Min(distance, path.Distances[i]), i));
                    DrawLine(from, to, new Color(.50f, .03f, .10f, .5f * alpha), 12, true);
                    DrawLine(from, to, new Color(1, .45f, .52f, alpha), 2, true);
                }
            }
        }

        if (state.TentacleFrame <= 0)
            return;
        Vector2 target = V(state.Target);
        if (state.TentacleFrame <= 26)
            Dashed(boss, target, new Color(1, .16f, .32f, .85f), 2);
        else
        {
            DrawLine(boss, target, new Color(.21f, .02f, .19f, .94f), 16, true);
            DrawLine(boss, target, new Color(.9f, .21f, .36f, .96f), 3, true);
        }
    }

    private void DrawRay(RayState ray)
    {
        var origin = V(ray.Origin);
        if (!ray.Active)
        {
            foreach (double angle in ray.Angles)
            {
                var end = origin + V(Direction(angle)) * ray.Length;
                Dashed(origin, end, new Color(1, .25f + .45f * (float)ray.Charge, .3f, .3f + .6f * (float)ray.Charge), 2.5f);
            }
        }
        float radius = ray.Active ? 11 : Mathf.Lerp(64, 28, (float)ray.Charge);
        DrawArc(origin, radius, 0, Mathf.Tau, 64, new Color(1, .38f, .45f, .88f), 2, true);
        DrawCircle(origin, 6, new Color(1, .88f, .86f), true);
    }

    private void DrawSlumber(Vector2 boss, SlumberState state)
    {
        float pulse = (1 + Mathf.Sin(_frame * .22f)) / 2;
        float radius = state.Releasing ? 20 + pulse * 8 + Math.Min(20, state.Frame * .4f)
            : 26 + 30 * Math.Min(1, state.Absorbed / 120f);
        DrawCircle(boss, radius, new Color(.36f, .08f, .63f, .47f), true);
        DrawArc(boss, radius + 4 + pulse * 3, 0, Mathf.Tau, 60, new Color(.76f, .42f, 1, .78f), 2, true);
        if (!state.Releasing)
            for (int i = 0; i < 4; i++)
                DrawCircle(boss + V(Direction(_frame * .1 + i * Math.Tau / 4)) * (radius + 16), 3, new Color(.94f, .75f, 1, .75f), true);
        else if (state.Frame < 46)
        {
            float progress = state.Frame / 46f;
            DrawArc(boss, 16 + 300 * progress, 0, Mathf.Tau, 96, new Color(1, .82f, 1, 1 - progress), 3, true);
        }
    }

    private void ArtAt(Texture2D? texture, Vector2 center, float height, Color color)
    {
        if (texture == null)
            return;
        Vector2 size = new(height * texture.GetWidth() / texture.GetHeight(), height);
        DrawTextureRect(texture, new Rect2(center - size / 2, size), false, color);
    }

    private void Dashed(Vector2 start, Vector2 end, Color color, float width)
    {
        var line = end - start;
        float length = line.Length();
        var direction = line.Normalized();
        for (float d = 0; d < length; d += 52)
            DrawLine(start + d * direction, start + Math.Min(length, d + 30) * direction, color, width, true);
    }
}
