using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 符卡背景用的静态图案，逐条对齐源版 `spell_bg.py` 里的
/// `_make_*_pattern` / `_tinted_web_asset` / `_load_item_icon` / `_make_glow` / `_make_vignette`。
///
/// 源版用 pygame 在 256×256 的 SRCALPHA 表面上画线，然后用 `rotozoom` 每帧旋转。
/// 这里把同样的笔画画进一张「覆盖率」缓冲，再一次生成 RGBA 贴图，交给 Node2D 的
/// 旋转 / 缩放进 GPU —— 图案本身只在第一次用到时算一遍，之后全程复用。
///
/// 覆盖率而不是逐像素颜色：源版的程序化图案本来就只用一种颜色、靠 alpha 叠出层次，
/// 所以只需要一张 alpha 遮罩 + 一个颜色常量。
/// </summary>
public static class SpellPatterns
{
    private const int PatternSize = 256;

    private static readonly Dictionary<string, Texture2D?> Cache = new();
    private static readonly Dictionary<uint, Texture2D> GlowCache = new();
    private static Texture2D? _vignette;

    // ==================================================================
    // 对外：按 key 取图案（源版 `_PATTERN_MAKERS`）
    // ==================================================================

    public static Texture2D? Get(string key)
    {
        if (Cache.TryGetValue(key, out Texture2D? cached))
            return cached;

        Texture2D? texture = key.StartsWith("backgrounds/", StringComparison.Ordinal)
            ? AssetLibrary.LoadTexture(key)
            : Build(key);
        Cache[key] = texture;
        return texture;
    }

    private static Texture2D? Build(string key) => key switch
    {
        // 蛛网贴图（染色）：金 / 紫 / 淡蓝 / 紫罗兰
        "web_gold" => TintedWeb(150, 108, 46),
        "web_gold_dim" => TintedWeb(80, 58, 26),
        "web_purple" => TintedWeb(96, 56, 140),
        "web_purple_dim" => TintedWeb(50, 30, 80),
        "web_pale" => TintedWeb(72, 92, 128),

        // 螺旋 / 丝线 / 魂灵（程序化）
        "spiral_purple" => Spiral(Rgb(118, 44, 160)),
        "spiral_purple_dim" => Spiral(Rgb(64, 28, 92)),
        "spiral_red" => Spiral(Rgb(132, 42, 72)),
        "spiral_green_dim" => Spiral(Rgb(46, 96, 54)),
        "thread_pale" => Thread(Rgb(110, 144, 214)),
        "thread_gold" => Thread(Rgb(178, 140, 66)),
        "thread_green" => Thread(Rgb(92, 172, 104)),
        "soul_violet" => Soul(Rgb(150, 66, 214)),

        "canopy_green" => Canopy(Rgb(66, 146, 72)),
        "canopy_green_dim" => Canopy(Rgb(34, 78, 42)),
        "ripple_swamp" => Ripple(Rgb(66, 176, 158)),
        "mirror_shards" => MirrorShards(Rgb(176, 196, 245)),
        "mirror_shards_dim" => MirrorShards(Rgb(104, 84, 168)),

        // 物品图标徽记（一面用到的六种）
        "icon_spool" => ItemIcon("Luxurious_Spool.png", (1.05f, 0.70f, 0.32f), 150, 0.68f, 0.55f)
                        ?? Spiral(Rgb(120, 90, 40)),
        "icon_string" => ItemIcon("Soul_String.png", (0.75f, 0.95f, 1.15f), 150, 0.62f, 0.45f)
                         ?? Thread(Rgb(110, 150, 220)),
        "icon_arack" => ItemIcon("Arack.png", (0.80f, 0.95f, 0.75f), 185, 0.85f, 0.60f)
                        ?? Spiral(Rgb(100, 140, 90)),
        "icon_fang" => ItemIcon("Arachne's_Fang.png", (0.90f, 0.78f, 1.10f), 95, 0.55f, 0.40f)
                       ?? Soul(Rgb(150, 120, 200)),
        "icon_fragment" => ItemIcon("Arachne_Fragment.png", (0.85f, 0.70f, 1.20f), 150, 0.58f, 0.50f)
                           ?? Soul(Rgb(140, 90, 220)),
        "icon_essence" => ItemIcon("Spider_Essence.png", (0.70f, 0.90f, 0.65f), 95, 0.80f, 0.55f)
                          ?? Soul(Rgb(110, 150, 110)),

        // ---- 第二面（末地）：末地石守护者 ----
        "stone_floor" => TintedTexture("backgrounds/stage2/floor1.png", 172, 164, 128),
        "monolith_pale" => Monolith(Rgb(222, 212, 168)),
        "debris_pale" => Debris(Rgb(212, 202, 162)),
        "spiral_teal" => Spiral(Rgb(74, 176, 168)),
        "icon_endstone" => ItemIcon("Enchanted_End_Stone.png", (1.02f, 0.96f, 0.78f), 150, 0.78f, 0.55f, "stage2")
                           ?? Monolith(Rgb(220, 210, 165)),
        "icon_pearl" => ItemIcon("Enchanted_Ender_Pearl.png", (0.55f, 1.05f, 1.05f), 90, 0.72f, 0.60f, "stage2")
                        ?? Soul(Rgb(90, 200, 200)),
        "icon_eye" => ItemIcon("Summoning_Eye.webp", (0.45f, 0.95f, 0.85f), 80, 0.66f, 0.55f, "stage2")
                      ?? Soul(Rgb(80, 190, 170)),
        "icon_rose" => ItemIcon("End_stone_rose.png", (0.95f, 0.55f, 0.80f), 70, 0.70f, 0.50f, "stage2")
                       ?? Soul(Rgb(200, 110, 160)),
        "icon_golem" => ItemIcon("Golem_Pet.png", (0.85f, 0.90f, 1.00f), 110, 0.70f, 0.50f, "stage2")
                        ?? Monolith(Rgb(150, 160, 180)),
        "pillar_left" => ItemIcon("pillar1.png", (0.85f, 0.80f, 1.05f), 300, 0.60f, 0.40f, "stage2")
                         ?? Thread(Rgb(90, 80, 130)),
        "pillar_right" => ItemIcon("pillar2.png", (0.80f, 0.75f, 1.10f), 300, 0.60f, 0.40f, "stage2")
                          ?? Thread(Rgb(90, 80, 130)),

        // ---- 第二面关底（末影龙）：龙息 / 落雷 / 万龙 / 上位龙铠 ----
        "bg_end" => TintedTexture("backgrounds/stage2/bg.png", 168, 118, 200),
        "bg_storm" => TintedTexture("backgrounds/stage2/bg2.png", 96, 160, 210),
        "bg_fire" => TintedTexture("backgrounds/stage2/bg2.png", 216, 88, 38),
        "bg_gold" => TintedTexture("backgrounds/stage2/bg.png", 216, 168, 66),
        "spiral_gold" => Spiral(Rgb(212, 158, 64)),
        "soul_fire" => Soul(Rgb(255, 118, 40), 26, 13),
        "bolt_pale" => Bolt(Rgb(168, 216, 255)),
        "icon_core" => ItemIcon("Judgement_Core.png", (1.05f, 0.72f, 0.35f), 130, 0.75f, 0.65f, "stage2")
                       ?? Spiral(Rgb(220, 150, 60)),
        "icon_terminator" => ItemIcon("42px-Terminator.png", (0.70f, 1.05f, 1.15f), 110, 0.70f, 0.55f, "stage2")
                             ?? Bolt(Rgb(120, 200, 255)),
        "icon_helmet" => ItemIcon("64px-Superior_Dragon_Helmet.png", (1.30f, 1.06f, 0.42f), 120, 0.80f, 0.65f, "stage2")
                         ?? Spiral(Rgb(230, 190, 80)),
        "icon_superior_frag" => ItemIcon("64px-Superior_Dragon_Fragment.png", (1.35f, 0.92f, 0.30f), 95, 0.72f, 0.55f, "stage2")
                                ?? Soul(Rgb(240, 180, 70)),

        "catacomb_floor" => TintedTexture("backgrounds/stage3/floor.png", 128, 150, 164),
        "stage3_panorama" => AssetLibrary.LoadTexture("backgrounds/stage3/bg1.png"),
        "stage3_panorama_floor" => AssetLibrary.LoadTexture("backgrounds/stage3/bossfloor1.png"),
        "scarf_panorama" => AssetLibrary.LoadTexture("backgrounds/stage4/scarf/bg_scarf.png"),
        "scarf_panorama_floor" => AssetLibrary.LoadTexture("backgrounds/stage4/scarf/fl_scarf.png"),
        "sadan_panorama" => AssetLibrary.LoadTexture("backgrounds/stage4/sadan/bg_sadan.png"),
        "sadan_panorama_floor" => AssetLibrary.LoadTexture("backgrounds/stage4/sadan/fl_sadan.png"),
        "icon_watcher_eye" => Bolt(Rgb(110, 210, 235)),
        "icon_skull" => Soul(Rgb(190, 190, 180)),
        "icon_dark_orb" => ItemIcon("Dark_Orb.png", (1.10f, 0.55f, 1.05f), 80, 0.70f, 0.60f, "stage3")
                           ?? Soul(Rgb(160, 60, 190)),
        "icon_balloon" => Spiral(Rgb(220, 90, 130)),
        "icon_balloon_cyan" => Spiral(Rgb(80, 200, 210)),
        "icon_balloon_gold" => Spiral(Rgb(230, 200, 90)),

        "ka_web_violet" => TintedTexture("backgrounds/stage6/spells/web.png", 104, 50, 150),
        "ka_bg_end" => TintedTexture("backgrounds/stage6/spells/bg.png", 168, 118, 200),
        "ka_stone_floor" => TintedTexture("backgrounds/stage6/spells/floor1.png", 172, 164, 128),
        "ka_icon_fragment" => ItemIcon("Arachne_Fragment.png", (.85f, .70f, 1.20f), 150, .58f, .50f, "stage6/spells"),
        "ka_icon_fang" => ItemIcon("Arachne's_Fang.png", (.90f, .78f, 1.10f), 95, .55f, .40f, "stage6/spells"),
        "ka_icon_skull" => ItemIcon("skull.png", (.95f, 1.05f, 1), 100, .66f, .45f, "stage6/spells"),
        "ka_icon_dark_orb" => ItemIcon("dark_orb.png", (1.10f, .55f, 1.05f), 80, .70f, .60f, "stage6/spells"),
        "ka_icon_dragon_pet" => ItemIcon("Ender_Dragon_Pet.png", (1.05f, .72f, 1.20f), 170, .80f, .55f, "stage6/spells"),
        "ka_icon_claw" => ItemIcon("Dragon_Claw.png", (.95f, .68f, 1.22f), 110, .62f, .45f, "stage6/spells"),
        "ka_icon_scale" => ItemIcon("Dragon_Scale.png", (.58f, 1.02f, 1.06f), 90, .66f, .50f, "stage6/spells"),
        "ka_icon_pearl" => ItemIcon("Enchanted_Ender_Pearl.png", (.55f, 1.05f, 1.05f), 90, .72f, .60f, "stage6/spells"),
        "ka_icon_eye" => ItemIcon("Summoning_Eye.webp", (.45f, .95f, .85f), 80, .66f, .55f, "stage6/spells"),
        _ => null,
    };

    // ==================================================================
    // 程序化图案（覆盖率缓冲 → RGBA 贴图）
    // ==================================================================

    private static Texture2D Canopy(Color color)
    {
        var coverage = new float[PatternSize * PatternSize];
        var random = new PythonRandom(20261003);
        const int branches = 9;
        double spread = Math.Tau / (branches * 1.45);
        for (int i = 0; i < branches; i++)
        {
            double angle = -Math.PI / 2 + (i - (branches - 1) / 2.0) * spread;
            float x = PatternSize / 2f, y = PatternSize * .64f;
            for (int step = 0; step < 7; step++)
            {
                double distance = PatternSize * (.055 - .004 * step) * random.Uniform(1, 1.35);
                float nx = x + (float)(Math.Cos(angle) * distance);
                float ny = y + (float)(Math.Sin(angle) * distance);
                Line(coverage, x, y, nx, ny, 3, 30 / 255f);
                Line(coverage, x, y, nx, ny, 1, 76 / 255f);
                if (step >= 2)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float leafAngle = (float)(angle + side * .7);
                        Vector2 direction = Vector2.FromAngle(leafAngle) * 2;
                        Line(coverage, nx - direction.X, ny - direction.Y, nx + direction.X, ny + direction.Y, 5, 84 / 255f);
                    }
                (x, y) = (nx, ny);
                angle += spread * .55 * ((i + step) % 2 == 0 ? -1 : 1);
            }
        }
        return ToTexture(coverage, color);
    }

    private static Texture2D Ripple(Color color)
    {
        var coverage = new float[PatternSize * PatternSize];
        var random = new PythonRandom(17);
        for (int i = 0; i < 5; i++)
        {
            double x = random.Uniform(.18, .82) * PatternSize, y = random.Uniform(.18, .82) * PatternSize;
            double reach = PatternSize * (.10 + .045 * i);
            for (int ring = 1; ring <= 3; ring++)
                CircleStroke(coverage, (int)x, (int)y, (int)(reach * ring / 3), 2, (20 + 34 / ring) / 255f);
            for (int dot = 0; dot < 6; dot++)
            {
                double direction = random.Uniform(0, Math.Tau);
                double radius = random.Uniform(4, reach);
                Disc(coverage, (int)(x + Math.Cos(direction) * radius), (int)(y + Math.Sin(direction) * radius), 1, 64 / 255f);
            }
        }
        return ToTexture(coverage, color);
    }

    private static Texture2D MirrorShards(Color color)
    {
        var coverage = new float[PatternSize * PatternSize];
        var random = new PythonRandom(20261016);
        for (int crack = 0; crack < 9; crack++)
        {
            double x = random.Uniform(.08, .92) * PatternSize, y = random.Uniform(.08, .92) * PatternSize;
            double heading = random.Uniform(0, Math.Tau);
            int segments = 2 + random.BinaryChoice();
            for (int i = 0; i < segments; i++)
            {
                heading += random.Uniform(-.7, .7);
                double length = random.Uniform(.06, .15) * PatternSize;
                double nx = x + Math.Cos(heading) * length, ny = y + Math.Sin(heading) * length;
                for (int reflection = 0; reflection < 4; reflection++)
                {
                    float x0 = MirrorCoordinate(x, (reflection & 1) != 0);
                    float x1 = MirrorCoordinate(nx, (reflection & 1) != 0);
                    float y0 = MirrorCoordinate(y, (reflection & 2) != 0);
                    float y1 = MirrorCoordinate(ny, (reflection & 2) != 0);
                    Line(coverage, x0, y0, x1, y1, 2, 12 / 255f);
                    Line(coverage, x0, y0, x1, y1, 1, 38 / 255f);
                }
                (x, y) = (nx, ny);
            }
        }
        for (int star = 0; star < 8; star++)
        {
            double x = random.Uniform(.06, .94) * PatternSize, y = random.Uniform(.06, .94) * PatternSize;
            for (int reflection = 0; reflection < 4; reflection++)
                Disc(coverage, MirrorCoordinate(x, (reflection & 1) != 0),
                    MirrorCoordinate(y, (reflection & 2) != 0), 1, 60 / 255f);
        }
        return ToTexture(coverage, color);

        static float MirrorCoordinate(double coordinate, bool reflected) =>
            (float)(reflected ? PatternSize - coordinate : coordinate);
    }

    /// <summary>源版 `_make_web_pattern`：放射臂 + 同心环，多层描边模拟辉光。</summary>
    private static Texture2D Web(Color color, int arms = 8, int rings = 5)
    {
        var cov = new float[PatternSize * PatternSize];
        const float cx = PatternSize / 2f;
        const float cy = PatternSize / 2f;
        float rMax = PatternSize * 0.60f;

        for (int arm = 0; arm < arms; arm++)
        {
            double a = arm * Math.Tau / arms + Math.PI * 0.125;
            float ex = cx + (float)Math.Cos(a) * rMax;
            float ey = cy + (float)Math.Sin(a) * rMax;
            foreach ((float width, float alpha) in new[] { (3f, 110f), (6f, 52f), (12f, 22f) })
                Line(cov, cx, cy, ex, ey, width, alpha / 255f);
        }

        for (int i = 1; i <= rings; i++)
        {
            float r = rMax * i / rings;
            foreach ((float width, float alpha) in new[] { (2f, 92f), (6f, 36f) })
                CircleStroke(cov, cx, cy, r, width, alpha / 255f);
        }

        return ToTexture(cov, color);
    }

    /// <summary>源版 `_make_spiral_pattern`：对数螺旋，臂尾渐亮。</summary>
    private static Texture2D Spiral(Color color, int arms = 2)
    {
        var cov = new float[PatternSize * PatternSize];
        const float cx = PatternSize / 2f;
        const float cy = PatternSize / 2f;
        const double turns = 4.2;
        const int n = 260;

        for (int arm = 0; arm < arms; arm++)
        {
            float px = 0f, py = 0f;
            bool hasPrev = false;
            for (int i = 0; i <= n; i++)
            {
                double t = i / (double)n;
                double theta = t * turns * Math.Tau + arm * Math.PI;
                double r = 6 + (PatternSize * 0.58 - 6) * t;
                float x = cx + (float)(Math.Cos(theta) * r);
                float y = cy + (float)(Math.Sin(theta) * r);
                if (hasPrev)
                    Line(cov, px, py, x, y, 2f, (float)(24 + 82 * t) / 255f);
                px = x;
                py = y;
                hasPrev = true;
            }
        }

        return ToTexture(cov, color);
    }

    /// <summary>源版 `_make_thread_pattern`：竖直正弦细线（横纵均无缝平铺）。</summary>
    private static Texture2D Thread(Color color, int count = 9, float amp = 9f)
    {
        var cov = new float[PatternSize * PatternSize];
        float spacing = PatternSize / (float)count;

        for (int i = 0; i < count; i++)
        {
            float baseX = (i + 0.5f) * spacing;
            float px = 0f, py = 0f;
            bool hasPrev = false;
            for (int y = 0; y <= PatternSize; y += 3)
            {
                float x = baseX + amp * Mathf.Sin(Mathf.Tau * y / PatternSize);
                if (hasPrev)
                {
                    Line(cov, px, py, x, y, 2f, 58f / 255f);
                    Line(cov, px, py, x, y, 5f, 20f / 255f);
                }
                px = x;
                py = y;
                hasPrev = true;
            }
        }

        return ToTexture(cov, color);
    }

    /// <summary>源版 `_make_soul_pattern`：散布光点 + 拖尾 + 微弱外环。</summary>
    private static Texture2D Soul(Color color, int count = 30, int seed = 7)
    {
        var cov = new float[PatternSize * PatternSize];
        var rng = new Random(seed);
        const float cx = PatternSize / 2f;
        const float cy = PatternSize / 2f;

        double Uniform(double a, double b) => a + (b - a) * rng.NextDouble();

        for (int i = 0; i < count; i++)
        {
            float x = (float)Uniform(12, PatternSize - 12);
            float y = (float)Uniform(12, PatternSize - 12);
            double r = Uniform(1.5, 4.0);
            double a = Uniform(34, 96) / 255.0;

            Disc(cov, x, y, Math.Max(1f, (float)r), a);
            CircleStroke(cov, x, y, (float)r + 2f, 1.5f, (float)(a * 0.5));
            CircleStroke(cov, x, y, (float)r + 4f, 1.5f, (float)(a * 0.28));

            for (int k = 0; k < 3; k++)
            {
                float tx = x - (k + 1) * 3.5f;
                float ty = y + (k + 1) * 1.5f;
                float tr = Math.Max(1f, (float)(r * (1 - k * 0.25)));
                Disc(cov, tx, ty, tr, a * (0.5 - k * 0.13));
            }
        }

        CircleStroke(cov, cx, cy, PatternSize * 0.42f, 2f, 30f / 255f);
        CircleStroke(cov, cx, cy, PatternSize * 0.42f + 4f, 1f, 16f / 255f);
        return ToTexture(cov, color);
    }

    // ==================================================================
    // 贴图染色（源版 `_tint_texture_asset` / `_tinted_web_asset`）
    // ==================================================================

    /// <summary>加载 backgrounds/stage1/web.png，缩到 256 高后按 RGB 乘算染色。</summary>
    private static Texture2D? TintedWeb(int r, int g, int b)
    {
        Image? image = AssetLibrary.LoadImage("backgrounds/stage1/web.png");
        if (image == null)
            return Web(Rgb(r, g, b));

        return TintImage(image, r, g, b) ?? Web(Rgb(r, g, b));
    }

    private static Texture2D? TintImage(Image source, int r, int g, int b)
    {
        Image image = CopyToRgba(source);

        int w = image.GetWidth();
        int h = Math.Max(1, image.GetHeight());
        float scale = PatternSize / (float)h;
        int nw = Math.Max(1, (int)(w * scale));
        if (nw != w || h != PatternSize)
            image.Resize(nw, PatternSize, Image.Interpolation.Bilinear);

        byte[] pixels = image.GetData();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)Math.Min(255, pixels[i] * r / 255);
            pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] * g / 255);
            pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] * b / 255);
        }

        Image tinted = Image.CreateFromData(image.GetWidth(), image.GetHeight(), false,
                                            Image.Format.Rgba8, pixels);
        return tinted != null ? ImageTexture.CreateFromImage(tinted) : null;
    }

    /// <summary>任意背景贴图缩到 256 高后按 RGB 乘算染色（源版 `_tint_texture_asset`）。</summary>
    private static Texture2D? TintedTexture(string relative, int r, int g, int b)
    {
        Image? image = AssetLibrary.LoadImage(relative);
        return image == null ? null : TintImage(image, r, g, b);
    }

    /// <summary>源版 `_make_monolith_pattern`：环立巨石阵（圆角石板 + 风化裂纹 + 祭坛虚线环）。</summary>
    private static Texture2D Monolith(Color color, int count = 8)
    {
        var cov = new float[PatternSize * PatternSize];
        const float cx = PatternSize / 2f;
        const float cy = PatternSize / 2f;
        float ring = PatternSize * 0.33f;
        float w = PatternSize * 0.075f;
        float h = PatternSize * 0.26f;

        for (int i = 0; i < count; i++)
        {
            double a = i * Math.Tau / count;
            float x = cx + (float)Math.Cos(a) * ring;
            float y = cy + (float)Math.Sin(a) * ring;
            float l = x - w / 2f, t = y - h / 2f, r = x + w / 2f, b = y + h / 2f;

            RectStroke(cov, l, t, r, b, 3f, 100f / 255f);
            RectStroke(cov, l, t, r, b, 8f, 38f / 255f);

            Line(cov, x, t + 8f, x, t + h * 0.45f, 2f, 72f / 255f);
            Line(cov, x, t + h * 0.45f, x + w * 0.4f, t + h * 0.61f, 1f, 46f / 255f);
            Line(cov, x, t + h * 0.78f, x - w * 0.3f, t + h * 0.92f, 1f, 46f / 255f);
        }

        for (int k = 0; k < 54; k++)
        {
            double ang = k * Math.Tau / 54;
            Disc(cov, cx + (float)Math.Cos(ang) * ring * 0.55f,
                 cy + (float)Math.Sin(ang) * ring * 0.55f, 2f, 48f / 255f);
        }

        return ToTexture(cov, color);
    }

    /// <summary>源版 `_make_debris_pattern`：飘浮碎石（随机四边形轮廓 + 微尘）。</summary>
    private static Texture2D Debris(Color color, int count = 26, int seed = 11)
    {
        var cov = new float[PatternSize * PatternSize];
        var rng = new Random(seed);
        const float cx = PatternSize / 2f;
        const float cy = PatternSize / 2f;

        for (int i = 0; i < count; i++)
        {
            double ang = rng.NextDouble() * Math.Tau;
            double rad = 22 + rng.NextDouble() * (PatternSize * 0.44 - 22);
            float x = cx + (float)(Math.Cos(ang) * rad);
            float y = cy + (float)(Math.Sin(ang) * rad);
            float s = (float)(3 + rng.NextDouble() * 6);
            double rot = rng.NextDouble() * Math.Tau;

            var pts = new (float X, float Y)[4];
            for (int k = 0; k < 4; k++)
            {
                double rr = s * (0.5 + rng.NextDouble() * 0.5);
                double aa = rot + k * Math.PI / 2 + (rng.NextDouble() * 0.8 - 0.4);
                pts[k] = (x + (float)(Math.Cos(aa) * rr), y + (float)(Math.Sin(aa) * rr));
            }

            float alpha = (float)((30 + rng.NextDouble() * 52) / 255.0);
            for (int k = 0; k < 4; k++)
                Line(cov, pts[k].X, pts[k].Y, pts[(k + 1) % 4].X, pts[(k + 1) % 4].Y, 1f, alpha);
            Disc(cov, x, y, 1f, alpha * 0.6f);
        }

        return ToTexture(cov, color);
    }

    /// <summary>源版 `_make_bolt_pattern`：数道折线电弧。</summary>
    private static Texture2D Bolt(Color color, int count = 7, int seed = 3)
    {
        var cov = new float[PatternSize * PatternSize];
        var rng = new Random(seed);
        const float cx = PatternSize / 2f;
        const float cy = PatternSize / 2f;

        for (int i = 0; i < count; i++)
        {
            double angle = i * Math.Tau / count + (rng.NextDouble() * 0.6 - 0.3);
            float x = cx, y = cy;
            float length = PatternSize * (0.28f + (float)rng.NextDouble() * 0.22f);
            int segs = 4 + rng.Next(4);

            for (int k = 0; k < segs; k++)
            {
                float nx = x + (float)(Math.Cos(angle) * length / segs) + (float)(rng.NextDouble() * 16 - 8);
                float ny = y + (float)(Math.Sin(angle) * length / segs) + (float)(rng.NextDouble() * 16 - 8);
                float alpha = (150f - 65f * k / segs) / 255f;
                Line(cov, x, y, nx, ny, 3f, alpha);
                Line(cov, x, y, nx, ny, 7f, alpha * 0.5f);
                x = nx;
                y = ny;
            }
        }

        return ToTexture(cov, color);
    }

    // ==================================================================
    // 物品图标徽记（源版 `_load_item_icon`）
    // ==================================================================

    /// <summary>
    /// 黑底物品图标 → 半透明徽记：亮度抠底 → 去角部方块底 → 裁剪 → 缩放
    /// → 染色压暗 → 光晕垫底。任何一步失败都返回 null，由调用方退回程序化图案。
    /// </summary>
    private static Texture2D? ItemIcon(string file, (float R, float G, float B) tint,
                                       int targetHeight, float dim, float glow,
                                       string folder = "stage1")
    {
        Image? source = AssetLibrary.LoadImage($"backgrounds/{folder}/{file}");
        if (source == null)
            return null;

        Image image = CopyToRgba(source);
        int w = image.GetWidth();
        int h = image.GetHeight();
        byte[] src = image.GetData();
        int count = w * h;

        var alpha = new float[count];
        var rgb = new float[count * 3];

        for (int i = 0; i < count; i++)
        {
            byte r = src[i * 4], g = src[i * 4 + 1], b = src[i * 4 + 2], a = src[i * 4 + 3];
            rgb[i * 3] = r;
            rgb[i * 3 + 1] = g;
            rgb[i * 3 + 2] = b;

            // 亮度抠底：(lum - 6) / 24，暗色主体也保留；
            // 素材自带的透明通道再压一层（透明像素不被亮度假装成不透明）
            float lum = (r + g + b) / 3f;
            float cover = Math.Clamp((lum - 6f) / 24f, 0f, 1f);
            if (a < 255)
                cover = Math.Min(cover, a / 255f);
            alpha[i] = cover;
        }

        // 去除角部纯色方块底：边角色彩较亮且均匀时按主色全局抠除
        (float R, float G, float B) border = BorderMedian(rgb, w, h);
        float borderMean = (border.R + border.G + border.B) / 3f;
        if (borderMean > 25f)
        {
            for (int i = 0; i < count; i++)
            {
                float dist = Math.Abs(rgb[i * 3] - border.R)
                             + Math.Abs(rgb[i * 3 + 1] - border.G)
                             + Math.Abs(rgb[i * 3 + 2] - border.B);
                if (dist <= 48f)
                    alpha[i] = 0f;
            }
        }

        // 叠加混合只看 RGB：按 alpha 预乘，让透明像素变成黑色（叠加贡献为 0）
        for (int i = 0; i < count; i++)
        {
            float a = alpha[i];
            rgb[i * 3] *= a;
            rgb[i * 3 + 1] *= a;
            rgb[i * 3 + 2] *= a;
        }

        // 裁剪到不透明包围盒（四周留 8px）
        int x0 = w, x1 = -1, y0 = h, y1 = -1;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            if (alpha[y * w + x] <= 0.05f)
                continue;
            if (x < x0) x0 = x;
            if (x > x1) x1 = x;
            if (y < y0) y0 = y;
            if (y > y1) y1 = y;
        }

        if (x1 < x0 || y1 < y0)
            return null;

        const int pad = 8;
        x0 = Math.Max(0, x0 - pad);
        y0 = Math.Max(0, y0 - pad);
        x1 = Math.Min(w - 1, x1 + pad);
        y1 = Math.Min(h - 1, y1 + pad);

        int cw = x1 - x0 + 1;
        int ch = y1 - y0 + 1;

        // 裁剪 + 缩放到目标高度
        var cropPixels = new byte[cw * ch * 4];
        for (int y = 0; y < ch; y++)
        for (int x = 0; x < cw; x++)
        {
            int s = (y + y0) * w + (x + x0);
            int d = (y * cw + x) * 4;
            cropPixels[d] = (byte)Math.Clamp(rgb[s * 3], 0f, 255f);
            cropPixels[d + 1] = (byte)Math.Clamp(rgb[s * 3 + 1], 0f, 255f);
            cropPixels[d + 2] = (byte)Math.Clamp(rgb[s * 3 + 2], 0f, 255f);
            cropPixels[d + 3] = (byte)Math.Clamp(alpha[s] * 255f, 0f, 255f);
        }

        Image crop = Image.CreateFromData(cw, ch, false, Image.Format.Rgba8, cropPixels);
        if (crop == null)
            return null;

        float s2 = targetHeight / (float)ch;
        int nw = Math.Max(1, (int)(cw * s2));
        crop.Resize(nw, targetHeight, Image.Interpolation.Bilinear);

        // 染色 + 压暗
        byte[] iconPixels = crop.GetData();
        for (int i = 0; i < nw * targetHeight; i++)
        {
            for (int c = 0; c < 3; c++)
            {
                float v = iconPixels[i * 4 + c];
                v *= (c == 0 ? tint.R : c == 1 ? tint.G : tint.B) * dim;
                iconPixels[i * 4 + c] = (byte)Math.Clamp(v, 0f, 255f);
            }
        }

        // 光晕：调亮 1.6 倍 + alpha 乘 glow，模糊后放大 1.35 倍垫底
        int hw = nw, hh = targetHeight;
        var haloPixels = new byte[hw * hh * 4];
        for (int i = 0; i < hw * hh; i++)
        {
            for (int c = 0; c < 3; c++)
                haloPixels[i * 4 + c] = (byte)Math.Clamp(iconPixels[i * 4 + c] * 1.6f, 0f, 255f);
            haloPixels[i * 4 + 3] = (byte)Math.Clamp(iconPixels[i * 4 + 3] * glow, 0f, 255f);
        }

        Image halo = Image.CreateFromData(hw, hh, false, Image.Format.Rgba8, haloPixels);
        if (halo == null)
            return null;
        halo = Blur(halo);
        halo.Resize(Math.Max(2, (int)(halo.GetWidth() * 1.35f)),
                    Math.Max(2, (int)(halo.GetHeight() * 1.35f)),
                    Image.Interpolation.Bilinear);

        // 图标贴到光晕正中
        Image icon = Image.CreateFromData(nw, targetHeight, false, Image.Format.Rgba8, iconPixels);
        if (icon == null)
            return null;
        halo.BlendRect(icon, new Rect2I(0, 0, nw, targetHeight),
                       new Vector2I((halo.GetWidth() - nw) / 2, (halo.GetHeight() - targetHeight) / 2));

        return ImageTexture.CreateFromImage(halo);
    }

    private static (float R, float G, float B) BorderMedian(float[] rgb, int w, int h)
    {
        var samples = new List<(float R, float G, float B)>(w * 2 + h * 2);
        for (int x = 0; x < w; x++)
        {
            samples.Add((rgb[x * 3], rgb[x * 3 + 1], rgb[x * 3 + 2]));
            int idx = ((h - 1) * w + x) * 3;
            samples.Add((rgb[idx], rgb[idx + 1], rgb[idx + 2]));
        }

        for (int y = 0; y < h; y++)
        {
            int idx = (y * w) * 3;
            samples.Add((rgb[idx], rgb[idx + 1], rgb[idx + 2]));
            idx = (y * w + w - 1) * 3;
            samples.Add((rgb[idx], rgb[idx + 1], rgb[idx + 2]));
        }

        if (samples.Count == 0)
            return (0, 0, 0);

        var rs = new List<float>(samples.Count);
        var gs = new List<float>(samples.Count);
        var bs = new List<float>(samples.Count);
        foreach ((float r, float g, float b) in samples)
        {
            rs.Add(r);
            gs.Add(g);
            bs.Add(b);
        }

        rs.Sort();
        gs.Sort();
        bs.Sort();
        int mid = rs.Count / 2;
        return (rs[mid], gs[mid], bs[mid]);
    }

    /// <summary>廉价模糊：缩小再放大（源版 `_soft_blur`）。</summary>
    private static Image Blur(Image image, int factor = 6)
    {
        int w = image.GetWidth();
        int h = image.GetHeight();
        int sw = Math.Max(2, w / factor);
        int sh = Math.Max(2, h / factor);
        image.Resize(sw, sh, Image.Interpolation.Bilinear);
        image.Resize(w, h, Image.Interpolation.Bilinear);
        return image;
    }

    // ==================================================================
    // 中心微光 / 暗角（源版 _make_glow / _make_vignette）
    // ==================================================================

    /// <summary>中心径向微光：RGB = glow * (1-d)²，alpha 满，用于叠加混合。</summary>
    public static Texture2D Glow(Color color)
    {
        uint key = (uint)(color.R8 << 16 | color.G8 << 8 | color.B8);
        if (GlowCache.TryGetValue(key, out Texture2D? cached))
            return cached;

        int w = Display.Width, h = Display.Height;
        float cx = w / 2f;
        float cy = h * 0.42f;
        float radius = h * 0.62f;

        var pixels = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float dx = (x - cx) / radius;
            float dy = (y - cy) / radius;
            float d = 1f - Mathf.Clamp(Mathf.Sqrt(dx * dx + dy * dy), 0f, 1f);
            float v = d * d;
            int i = (y * w + x) * 4;
            pixels[i] = (byte)Math.Clamp(color.R8 * v, 0f, 255f);
            pixels[i + 1] = (byte)Math.Clamp(color.G8 * v, 0f, 255f);
            pixels[i + 2] = (byte)Math.Clamp(color.B8 * v, 0f, 255f);
            pixels[i + 3] = 255;
        }

        Image image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, pixels);
        var texture = ImageTexture.CreateFromImage(image);
        GlowCache[key] = texture;
        return texture;
    }

    /// <summary>
    /// 四周暗角：源版是乘算 `1 - strength*d^1.6`。用「黑色 + 该 alpha」的普通混合
    /// 来画，等价于把四周往黑里插值同样的比例。
    /// </summary>
    public static Texture2D Vignette()
    {
        if (_vignette != null)
            return _vignette;

        const float strength = 0.42f;
        int w = Display.Width, h = Display.Height;
        float cx = w / 2f, cy = h / 2f;

        var pixels = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float dx = (x - cx) / (w * 0.62f);
            float dy = (y - cy) / (h * 0.62f);
            float d = Math.Clamp(Mathf.Sqrt(dx * dx + dy * dy), 0f, 1f);
            d = Mathf.Pow(d, 1.6f);
            int i = (y * w + x) * 4;
            pixels[i] = 0;
            pixels[i + 1] = 0;
            pixels[i + 2] = 0;
            pixels[i + 3] = (byte)Math.Clamp(strength * d * 255f, 0f, 255f);
        }

        Image image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, pixels);
        _vignette = ImageTexture.CreateFromImage(image);
        return _vignette;
    }

    // ==================================================================
    // 光栅化小工具（覆盖率缓冲，0..1）
    // ==================================================================

    private static void Line(float[] cov, float x0, float y0, float x1, float y1,
                             float width, float alpha)
    {
        float half = width * 0.5f;
        int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, x1) - half - 1));
        int maxX = Math.Min(PatternSize - 1, (int)Math.Ceiling(Math.Max(x0, x1) + half + 1));
        int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, y1) - half - 1));
        int maxY = Math.Min(PatternSize - 1, (int)Math.Ceiling(Math.Max(y0, y1) + half + 1));

        float dx = x1 - x0, dy = y1 - y0;
        float lenSq = dx * dx + dy * dy;

        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            float px = x + 0.5f - x0;
            float py = y + 0.5f - y0;
            float t = lenSq <= 1e-6f ? 0f : Math.Clamp((px * dx + py * dy) / lenSq, 0f, 1f);
            float qx = px - dx * t;
            float qy = py - dy * t;
            if (qx * qx + qy * qy <= half * half)
                Composite(cov, y * PatternSize + x, alpha);
        }
    }

    private static void RectStroke(float[] cov, float l, float t, float r, float b,
                                   float width, float alpha)
    {
        Line(cov, l, t, r, t, width, alpha);
        Line(cov, r, t, r, b, width, alpha);
        Line(cov, r, b, l, b, width, alpha);
        Line(cov, l, b, l, t, width, alpha);
    }

    private static void CircleStroke(float[] cov, float cx, float cy, float radius,
                                     float width, float alpha)
    {
        float outer = radius + width * 0.5f;
        float inner = radius - width * 0.5f;
        int minX = Math.Max(0, (int)Math.Floor(cx - outer - 1));
        int maxX = Math.Min(PatternSize - 1, (int)Math.Ceiling(cx + outer + 1));
        int minY = Math.Max(0, (int)Math.Floor(cy - outer - 1));
        int maxY = Math.Min(PatternSize - 1, (int)Math.Ceiling(cy + outer + 1));

        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            float dx = x + 0.5f - cx;
            float dy = y + 0.5f - cy;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            if (d <= outer && d >= inner)
                Composite(cov, y * PatternSize + x, alpha);
        }
    }

    private static void Disc(float[] cov, float cx, float cy, float radius, double alpha)
    {
        int minX = Math.Max(0, (int)Math.Floor(cx - radius));
        int maxX = Math.Min(PatternSize - 1, (int)Math.Ceiling(cx + radius));
        int minY = Math.Max(0, (int)Math.Floor(cy - radius));
        int maxY = Math.Min(PatternSize - 1, (int)Math.Ceiling(cy + radius));

        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            float dx = x + 0.5f - cx;
            float dy = y + 0.5f - cy;
            if (dx * dx + dy * dy <= radius * radius)
                Composite(cov, y * PatternSize + x, (float)alpha);
        }
    }

    /// <summary>标准 alpha 叠加：cov = a + cov*(1-a)。</summary>
    private static void Composite(float[] cov, int index, float alpha)
    {
        if (alpha <= 0f)
            return;
        cov[index] = alpha + cov[index] * (1f - alpha);
    }

    private static Texture2D ToTexture(float[] coverage, Color color)
    {
        var pixels = new byte[PatternSize * PatternSize * 4];
        byte r = (byte)Math.Clamp(color.R8, 0, 255);
        byte g = (byte)Math.Clamp(color.G8, 0, 255);
        byte b = (byte)Math.Clamp(color.B8, 0, 255);

        for (int i = 0; i < coverage.Length; i++)
        {
            float a = Math.Clamp(coverage[i], 0f, 1f);
            pixels[i * 4] = r;
            pixels[i * 4 + 1] = g;
            pixels[i * 4 + 2] = b;
            pixels[i * 4 + 3] = (byte)(a * 255f);
        }

        Image image = Image.CreateFromData(PatternSize, PatternSize, false,
                                           Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(image);
    }

    private static Image CopyToRgba(Image source)
    {
        Image image = source.Duplicate() as Image ?? source;
        if (image.IsCompressed())
            image.Decompress();
        if (image.GetFormat() != Image.Format.Rgba8)
            image.Convert(Image.Format.Rgba8);
        if (image.HasMipmaps())
            image.ClearMipmaps();
        return image;
    }

    private static Color Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f);

    /// <summary>战斗区尺寸（避免和 Core 常量脱节）。</summary>
    private static class Display
    {
        public static int Width => (int)BossEntity.AreaWidth;
        public static int Height => (int)BossEntity.AreaHeight;
    }
}
