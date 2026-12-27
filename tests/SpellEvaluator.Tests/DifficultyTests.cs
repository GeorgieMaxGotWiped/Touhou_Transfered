using System.Linq;
using SpellEvaluator;

namespace SpellEvaluator.Tests;

public class DifficultyTests
{
    static Trial Run(string profile,int seed,Outcome result,int repeat=0) =>
        new(profile,seed,repeat,288,590,result,180,120,288,590,"Test",0,0,60,0,10)
        { Combat=new(120,40,8,100,35) };

    [Fact]
    public void PairedPlanningDiscountsReversalsAndUsesAllPairs()
    {
        var trials = new[] {
            Run("skilled",1,Outcome.Capture) with {Timing=new(90,Outcome.Hit,Outcome.Capture)},
            Run("local",1,Outcome.Hit),
            Run("local",2,Outcome.Hit),
            Run("skilled",2,Outcome.Capture) with {Timing=new(100,Outcome.Timeout,Outcome.Capture)},
            Run("skilled",3,Outcome.Hit),
            Run("local",3,Outcome.Capture),
            Run("local",4,Outcome.Hit),
            Run("skilled",4,Outcome.Hit),
            Run("probe",1,Outcome.Hit) with {Combat=new(120,40,40,100,100)}
        };
        var a = Difficulty.Describe(trials,false,50);
        Assert.Equal(25,a.Planning);
        Assert.Equal(2,a.LostWithoutGuide);
        Assert.Equal(1,a.WonWithoutGuide);
        Assert.Equal(50,a.Precision);
        Assert.Equal(20,a.Evasion);
        Assert.Equal(35,a.Output);
        Assert.Equal(2,a.ClearSeconds);
        Assert.Equal(.4,a.PressureSeconds);
        Assert.Equal(4,a.Seeds);
        trials[1]=trials[1] with {StartX=289};
        Assert.Null(Difficulty.Describe(trials,false,50).Planning);
    }

    [Fact]
    public void EarlyRiskCountsAllSkilledAttemptsButTimeConditionsOnActualHits()
    {
        var a=Difficulty.Describe([
            Run("skilled",1,Outcome.Hit) with { Combat=new(300,100,4,0,0) },
            Run("skilled",2,Outcome.Hit) with { Combat=new(420,140,4,0,0) },
            Run("skilled",3,Outcome.Capture),
            Run("skilled",4,Outcome.Timeout),
            Run("expert",1,Outcome.Hit)
        ],false,75);
        Assert.Equal(25,a.EarlyHitPct);
        Assert.Equal(6,a.HitSeconds);
        Assert.Equal(2,a.HitCount);
        var clear=Difficulty.Describe([Run("skilled",1,Outcome.Capture)],false,0);
        Assert.Equal(0,clear.EarlyHitPct);
        Assert.Null(clear.HitSeconds);
        var partial=Difficulty.Describe([Run("skilled",1,Outcome.Limit)],false,null);
        Assert.Null(partial.EarlyHitPct);
        Assert.Null(partial.HitSeconds);
    }

    [Fact]
    public void StrictReplayRequiresVerifiedSettlementAndAccurateBossTrace()
    {
        var route=new PlayerRoute("test","Capture",null,false,[]);
        Assert.False(route.StrictReplay);
        route.Verified=true;
        Assert.False(route.StrictReplay);
        route.MaxBossError=.99;
        route.MaxHpError=.009;
        Assert.True(route.StrictReplay);
        Assert.False((route with {MaxHpError=.01}).StrictReplay);
        Assert.False((route with {MaxBossError=1}).StrictReplay);
        Assert.False((route with {Verified=false}).StrictReplay);
    }

    [Fact]
    public void MissingEvidenceAndCensoringAreNotZeroDifficulty()
    {
        var win=Run("skilled",1,Outcome.Capture);
        var a=Difficulty.Describe([win],true,20);
        Assert.Null(a.Output);
        Assert.Null(a.Planning);
        Assert.Null(a.Precision);
        var b=Difficulty.Describe([Run("skilled",1,Outcome.Hit),Run("local",1,Outcome.Hit)],false,100);
        Assert.Null(b.ClearSeconds);
        Assert.Null(b.PressureSeconds);
        Assert.Null(b.Planning);
        var c=Difficulty.Describe([win with {Timing=new(10,Outcome.Capture,Outcome.Limit)}],false,20);
        Assert.Null(c.Precision);
        Assert.Equal(1,c.TimingLimits);
        var truncated=Difficulty.Describe([Run("skilled",1,Outcome.Limit)],false,null);
        Assert.Null(truncated.Low);
        Assert.Null(truncated.Evasion);
        Assert.Null(truncated.Output);
    }

    [Fact]
    public void RepeatsDoNotNarrowSeedBandAndControlsDoNotChangeScore()
    {
        var card=Card.All().First();
        var profiles=Profile.Benchmark(true);
        var trials=Enumerable.Range(1,50).SelectMany(seed=>profiles.Select(p=>
            Run(p.Key,seed,p.Key=="regular" || p.Weight==0 ? Outcome.Hit : Outcome.Capture))).ToArray();
        var r=Analysis.Build(card,profiles,trials);
        var more=Analysis.Build(card,profiles,trials.Concat(trials.Select(t=>t with {Repeat=1})).ToArray());
        Assert.Equal(35,r.Score);
        Assert.Equal(r.Score,more.Score);
        Assert.Equal(50,more.Axes!.Seeds);
        Assert.Equal(r.Axes!.Low,more.Axes.Low);
        Assert.Equal(r.Axes.High,more.Axes.High);
        Assert.True(r.Axes.Low<35 && r.Axes.High>35);
        Assert.Null(Analysis.Build(card,profiles,trials.Skip(1).ToArray()).Score);
        trials[0]=trials[0] with {StartX=290};
        Assert.Null(Analysis.Build(card,profiles,trials).Score);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(0)]
    [InlineData(2)]
    public void ShiftingAfterPauseDoesNotResizeMovementOrMoveBeforeTheSpell(int shift)
    {
        var tape=new InputTape();
        Move idle=new(0,0,true), left=new(-1,0,false), up=new(0,-1,true);
        for (int i=0;i<10;i++) tape.Record(idle,false,false);
        foreach (var key in new[]{left,idle,idle,idle,up,up,left}) tape.Record(key,true,false);
        Assert.True(tape.Eligible);
        Assert.Equal(14,tape.Start);
        Assert.Equal(left,tape.At(10,shift));
        Assert.Equal(idle,tape.At(13+shift,shift));
        Assert.Equal(up,tape.At(14+shift,shift));
        Assert.Equal(up,tape.At(15+shift,shift));
        Assert.Equal(left,tape.At(16+shift,shift));
        Assert.Equal(idle,tape.At(17+shift,shift));
        tape.Record(idle,true,true);
        Assert.False(tape.Eligible);
    }

    [Fact]
    public void UnshiftedInputTapeReplaysSeedSpawnDamageAndOutcomeExactly()
    {
        var card=new Options {Stage=3,Index=4}.Select().Single();
        var model=Profile.Benchmark(false).Single(p=>p.Key=="skilled");
        var tape=new InputTape();
        Trial Simulate(int? shift)=>Simulation.Run(card,model,"mage",731012,0,1800,
            fit:Difficulty.Reference,commands:tape,offset:shift);
        var expected=Simulate(null);
        Assert.True(tape.Eligible);
        Assert.Equal(expected,Simulate(0));
        Assert.True(expected.Combat.Active>0);
        Assert.True(expected.Combat.Close<=expected.Combat.Samples);
        Assert.True(expected.Combat.Dry<=expected.Combat.Vulnerable);
    }
}
