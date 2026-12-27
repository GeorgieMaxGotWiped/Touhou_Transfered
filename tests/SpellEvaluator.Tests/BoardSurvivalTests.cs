using System.Collections.Generic;
using System.Linq;
using SpellEvaluator;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;

namespace SpellEvaluator.Tests;

public class BoardSurvivalTests
{
    static Card Quad() => Card.All().Single(c=>c.Id=="7-18-03");

    [Fact]
    public void ScriptedClearHasItsOwnObjectiveEvenWithAnHpBar()
    {
        var card=Quad();
        Assert.False(card.Timeline.CreateBoss!().CurrentSpell!.TimeSpell);
        Assert.True(card.BoardSurvival);
        Assert.True(card.Survival);
        var brawl=Card.All().Single(c=>c.Id=="7-18-02");
        Assert.False(brawl.BoardSurvival);
        Assert.False(brawl.Survival);
        var timed=Card.All().Single(c=>c.Id=="7-19-01");
        Assert.True(timed.Survival);
        Assert.False(timed.BoardSurvival);
    }

    [Fact]
    public void LanesUseBothSidesAndStayOutsideTheBoard()
    {
        var left=Goal.Board(265,602,true);
        var right=Goal.Board(311,602,true);
        Assert.InRange(left.X,PlayerState.PlayLeft,ExtraSpells.QuadLeft);
        Assert.Equal(576,left.X+right.X);
        Assert.Equal(left.Y,right.Y);
        Assert.True(left.SideLane && right.SideLane);
        Assert.False(left.FollowBoss || right.FollowBoss);
        Assert.False(Goal.Board(265,602,false).SideLane);
        Assert.Equal(288,Goal.Board(311,602,false).X);
    }

    [Fact]
    public void HumanInputRetainsBothShootingAndSilenceOnTheBoard()
    {
        var card=Quad();
        var model=Profile.Benchmark(false,true).Single(p=>p.Key=="skilled");
        double LastHp(bool shoot)
        {
            var path=new List<MotionPoint>();
            var frames=Enumerable.Range(1,200).Select(n=>
                new PracticeFrame(n,n,0,0,true,shoot,false,false,288,590,288,120,640,1,0)).ToArray();
            Simulation.Run(card,model,"mage",1,0,frames.Length,trace:path,recording:new RecordedInput(frames));
            Assert.NotEmpty(path);
            return path[^1].Hp;
        }
        Assert.True(LastHp(true)<LastHp(false));
    }

    [Fact]
    public void ChaseControlReproducesTheOriginalAimingTrajectory()
    {
        var card=Quad();
        var profiles=Profile.Benchmark(false,true);
        List<MotionPoint> Path(Card target,string key)
        {
            var path=new List<MotionPoint>();
            Simulation.Run(target,profiles.Single(p=>p.Key==key),"mage",731000,0,900,
                fit:Difficulty.Reference,trace:path);
            return path;
        }
        var before=Path(card with { BoardSurvival=false, Survival=false },"skilled");
        Assert.NotEmpty(before);
        Assert.Equal(before,Path(card,"chase"));
        Assert.NotEqual(before,Path(card,"skilled"));
    }

    [Fact]
    public void SurvivingWithoutShootingCompletesTheScriptAndShortLimitsAreCensored()
    {
        var card=Quad();
        var probe=Profile.Benchmark(false,true).Single(p=>p.Key=="probe");
        var trace=new List<MotionPoint>();
        var run=Simulation.Run(card,probe,"mage",20261107,0,3600,trace:trace);
        Assert.Equal(Outcome.Capture,run.Result);
        Assert.Equal("Survival",run.Cause);
        Assert.Equal(0,run.Combat.Vulnerable);
        Assert.Equal(0,run.Combat.Dry);
        Assert.True(trace.Count>2000);
        Assert.All(trace.SkipLast(1),p=>Assert.Equal(trace[0].Hp,p.Hp));
        Assert.Equal(Outcome.Limit,Simulation.Run(card,probe,"mage",20261107,0,150).Result);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MatchedControlsOnlyChangeStrategyAndNeverAddWeight(bool diagnose)
    {
        var ordinary=Profile.Benchmark(diagnose);
        var board=Profile.Benchmark(diagnose,true);
        Assert.Equal(ordinary,board.Take(ordinary.Length));
        var skilled=board.Single(p=>p.Key=="skilled");
        foreach (string key in new[]{"center","chase"})
        {
            var control=board.Single(p=>p.Key==key);
            Assert.Equal(skilled with { Key=key,Name=control.Name,Weight=0 },control);
        }
        var card=Quad();
        var trials=board.Select(p=>Simulation.Run(card,p,"mage",20261107,0,250,
            fit:p.Key=="probe" ? null : Difficulty.Reference)).ToArray();
        Assert.Single(trials.Select(t=>(t.Seed,t.Repeat,t.StartX,t.StartY)).Distinct());
        var complete=trials.Select(t=>t with {Result=t.Profile=="skilled" ? Outcome.Hit : Outcome.Capture}).ToArray();
        var report=Analysis.Build(card,board,complete);
        Assert.Equal(30,report.Score);
        Assert.Null(report.Axes!.Output);
        Assert.Equal(report.Score,Analysis.Build(card,ordinary,complete.Take(ordinary.Length).ToArray()).Score);
    }
}
