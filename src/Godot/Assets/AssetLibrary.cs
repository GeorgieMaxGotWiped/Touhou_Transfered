using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace TouhouTransfered.Game.Assets;

/// <summary>一段 GIF 转出来的帧序列。</summary>
public sealed class GifClip
{
    private readonly Texture2D?[] _frames;

    public GifClip(string name, int width, int height, int[] durationsMs, string[] files, string directory)
    {
        Name = name;
        Width = width;
        Height = height;
        DurationsMs = durationsMs;
        _frames = new Texture2D?[files.Length];
        Directory = directory;
    }

    public string Name { get; }
    public int Width { get; }
    public int Height { get; }
    public int[] DurationsMs { get; }
    public string Directory { get; }
    public int FrameCount => _frames.Length;

    /// <summary>按时间（毫秒）取帧，循环播放。</summary>
    public Texture2D? FrameAt(double timeMs)
    {
        if (_frames.Length == 0)
            return null;

        double total = 0;
        foreach (int d in DurationsMs) total += d;
        if (total <= 0)
            return Frame(0);

        double t = timeMs % total;
        double acc = 0;
        for (int i = 0; i < DurationsMs.Length; i++)
        {
            acc += DurationsMs[i];
            if (t < acc)
                return Frame(i);
        }

        return Frame(0);
    }

    public Texture2D? Frame(int index)
    {
        if (_frames.Length == 0)
            return null;

        index = Math.Clamp(index, 0, _frames.Length - 1);
        return _frames[index] ??= AssetLibrary.LoadTexture(Path.Combine(Directory, $"frame_{index:000}.png"));
    }
}

/// <summary>
/// 素材访问层。
///
/// 关键决定：`assets/` 里放的是**原始素材**（带 .gdignore，Godot 不导入），
/// 运行时用 Image.LoadFromFile 直接读、自己建纹理。原因：
///   1) 319 张 PNG 走导入管线会让 .godot/imported 膨胀，首次导入几分钟（风险 R3）；
///   2) 导入会做压缩/过滤设置，像素素材被压出色块就不 1:1 了；
///   3) 源版本来就是运行时按路径加载，保持一致最容易对拍。
/// 代价：编辑器里不能直接把素材拖进场景——本作所有绘制本来就是代码驱动的，可以接受。
/// </summary>
public static class AssetLibrary
{
    private static readonly Dictionary<string, Texture2D?> Textures = new();
    private static readonly Dictionary<string, GifClip?> Gifs = new();

    public static string Root { get; private set; } = string.Empty;

    /// <summary>
    /// 本次运行累计的「缺失 / 不可用」资源数（图片、GIF、音频）。
    /// 只读给调试浮层用：素材不全时一眼能看出少了东西，不用去翻控制台。
    /// </summary>
    public static int MissingCount { get; private set; }

    /// <summary>
    /// 缺失资源统一收口：一条警告 + 计数。
    /// 以前各处自己 PushWarning，漏写的地方就成了「返回 null 但没人知道为什么」的静默缺图；
    /// 收口后至少保证「有缺失必有警告」，计数也只在一个地方累加。
    /// </summary>
    internal static void NoteMissing(string message)
    {
        MissingCount++;
        GD.PushWarning(message);
    }

    public static void Initialize()
    {
        Root = System.IO.Path.Combine(ConfigPaths.ConfigDirectory, "assets").Replace('\\', '/');
        if (!Directory.Exists(Root))
        {
            // 目录级缺失单独记一次（里面的每张图后面还会各自计数）；
            // 连素材目录都没有属于硬错误，保留 PushError 的级别。
            MissingCount++;
            GD.PushError($"[Assets] 素材目录不存在：{Root}");
        }
    }

    public static string Path(string relative) =>
        System.IO.Path.Combine(Root, relative.Replace('\\', '/')).Replace('\\', '/');

    public static bool Exists(string relative) => File.Exists(Path(relative));

    public static Image? LoadImage(string relative)
    {
        string full = Path(relative);
        if (!File.Exists(full))
        {
            NoteMissing($"[Assets] 缺图：{relative}");
            return null;
        }

        var image = new Image();
        Error err = image.Load(full);
        if (err != Error.Ok)
        {
            NoteMissing($"[Assets] 解码失败（{err}）：{relative}");
            return null;
        }

        return image;
    }

    public static Texture2D? LoadTexture(string relative)
    {
        string key = relative.Replace('\\', '/');
        if (Textures.TryGetValue(key, out Texture2D? cached))
            return cached;

        Image? image;

        // Godot 解不了 GIF（源版 pygame 可以）。prepare_assets 会生成同名的 PNG
        // 副本（第一帧），有副本直接用，免得每次都先吃一条解码失败警告。
        string? gifTwin = null;
        if (key.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
        {
            string twin = key[..^4] + ".png";
            if (File.Exists(Path(twin)))
                gifTwin = twin;
        }

        image = gifTwin != null ? LoadImage(gifTwin) : LoadImage(key);

        if (image == null && gifTwin == null &&
            key.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
        {
            // 先看副本在不在：不在就不要再 LoadImage 一次，否则同一张缺图会报两条
            // 「缺图」（.gif 一条、.png 一条），计数也会多加一次。
            string twin = key[..^4] + ".png";
            if (File.Exists(Path(twin)))
            {
                image = LoadImage(twin);
                if (image != null)
                    GD.Print($"[Assets] GIF→PNG 回退：{key} -> {twin}");
            }
        }

        Texture2D? texture = image == null ? null : ImageTexture.CreateFromImage(
            PrepareMipmaps(image));
        Textures[key] = texture;
        return texture;
    }

    /// <summary>
    /// 大图（自机 / 敌机 / Boss 立绘，原图 1024×1536 起步）在屏幕上往往只占几十到
    /// 几百像素，靠单级纹理做线性缩小只能取到 2×2 个纹素，细节全丢、边缘起锯齿。
    /// 生成 mipmap 后由 LinearWithMipmaps 采样，等于先做面积平均再取，跟源版
    /// `pygame.transform.smoothscale` 的效果一致。小图（弹幕图集那类）不需要，
    /// 生成 mipmap 反而多占显存。
    /// </summary>
    private static Image PrepareMipmaps(Image image)
    {
        const int MinSide = 256;
        if (Math.Max(image.GetWidth(), image.GetHeight()) < MinSide)
            return image;
        if (image.HasMipmaps())
            return image;
        image.GenerateMipmaps();
        return image;
    }

    public static Texture2D? FromImage(Image image) => ImageTexture.CreateFromImage(image);

    /// <summary>读取 tools/prepare_assets.py 生成的 GIF 帧序列（相对 assets/_generated/gif 的路径）。</summary>
    public static GifClip? LoadGif(string relative)
    {
        string key = relative.Replace('\\', '/');
        if (Gifs.TryGetValue(key, out GifClip? cached))
            return cached;

        string dir = Path(System.IO.Path.Combine("_generated", "gif", key));
        string index = System.IO.Path.Combine(dir, "index.json");
        if (!File.Exists(index))
        {
            NoteMissing($"[Assets] GIF 未转换：{key}（先跑 tools/prepare_assets.py）");
            Gifs[key] = null;
            return null;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(index));
            JsonElement root = doc.RootElement;
            int w = root.GetProperty("width").GetInt32();
            int h = root.GetProperty("height").GetInt32();
            var durations = new List<int>();
            var files = new List<string>();
            foreach (JsonElement frame in root.GetProperty("frames").EnumerateArray())
            {
                files.Add(frame.GetProperty("file").GetString() ?? string.Empty);
                durations.Add(frame.GetProperty("duration_ms").GetInt32());
            }

            var clip = new GifClip(key, w, h, durations.ToArray(), files.ToArray(), dir);
            if (clip.FrameCount == 0)
            {
                // 索引在但一帧都没有：以前会返回一个永远取不到图的 clip，
                // 调用方只看到空白、控制台又没线索，按「索引不可用」处理。
                NoteMissing($"[Assets] GIF 索引没有帧：{key}");
                Gifs[key] = null;
                return null;
            }

            Gifs[key] = clip;
            return clip;
        }
        catch (Exception ex)
        {
            NoteMissing($"[Assets] GIF 索引损坏：{key} — {ex.Message}");
            Gifs[key] = null;
            return null;
        }
    }
}
