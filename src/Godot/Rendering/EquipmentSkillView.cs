using System;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

internal sealed partial class EquipmentSkillView : Node2D
{
    private static readonly Rect2 Area = new(0, 0, (float)BossEntity.AreaWidth, (float)BossEntity.AreaHeight);
    private readonly EquipmentActiveSkill _skill;
    private readonly PlayerState _player;
    private Texture2D? _sword;
    private Texture2D? _creeper;
    private Texture2D?[]? _balloons;
    private Texture2D? _flower;
    private Texture2D? _orb;
    private Texture2D? _minion;
    private Texture2D?[]? _explosions;
    private Texture2D?[]? _poofs;
    private Texture2D?[]? _sparks;
    private GradientTexture2D? _laserGlow;
    private bool _loadedAssets;

    public EquipmentSkillView(EquipmentActiveSkill skill, PlayerState player)
    {
        _skill = skill;
        _player = player;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    private void EnsureAssets()
    {
        if (_loadedAssets)
            return;
        _loadedAssets = true;

        _creeper = LoadOptional("sprites/skills/wither_cloak_creeper.png");
        _balloons = new[]
        {
            LoadOptional("sprites/skills/bonzo_balloon_red.png"),
            LoadOptional("sprites/skills/bonzo_balloon_yellow.png"),
            LoadOptional("sprites/skills/bonzo_balloon_blue.png"),
        };
        _flower = LoadOptional("items/flower_of_truth.png");
        _orb = LoadOptional("sprites/bullets/Overflux_Power_Orb.png");
        _minion = LoadOptional("sprites/enemies/stage4/soul.png");
        _explosions = LoadParticleRange("sprites/particles/mc/explosion_", 0, 15);
        _poofs = LoadParticleRange("sprites/particles/mc/generic_", 7, 0);
        _sparks = LoadParticleRange("sprites/particles/mc/spark_", 0, 7);

        using Image? source = AssetLibrary.LoadImage("sprites/enemies/stage5/goldor/Big_Sword.png");
        if (source != null)
        {
            using Image image = source.GetRegion(new Rect2I(Vector2I.Zero, source.GetSize()));
            image.Convert(Image.Format.Rgba8);
            for (int y = 0; y < image.GetHeight(); y++)
                for (int x = 0; x < image.GetWidth(); x++)
                {
                    Color pixel = image.GetPixel(x, y);
                    if (Math.Max(pixel.R8, Math.Max(pixel.G8, pixel.B8)) < 26)
                        image.SetPixel(x, y, new Color(pixel, 0));
                }
            _sword = ImageTexture.CreateFromImage(image);
        }
    }

    private static Texture2D? LoadOptional(string rel) =>
        AssetLibrary.Exists(rel) ? AssetLibrary.LoadTexture(rel) : null;

    private static Texture2D?[] LoadParticleRange(string prefix, int start, int end)
    {
        int step = end >= start ? 1 : -1;
        int count = Math.Abs(end - start) + 1;
        var list = new Texture2D?[count];
        for (int i = 0; i < count; i++)
        {
            int idx = start + i * step;
            list[i] = LoadOptional($"{prefix}{idx}.png");
        }
        return list;
    }

    public override void _Draw()
    {
        EnsureAssets();

        // 1) Wither Cloak Sword 环绕护盾（原版 MC 苦力怕）
        foreach (var shield in _skill.Shields)
        {
            float radius = (float)EquipmentActiveSkill.ShieldSize;
            Vector2 p = Point(shield.X, shield.Y);
            DrawCircle(p, radius + 3f, new Color(0.42f, 0.84f, 1f, 0.24f), true, -1, true);
            if (_creeper != null)
            {
                DrawCentered(_creeper, p, radius * 3.0f);
            }
            else
            {
                DrawCircle(p, radius, Color.Color8(120, 200, 255), true, -1, true);
                DrawCircle(p, radius, Color.Color8(20, 60, 120), false, 1, true);
            }
        }

        // 2) Bonzo's Staff 气球
        for (int i = 0; i < _skill.Balloons.Count; i++)
        {
            var balloon = _skill.Balloons[i];
            float radius = (float)EquipmentActiveSkill.BalloonRadius;
            Vector2 p = Point(balloon.X, balloon.Y + (int)(Math.Sin(balloon.Animation * .18) * 3));
            DrawLine(p + Vector2.Down * (radius * 0.7f), p + Vector2.Down * (radius + 9), Color.Color8(150, 110, 125), 1.5f);
            Texture2D? tex = _balloons != null ? _balloons[(i + balloon.Animation / 24) % _balloons.Length] : null;
            if (tex != null)
            {
                DrawCircle(p, radius * 1.1f, new Color(1f, 0.6f, 0.8f, 0.16f), true, -1, true);
                DrawCentered(tex, p, radius * 2.25f);
            }
            else
            {
                Color color = balloon.Animation / 12 % 2 == 0
                    ? Color.Color8(240, 130, 150) : Color.Color8(255, 170, 190);
                DrawCircle(p, radius, color, true, -1, true);
            }
        }

        // 3) Flower of Truth（真实物品贴图自转）
        if (_skill.Flower is { } flower)
        {
            float radius = (float)EquipmentActiveSkill.RoseRadius;
            Vector2 p = Point(flower.X, flower.Y);
            DrawCircle(p, radius + 5f, new Color(1f, 0.35f, 0.55f, 0.22f), true, -1, true);
            if (_flower != null)
            {
                float angle = Time.GetTicksMsec() * 0.008f;
                DrawSetTransform(p, angle);
                DrawCentered(_flower, Vector2.Zero, radius * 2.8f);
                DrawSetTransform(Vector2.Zero);
            }
            else
            {
                DrawCircle(p, radius, Color.Color8(255, 90, 140), true, -1, true);
                DrawCircle(p, 4, Color.Color8(255, 220, 230), true, -1, true);
            }
        }

        // 4) Overflux Power Orb（真实 3D 宝珠贴图 + 充能进度弧）
        if (_skill.PowerOrb is { } orb)
            DrawOrb(orb);

        // 5) Summoning Ring 随从（Catacombs 灵魂贴图）
        foreach (var minion in _skill.Minions)
        {
            float radius = (float)EquipmentActiveSkill.MinionRadius;
            Vector2 p = Point(minion.X, minion.Y);
            Color tint = ColorOf(minion.Color);
            DrawCircle(p, radius + 4f, new Color(tint, 0.28f), true, -1, true);
            DrawArc(p, radius + 2f, 0, Mathf.Tau, 20, new Color(tint, 0.65f), 1.2f, true);
            if (_minion != null)
            {
                DrawCentered(_minion, p, radius * 2.9f);
            }
            else
            {
                DrawCircle(p, radius, tint, true, -1, true);
                DrawCircle(p, radius, Color.Color8(30, 30, 60), false, 1, true);
            }
        }

        // 6) 爆发技能（Dragon Breath / Giant's Sword）
        foreach (var burst in _skill.Bursts)
        {
            if (burst.Dragon)
                DrawDragon(burst);
            else
                DrawSword(burst);

            foreach (var spark in burst.Sparks)
            {
                float alpha = burst.Dragon ? spark.Frames / 26f * .88f : spark.Frames / 30f * .92f;
                Vector2 sp = Point(spark.X, spark.Y);
                Texture2D? sparkTex = _sparks != null && _sparks.Length > 0
                    ? _sparks[Math.Clamp((30 - spark.Frames) * _sparks.Length / 30, 0, _sparks.Length - 1)]
                    : null;
                if (sparkTex != null)
                    DrawCentered(sparkTex, sp, Math.Max(8f, spark.Size * 3.0f), ColorOf(spark.Color, alpha));
                else
                    DrawCircle(sp, spark.Size, ColorOf(spark.Color, alpha), true, -1, true);
            }
        }

        if (_skill.LaserActive)
        {
            Vector2 p = Point(_player.X, _player.Y);
            float reach = (float)_skill.LaserReach;
            float half = 32 * Mathf.Sqrt(reach);
            DrawTextureRect(_laserGlow ??= LaserView.CreateSkillGlow(),
                new Rect2(p.X - half, p.Y * (1 - reach), half * 2, p.Y * reach), false);
            DrawLine(new Vector2(p.X, 0), p, new Color(1, .83f, .83f), 2, true);
        }
    }

    private void DrawOrb(EquipmentActiveSkill.Orb orb)
    {
        float t = (1200 - orb.Frames) / 60f;
        float bob = Mathf.Sin(t * 3.2f) * 3.0f;
        Vector2 p = Point(orb.X, orb.Y + bob);
        float pulse = .78f + .22f * Mathf.Sin(t * 8f);
        float radius = (float)EquipmentActiveSkill.OrbRadius;

        DrawCircle(p, radius * pulse, new Color(0.24f, 0.90f, 0.50f, 0.14f), true, -1, true);
        DrawArc(p, radius * pulse, 0, Mathf.Tau, 32, Color.Color8(90, 235, 145, 180), 2f, true);

        if (_orb != null)
            DrawCentered(_orb, p, 30f);
        else
            DrawCircle(p, Math.Max(4, radius / 3), Color.Color8(120, 255, 170), true, -1, true);

        if (orb.Charge > 0)
        {
            float angle = -Mathf.Tau * orb.Charge / EquipmentActiveSkill.OrbChargeFrames;
            DrawArc(p, radius + 4, angle, 0, 64, Colors.White, 2.5f, true);
        }
    }

    private void DrawDragon(EquipmentActiveSkill.Burst burst)
    {
        Vector2 p = Point(burst.X, burst.Y);
        int age = burst.Age;
        float progress = Math.Clamp(age / (float)Math.Max(1, burst.Duration), 0f, 1f);
        float fade = Math.Clamp(1f - progress * 0.9f, 0f, 1f);

        // 用 MC 原版爆炸云与烟尘粒子柱取代生硬纯色矩形
        int steps = Math.Max(6, (int)(p.Y / 28f));
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            float yy = p.Y * (1f - t);
            float wobble = Mathf.Sin(age * 0.45f + i * 1.1f) * (6f + 8f * t);
            float sz = (34f + 22f * (1f - t) + 10f * Mathf.Sin(age * 0.35f + i)) * (0.75f + 0.35f * fade);
            float rot = ((i + age / 2) & 3) * (Mathf.Pi * 0.5f);
            Vector2 pos = new(p.X + wobble, yy);

            if (_poofs != null && _poofs.Length > 0)
            {
                int pi = Math.Clamp((int)((progress * 0.7f + (i % 3) * 0.1f) * _poofs.Length), 0, _poofs.Length - 1);
                if (_poofs[pi] is { } pTex)
                {
                    Color tint = i % 2 == 0
                        ? new Color(1f, 0.58f, 0.20f, 0.72f * fade)
                        : new Color(0.86f, 0.36f, 0.96f, 0.52f * fade);
                    DrawSetTransform(pos, rot);
                    DrawCentered(pTex, Vector2.Zero, sz * 1.25f, tint);
                    DrawSetTransform(Vector2.Zero);
                }
            }
            if (_explosions != null && _explosions.Length > 0 && i % 2 == 0)
            {
                int ei = Math.Clamp((int)((progress * 0.85f + (i % 4) * 0.05f) * _explosions.Length), 0, _explosions.Length - 1);
                if (_explosions[ei] is { } eTex)
                {
                    DrawSetTransform(pos, -rot);
                    DrawCentered(eTex, Vector2.Zero, sz, new Color(1f, 0.76f, 0.36f, 0.84f * fade));
                    DrawSetTransform(Vector2.Zero);
                }
            }
        }

        // 中心热核光芯
        DrawLine(new Vector2(p.X, 0), p - new Vector2(0, 8), new Color(1f, 0.94f, 0.72f, 0.75f * fade), 2.5f, true);

        if (age <= 26)
        {
            float p2 = age / 26f, rx = 10 + p2 * 130;
            Ellipse(p, rx, Math.Max(3, rx * .22f), Glow(255, 165, 65, 220 * (1 - p2)), 2.5f);
        }
        if (age is >= 4 and <= 30)
        {
            float p2 = (age - 4) / 26f, rx = 14 + p2 * 150;
            Ellipse(new Vector2(p.X, p.Y * (1 - p2)), rx, Math.Max(3, rx * .18f),
                Glow(255, 210, 110, 210 * (1 - p2)), 2.5f);
        }
    }

    private void DrawSword(EquipmentActiveSkill.Burst burst)
    {
        Vector2 impact = Point(burst.X, burst.Y);
        int age = burst.Age;
        if (age < 20)
        {
            float progress = age / 20f;
            float y = Mathf.Lerp(-230, impact.Y, progress * progress);
            if (y > 79)
                DrawLine(new Vector2(impact.X, 0), new Vector2(impact.X, y - 79), Color.Color8(255, 235, 170), 2, true);
            for (int i = 2; i >= 0; i--)
                SwordAt(new Vector2(impact.X, y - 26 * (i + 1)), (80 - i * 25) / 255f);
            SwordAt(new Vector2(impact.X, y), 1);
            return;
        }

        int impactAge = age - 20;
        float fade = Math.Max(0, 1 - impactAge / 54f);
        for (int i = 0; i < 5; i++)
            DrawCircle(impact, 76 - i * 12, Glow(255, 200, 110, fade * 10), true, -1, true);
        if (impactAge <= 20)
        {
            float progress = impactAge / 20f, rx = 30 + progress * 300, ry = Math.Max(4, rx * .5f);
            Ellipse(impact, rx, ry, Glow(255, 215, 120, 230 * (1 - progress)), 4);
            Ellipse(impact, Math.Max(2, rx - 26), Math.Max(3, ry - 14), Glow(255, 160, 60, 200 * (1 - progress)), 3);
        }
        if (impactAge < 8)
            DrawRect(Area, Glow(255, 245, 220, 150 * (1 - impactAge / 8f)));
        SwordAt(impact + new Vector2(0, impactAge < 10 ? Mathf.Sin(impactAge * 2f) * 1.5f : 0), 1);
    }

    private void SwordAt(Vector2 position, float alpha)
    {
        if (_sword == null)
            return;
        DrawSetTransform(position, Mathf.Pi / 4);
        DrawTextureRect(_sword, new Rect2(-60, -60, 120, 120), false, new Color(1, 1, 1, alpha));
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawCentered(Texture2D texture, Vector2 center, float targetSize, Color? modulate = null)
    {
        float w = texture.GetWidth();
        float h = texture.GetHeight();
        float scale = targetSize / Math.Max(1f, Math.Max(w, h));
        var size = new Vector2(w * scale, h * scale);
        DrawTextureRect(texture, new Rect2(center - size * 0.5f, size), false, modulate ?? Colors.White);
    }

    private void Ellipse(Vector2 center, float rx, float ry, Color color, float width)
    {
        var points = new Vector2[97];
        for (int i = 0; i < points.Length; i++)
        {
            float angle = Mathf.Tau * i / (points.Length - 1);
            points[i] = center + new Vector2(rx * Mathf.Cos(angle), ry * Mathf.Sin(angle));
        }
        DrawPolyline(points, color, width, true);
    }

    private static Vector2 Point(double x, double y) => new((float)x, (float)y);
    private static Color ColorOf(BulletColor color, float alpha = 1) => Glow(color.R, color.G, color.B, alpha * 255);
    private static Color Glow(byte r, byte g, byte b, float alpha) => new(r / 255f, g / 255f, b / 255f, alpha / 255);
}
