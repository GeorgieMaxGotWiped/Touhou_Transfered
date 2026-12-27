using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class PracticeRecorderTests
{
    private static PracticeAttempt NewAttempt()
        => new(new PracticeInfo { StageNum = 3, EntryIndex = 5, CardIndex = 3, BossName = "Bonzo" },
            "mage", "5th", 400, false, false, false);

    [Fact]
    public void PreservesIndividualTapsAndPositionsWithoutSmoothing()
    {
        var attempt = NewAttempt();
        var player = new PlayerState(288, 590);
        var boss = StageCatalog.BuildPracticeBoss(StageCatalog3.Stage3().CreateBoss!, 3);
        void Step(PlayerInput input)
        {
            player.HandleInput(input);
            player.Step();
            attempt.Sample(boss, player, input, false, 1);
        }
        Step(new() { Focus = true, Left = true, Shoot = true });
        Step(new() { Focus = true, Shoot = true });
        Step(new() { Right = true, Up = true });
        Assert.Equal(new[] { -1, 0, 1 }, attempt.Frames.Select(f => f.Dx));
        Assert.Equal(285.8, attempt.Frames[0].X, 6);
        Assert.Equal(285.8, attempt.Frames[1].X, 6);
        Assert.True(attempt.Frames[1].Focus && attempt.Frames[1].Shoot);
        Assert.Equal(285.8 + 6 * PlayerState.DiagonalScale, attempt.Frames[2].X, 6);
        Assert.Equal(590 - 6 * PlayerState.DiagonalScale, attempt.Frames[2].Y, 6);
        Assert.Equal(-1, attempt.Frames[2].Dy);
    }

    [Theory]
    [InlineData(false, "Timeout")]
    [InlineData(true, "Capture")]
    public void OnlySurvivalCountsAsCaptureAtDeadline(bool survival, string expected)
    {
        var boss = StageCatalog.BuildPracticeBoss(StageCatalog3.Stage3().CreateBoss!, 3);
        var spell = new SpellCard("test", (_, _, _, _, _, _) => { }, timeSpell: survival, autoBreakFrames: 60);
        var player = new PlayerState(288, 590);
        boss.StartSpell(spell);
        var attempt = NewAttempt();
        attempt.Sample(boss, player, default, false, 1);
        spell.Timer = 60;
        boss.EndSpell();
        attempt.Sample(boss, player, default, false, 1);
        Assert.Equal(60, attempt.Frames[^1].SpellFrame);
        Assert.Equal(expected, attempt.Result);
    }

    [Fact]
    public void FailedSaveIsVisibleAndDoesNotPreventNextAttempt()
    {
        var temp = Directory.CreateTempSubdirectory("practice-record-test-");
        try
        {
            string folder = Path.Combine(temp.FullName, "records");
            File.WriteAllText(folder, "blocked");
            var log = new PracticeRecorder(folder) { Enabled = true };
            var attempt = NewAttempt();
            var boss = StageCatalog.BuildPracticeBoss(StageCatalog3.Stage3().CreateBoss!, 3);
            var player = new PlayerState(288, 590);
            attempt.Sample(boss, player, default, false, .75);
            attempt.Hit(player, "Knife");
            log.Save(attempt);
            Assert.NotNull(log.Error);
            Assert.Equal(0, log.Saved);
            File.Delete(folder);
            log.Save(attempt);
            Assert.Null(log.Error);
            Assert.Equal(1, log.Saved);
            var path = Assert.Single(Directory.GetFiles(folder));
            Assert.EndsWith(".json", path);
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal("3-06-04", json.RootElement.GetProperty("id").GetString());
            Assert.Equal(.75, json.RootElement.GetProperty("frames")[0].GetProperty("gameSpeed").GetDouble());
        }
        finally
        {
            temp.Delete(true);
        }
    }
}
