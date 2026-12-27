using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using TouhouTransfered.Core.Audio;
using TouhouTransfered.Core.Config;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Audio;

/// <summary>
/// 音频：音乐 + 音效，运行时从 assets/ 直接读（素材目录被 .gdignore 排除，不走导入管线）。
///
/// 对齐源版 game.py 的音频语义：
///   • 音乐单轨播放，默认循环；无音频设备时静默降级，不抛异常；
///   • 音效预加载后缓存，8 个播放器轮转，允许同时叠响；
///   • 缺文件 / 解析不出 / 格式不支持时只警告并返回 false（相当于静音），
///     不抛异常也不静默——与图片缺失「警告 + 不画」的口径保持一致；
///   • 音量用 0~1 线性值保存到 config.json，播发时转 dB。
/// 开场曲自然结束时用 Finished 信号接循环曲。
/// </summary>
public sealed class AudioService
{
    private static readonly Dictionary<string, string> SfxFiles = new()
    {
        ["shot"] = "sounds/se/se_shot.mp3",
        ["enemy_down_small"] = "sounds/se/se_enep00.mp3",
        ["enemy_down_boss"] = "sounds/se/se_enep01.mp3",
        ["damage"] = "sounds/se/se_damage.wav",
        ["graze"] = "sounds/se/se_graze.wav",
        ["bomb"] = "sounds/se/se_bomb.wav",
        ["cardget"] = "sounds/se/se_cardget.wav",
        ["bonus"] = "sounds/se/se_bonus.wav",
        ["powerup"] = "sounds/se/se_powerup.wav",
        ["cursor"] = "sounds/se/se_cursor.wav",
        ["ok"] = "sounds/se/se_ok.wav",
        ["stillness_flute"] = "sounds/se/stillness_flute.wav",
        ["metal_heartbeat"] = "sounds/se/metal_heartbeat.wav",
        ["cancel_menu"] = "sounds/se/se_cancel_menu.wav",
    };

    private const int SfxVoices = 8;

    private readonly Dictionary<string, AudioStream?> _sfxCache = new();
    private readonly Dictionary<string, AudioStream?> _musicCache = new();
    private readonly List<AudioStreamPlayer> _voices = new();

    private AudioStreamPlayer? _music;
    private string _currentMusic = string.Empty;
    private string? _pendingMusicLoop;
    private bool _musicLoop;
    private double _musicVolume = GameConfig.MusicVolumeDefault;
    private double _sfxVolume = GameConfig.SfxVolumeDefault;

    /// <summary>音频设备可用；不可用时所有播放调用都是空操作。</summary>
    public bool Available { get; private set; }

    public string CurrentMusic => _currentMusic;
    internal AudioStream? CurrentMusicStream => _music?.Stream;
    internal bool HasPendingMusicLoop => _pendingMusicLoop != null;

    internal bool IsMusicSequenceCached(string start, string loop)
    {
        start = NormalizePath(start);
        loop = NormalizePath(loop);
        string key = string.IsNullOrEmpty(loop) || string.Equals(start, loop, StringComparison.OrdinalIgnoreCase)
            ? start + "|loop"
            : SequenceKey(start, loop);
        return _musicCache.TryGetValue(key, out AudioStream? stream) && stream != null;
    }

    public void Initialize(Node root)
    {
        try
        {
            _music = new AudioStreamPlayer { Name = "Music" };
            root.AddChild(_music);
            _music.Finished += OnMusicFinished;

            for (int i = 0; i < SfxVoices; i++)
            {
                var voice = new AudioStreamPlayer { Name = $"Sfx{i}" };
                root.AddChild(voice);
                _voices.Add(voice);
            }

            Available = true;
            GD.Print("[Audio] 初始化完成");
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Audio] 初始化失败，静音运行：{ex.Message}");
            Available = false;
        }
    }

    public void ApplyVolumes(double music, double sfx)
    {
        _musicVolume = Math.Clamp(music, 0.0, 1.0);
        _sfxVolume = Math.Clamp(sfx, 0.0, 1.0);

        if (_music != null)
            _music.VolumeDb = ToDb(_musicVolume);

        foreach (AudioStreamPlayer voice in _voices)
            voice.VolumeDb = ToDb(_sfxVolume);
    }

    public void SetMusicVolume(double volume)
    {
        _musicVolume = Math.Clamp(volume, 0.0, 1.0);
        if (_music != null)
            _music.VolumeDb = ToDb(_musicVolume);
    }

    public void SetSfxVolume(double volume)
    {
        _sfxVolume = Math.Clamp(volume, 0.0, 1.0);
        foreach (AudioStreamPlayer voice in _voices)
            voice.VolumeDb = ToDb(_sfxVolume);
    }

    /// <summary>预载单轨音乐到缓存，避免切换或循环瞬间在主线程读盘。</summary>
    public void PreloadMusic(string relativePath, bool loop = true)
    {
        if (!Available || string.IsNullOrEmpty(relativePath))
            return;
        LoadMusic(NormalizePath(relativePath), loop);
    }

    /// <summary>预载开场曲 + 循环曲序列；两段同为兼容 PCM16 WAV 时直接拼成单轨无缝循环流。</summary>
    public void PreloadMusicSequence(string start, string loop)
    {
        if (!Available || string.IsNullOrEmpty(start))
            return;

        start = NormalizePath(start);
        loop = NormalizePath(loop);
        if (string.IsNullOrEmpty(loop) || string.Equals(start, loop, StringComparison.OrdinalIgnoreCase))
        {
            LoadMusic(start, loop: true);
            return;
        }

        if (LoadStitchedMusicSequence(start, loop) != null)
            return;

        LoadMusic(start, loop: false);
        LoadMusic(loop, loop: true);
    }

    /// <summary>播放一次开场曲，再切到循环曲。两段可以是同一文件。</summary>
    public void PlayMusicSequence(string start, string loop)
    {
        start = NormalizePath(start);
        loop = NormalizePath(loop);
        if (string.IsNullOrEmpty(loop) || string.Equals(start, loop, StringComparison.OrdinalIgnoreCase))
        {
            PlayMusic(start, loop: true);
            return;
        }

        if (!Available || _music == null)
            return;

        string key = SequenceKey(start, loop);
        if (_currentMusic == key && _musicLoop && _music.Playing)
        {
            _pendingMusicLoop = null;
            return;
        }

        AudioStream? stitched = LoadStitchedMusicSequence(start, loop);
        if (stitched != null)
        {
            _pendingMusicLoop = null;
            _currentMusic = key;
            _musicLoop = true;
            _music.Stream = stitched;
            _music.VolumeDb = ToDb(_musicVolume);
            _music.StreamPaused = false;
            _music.Play();
            GD.Print($"[Audio] 音乐序列 {start} -> {loop}  {stitched.GetLength():0.0}s");
            return;
        }

        if (PlayMusic(start, loop: false))
        {
            LoadMusic(loop, loop: true);
            _pendingMusicLoop = loop;
        }
        else
        {
            PlayMusic(loop, loop: true);
        }
    }

    /// <summary>播放背景音乐；同一首且播放模式相同则继续播放。</summary>
    public bool PlayMusic(string relativePath, bool loop = true)
    {
        if (!Available || _music == null)
            return false;

        relativePath = NormalizePath(relativePath);
        if (_currentMusic == relativePath && _musicLoop == loop && _music.Playing)
        {
            _pendingMusicLoop = null;
            return true;
        }

        AudioStream? stream = LoadMusic(relativePath, loop);
        if (stream == null)
            return false;

        _pendingMusicLoop = null;
        _currentMusic = relativePath;
        _musicLoop = loop;
        _music.Stream = stream;
        _music.VolumeDb = ToDb(_musicVolume);
        _music.StreamPaused = false;   // 上一首可能是在暂停菜单里被暂停的
        _music.Play();
        GD.Print($"[Audio] 音乐 {relativePath}  {stream.GetLength():0.0}s  循环={loop}");
        return true;
    }

    public void StopMusic()
    {
        _pendingMusicLoop = null;
        _currentMusic = string.Empty;
        _music?.Stop();
    }

    public bool MusicBusy => _music?.Playing ?? false;

    /// <summary>暂停背景音乐（源版菜单暂停时 pygame.mixer.music.pause()）。</summary>
    public void PauseMusic()
    {
        if (_music is { Playing: true })
            _music.StreamPaused = true;
    }

    /// <summary>恢复被暂停的背景音乐。</summary>
    public void ResumeMusic()
    {
        if (_music != null)
            _music.StreamPaused = false;
    }

    public bool PlaySfx(string name, double? volume = null)
    {
        if (!Available || _voices.Count == 0)
            return false;

        if (!_sfxCache.TryGetValue(name, out AudioStream? stream))
        {
            if (!SfxFiles.TryGetValue(name, out string? relative))
            {
                // 未登记的键以前只返回 false，排错时分不清「名字写错」还是「文件缺失」。
                // 缓存 null，避免同一处每帧调用时反复刷警告。
                GD.PushWarning($"[Audio] 未知音效名：{name}");
                _sfxCache[name] = null;
                return false;
            }

            stream = LoadStream(relative, false);
            _sfxCache[name] = stream;
        }

        // 缓存命中也可能是 null（缺文件 / 解析失败）：以前会拿 null 去 Play 还返回 true，
        // 调用方以为放出来了。这里统一按静音失败返回 false。
        if (stream == null)
            return false;

        AudioStreamPlayer? voice = PickVoice();
        if (voice == null)
            return false;

        voice.Stream = stream;
        voice.VolumeDb = ToDb(volume ?? _sfxVolume);
        voice.Play();
        return true;
    }

    private AudioStreamPlayer? PickVoice()
    {
        foreach (AudioStreamPlayer voice in _voices)
        {
            if (!voice.Playing)
                return voice;
        }

        // 全在响：轮转覆盖最老的一路
        _voiceCursor = (_voiceCursor + 1) % _voices.Count;
        return _voices[_voiceCursor];
    }

    private int _voiceCursor;

    private static string NormalizePath(string relativePath) => relativePath.Replace('\\', '/');

    private static string SequenceKey(string start, string loop) => $"{start}->{loop}";

    private AudioStream? LoadMusic(string relativePath, bool loop)
    {
        string key = relativePath + (loop ? "|loop" : "|once");
        if (_musicCache.TryGetValue(key, out AudioStream? cached))
            return cached;

        AudioStream? stream = LoadStream(relativePath, loop);
        _musicCache[key] = stream;
        return stream;
    }

    private AudioStream? LoadStitchedMusicSequence(string start, string loop)
    {
        if (string.Equals(start, loop, StringComparison.OrdinalIgnoreCase) ||
            !start.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ||
            !loop.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            return null;

        string key = SequenceKey(start, loop);
        if (_musicCache.TryGetValue(key, out AudioStream? cached))
            return cached;

        string startFull = AssetLibrary.Path(start);
        string loopFull = AssetLibrary.Path(loop);
        if (!File.Exists(startFull) || !File.Exists(loopFull))
            return null;

        try
        {
            if (!WavPcmReader.TryStitchPcm16Files(
                    startFull, loopFull, out byte[] pcmData, out int sampleRate,
                    out bool stereo, out int loopBeginFrame, out int loopEndFrame))
            {
                GD.PushWarning($"[Audio] 无法拼接音乐序列 {start} -> {loop}，回退双轨切换");
                _musicCache[key] = null;
                return null;
            }

            var stitched = new AudioStreamWav
            {
                Format = AudioStreamWav.FormatEnum.Format16Bits,
                MixRate = sampleRate,
                Stereo = stereo,
                Data = pcmData,
                LoopMode = AudioStreamWav.LoopModeEnum.Forward,
                LoopBegin = loopBeginFrame,
                LoopEnd = loopEndFrame,
            };
            _musicCache[key] = stitched;
            return stitched;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Audio] 拼接音乐序列失败 {start} -> {loop}：{ex.Message}");
            _musicCache[key] = null;
            return null;
        }
    }

    /// <summary>按扩展名装载：wav 用 Godot 的 WAV 解析，mp3 直接喂字节。</summary>
    private static AudioStream? LoadStream(string relativePath, bool loop)
    {
        string full = AssetLibrary.Path(relativePath);
        if (!File.Exists(full))
        {
            // 和图片走同一套缺失口径：一条警告 + 计入 AssetLibrary.MissingCount，
            // 调试浮层只看一个数就知道素材齐不齐。
            AssetLibrary.NoteMissing($"[Audio] 缺文件：{relativePath}");
            return null;
        }

        try
        {
            if (full.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            {
                AudioStreamWav? wav = AudioStreamWav.LoadFromFile(full, new Godot.Collections.Dictionary
                {
                    // WAV 导入选项：1 = 禁用，2 = 正向；导入时 -1 会换算为最后一个采样帧。
                    ["edit/loop_mode"] = loop ? 2 : 1,
                    ["edit/loop_end"] = -1,
                });
                if (wav == null)
                {
                    // 文件在但解析不出内容（空文件 / 扩展名骗人）：以前会在下面写
                    // LoopMode 时 NRE，被 catch 成一条含糊的「载入失败」，这里直接说清楚。
                    AssetLibrary.NoteMissing($"[Audio] 解析失败（空流）：{relativePath}");
                    return null;
                }

                if (loop && (wav.LoopMode != AudioStreamWav.LoopModeEnum.Forward || wav.LoopEnd <= wav.LoopBegin))
                {
                    if (WavPcmReader.TryReadPcm16File(full, out WavPcmHeader header))
                    {
                        wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                        wav.LoopBegin = 0;
                        wav.LoopEnd = header.FrameCount;
                    }
                }
                else if (!loop)
                {
                    wav.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
                }

                return wav;
            }

            if (full.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
            {
                var mp3 = new AudioStreamMP3 { Data = File.ReadAllBytes(full), Loop = loop };
                return mp3;
            }

            AssetLibrary.NoteMissing($"[Audio] 不支持的格式：{relativePath}");
            return null;
        }
        catch (Exception ex)
        {
            AssetLibrary.NoteMissing($"[Audio] 载入失败 {relativePath}：{ex.Message}");
            return null;
        }
    }

    private void OnMusicFinished()
    {
        if (_musicLoop || MusicBusy || _pendingMusicLoop is not { } loop)
            return;

        _pendingMusicLoop = null;
        PlayMusic(loop);
    }

    /// <summary>线性音量 → dB。0 用 -80dB（等于静音）。</summary>
    private static float ToDb(double volume)
    {
        if (volume <= 0.0001)
            return -80f;
        return Mathf.LinearToDb((float)volume);
    }
}
