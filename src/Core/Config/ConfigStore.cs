using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace TouhouTransfered.Core.Config;

/// <summary>
/// config.json 的读写。目标是和源版 src/engine/settings.py 的
/// load_user_config() / save_user_config() **双向兼容**：
///   • 读：只认已知键，类型不对就跳过，越界就收紧；文件坏了整份回退默认值
///     （源版用一整段 try 包住，异常时返回默认值）。
///   • 写：9 个键、缩进 2 空格、UTF-8 无 BOM、CRLF 换行，与 Python
///     json.dump(..., ensure_ascii=False, indent=2) 在 Windows 上的输出一致。
/// </summary>
public static class ConfigStore
{
    public static GameConfig Load(string path, out string error)
    {
        error = string.Empty;
        var config = new GameConfig();
        if (!File.Exists(path))
            return config;

        try
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new FormatException("config root is not an object");

            if (TryNumber(root, "music_volume", out double music))
                config.MusicVolume = Math.Clamp(music, 0.0, 1.0);
            if (TryNumber(root, "sfx_volume", out double sfx))
                config.SfxVolume = Math.Clamp(sfx, 0.0, 1.0);
            if (TryNumber(root, "game_speed", out double speed))
                config.GameSpeed = Math.Clamp(speed, GameConfig.GameSpeedMin, GameConfig.GameSpeedMax);
            if (TryString(root, "boss_art", out string bossArt) && Array.IndexOf(GameConfig.BossArtSets, bossArt) >= 0)
                config.BossArt = bossArt;
            if (TryString(root, "player_character", out string character) &&
                Array.IndexOf(GameConfig.PlayerCharacterKeys, character) >= 0)
                config.PlayerCharacter = character;
            if (TryInt(root, "resolution_index", out int resolution) &&
                resolution >= 0 && resolution < Display.DisplayOptions.Resolutions.Length)
                config.ResolutionIndex = resolution;
            if (TryString(root, "scale_mode", out string scaleMode) &&
                Array.IndexOf(GameConfig.ScaleModes, scaleMode) >= 0)
                config.ScaleMode = scaleMode;
            if (TryBool(root, "fullscreen", out bool fullscreen))
                config.Fullscreen = fullscreen;
            if (TryInt(root, "render_scale_index", out int renderScale) &&
                renderScale >= 0 && renderScale < Display.DisplayOptions.RenderScales.Length)
                config.RenderScaleIndex = renderScale;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return new GameConfig();
        }

        return config;
    }

    public static void Save(string path, GameConfig config) =>
        AtomicFile.WriteAllBytes(path, Serialize(config));

    public static byte[] Serialize(GameConfig config)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            WritePythonFloat(writer, "music_volume", Math.Round(config.MusicVolume, 3));
            WritePythonFloat(writer, "sfx_volume", Math.Round(config.SfxVolume, 3));
            WritePythonFloat(writer, "game_speed", Math.Round(config.GameSpeed, 2));
            writer.WriteString("boss_art", config.BossArt);
            writer.WriteNumber("resolution_index", config.ResolutionIndex);
            writer.WriteString("player_character", config.PlayerCharacter);
            writer.WriteString("scale_mode", config.ScaleMode);
            writer.WriteBoolean("fullscreen", config.Fullscreen);
            writer.WriteNumber("render_scale_index", config.RenderScaleIndex);
            writer.WriteEndObject();
        }

        // .NET 的缩进写入在 Windows 上已经是 CRLF；这里只兜底补上缺失的 \r，
        // 避免出现 \r\r\n（曾经把 10 行换行写成 235 字节）
        byte[] lf = stream.ToArray();
        var crlf = new List<byte>(lf.Length + 24);
        foreach (byte b in lf)
        {
            if (b == (byte)'\n' && (crlf.Count == 0 || crlf[^1] != (byte)'\r'))
                crlf.Add((byte)'\r');
            crlf.Add(b);
        }

        return crlf.ToArray();
    }

    /// <summary>
    /// 按 Python 的浮点字面量写法输出：json.dump(1.0) 写的是 "1.0"，而 .NET 会写 "1"。
    /// 数值上两者等价（Python 读回都是 float），但要和源版逐字节对齐就得补这个 ".0"。
    /// </summary>
    private static void WritePythonFloat(Utf8JsonWriter writer, string name, double value)
    {
        string text = value.ToString("R", CultureInfo.InvariantCulture);
        if (text.IndexOf('.') < 0 && text.IndexOf('E') < 0 && text.IndexOf('e') < 0)
            text += ".0";
        writer.WritePropertyName(name);
        writer.WriteRawValue(text);
    }

    private static bool TryNumber(JsonElement root, string name, out double value)    {
        value = 0;
        return root.TryGetProperty(name, out JsonElement e) &&
               e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out value);
    }

    private static bool TryInt(JsonElement root, string name, out int value)
    {
        value = 0;
        if (!root.TryGetProperty(name, out JsonElement e) || e.ValueKind != JsonValueKind.Number)
            return false;
        // Python 的 isinstance(index, int) 不接受 1.5；这里同样只认整数
        if (!e.TryGetInt32(out value))
            return false;
        return true;
    }

    private static bool TryString(JsonElement root, string name, out string value)
    {
        value = string.Empty;
        if (!root.TryGetProperty(name, out JsonElement e) || e.ValueKind != JsonValueKind.String)
            return false;
        value = e.GetString() ?? string.Empty;
        return true;
    }

    private static bool TryBool(JsonElement root, string name, out bool value)
    {
        value = false;
        if (!root.TryGetProperty(name, out JsonElement e) ||
            (e.ValueKind != JsonValueKind.True && e.ValueKind != JsonValueKind.False))
            return false;
        value = e.GetBoolean();
        return true;
    }
}
