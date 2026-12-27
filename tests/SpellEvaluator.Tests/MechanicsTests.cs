using System;
using System.Linq;
using SpellEvaluator;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using Xunit;

namespace SpellEvaluator.Tests;

public class MechanicsTests
{
    [Fact]
    public void HiveOnlyForecastsAGhostDuringTheVisibleCountdown()
    {
        var hive=new ExtraSpells.HiveMindState();
        var boss=new BossEntity("Test",1000) { ExtraPattern=hive };
        var field=new BulletManager();
        var observation=new Observation();
        var history=new MotionHistory(Profile.Standard[4],1,true);
        foreach (var x in new[] { 50,100,150,-50 })
        {
            var bullet=BulletEntity.CreateAngle(x,200,0,1,BulletKind.Circle,3,BulletColor.Red);
            bullet.Harmless=x!=50;
            bullet.DrawnBySpell=x!=150;
            field.AddEnemyBullet(bullet);
        }
        int warn=hive.NextToggleFrame-ExtraSpells.HiveMindState.ToggleWarnFrames;
        hive.Advance(boss,new BulletManager(),warn-1);
        observation.Read(field,boss,default,history);
        Assert.Equal(int.MaxValue,Assert.Single(observation.Tracks).Expire);
        hive.Advance(boss,new BulletManager(),warn);
        observation.Read(field,boss,default,history);
        Assert.Equal(2,observation.Tracks.Count);
        Assert.Equal(32,observation.Tracks.Single(t=>t.Shape.X==50).Expire);
        var dark=observation.Tracks.Single(t=>t.Shape.X==100);
        Assert.Equal(32,dark.Arm);
        Assert.Equal(32,dark.Brighten);
    }

    [Fact]
    public void ForecastSplitsTheStepAtAChangeOfSpeedOrRelease()
    {
        var ghost=new Track { Shape=new(0,200,3),Vx=.68,Brighten=10 };
        var stepped=ghost;
        ghost.Advance(12);
        for (int i=0;i<12;i++) stepped.Advance(1);
        Assert.Equal(8.8,ghost.Shape.X,8);
        Assert.Equal(stepped.Shape.X,ghost.Shape.X,8);
        var claw=new Track { Shape=new(0,200,3),Vy=1,Waiting=10 };
        claw.Advance(9);
        Assert.Equal(200,claw.Shape.Y);
        claw.Advance(3);
        Assert.Equal(202,claw.Shape.Y);
    }

    [Fact]
    public void BeamTelegraphExpiresWhenActualBeamsTakeOver()
    {
        var frenzy=new Stage5Spells.FrenzyState { Frame=Stage5Spells.FrenzyState.WarningFrames-5 };
        var boss=new BossEntity("Test",1000) { Stage5Pattern=frenzy };
        var observation=new Observation();
        var field=new BulletManager();
        var history=new MotionHistory(Profile.Standard[4],1,true);
        observation.Read(field,boss,default,history);
        Assert.Equal(4,observation.Tracks.Count);
        Assert.All(observation.Tracks,t=>Assert.True(t.Shape.Line && t.Arm==5));
        frenzy.Frame=Stage5Spells.FrenzyState.WarningFrames;
        observation.Read(field,boss,default,history);
        Assert.Empty(observation.Tracks);
    }

    [Fact]
    public void GuidedPostureRespondsToArenaAndPickupHeight()
    {
        var boss=new BossEntity("Test",1000,288,120);
        var player=new PlayerState(288,650);
        var ring=new Stage6Spells.DominionState { Radius=380 };
        boss.Stage6Pattern=ring;
        var center=Goal.Choose(boss,[],player,570,true);
        Assert.InRange(center.Y,boss.Y,boss.Y+ring.Radius-1);
        ring.Radius-=40;
        Assert.True(Goal.Choose(boss,[],player,570,true).Y<center.Y);
        boss.Stage6Pattern=new Stage6Spells.SlumberState();
        Assert.True(Goal.Choose(boss,[],player,650,true).Y<=PlayerState.PlayBottom-20*player.SpeedNormal);
        boss.Stage6Pattern=null;
        boss.Stage5Pattern=new Stage5Spells.ZooState { Stage=Stage5Spells.ZooStage.BowDrop,BowY=180 };
        Assert.Equal(448,Goal.Choose(boss,[],player,570,true).Y);
        Assert.Equal(180,Goal.Choose(boss,[],player,570,true,false).Y);
    }

    [Theory]
    [InlineData(24)]
    [InlineData(288)]
    [InlineData(550)]
    public void EscapeTheVisibleColumnOnThePlayableSide(int x)
    {
        var column=new ExtraSpells.BreachColumn(new BulletManager(),ExtraSpells.BreachColumnStart,x,550);
        var aim=Goal.AvoidColumn(column,x,550,550);
        Assert.InRange(aim.X,PlayerState.PlayLeft,PlayerState.PlayRight);
        Assert.True(Math.Abs(aim.X-x)>ExtraSpells.BreachColumn.BoundHalfWidth);
        Assert.True(aim.Fast);
    }

    [Fact]
    public void CurtainsUseOnlyCrossingsInTheReactionAndForecastWindow()
    {
        var goal=new Goal(288,590,.22,.28,Curtain:true);
        var tracks=Enumerable.Range(1,28).Select(i=>20*i).Where(x=>x<330||x>410)
            .Select(x=>new Track { Shape=new(x,480,3),Vy=2,Expire=int.MaxValue }).ToArray();
        Assert.InRange(Pilot.ReadCurtain(tracks,goal,288,10,75).X,350,390);
        Assert.Equal(goal,Pilot.ReadCurtain(tracks,goal,288,10,38));
        Assert.Equal(goal,Pilot.ReadCurtain(tracks,goal,288,60,75));
    }

    [Fact]
    public void BowFireIsAPulseAndCannotBeStretchedAsANeutralPause()
    {
        PracticeFrame idle=new(1,1,0,0,true,true,false,false,288,590,288,120,1000,1,0);
        var input=new RecordedInput([idle,idle with { BombPressed=true },idle]);
        var tape=new InputTape();
        for (int i=1;i<=3;i++)
        {
            var key=input.At(i).Move;
            Assert.Equal(i==2,key.FireBow);
            tape.Record(key,true,false);
        }
        tape.Record(new Move(-1,0,true),true,false);
        Assert.False(tape.Eligible);
    }
}
