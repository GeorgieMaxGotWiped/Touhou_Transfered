using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 消弹视觉（Minecraft 像素粒子风格）：
///
///   · `cancel_delay` 期间保留一层 72/255 的静止残影（由 BattleView 画弹体贴图）
///   · 起爆后使用原版 MC 1.21 像素粒子序列（Nearest 硬边采样），由浅到深分为四层：
///     1. 瞬时高亮闪光（`flash.png`）
///     2. 主爆炸像素云（`explosion_0..15.png`，随弹体 `VisualRadius` 缩放并按序号正交旋转）
///     3. 二次扩散白烟团（`generic_7..0.png`，轻微上浮消散）
///     4. 弹色星芒与火星碎屑（`spark_0..7.png` / `glitter_0..7.png`）
///   · 同屏待绘消弹超过 48 发时自动收敛每发粒子数量，保证清屏高峰帧率稳定。
/// </summary>
public sealed partial class CancelFx : Node2D
{
    private const int DenseThreshold = 48;

    private static bool _assetsLoaded;
    private static bool _mcTexturesLoaded;
    private static Texture2D[] _explosion = Array.Empty<Texture2D>();
    private static Texture2D[] _poof = Array.Empty<Texture2D>();
    private static Texture2D[] _spark = Array.Empty<Texture2D>();
    private static Texture2D[] _glitter = Array.Empty<Texture2D>();
    private static Texture2D? _flash;

    /// <summary>弹 → 最后一次被 Sync 报到时的帧号（账本口径见类注释）。</summary>
    private readonly Dictionary<BulletEntity, int> _tracked = new();
    private readonly List<BulletEntity> _stale = new();
    private int _frame;

    internal int TrackedCount => _tracked.Count;

    public CancelFx()
    {
        Name = "CancelFx";
        ZIndex = 5;
        // Minecraft 像素粒子需要硬朗像素边缘
        TextureFilter = TextureFilterEnum.Nearest;
    }

    internal static bool AreMcTexturesLoaded()
    {
        EnsureAssets();
        return _mcTexturesLoaded;
    }

    private static void EnsureAssets()
    {
        if (_assetsLoaded)
            return;
        _assetsLoaded = true;

        Texture2D[] expLoaded = LoadSequence("sprites/particles/mc/explosion_", 0, 15, step: 1);
        Texture2D[] poofLoaded = LoadSequence("sprites/particles/mc/generic_", 7, 0, step: -1);
        Texture2D[] sparkLoaded = LoadSequence("sprites/particles/mc/spark_", 0, 7, step: 1);
        Texture2D[] glitterLoaded = LoadSequence("sprites/particles/mc/glitter_", 0, 7, step: 1);

        const string flashPath = "sprites/particles/mc/flash.png";
        _flash = AssetLibrary.Exists(flashPath) ? AssetLibrary.LoadTexture(flashPath) : null;

        _mcTexturesLoaded = expLoaded.Length == 16
            && poofLoaded.Length == 8
            && sparkLoaded.Length == 8
            && glitterLoaded.Length == 8
            && _flash != null;

        _explosion = expLoaded.Length > 0 ? expLoaded : McParticleSprites.Explosion;
        _poof = poofLoaded.Length > 0 ? poofLoaded : McParticleSprites.Poof;
        _spark = sparkLoaded.Length > 0 ? sparkLoaded : McParticleSprites.Crit;
        _glitter = glitterLoaded.Length > 0 ? glitterLoaded : McParticleSprites.Sparkle;
    }

    private static Texture2D[] LoadSequence(string prefix, int start, int end, int step)
    {
        int capacity = Math.Abs(end - start) + 1;
        var list = new List<Texture2D>(capacity);
        for (int i = start; step > 0 ? i <= end : i >= end; i += step)
        {
            string path = $"{prefix}{i}.png";
            if (!AssetLibrary.Exists(path))
                continue;
            Texture2D? tex = AssetLibrary.LoadTexture(path);
            if (tex != null)
                list.Add(tex);
        }

        return list.ToArray();
    }

    /// <summary>每帧报一次当前仍处于消弹状态的弹（BattleView.SyncBullets 调用）。</summary>
    public void Sync(IReadOnlyList<BulletEntity> canceling)
    {
        _frame++;
        for (int i = 0; i < canceling.Count; i++)
            _tracked[canceling[i]] = _frame;

        if (_tracked.Count > 0)
        {
            _stale.Clear();
            foreach (KeyValuePair<BulletEntity, int> pair in _tracked)
            {
                if (pair.Value != _frame)
                    _stale.Add(pair.Key);
            }

            foreach (BulletEntity bullet in _stale)
                _tracked.Remove(bullet);
        }

        QueueRedraw();
    }

    /// <summary>整批清掉（通关清屏 / 拆场景时用）。</summary>
    public void Clear()
    {
        _tracked.Clear();
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_tracked.Count == 0)
            return;

        EnsureAssets();
        bool dense = _tracked.Count > DenseThreshold;
        foreach (BulletEntity bullet in _tracked.Keys)
            DrawCancel(bullet, dense);
    }

    private void DrawCancel(BulletEntity bullet, bool dense)
    {
        if (bullet.CancelTimer <= 0 || !bullet.CancelRender || bullet.CancelDelay > 0)
            return;

        int duration = Math.Max(1, bullet.CancelDuration);
        float progress = Mathf.Clamp(1f - (float)bullet.CancelTimer / duration, 0f, 1f);
        float baseRadius = BaseRadius(bullet);
        float scale = Mathf.Clamp(baseRadius / 12f, 0.65f, 2.8f);
        float sqrtScale = MathF.Sqrt(scale);
        float x = (float)bullet.X;
        float y = (float)bullet.Y;
        int rank = bullet.CancelRank;

        Color brightBullet = LiftColor(ToColor(bullet.Color));
        Color brightAccent = LiftColor(ToColor(bullet.CancelAccent ?? bullet.Color));

        // 1. 瞬时 MC 爆破闪光
        if (_flash != null && progress < 0.24f)
        {
            float t = progress / 0.24f;
            float size = MathF.Round(Mathf.Clamp(baseRadius * (1.85f + 0.75f * t), 14f, 76f));
            float alpha = MathF.Pow(1f - t, 1.5f) * 0.85f;
            if (alpha > 0.01f)
            {
                Color tint = Colors.White.Lerp(brightAccent, 0.30f);
                tint.A = alpha;
                DrawTextureRect(_flash,
                    new Rect2(MathF.Round(x - size * 0.5f), MathF.Round(y - size * 0.5f), size, size),
                    false, tint);
            }
        }

        // 2. 主 MC 爆炸像素云（正交旋转错落，紧致硬边）
        if (_explosion.Length > 0 && progress < 0.92f)
        {
            float t = progress / 0.92f;
            float eased = MathF.Pow(t, 0.80f);
            int idx = Math.Min(_explosion.Length - 1, (int)(eased * _explosion.Length));
            float size = Mathf.Clamp(MathF.Round(baseRadius * 2.8f / 2f) * 2f, 18f, 92f);
            float alpha = progress > 0.70f ? Math.Clamp((0.92f - progress) / 0.22f, 0f, 1f) : 1f;
            if (alpha > 0.01f)
            {
                Color tint = Colors.White.Lerp(brightBullet, 0.26f);
                tint.A = alpha;
                float rot = (rank & 3) * (MathF.PI * 0.5f);
                DrawSetTransform(new Vector2(MathF.Round(x), MathF.Round(y)), rot, Vector2.One);
                DrawTextureRect(_explosion[idx],
                    new Rect2(-size * 0.5f, -size * 0.5f, size, size),
                    false, tint);
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }
        }

        // 3. 二次扩散 MC 烟团（generic_7 → generic_0，轻微上浮）
        if (_poof.Length > 0)
        {
            int poofCount = dense ? 1 : (baseRadius >= 20f ? 3 : baseRadius < 9f ? 1 : 2);
            for (int i = 0; i < poofCount; i++)
            {
                float delay = 0.05f + Hash01(rank, 10 + i) * 0.08f;
                if (progress < delay)
                    continue;

                float local = Mathf.Clamp((progress - delay) / (1f - delay), 0f, 1f);
                float angle = i * (MathF.Tau / poofCount)
                    + (Hash01(rank, 20 + i) - 0.5f) * 1.1f
                    + rank * 0.71f;
                float distMax = (10f + Hash01(rank, 30 + i) * 10f) * sqrtScale;
                float travel = distMax * (1f - MathF.Exp(-local * 3.4f));
                float upDrift = -local * (5f + 3f * Hash01(rank, 40 + i)) * sqrtScale;
                float px = x + MathF.Cos(angle) * travel;
                float py = y + MathF.Sin(angle) * travel + upDrift;
                float size = MathF.Max(4f, MathF.Round((10f + Hash01(rank, 50 + i) * 5f) * sqrtScale));
                int idx = Math.Min(_poof.Length - 1, (int)(local * _poof.Length));
                float alpha = (local > 0.78f ? Math.Clamp((1f - local) / 0.22f, 0f, 1f) : 1f) * 0.80f;
                if (alpha <= 0.01f)
                    continue;

                Color tint = Colors.White.Lerp(brightBullet, 0.18f);
                tint.A = alpha;
                DrawTextureRect(_poof[idx],
                    new Rect2(MathF.Round(px - size * 0.5f), MathF.Round(py - size * 0.5f), size, size),
                    false, tint);
            }
        }

        // 4. 弹色星芒与火星碎屑（spark / glitter）
        if ((_spark.Length > 0 || _glitter.Length > 0) && progress < 0.88f)
        {
            int shardCount = dense ? 2 : (baseRadius >= 20f ? 5 : baseRadius < 9f ? 2 : 3);
            bool hasOriginBias = Math.Abs(bullet.CancelOriginX - bullet.X) > 1.0
                || Math.Abs(bullet.CancelOriginY - bullet.Y) > 1.0;

            for (int i = 0; i < shardCount; i++)
            {
                float delay = Hash01(rank, 100 + i) * 0.08f;
                if (progress < delay)
                    continue;

                float local = Mathf.Clamp((progress - delay) / (0.88f - delay), 0f, 1f);
                float angle = (i / (float)shardCount) * MathF.Tau
                    + Hash01(rank, 110 + i) * 0.9f
                    + rank * 0.43f;
                float distMax = (14f + Hash01(rank, 120 + i) * 14f) * sqrtScale;
                float drag = 1f - MathF.Exp(-local * 4.2f);
                float px = x + MathF.Cos(angle) * distMax * drag;
                float py = y + MathF.Sin(angle) * distMax * drag + 3.5f * local * local;
                if (hasOriginBias)
                {
                    float kick = 6f * sqrtScale * drag;
                    px += MathF.Cos((float)bullet.CancelAngle) * kick;
                    py += MathF.Sin((float)bullet.CancelAngle) * kick;
                }

                float size = MathF.Max(3f, MathF.Round((7f + Hash01(rank, 130 + i) * 4f) * sqrtScale));
                bool useGlitter = (i & 1) == 1;
                Texture2D[] sheet = (useGlitter && _glitter.Length > 0)
                    ? _glitter
                    : (_spark.Length > 0 ? _spark : _glitter);
                int idx = Math.Min(sheet.Length - 1, (int)(local * sheet.Length));
                float alpha = local > 0.75f ? Math.Clamp((1f - local) / 0.25f, 0f, 1f) : 1f;
                if (alpha <= 0.01f)
                    continue;

                Color tint = useGlitter
                    ? Colors.White.Lerp(brightAccent, 0.55f)
                    : brightBullet;
                tint.A = alpha;
                DrawTextureRect(sheet[idx],
                    new Rect2(MathF.Round(px - size * 0.5f), MathF.Round(py - size * 0.5f), size, size),
                    false, tint);
            }
        }
    }

    /// <summary>
    /// 源版 `_cancel_explosion_base_radius`：按**实际显示尺寸**算（visual_radius），
    /// 不是判定半径。自定义贴图弹另外按贴图高度的一半取大。
    /// </summary>
    private static float BaseRadius(BulletEntity bullet)
    {
        double baseRadius = bullet.VisualRadius;
        if (bullet.HasCustomSprite && bullet.SpriteSize > 0)
            baseRadius = Math.Max(baseRadius, bullet.SpriteSize * 0.5);
        return (float)Math.Max(2.0, baseRadius);
    }

    private static Color LiftColor(Color c)
    {
        float max = MathF.Max(c.R, MathF.Max(c.G, c.B));
        if (max < 0.001f)
            return new Color(0.92f, 0.94f, 0.98f);
        float liftedMax = MathF.Max(max, 0.85f);
        float gain = liftedMax / max;
        Color boosted = new(
            Mathf.Clamp(c.R * gain, 0f, 1f),
            Mathf.Clamp(c.G * gain, 0f, 1f),
            Mathf.Clamp(c.B * gain, 0f, 1f),
            1f);
        return boosted.Lerp(Colors.White, 0.25f);
    }

    private static uint Hash(int rank, int salt)
    {
        unchecked
        {
            uint h = (uint)rank * 0x9E3779B1u ^ (uint)salt * 0x85EBCA77u;
            h ^= h >> 16;
            h *= 0x7FEB352Du;
            h ^= h >> 15;
            h *= 0x846CA68Bu;
            h ^= h >> 16;
            return h;
        }
    }

    private static float Hash01(int rank, int salt) =>
        (Hash(rank, salt) & 0xFFFFFFu) / 16777216f;

    private static Color ToColor(BulletColor color) =>
        new(color.R / 255f, color.G / 255f, color.B / 255f);
}
