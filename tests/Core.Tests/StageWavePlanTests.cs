using System;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class StageWavePlanTests
{
    private const string Json = """
            {"version":1,"stages":{
                "1":{"enabled":false},
                "2":{"enabled":true,"version":1.0,"pre":[{"name":"Line","time":1.25,"enemies":[
                    {"kind":"fairy","x":100,"y":-40,"move":"descend"},
                    {"kind":"volley","x":610,"y":72,"spawn_delay":0.25,"params":{"chain_count":2,"chain_depth":46}}
                ]}],"post":[{"name":"After","time":2,"enemies":[{"kind":"guard","x":288,"y":120}]}]},
                "3":{"enabled":true,"pre":[{"enemies":[{"kind":"invalid"}]}]},
                "6":{"enabled":true,"pre":[{"enemies":[{"kind":"lord","x":620,"y":150}]}]}
            }}
            """;

    [Fact]
    public void AppliesIntroShiftSpawnDelaysAndFreshPostWaves()
    {
        StageTimeline timeline = StageCatalog2.Stage2();
        var enemies = new EnemyManager();
        StageWavePlan.Read(Json, 2)!.Apply(timeline, 60);
        timeline.BuildIntroWaves(enemies);
        Assert.Equal(new[] { 15, 30 }, enemies.TimedWaves.Select(group => group.StartTime));
        var chain = enemies.TimedWaves[1].Wave.Enemies;
        Assert.Equal(2, chain.Count);
        Assert.Equal(656, Assert.IsType<FairyVolleyEnemy>(chain[1]).X);
        var post = Assert.Single(timeline.BuildPostWaves(enemies, 300));
        Assert.Equal(420, enemies.TimedWaves[^1].StartTime);
        Assert.NotSame(post.Enemies[0], timeline.BuildPostWaves(enemies, 300)[0].Enemies[0]);
    }

    [Fact]
    public void SupportsIntroWithoutMidBoss()
    {
        var approach = StageCatalog6.Stage6();
        var enemies = new EnemyManager();
        StageWavePlan.Read(Json, 6)!.Apply(approach, 0);
        approach.BuildIntroWaves(enemies);
        Assert.IsType<WitherSoldier>(Assert.Single(enemies.TimedWaves).Wave.Enemies[0]);
    }

    [Fact]
    public void DisabledIsIgnoredAndUnknownEnemyIsRejected()
    {
        Assert.Null(StageWavePlan.Read(Json, 1));
        Assert.Throws<FormatException>(() => StageWavePlan.Read(Json, 3));
    }

    [Fact]
    public void TrainingTargetRefillsOnDepletionAndUsesCircularCollision()
    {
        var target = new TrainingTarget(TrainingTarget.DefaultSizeIndex);
        Assert.False(((ICombatTarget)target).TakeDamage(800, DamageSource.Main));
        Assert.False(((ISpellTarget)target).TakeDamage(5000));
        Assert.True(target.Alive);
        Assert.Equal(1, target.Depletions);
        Assert.Equal(target.MaxHp, target.Hp);
        Assert.True(target.CollidesWithBullet(target.X + 13, target.Y, 0));
        Assert.False(target.CollidesWithBullet(target.X + 14, target.Y, 0));
    }
}
