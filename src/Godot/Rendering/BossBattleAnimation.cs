using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

// 贴图可共用，播放进度、朝向和速度采样属于每次登场的本体。
internal sealed class BossBattleAnimation(BossBattleAnimation.Frames frames)
{
    internal const string AssetFolder = "sprites/bosses/Latest/boss-animations-v2/";

    internal sealed record Clip(Texture2D[] Textures, double[] Durations, int[] Entry, int[] Hold)
    {
        internal Texture2D? At(double age)
        {
            foreach (int index in Entry)
            {
                if (age < Durations[index])
                    return Textures[index];
                age -= Durations[index];
            }

            if (Hold.Length == 0)
                return null;

            double period = 0;
            foreach (int index in Hold)
                period += Durations[index];
            age %= period;
            foreach (int index in Hold)
            {
                if (age < Durations[index])
                    return Textures[index];
                age -= Durations[index];
            }
            return Textures[Hold[0]];
        }

        internal Texture2D? DuringRelease(double age)
        {
            for (int i = Entry.Length - 1; i >= 0; i--)
            {
                int index = Entry[i];
                if (age < Durations[index])
                    return Textures[index];
                age -= Durations[index];
            }
            return null;
        }
    }

    internal sealed record Frames(Clip Idle, Clip MoveLeft, Clip MoveRight, Clip Cast, Clip? Special)
    {
        private static readonly Lazy<Manifest?> AnimationManifest = new(LoadManifest);

        internal static Frames? Load(string folder)
        {
            if (AnimationManifest.Value is not { } manifest ||
                !manifest.Characters.TryGetValue(folder, out JsonElement character))
                return null;

            try
            {
                JsonElement actions = character.GetProperty("actions");
                Clip idle = ReadClip(actions.GetProperty("idle"));
                var move = actions.GetProperty("move");
                Clip left = ReadClip(move);
                Clip right = manifest.FlipForRight ? ReadClip(move, flip: true) : left;
                Clip cast = ReadClip(actions.GetProperty("cast"));
                Clip? special = actions.TryGetProperty("special", out JsonElement action) ? ReadClip(action) : null;
                return new Frames(idle, left, right, cast, special);
            }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException or KeyNotFoundException)
            {
                AssetLibrary.NoteMissing($"[Assets] Boss 动画配置不可用（{folder}）：{ex.Message}");
                return null;
            }
        }

        internal static string? AlternateBody(string folder)
        {
            if (AnimationManifest.Value is { } manifest &&
                manifest.Characters.TryGetValue(folder, out JsonElement character) &&
                character.TryGetProperty("alternate_body", out JsonElement body) &&
                body.ValueKind == JsonValueKind.String && body.GetString() is { Length: > 0 } path &&
                AssetLibrary.Exists(AssetFolder + path))
                return AssetFolder + path;
            return null;
        }

        private sealed record Manifest(Dictionary<string, JsonElement> Characters, bool FlipForRight);

        private static Manifest? LoadManifest()
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(AssetLibrary.Path(AssetFolder + "animations.json")));
                JsonElement root = document.RootElement;
                var characters = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                foreach (var character in root.GetProperty("characters").EnumerateObject())
                    characters.Add(character.Name, character.Value.Clone());
                return new Manifest(characters, root.GetProperty("flip_horizontal_for_right").GetBoolean());
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or KeyNotFoundException)
            {
                AssetLibrary.NoteMissing($"[Assets] Boss 动画清单不可用：{ex.Message}");
                return null;
            }
        }

        private static Clip ReadClip(JsonElement action, bool flip = false)
        {
            // 每个 GIF 在素材包里都有同源的 RGBA 帧，保持完整透明度和统一画布。
            var textures = new List<Texture2D>();
            foreach (var frame in action.GetProperty("frames").EnumerateArray())
            {
                string path = AssetFolder + frame.GetString();
                textures.Add(BossSprites.Texture(path, flipH: flip) ?? throw new FormatException(path));
            }
            var durations = new List<double>();
            foreach (var duration in action.GetProperty("durations_ms").EnumerateArray())
                durations.Add(duration.GetInt32() / 1000.0);
            if (textures.Count == 0 || durations.Count != textures.Count || durations.Exists(d => d <= 0))
                throw new FormatException("帧与时长不对应");

            if (action.TryGetProperty("game_play_once_frames", out JsonElement once))
            {
                int[] sequence = ReadOrder(once);
                if (sequence.Length == 0)
                    throw new FormatException("单次动作没有可播放的帧");
                return new Clip(textures.ToArray(), durations.ToArray(), sequence, []);
            }

            int[] entry = action.TryGetProperty("game_entry_frames", out JsonElement start) ? ReadOrder(start) : [];
            int[] hold = ReadOrder(action.GetProperty("game_hold_frames"));
            if (hold.Length == 0)
                throw new FormatException("循环没有可播放的帧");
            return new Clip(textures.ToArray(), durations.ToArray(), entry, hold);

            int[] ReadOrder(JsonElement order)
            {
                var result = new List<int>();
                foreach (var item in order.EnumerateArray())
                {
                    int index = item.GetInt32() - 1;
                    if (index < 0 || index >= textures.Count)
                        throw new FormatException("播放顺序引用了不存在的帧");
                    result.Add(index);
                }
                return result.ToArray();
            }
        }
    }

    private enum Action { Idle, Move, Cast, Special }

    private const double StartSpeed = 16.0;
    private const double StopSpeed = 10.0;
    private const double StopDelay = .065;

    private Action _action;
    private double _age;
    private double _lastTime = -1;
    private double _lastX;
    private double _velocity;
    private double _slowTime;
    private bool _left;
    private bool _releasing;

    internal Texture2D ForBoss(BossEntity boss)
    {
        double time = boss.VisualTime;
        if (_lastTime < 0)
        {
            _lastTime = time;
            _lastX = boss.X;
        }

        double elapsed = time - _lastTime;
        if (elapsed > 0)
        {
            _velocity = (boss.X - _lastX) / elapsed;
            _slowTime = Math.Abs(_velocity) <= StopSpeed ? _slowTime + elapsed : 0.0;
            _lastTime = time;
            _lastX = boss.X;
            _age += elapsed;
        }

        Action wanted = Action.Idle;
        if (!boss.Entering && boss.CombatEnabled)
        {
            if (boss.Stage5Pattern is Stage5Spells.StormState { Phase: Stage5Spells.StormPhase.Charge } && frames.Special != null)
                wanted = Action.Special;
            else if (boss.SpecialGesture && boss.Name == "Necron" && frames.Special != null)
                wanted = Action.Special;
            else if (boss.Stage5Pattern is Stage5Spells.LividState ||
                     (boss.Name is "End Stone Protector" or "The Professor" or "Thorn" && boss.Gesturing))
                // 八个身影共用朝向，守卫者、教授和 Thorn 的标志性蓄力在移动时仍需可读。
                wanted = Gesture();
            else if (Math.Abs(_velocity) > StartSpeed)
            {
                wanted = Action.Move;
                _left = _velocity < 0;
            }
            else if (_action == Action.Move && !_releasing && _slowTime < StopDelay)
                wanted = Action.Move;
            else
                wanted = Gesture();
        }

        if (wanted != _action)
        {
            if (_action == Action.Idle || wanted == Action.Move ||
                (wanted == Action.Special && boss.SpecialGesture) ||
                (wanted == Action.Cast && _action == Action.Move && boss.Gesturing))
                Start(wanted);
            else
            {
                if (!_releasing)
                {
                    _releasing = true;
                    _age = 0;
                }
                if (CurrentClip() is { Hold.Length: > 0 } clip && clip.DuringRelease(_age) is { } frame)
                    return frame;
                Start(wanted);
            }
        }
        else if (_releasing)
            Start(wanted);

        return CurrentClip().At(_age) ?? IdleAt(_age);

        Action Gesture() => boss.SpecialGesture && frames.Special != null ? Action.Special :
            boss.Gesturing ? Action.Cast : Action.Idle;
    }

    internal Texture2D IdleAt(double time) => frames.Idle.At(time)!;

    private Clip CurrentClip() => _action switch
    {
        Action.Move => _left ? frames.MoveLeft : frames.MoveRight,
        Action.Cast => frames.Cast,
        Action.Special => frames.Special!,
        _ => frames.Idle,
    };

    private void Start(Action action)
    {
        _action = action;
        _age = 0;
        _releasing = false;
    }
}

