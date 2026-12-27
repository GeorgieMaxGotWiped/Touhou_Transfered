using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 战斗特效层（Minecraft 像素粒子风格）：
///
///   · <see cref="HitSparkFX"/>      自机弹命中：MC 暴击星 + 贴图采样像素碎屑 + 烟尘微粒 + 伤害心形指示
///   · <see cref="EnemyHitFlashFX"/> 被弹目标受击闪烁（小怪为 6 帧 MC 受击红闪，Boss 沿用原版 5 帧白色剪影闪）
///   · <see cref="EnemyDeathFX"/>    击破：MC 生物倒伏红闪 → 瞬间化作白色烟团（Poof）+ 像素碎块 + 经验闪粒（44 / Boss 112 帧）
///   · <see cref="BulletClearWaveFX"/> 清弹涟漪（34 帧）
///
/// 这些特效挂在战斗区根节点下（跟着震屏一起动），ZIndex 1：压在背景/敌机之上、
/// 弹幕（2）与自机之下；像素粒子通过 Nearest 采样的子层 <see cref="PixelLayer"/> 绘制以保持硬朗像素边缘。
/// </summary>
public sealed partial class CombatFx : Node2D
{
    private const int SmallDeathFrames = 44;
    private const int BossDeathFrames = 112;
    private const int MaxDeathEffects = 28;
    private const int MaxClearEffects = 8;
    private const int MaxHitEffects = 48;

    private readonly List<Effect> _items = new();
    private readonly List<PixelDraw> _pixelDraws = new();
    private PixelLayer? _pixelLayer;

    public Texture2D? BossArt { get; set; }
    public double BossArtHeight { get; set; }
    internal (BossEntity Boss, Vector2 Center)? BossVisual { private get; set; }

    private (double X, double Y) VisualCenter(ICombatTarget target)
    {
        if (BossVisual is { } visual && ReferenceEquals(visual.Boss, target))
            return (visual.Center.X, visual.Center.Y);

        var hitbox = target.Hitbox;
        return (hitbox.X, hitbox.Y);
    }

    /// <summary>同一目标只起一次击破演出。</summary>
    private readonly HashSet<ICombatTarget> _deathStarted =
        new(ReferenceEqualityComparer.Instance);

    public CombatFx()
    {
        Name = "CombatFx";
        ZIndex = 1;
        TextureFilter = TextureFilterEnum.Linear;
        // 由 StageState 按逻辑帧推进（暂停时不走）。
        SetProcess(false);
    }

    public override void _Ready()
    {
        _pixelLayer = new PixelLayer(_pixelDraws)
        {
            Name = "CombatFxPixels",
            TextureFilter = TextureFilterEnum.Nearest,
        };
        AddChild(_pixelLayer);
    }

    public int Count => _items.Count;

    // ------------------------------------------------------------------
    // 外部入口
    // ------------------------------------------------------------------

    /// <summary>命中受击反馈：目标 MC 红闪 + 像素暴击/碎屑粒子（9px 内合并）。</summary>
    public void AddHit(in HitFxEvent e)
    {
        if (e.Target != null)
        {
            EnemyHitFlashFX? flash = null;
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (_items[i] is EnemyHitFlashFX existing
                    && ReferenceEquals(existing.Target, e.Target))
                {
                    existing.Refresh();
                    flash = existing;
                    break;
                }
            }

            if (flash == null)
            {
                if (CountOf<EnemyHitFlashFX>() >= MaxHitEffects)
                    RemoveFirst<EnemyHitFlashFX>();
                _items.Add(new EnemyHitFlashFX(this, e.Target));
            }
        }

        for (int i = _items.Count - 1; i >= 0; i--)
        {
            if (_items[i] is HitSparkFX spark && spark.Age < 2.0
                && Math.Abs(spark.X - e.X) < 9.0 && Math.Abs(spark.Y - e.Y) < 9.0)
            {
                spark.Merge(e);
                return;
            }
        }

        if (CountOf<HitSparkFX>() >= MaxHitEffects)
            RemoveFirst<HitSparkFX>();
        _items.Add(new HitSparkFX(this, e));
    }

    /// <summary>击破演出（每个目标只起一次；可复活目标传 repeatable: true）。</summary>
    public void SpawnEnemyDeath(ICombatTarget target, Texture2D? body, double height, bool isBoss, bool repeatable = false)
    {
        if (!repeatable && !_deathStarted.Add(target))
            return;

        if (CountOf<EnemyDeathFX>() >= MaxDeathEffects)
            RemoveFirst<EnemyDeathFX>();
        _items.Add(new EnemyDeathFX(this, target, body, height, isBoss));
    }

    internal bool HasDeathEffect(ICombatTarget target) =>
        _items.Exists(effect => effect is EnemyDeathFX death && ReferenceEquals(death.Target, target));

    /// <summary>清弹涟漪（同点 4 帧内合并）。</summary>
    public void AddClear(in ClearFxEvent e)
    {
        foreach (Effect item in _items)
        {
            if (item is BulletClearWaveFX wave && wave.Age < 4.0
                && Math.Abs(wave.X - e.X) < 18.0 && Math.Abs(wave.Y - e.Y) < 18.0)
            {
                wave.TargetRadius = Math.Max(wave.TargetRadius, Math.Max(32.0, e.Radius));
                wave.Count = Math.Max(wave.Count, e.Count);
                return;
            }
        }

        if (CountOf<BulletClearWaveFX>() >= MaxClearEffects)
            RemoveFirst<BulletClearWaveFX>();
        _items.Add(new BulletClearWaveFX(e));
    }

    public void ClearAll()
    {
        _items.Clear();
        _pixelDraws.Clear();
        _deathStarted.Clear();
        QueueRedraw();
        _pixelLayer?.QueueRedraw();
    }

    private int CountOf<T>() where T : Effect
    {
        int n = 0;
        foreach (Effect item in _items)
        {
            if (item is T)
                n++;
        }
        return n;
    }

    private void RemoveFirst<T>() where T : Effect
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i] is T)
            {
                _items.RemoveAt(i);
                return;
            }
        }
    }

    // ------------------------------------------------------------------
    // 推进与绘制
    // ------------------------------------------------------------------

    /// <summary>推进一帧（由 StageState 按逻辑帧调用；暂停时自然不推进）。</summary>
    public void Tick(double dt)
    {
        if (_items.Count == 0)
            return;

        for (int i = _items.Count - 1; i >= 0; i--)
        {
            _items[i].Update(dt);
            if (_items[i].Done)
                _items.RemoveAt(i);
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        _pixelDraws.Clear();
        foreach (Effect item in _items)
            item.Draw(this);

        _pixelLayer?.QueueRedraw();
    }

    internal void DrawPixelParticle(Texture2D texture, double cx, double cy, double size, Color modulate)
    {
        float s = MathF.Max(2f, MathF.Round((float)size));
        float x = MathF.Round((float)cx - s * 0.5f);
        float y = MathF.Round((float)cy - s * 0.5f);
        _pixelDraws.Add(new PixelDraw(texture, new Rect2(x, y, s, s), modulate));
    }

    private readonly record struct PixelDraw(Texture2D Texture, Rect2 Rect, Color Modulate);

    /// <summary>Nearest 过滤的像素粒子绘制子层，直接读取宿主帧内收集的粒子列表。</summary>
    private sealed partial class PixelLayer : Node2D
    {
        private readonly List<PixelDraw> _draws;

        public PixelLayer(List<PixelDraw> draws) => _draws = draws;

        public override void _Draw()
        {
            for (int i = 0; i < _draws.Count; i++)
            {
                PixelDraw draw = _draws[i];
                DrawTextureRect(draw.Texture, draw.Rect, false, draw.Modulate);
            }
        }
    }

    // ------------------------------------------------------------------
    // 小工具
    // ------------------------------------------------------------------

    internal static double Clamp01(double v) => Math.Clamp(v, 0.0, 1.0);

    internal static double EaseOutCubic(double t)
    {
        t = Clamp01(t);
        return 1.0 - Math.Pow(1.0 - t, 3.0);
    }

    internal static double EaseInOut(double t)
    {
        t = Clamp01(t);
        return t * t * (3.0 - 2.0 * t);
    }

    internal static (double R, double G, double B) Mix((double R, double G, double B) a,
                                                      (double R, double G, double B) b,
                                                      double amount)
    {
        amount = Clamp01(amount);
        return (a.R + (b.R - a.R) * amount,
                a.G + (b.G - a.G) * amount,
                a.B + (b.B - a.B) * amount);
    }

    internal static Color ToColor((double R, double G, double B) c, double alpha) =>
        new((float)(c.R / 255.0), (float)(c.G / 255.0), (float)(c.B / 255.0),
            (float)Math.Clamp(alpha, 0.0, 1.0));

    internal static Color ToColor((byte R, byte G, byte B) c, double alpha) =>
        new(c.R / 255f, c.G / 255f, c.B / 255f, (float)Math.Clamp(alpha, 0.0, 1.0));

    /// <summary>视觉专用随机数（不参与逻辑结算）。</summary>
    internal sealed class Rng
    {
        private readonly Random _random;
        private bool _hasSpare;
        private double _spare;

        public Rng(int seed) => _random = new Random(seed);

        public double Uniform(double a, double b) => a + (b - a) * _random.NextDouble();

        /// <summary>正态分布（Box-Muller）。</summary>
        public double Gauss(double sigma)
        {
            if (_hasSpare)
            {
                _hasSpare = false;
                return _spare * sigma;
            }

            double u1 = 1.0 - _random.NextDouble();
            double u2 = _random.NextDouble();
            double magnitude = Math.Sqrt(-2.0 * Math.Log(u1));
            _spare = magnitude * Math.Sin(2.0 * Math.PI * u2);
            _hasSpare = true;
            return magnitude * Math.Cos(2.0 * Math.PI * u2) * sigma;
        }

        public int NextInt(int minInclusive, int maxInclusive)
            => _random.Next(minInclusive, maxInclusive + 1);

        public int Choice(params int[] values) => values[_random.Next(values.Length)];
    }

    // ------------------------------------------------------------------
    // 剪影缓存（用于 MC 受击/死亡红闪着色）
    // ------------------------------------------------------------------

    private static readonly Dictionary<(Texture2D, int), ImageTexture?> WhiteCache = new();

    internal static ImageTexture? WhiteSilhouette(Texture2D? body)
    {
        if (body == null)
            return null;

        var key = (body, 0);
        if (WhiteCache.TryGetValue(key, out ImageTexture? cached))
            return cached;

        using Image? image = body.GetImage();
        if (image == null)
        {
            WhiteCache[key] = null;
            return null;
        }

        if (image.IsCompressed())
            image.Decompress();
        if (image.GetFormat() != Image.Format.Rgba8)
            image.Convert(Image.Format.Rgba8);
        if (image.HasMipmaps())
            image.ClearMipmaps();

        byte[] pixels = image.GetData();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            byte alpha = pixels[i + 3];
            byte value = alpha >= 28 ? (byte)255 : (byte)0;
            pixels[i] = 255;
            pixels[i + 1] = 255;
            pixels[i + 2] = 255;
            pixels[i + 3] = value;
        }

        using Image? white = Image.CreateFromData(image.GetWidth(), image.GetHeight(), false,
                                                  Image.Format.Rgba8, pixels);
        if (white == null)
        {
            WhiteCache[key] = null;
            return null;
        }

        ImageTexture texture = ImageTexture.CreateFromImage(white);
        WhiteCache[key] = texture;
        return texture;
    }

    /// <summary>把贴图按逻辑高度铺到 (cx, cy) 居中，返回实际矩形。</summary>
    internal static Rect2 Centered(Texture2D texture, double height,
                                   double cx, double cy, double grow = 1.0)
    {
        double scale = height / Math.Max(1.0, texture.GetHeight()) * grow;
        double w = texture.GetWidth() * scale;
        double h = texture.GetHeight() * scale;
        return new Rect2((float)(cx - w * 0.5), (float)(cy - h * 0.5),
                         (float)w, (float)h);
    }

    // ------------------------------------------------------------------
    // 特效基类
    // ------------------------------------------------------------------

    private abstract class Effect
    {
        public double Age;

        public abstract bool Done { get; }

        public abstract void Update(double dt);

        public abstract void Draw(CombatFx host);

        protected static double Advance(ref double age, double dt)
            => age += Math.Max(0.0, dt) * 60.0;   // 帧口径：60fps
    }

    // ==================================================================
    // HitSparkFX：MC 命中粒子溅射（Crit 星 + 贴图采样像素碎屑 + 微烟 + 伤害心形）
    // ==================================================================
    private sealed class HitSparkFX : Effect
    {
        private readonly double _duration = 20.0;
        private readonly double _impactAngle;

        private readonly List<(double Angle, double Speed, double Delay, double LifeFrames,
                               double Size, (double R, double G, double B) Color)> _crits = new();
        private readonly List<(double Angle, double Speed, double Delay, double LifeFrames,
                               double Size, int Variant, (byte R, byte G, byte B) Color)> _crumbs = new();
        private readonly List<(double Dx, double Dy, double Delay, double LifeFrames, double Size)> _puffs = new();

        private bool _hasHeart;
        private readonly double _heartVx;
        private readonly double _heartVy;
        private readonly double _heartSize;
        private const double HeartLifeFrames = 15.0;

        public double X { get; }
        public double Y { get; }
        public double Intensity { get; private set; }

        public HitSparkFX(CombatFx host, in HitFxEvent e)
        {
            X = e.X;
            Y = e.Y;
            _impactAngle = e.Angle;
            Intensity = Math.Clamp(e.Strength, 0.75, 2.4);

            Texture2D? body = e.Target != null ? host.ResolveBody(e.Target) : null;
            var sampled = McParticleSprites.SampleSpriteColors(body);
            var palette = sampled.Length > 0
                ? sampled
                : McParticleSprites.BuildFallbackPalette(e.R, e.G, e.B);

            int seed = (int)(long)Math.Abs(X * 31 + Y * 53 + _impactAngle * 97 + e.Damage * 17);
            var rng = new Rng(seed);
            double backAngle = _impactAngle + Math.PI;
            (double R, double G, double B) targetTint = CombatFx.Mix((e.R, e.G, e.B), (255, 255, 255), 0.45);

            // 1. MC 暴击星 (crit / enchanted_hit)
            for (int i = 0; i < 5; i++)
            {
                (double R, double G, double B) color = i switch
                {
                    0 => (255, 218, 122),
                    1 => (255, 246, 206),
                    2 => (138, 242, 255),
                    3 => (255, 214, 118),
                    _ => targetTint,
                };
                _crits.Add((backAngle + rng.Gauss(0.95),
                            rng.Uniform(14.0, 28.0),
                            rng.Uniform(0.0, 1.5),
                            rng.Uniform(10.0, 17.0),
                            rng.Uniform(7.0, 11.0),
                            color));
            }

            // 2. 贴图采样像素碎屑 (block/mob crumb)
            for (int i = 0; i < 5; i++)
            {
                (byte R, byte G, byte B) swatch = palette[rng.NextInt(0, palette.Length - 1)];
                _crumbs.Add((backAngle + rng.Gauss(1.05),
                             rng.Uniform(12.0, 25.0),
                             rng.Uniform(0.0, 2.0),
                             rng.Uniform(12.0, 18.0),
                             rng.Uniform(3.0, 5.0),
                             rng.NextInt(0, McParticleSprites.Crumb.Length - 1),
                             swatch));
            }

            // 3. 轻质撞击烟尘微粒
            for (int i = 0; i < 2; i++)
            {
                _puffs.Add((rng.Uniform(-4.0, 4.0),
                            rng.Uniform(-5.0, 2.0),
                            rng.Uniform(0.0, 1.5),
                            rng.Uniform(9.0, 13.0),
                            rng.Uniform(7.0, 9.0)));
            }

            // 4. MC 1.9+ 伤害心形粒子（强击或约 1/3 概率出现）
            _hasHeart = Intensity >= 1.15 || rng.NextInt(0, 2) == 0;
            _heartVx = rng.Uniform(-0.55, 0.55);
            _heartVy = rng.Uniform(-1.55, -1.05);
            _heartSize = rng.Uniform(8.0, 10.0);
        }

        public override bool Done => Age >= _duration;

        public void Merge(in HitFxEvent e)
        {
            double strength = Math.Clamp(e.Strength, 0.75, 2.4);
            Intensity = Math.Min(2.4, Math.Max(Intensity, strength) + 0.13 * strength);
            _hasHeart = true;
        }

        public override void Update(double dt) => Advance(ref Age, dt);

        public override void Draw(CombatFx host)
        {
            if (Done)
                return;

            int activeCount = Intensity >= 1.55 ? 5 : Intensity >= 1.05 ? 4 : 3;

            // --- 1. 微烟尘 ---
            ImageTexture[] poofFrames = McParticleSprites.Poof;
            for (int i = 0; i < _puffs.Count; i++)
            {
                var (dx, dy, delay, lifeFrames, size) = _puffs[i];
                double local = Age - delay;
                if (local < 0.0 || local >= lifeFrames)
                    continue;

                double q = local / lifeFrames;
                int frame = Math.Clamp(3 + (int)(q * 5.0), 3, poofFrames.Length - 1);
                double px = X + dx * (1.0 + q * 0.6);
                double py = Y + dy - local * 0.25;
                host.DrawPixelParticle(poofFrames[frame], px, py, size,
                    new Color(1f, 1f, 1f, 0.78f));
            }

            // --- 2. 贴图采样像素碎屑 ---
            ImageTexture[] crumbFrames = McParticleSprites.Crumb;
            for (int i = 0; i < activeCount && i < _crumbs.Count; i++)
            {
                var (angle, speed, delay, lifeFrames, size0, variant, color) = _crumbs[i];
                double local = Age - delay;
                if (local < 0.0 || local >= lifeFrames)
                    continue;

                double q = local / lifeFrames;
                double travel = speed * (1.0 - Math.Exp(-local / 4.6));
                double px = X + Math.Cos(angle) * travel;
                double py = Y + Math.Sin(angle) * travel + 0.048 * local * local;
                double size = q > 0.8 ? size0 * (1.0 - (q - 0.8) / 0.2 * 0.5) : size0;
                host.DrawPixelParticle(crumbFrames[variant], px, py, size,
                    CombatFx.ToColor(color, 1.0));
            }

            // --- 3. MC 暴击星 ---
            ImageTexture[] critFrames = McParticleSprites.Crit;
            for (int i = 0; i < activeCount && i < _crits.Count; i++)
            {
                var (angle, speed, delay, lifeFrames, size, color) = _crits[i];
                double local = Age - delay;
                if (local < 0.0 || local >= lifeFrames)
                    continue;

                double q = local / lifeFrames;
                double travel = speed * (1.0 - Math.Exp(-local / 4.2));
                double px = X + Math.Cos(angle) * travel;
                double py = Y + Math.Sin(angle) * travel + 0.028 * local * local;
                int frame = Math.Min(critFrames.Length - 1, (int)(q * critFrames.Length));
                double alpha = q > 0.85 ? (1.0 - (q - 0.85) / 0.15) : 1.0;
                host.DrawPixelParticle(critFrames[frame], px, py, size,
                    CombatFx.ToColor(color, alpha));
            }

            // --- 4. MC 伤害心形指示 ---
            if (_hasHeart && Age >= 0.0 && Age < HeartLifeFrames)
            {
                double q = Age / HeartLifeFrames;
                double px = X + _heartVx * Age;
                double py = Y + _heartVy * Age + 0.065 * Age * Age;
                double alpha = Age >= HeartLifeFrames - 2.0
                    ? Math.Clamp((HeartLifeFrames - Age) / 2.0, 0.0, 1.0)
                    : 1.0;
                host.DrawPixelParticle(McParticleSprites.DamageHeart, px, py, _heartSize,
                    new Color(1f, 1f, 1f, (float)alpha));
            }
        }
    }

    // ==================================================================
    // EnemyHitFlashFX：小怪 MC 受击红闪（6 帧） / Boss 原版白色剪影闪（5 帧）
    // ==================================================================
    private sealed class EnemyHitFlashFX : Effect
    {
        private const double BossFlashOpacity = 0.26;
        private const double MinionFlashOpacity = 0.58;
        private readonly double _duration;
        private readonly ImageTexture? _white;
        private readonly double _size;
        private readonly Texture2D? _body;
        private readonly double _height;

        public ICombatTarget Target { get; }

        public EnemyHitFlashFX(CombatFx host, ICombatTarget target)
        {
            Target = target;
            _duration = target is BossEntity ? 5.0 : 6.0;
            _body = host.ResolveBody(target);
            _white = WhiteSilhouette(_body);
            _size = _body != null
                ? Math.Max(12.0, _body.GetHeight() * 0.5)
                : Math.Max(7.0, target.Hitbox.Rx);
            _height = host.ResolveHeight(target, _body);
        }

        public override bool Done => Age >= _duration;

        public void Refresh() => Age = 0.0;

        public override void Update(double dt) => Advance(ref Age, dt);

        public override void Draw(CombatFx host)
        {
            if (Done)
                return;

            double p = CombatFx.Clamp01(Age / _duration);
            (double x, double y) = host.VisualCenter(Target);

            if (Target is BossEntity)
            {
                double bossAlpha = BossFlashOpacity * Math.Pow(1.0 - p, 0.62);
                if (bossAlpha <= 0.0)
                    return;

                if (_white != null && _body != null && _height > 0)
                {
                    double scale = 1.0 + 0.035 * Math.Sin(Math.PI * p);
                    Rect2 rect = Centered(_white, _height, x, y, scale);
                    host.DrawTextureRect(_white, rect, false,
                                         new Color(1f, 250f / 255f, 1f, (float)bossAlpha));
                    return;
                }

                host.DrawCircle(new Vector2((float)x, (float)y),
                                (float)(_size * (1.0 + 0.08 * p)),
                                new Color(1f, 1f, 1f, (float)bossAlpha));
                return;
            }

            double envelope = p < 0.45 ? 1.0 : 1.0 - (p - 0.45) / 0.55;
            double alpha = MinionFlashOpacity * CombatFx.Clamp01(envelope);
            if (alpha <= 0.0)
                return;

            var hurtRed = new Color(1f, 0.18f, 0.18f, (float)alpha);
            if (_white != null && _body != null && _height > 0)
            {
                Rect2 rect = Centered(_white, _height, x, y, 1.0);
                host.DrawTextureRect(_white, rect, false, hurtRed);
                return;
            }

            float side = MathF.Max(8f, MathF.Round((float)(_size * 1.8)));
            float rx = MathF.Round((float)x - side * 0.5f);
            float ry = MathF.Round((float)y - side * 0.5f);
            host.DrawRect(new Rect2(rx, ry, side, side), hurtRed);
        }
    }

    // ==================================================================
    // EnemyDeathFX：MC 生物倒伏红闪 → POOF! 白烟 + 像素碎屑 + 上升闪粒
    // ==================================================================
    private sealed class EnemyDeathFX : Effect
    {
        internal ICombatTarget Target { get; }
        private readonly double _duration;
        private readonly double _tumbleFrames;
        private readonly double _radius;
        private readonly double _halfW;
        private readonly double _halfH;
        private readonly bool _isBoss;
        private readonly Texture2D? _body;
        private readonly ImageTexture? _white;
        private readonly double _height;
        private readonly double _x;
        private readonly double _y;
        private readonly int _tiltSign;

        private readonly List<(double Ox, double Oy, double Vx, double Vy, double Delay,
                               double LifeFrames, double Size, (byte R, byte G, byte B) Shade)> _poofs = new();
        private readonly List<(double Ox, double Oy, double Vx, double Vy, double Delay,
                               double LifeFrames, double Size)> _explosions = new();
        private readonly List<(double Ox, double Oy, double Angle, double Speed, double Delay,
                               double LifeFrames, double Size, (double R, double G, double B) Color)> _crits = new();
        private readonly List<(double Ox, double Oy, double Angle, double Speed, double Delay,
                               double LifeFrames, double Size, int Variant, (byte R, byte G, byte B) Color)> _crumbs = new();
        private readonly List<(double Ox, double Oy, double RiseSpeed, double Delay,
                               double LifeFrames, double Size, double Phase, bool UseCrit,
                               (byte R, byte G, byte B) Color)> _motes = new();

        public EnemyDeathFX(CombatFx host, ICombatTarget target, Texture2D? body,
                            double height, bool isBoss)
        {
            Target = target;
            _isBoss = isBoss;
            _duration = isBoss ? BossDeathFrames : SmallDeathFrames;
            (_x, _y) = host.VisualCenter(target);
            _body = body;
            _white = WhiteSilhouette(body);
            _height = height;
            _tumbleFrames = _body != null && _height > 0 ? (isBoss ? 42.0 : 12.0) : 0.0;

            double baseHeight = body != null && height > 0
                ? height
                : Math.Max(24.0, target.Hitbox.Ry * 2.0);
            _radius = Math.Max(18.0, Math.Min(190.0, baseHeight * (isBoss ? 0.54 : 0.74)));

            if (body != null && height > 0)
            {
                double scale = height / Math.Max(1.0, body.GetHeight());
                _halfW = Math.Max(8.0, body.GetWidth() * scale * 0.42);
                _halfH = Math.Max(8.0, height * 0.42);
            }
            else
            {
                _halfW = Math.Max(10.0, _radius * 0.65);
                _halfH = Math.Max(10.0, _radius * 0.65);
            }

            BulletColor fxColor = target.FxColor;
            var sampled = McParticleSprites.SampleSpriteColors(body);
            var palette = sampled.Length > 0
                ? sampled
                : McParticleSprites.BuildFallbackPalette(fxColor.R, fxColor.G, fxColor.B);

            int seed = (int)(long)Math.Abs(_x * 37 + _y * 61 + _radius * 11);
            var rng = new Rng(seed);
            _tiltSign = rng.Choice(-1, 1);

            double sizeFactor = Math.Clamp(_radius / 32.0, 0.85, 1.55);

            // 1. 击破前摇 / 致命一击即时粒子
            if (isBoss)
            {
                // Boss 倒伏前摇（delay 2..38）：机身爆出多团像素小爆炸 + 暴击星 + 碎屑
                for (int i = 0; i < 14; i++)
                {
                    double delay = rng.Uniform(2.0, 38.0);
                    double life = Math.Min(rng.Uniform(14.0, 22.0), _duration - delay - 0.5);
                    _explosions.Add((rng.Uniform(-_halfW, _halfW),
                                     rng.Uniform(-_halfH, _halfH),
                                     rng.Uniform(-0.45, 0.45),
                                     rng.Uniform(-0.75, -0.15),
                                     delay, life,
                                     rng.Uniform(14.0, 24.0)));
                }

                for (int i = 0; i < 12; i++)
                {
                    double delay = rng.Uniform(1.0, 36.0);
                    double life = Math.Min(rng.Uniform(12.0, 20.0), _duration - delay - 0.5);
                    (double R, double G, double B) c = i % 3 == 0
                        ? (138, 242, 255)
                        : (255, 224, 128);
                    _crits.Add((rng.Uniform(-_halfW * 0.9, _halfW * 0.9),
                                rng.Uniform(-_halfH * 0.9, _halfH * 0.9),
                                rng.Uniform(0.0, Math.Tau),
                                rng.Uniform(18.0, 42.0),
                                delay, life,
                                rng.Uniform(8.0, 12.0),
                                c));
                }

                for (int i = 0; i < 10; i++)
                {
                    double delay = rng.Uniform(2.0, 36.0);
                    double life = Math.Min(rng.Uniform(14.0, 24.0), _duration - delay - 0.5);
                    (byte R, byte G, byte B) swatch = palette[rng.NextInt(0, palette.Length - 1)];
                    _crumbs.Add((rng.Uniform(-_halfW * 0.7, _halfW * 0.7),
                                 rng.Uniform(-_halfH * 0.7, _halfH * 0.7),
                                 rng.Uniform(0.0, Math.Tau),
                                 rng.Uniform(18.0, 38.0),
                                 delay, life,
                                 rng.Uniform(4.0, 6.0),
                                 rng.NextInt(0, McParticleSprites.Crumb.Length - 1),
                                 swatch));
                }
            }
            else
            {
                // 小怪致命一击即时暴击星 + 像素碎屑（delay 0..3）
                for (int i = 0; i < 3; i++)
                {
                    double delay = rng.Uniform(0.0, 3.0);
                    double life = Math.Min(rng.Uniform(10.0, 16.0), _duration - delay - 0.5);
                    _crits.Add((rng.Uniform(-_halfW * 0.4, _halfW * 0.4),
                                rng.Uniform(-_halfH * 0.4, _halfH * 0.4),
                                rng.Uniform(0.0, Math.Tau),
                                rng.Uniform(14.0, 26.0),
                                delay, life,
                                rng.Uniform(7.0, 10.0),
                                i == 0 ? (255, 220, 120) : (255, 246, 206)));
                }

                for (int i = 0; i < 4; i++)
                {
                    double delay = rng.Uniform(0.0, 3.0);
                    double life = Math.Min(rng.Uniform(10.0, 16.0), _duration - delay - 0.5);
                    (byte R, byte G, byte B) swatch = palette[rng.NextInt(0, palette.Length - 1)];
                    _crumbs.Add((rng.Uniform(-_halfW * 0.4, _halfW * 0.4),
                                 rng.Uniform(-_halfH * 0.4, _halfH * 0.4),
                                 rng.Uniform(0.0, Math.Tau),
                                 rng.Uniform(14.0, 24.0),
                                 delay, life,
                                 rng.Uniform(3.0, 5.0),
                                 rng.NextInt(0, McParticleSprites.Crumb.Length - 1),
                                 swatch));
                }
            }

            // 2. 主 Poof 白烟团（在倒伏结束时刻统一爆开）
            int poofCount = isBoss ? 30 : rng.NextInt(9, 12);
            (byte R, byte G, byte B)[] smokeShades =
            {
                (255, 255, 255),
                (244, 244, 248),
                (232, 232, 238),
                (218, 218, 226),
            };

            for (int i = 0; i < poofCount; i++)
            {
                double delay = _tumbleFrames + rng.Uniform(0.0, isBoss ? 12.0 : 4.0);
                double maxLife = Math.Max(4.0, _duration - delay - 0.5);
                double life = isBoss
                    ? Math.Min(rng.Uniform(38.0, 56.0), maxLife)
                    : Math.Min(rng.Uniform(20.0, 27.0), maxLife);
                double poofSize = isBoss
                    ? rng.Uniform(18.0, 34.0)
                    : rng.Uniform(14.0, 22.0) * sizeFactor;
                _poofs.Add((rng.Uniform(-_halfW * 0.9, _halfW * 0.9),
                            rng.Uniform(-_halfH * 0.9, _halfH * 0.9),
                            rng.Uniform(isBoss ? -1.4 : -0.85, isBoss ? 1.4 : 0.85),
                            rng.Uniform(isBoss ? -1.6 : -1.15, isBoss ? -0.45 : -0.35),
                            delay, life, poofSize,
                            smokeShades[rng.NextInt(0, smokeShades.Length - 1)]));
            }

            // Boss Poof 瞬间额外 7 团核心像素爆炸云
            if (isBoss)
            {
                for (int i = 0; i < 7; i++)
                {
                    double delay = _tumbleFrames + rng.Uniform(0.0, 6.0);
                    double life = Math.Min(rng.Uniform(18.0, 26.0), _duration - delay - 0.5);
                    _explosions.Add((rng.Uniform(-_halfW * 0.55, _halfW * 0.55),
                                     rng.Uniform(-_halfH * 0.55, _halfH * 0.55),
                                     rng.Uniform(-1.1, 1.1),
                                     rng.Uniform(-1.2, 0.2),
                                     delay, life,
                                     rng.Uniform(22.0, 34.0)));
                }
            }

            // 3. Poof 后的贴图采样像素碎屑溅射
            int crumbCount = isBoss ? 28 : 10;
            for (int i = 0; i < crumbCount; i++)
            {
                double delay = _tumbleFrames + rng.Uniform(0.0, isBoss ? 10.0 : 3.0);
                double maxLife = Math.Max(4.0, _duration - delay - 0.5);
                double life = isBoss
                    ? Math.Min(rng.Uniform(32.0, 54.0), maxLife)
                    : Math.Min(rng.Uniform(18.0, 28.0), maxLife);
                (byte R, byte G, byte B) swatch = palette[rng.NextInt(0, palette.Length - 1)];
                double angle = i / (double)crumbCount * Math.Tau + rng.Uniform(-0.32, 0.32);
                _crumbs.Add((rng.Uniform(-_halfW * 0.5, _halfW * 0.5),
                             rng.Uniform(-_halfH * 0.5, _halfH * 0.5),
                             angle,
                             isBoss ? rng.Uniform(28.0, 72.0) : rng.Uniform(18.0, 40.0),
                             delay, life,
                             isBoss ? rng.Uniform(4.0, 7.0) : rng.Uniform(3.0, 5.0),
                             rng.NextInt(0, McParticleSprites.Crumb.Length - 1),
                             swatch));
            }

            // 4. 上升 MC 经验/闪粒微点
            int moteCount = isBoss ? 20 : 4;
            (byte R, byte G, byte B) fxLight = (
                (byte)Math.Clamp((int)(fxColor.R * 0.65 + 255 * 0.35), 0, 255),
                (byte)Math.Clamp((int)(fxColor.G * 0.65 + 255 * 0.35), 0, 255),
                (byte)Math.Clamp((int)(fxColor.B * 0.65 + 255 * 0.35), 0, 255));
            (byte R, byte G, byte B)[] motePalette =
            {
                (162, 255, 68),
                (255, 232, 84),
                fxLight,
            };

            for (int i = 0; i < moteCount; i++)
            {
                double delay = _tumbleFrames + rng.Uniform(2.0, isBoss ? 14.0 : 6.0);
                double maxLife = Math.Max(4.0, _duration - delay - 0.5);
                double life = isBoss
                    ? Math.Min(rng.Uniform(34.0, 58.0), maxLife)
                    : Math.Min(rng.Uniform(18.0, 28.0), maxLife);
                _motes.Add((rng.Uniform(-_halfW * 1.1, _halfW * 1.1),
                            rng.Uniform(-_halfH * 0.4, _halfH * 0.9),
                            rng.Uniform(0.45, isBoss ? 1.35 : 0.95),
                            delay, life,
                            isBoss ? rng.Uniform(7.0, 11.0) : rng.Uniform(6.0, 8.0),
                            rng.Uniform(0.0, Math.Tau),
                            isBoss && i % 4 == 0,
                            motePalette[rng.NextInt(0, motePalette.Length - 1)]));
            }
        }

        public override bool Done => Age >= _duration;

        public override void Update(double dt) => Advance(ref Age, dt);

        public override void Draw(CombatFx host)
        {
            if (Done)
                return;

            double cx = _x, cy = _y;

            // --- 阶段一：MC 倒伏红闪（仅在 _tumbleFrames 内绘制本体）---
            if (Age < _tumbleFrames && _body != null && _height > 0)
            {
                double t = CombatFx.Clamp01(Age / _tumbleFrames);
                double eased = CombatFx.EaseOutCubic(t);

                if (_isBoss)
                {
                    double jitterX = Math.Round(Math.Sin(Age * 1.9) * 3.0);
                    double angle = _tiltSign * 0.52 * eased;
                    float redAlpha = (float)(0.36 + 0.22 * (0.5 + 0.5 * Math.Sin(Age * 0.85)));

                    host.DrawSetTransform(new Vector2((float)(cx + jitterX), (float)cy), (float)angle, Vector2.One);
                    Rect2 bodyRect = Centered(_body, _height, 0.0, 0.0, 1.0);
                    host.DrawTextureRect(_body, bodyRect, false, Colors.White);
                    if (_white != null)
                    {
                        Rect2 whiteRect = Centered(_white, _height, 0.0, 0.0, 1.0);
                        host.DrawTextureRect(_white, whiteRect, false, new Color(1f, 0.16f, 0.16f, redAlpha));
                    }
                    host.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
                }
                else
                {
                    double angle = _tiltSign * 0.95 * eased;
                    double dropY = 4.0 * eased;

                    host.DrawSetTransform(new Vector2((float)cx, (float)(cy + dropY)), (float)angle, Vector2.One);
                    Rect2 bodyRect = Centered(_body, _height, 0.0, 0.0, 1.0);
                    host.DrawTextureRect(_body, bodyRect, false, Colors.White);
                    if (_white != null)
                    {
                        Rect2 whiteRect = Centered(_white, _height, 0.0, 0.0, 1.0);
                        host.DrawTextureRect(_white, whiteRect, false, new Color(1f, 0.16f, 0.16f, 0.60f));
                    }
                    host.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
                }
            }

            // --- 粒子 1：MC 像素爆炸云（Boss 前摇 + 核心）---
            ImageTexture[] expFrames = McParticleSprites.Explosion;
            for (int i = 0; i < _explosions.Count; i++)
            {
                var (ox, oy, vx, vy, delay, lifeFrames, size) = _explosions[i];
                double local = Age - delay;
                if (local < 0.0 || local >= lifeFrames)
                    continue;

                double q = local / lifeFrames;
                int frame = Math.Min(expFrames.Length - 1, (int)(q * expFrames.Length));
                double drag = 1.0 - Math.Exp(-local / 8.0);
                double px = cx + ox + vx * drag * 14.0;
                double py = cy + oy + vy * drag * 14.0;
                host.DrawPixelParticle(expFrames[frame], px, py, size, Colors.White);
            }

            // --- 粒子 2：MC Poof 烟团 ---
            ImageTexture[] poofFrames = McParticleSprites.Poof;
            for (int i = 0; i < _poofs.Count; i++)
            {
                var (ox, oy, vx, vy, delay, lifeFrames, size, shade) = _poofs[i];
                double local = Age - delay;
                if (local < 0.0 || local >= lifeFrames)
                    continue;

                double q = local / lifeFrames;
                int frame = Math.Min(poofFrames.Length - 1, (int)(q * poofFrames.Length));
                double drag = 1.0 - Math.Exp(-local / 7.5);
                double px = cx + ox + vx * drag * 16.0;
                double py = cy + oy + vy * drag * 18.0 - local * 0.18;
                double alpha = q > 0.85 ? 1.0 - (q - 0.85) / 0.15 : 1.0;
                host.DrawPixelParticle(poofFrames[frame], px, py, size,
                    CombatFx.ToColor(shade, alpha));
            }

            // --- 粒子 3：贴图采样像素碎屑 ---
            ImageTexture[] crumbFrames = McParticleSprites.Crumb;
            double gravity = _isBoss ? 0.048 : 0.055;
            for (int i = 0; i < _crumbs.Count; i++)
            {
                var (ox, oy, angle, speed, delay, lifeFrames, size0, variant, color) = _crumbs[i];
                double local = Age - delay;
                if (local < 0.0 || local >= lifeFrames)
                    continue;

                double q = local / lifeFrames;
                double travel = speed * (1.0 - Math.Exp(-local / 7.2));
                double px = cx + ox + Math.Cos(angle) * travel;
                double py = cy + oy + Math.Sin(angle) * travel + gravity * local * local;
                double size = q > 0.82 ? size0 * (1.0 - (q - 0.82) / 0.18 * 0.45) : size0;
                double alpha = q > 0.88 ? 1.0 - (q - 0.88) / 0.12 : 1.0;
                host.DrawPixelParticle(crumbFrames[variant], px, py, size,
                    CombatFx.ToColor(color, alpha));
            }

            // --- 粒子 4：MC 暴击星 ---
            ImageTexture[] critFrames = McParticleSprites.Crit;
            for (int i = 0; i < _crits.Count; i++)
            {
                var (ox, oy, angle, speed, delay, lifeFrames, size, color) = _crits[i];
                double local = Age - delay;
                if (local < 0.0 || local >= lifeFrames)
                    continue;

                double q = local / lifeFrames;
                double travel = speed * (1.0 - Math.Exp(-local / 5.0));
                double px = cx + ox + Math.Cos(angle) * travel;
                double py = cy + oy + Math.Sin(angle) * travel + 0.025 * local * local;
                int frame = Math.Min(critFrames.Length - 1, (int)(q * critFrames.Length));
                double alpha = q > 0.85 ? 1.0 - (q - 0.85) / 0.15 : 1.0;
                host.DrawPixelParticle(critFrames[frame], px, py, size,
                    CombatFx.ToColor(color, alpha));
            }

            // --- 粒子 5：上升 MC 经验 / 闪烁光粒 ---
            ImageTexture[] sparkleFrames = McParticleSprites.Sparkle;
            for (int i = 0; i < _motes.Count; i++)
            {
                var (ox, oy, riseSpeed, delay, lifeFrames, size, phase, useCrit, color) = _motes[i];
                double local = Age - delay;
                if (local < 0.0 || local >= lifeFrames)
                    continue;

                double q = local / lifeFrames;
                double px = cx + ox + Math.Sin(phase + local * 0.25) * 4.0;
                double py = cy + oy - riseSpeed * local;
                double alpha = q < 0.15 ? q / 0.15 : q > 0.8 ? (1.0 - q) / 0.2 : 1.0;
                if (useCrit)
                {
                    int cFrame = Math.Clamp(1 + ((int)(local * 0.35) % 2), 1, critFrames.Length - 1);
                    host.DrawPixelParticle(critFrames[cFrame], px, py, size,
                        CombatFx.ToColor(color, alpha));
                }
                else
                {
                    int sFrame = (int)(q * sparkleFrames.Length * 1.5) % sparkleFrames.Length;
                    host.DrawPixelParticle(sparkleFrames[sFrame], px, py, size,
                        CombatFx.ToColor(color, alpha));
                }
            }
        }
    }

    // ==================================================================
    // BulletClearWaveFX：清弹涟漪（源版同名类）
    // ==================================================================
    private sealed class BulletClearWaveFX : Effect
    {
        private readonly double _duration = 34.0;
        private readonly (double R, double G, double B) _color;
        private readonly (double R, double G, double B) _hot;

        public double X { get; }
        public double Y { get; }
        public double TargetRadius { get; set; }
        public int Count { get; set; }

        public BulletClearWaveFX(in ClearFxEvent e)
        {
            X = e.X;
            Y = e.Y;
            TargetRadius = Math.Max(32.0, Math.Min(680.0, e.Radius));
            _color = (e.R, e.G, e.B);
            _hot = CombatFx.Mix(_color, (255, 255, 255), 0.74);
            Count = Math.Max(0, e.Count);
            Age = -Math.Max(0.0, e.Delay) * 60.0;
        }

        public override bool Done => Age >= _duration;

        public override void Update(double dt) => Advance(ref Age, dt);

        public override void Draw(CombatFx host)
        {
            if (Age < 0 || Done)
                return;

            double p = CombatFx.Clamp01(Age / _duration);
            double travel = CombatFx.EaseOutCubic(CombatFx.Clamp01(p / 0.78));
            double radius = 12.0 + (TargetRadius - 12.0) * travel;
            double fade = 1.0 - CombatFx.EaseInOut(CombatFx.Clamp01((p - 0.45) / 0.55));
            double alpha = 150 * fade / 255.0;
            if (alpha <= 0)
                return;

            var center = new Vector2((float)X, (float)Y);
            host.DrawArc(center, (float)radius, 0, Mathf.Tau, 64,
                         CombatFx.ToColor(_hot, alpha), 2f, true);
            if (p < 0.34)
            {
                host.DrawArc(center, (float)(radius * 0.82), 0, Mathf.Tau, 48,
                             CombatFx.ToColor(_color, alpha * 0.42), 1f, true);
            }

            if (p < 0.25)
            {
                double coreAlpha = 180 * (1.0 - p / 0.25) / 255.0;
                double coreR = 10 + 34 * CombatFx.EaseOutCubic(p / 0.25);
                host.DrawArc(center, (float)coreR, 0, Mathf.Tau, 32,
                             CombatFx.ToColor(_hot, coreAlpha), 2f, true);
            }
        }
    }

    // 目标贴图/高度的解析：小怪读自己的贴图集，Boss 读当前这一面登记的立绘
    private Texture2D? ResolveBody(ICombatTarget target) => target switch
    {
        EnemyEntity enemy => EnemySprites.Texture(enemy.SpriteSetName),
        BossEntity => BossArt,
        Stage4Spells.Soldier => AssetLibrary.LoadTexture("sprites/enemies/stage4/terracotta.png"),
        Stage4Spells.Golem => AssetLibrary.LoadTexture("sprites/enemies/stage4/Sleeping_Golem.png"),
        Stage4Spells.Giant giant => AssetLibrary.LoadTexture(giant.Sprite),
        _ => null,
    };

    private double ResolveHeight(ICombatTarget target, Texture2D? body) => target switch
    {
        EnemyEntity enemy when enemy.SpriteHeight > 0 => enemy.SpriteHeight,
        BossEntity when BossArtHeight > 0 => BossArtHeight,
        Stage4Spells.Soldier => 38.0,
        Stage4Spells.Golem => 68.0,
        Stage4Spells.Giant giant => giant.Height,
        _ when body != null => body.GetHeight(),
        _ => 24.0,
    };
}
