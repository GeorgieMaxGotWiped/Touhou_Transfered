using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Player;

namespace TouhouTransfered.Core.Session;

// Only gameplay actions that reached PlayerState, sampled on world ticks.
// A direction describes the input, not the displacement after a wall or a forced move.
internal readonly record struct PracticeFrame(int Frame, int SpellFrame, int Dx, int Dy,
    bool Focus, bool Shoot, bool BombPressed, bool InputLocked, double X, double Y,
    double BossX, double BossY, double BossHp, double GameSpeed, int Graze);

internal sealed record PracticeHit(int Frame, int SpellFrame, double X, double Y, string Cause);

internal sealed class PracticeAttempt(PracticeInfo info, string character, string art, int power,
                                      bool debugInvincible, bool autoShoot, bool forceFocus)
{
    public int Version => 1;
    public DateTimeOffset Started { get; } = DateTimeOffset.Now;
    public string Id { get; } = $"{info.StageNum}-{info.EntryIndex+1:D2}-{info.CardIndex+1:D2}";
    public string Boss { get; } = info.BossName;
    public string Card { get; } = info.CardName;
    public string Character { get; } = character;
    public string Art { get; } = art;
    public int Power { get; } = power;
    public bool DebugInvincible { get; } = debugInvincible;
    public bool AutoShoot { get; } = autoShoot;
    public bool ForceFocus { get; } = forceFocus;
    public bool UsedBomb { get; set; }
    public bool Cleared { get; private set; }
    public bool TimedOut { get; private set; }
    public List<PracticeHit> Hits { get; } = new();
    public List<PracticeFrame> Frames { get; } = new(1200);
    public string Result => DebugInvincible ? "Debug" : Hits.Count > 0 ? "Hit" :
        !Cleared ? "Abandoned" : TimedOut ? "Timeout" : UsedBomb ? "Bomb" : "Capture";

    // EndSpell clears CurrentSpell and the special mechanic state on the final tick.
    private SpellCard? _spell;
    private Stage5Spells.ZooState? _zoo;

    public void Sample(BossEntity boss, PlayerState player, in PlayerInput input, bool locked, double speed)
    {
        _spell ??= boss.CurrentSpell;
        _zoo ??= boss.Stage5Pattern as Stage5Spells.ZooState;
        int timer = _spell?.Timer ?? 0;
        Frames.Add(new(Frames.Count + 1, timer,
            input.Right ? 1 : input.Left ? -1 : 0, input.Down ? 1 : input.Up ? -1 : 0,
            input.Focus, input.Shoot, input.Bomb, locked, player.X, player.Y,
            boss.X, boss.Y, boss.Hp, speed, player.Graze));
        TimedOut |= _spell is { TimeSpell: false } &&
            (timer >= _spell.AutoBreakFrames || (_zoo is { HitsLanded: < 4 } && timer >= 4199));
        Cleared |= !boss.Alive;
    }

    public void Hit(PlayerState player, string cause)
        => Hits.Add(new(Frames.Count, _spell?.Timer ?? 0, player.X, player.Y, cause));
}

/// <summary>Session-only opt-in. Keep attempts in memory during play and commit once on exit or clear.</summary>
internal sealed class PracticeRecorder(string folder)
{
    public string Folder { get; } = folder;
    public bool Enabled { get; set; }
    public int Saved { get; private set; }
    public string? Error { get; private set; }
    public string Status => Error != null ? "记录保存失败" : $"本次已存 {Saved} 局";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public void Save(PracticeAttempt attempt)
    {
        if (attempt.Frames.Count == 0) return;
        // Auto-retry immediately creates another attempt. Don't count a trip back to the menu.
        if (!attempt.Cleared && attempt.Hits.Count == 0 && !attempt.UsedBomb) return;
        string name = $"{attempt.Started:yyyyMMdd-HHmmss-fff}_{attempt.Id}_{Guid.NewGuid():N}.json";
        string path = Path.Combine(Folder, name);
        try
        {
            Directory.CreateDirectory(Folder);
            using (var stream = new FileStream(path + ".tmp", FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(stream, attempt, Json);
            File.Move(path + ".tmp", path);
            Saved++;
            Error = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            // Never take down a practice session when the destination is read-only or full.
            Error = e.Message;
        }
    }
}
