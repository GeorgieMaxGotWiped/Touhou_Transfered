using System;
using System.Linq;
using System.Threading.Tasks;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;

namespace SpellEvaluator.Tests;

public class EvaluatorTests
{
    private static Card Fixture(bool survival, int duration, bool hit = false)
    {
        BossEntity Create()
        {
            var boss = new BossEntity("Dummy",100000,288,120);
            boss.AddSpellCard(new SpellCard("Test", (_,m,t,_,x,y) =>
            {
                if (hit && t == 2) m.AddEnemyBullet(BulletEntity.CreateAngle(x,y,0,0,BulletKind.Circle,4,BulletColor.Red));
            },1,0,timeSpell:survival,autoBreakFrames:duration));
            return boss;
        }
        return new Card("test",new PracticeInfo(),new StageTimeline
            { CreateBoss = () => StageCatalog.BuildPracticeBoss(Create,0) },survival);
    }

    [Fact]
    public void PracticeCoversTheCatalogWithFreshState()
    {
        var cards = Card.All().ToArray();
        Assert.Equal(PracticeCatalog.Entries.Sum(e => e.Cards.Count),cards.Length);
        Assert.Equal(cards.Length,cards.Select(c => c.Id).Distinct().Count());
        foreach (var card in cards)
        {
            var boss = card.Timeline.CreateBoss!();
            Assert.True(boss.PracticeMode);
            Assert.Equal(card.Info.CardName,boss.CurrentSpell!.Name);
            Assert.NotSame(boss.CurrentSpell,card.Timeline.CreateBoss().CurrentSpell);
        }
    }

    [Theory]
    [InlineData(true, false, 30, "Capture")]
    [InlineData(false, false, 30, "Timeout")]
    [InlineData(true, true, 30, "Hit")]
    [InlineData(true, false, 1, "Limit")]
    public void DistinguishesCleanCaptureTimeoutHitAndCensoring(bool survival,bool hit,int limit,string result)
    {
        var trial = Simulation.Run(Fixture(survival,10,hit),Profile.Standard[1],"mage",42,0,limit);
        Assert.Equal(result,trial.Result.ToString());
        if (hit) Assert.Equal(2,trial.SpellFrame);
    }

    [Fact]
    public void RiskUsesOnlySurvivorsAndDoesNotShiftFrameSixty()
    {
        var hit = Simulation.Run(Fixture(true,10,true),Profile.Standard[0],"mage",1,0,10);
        var curve = Analysis.Curve([hit with { Frame=60 },hit with { Frame=61 },
            hit with { Frame=60,Result=Outcome.Capture },hit with { Frame=121,Result=Outcome.Timeout }]);
        Assert.Equal(new[]{4,2,1},curve.Select(r => r.Entered));
        Assert.Equal(new[]{25d,50d,0d},curve.Select(r => r.Percent));
        Assert.Equal(1,curve[2].Timeouts);
    }

    [Fact]
    public void DiagnosticProfilesDoNotChangeScoreAndLimitsBlockScoring()
    {
        var card = Fixture(true,10);
        var profiles = Profile.Select(true);
        var trials = profiles.Select(m => Simulation.Run(card,m,"mage",42,0,30)).ToArray();
        trials[1] = trials[1] with { Result=Outcome.Hit };
        trials[4] = trials[4] with { Result=Outcome.Hit };
        trials[5] = trials[5] with { Result=Outcome.Hit };
        var report = Analysis.Build(card,profiles,trials);
        Assert.Equal(35,report.Score);
        Assert.Equal(100,report.Metrics.DelayLoss);
        Assert.Equal(4,report.Curve[0].Entered);
        trials[2] = trials[2] with { Result=Outcome.Limit };
        Assert.Null(Analysis.Build(card,profiles,trials).Score);
    }

    [Fact]
    public void ConcurrentRunsReproduceTheSameTrial()
    {
        var c = new Options { Stage=3, Index=2 }.Select().Single();
        Trial Run() => Simulation.Run(c,Profile.Standard[2],"mage",20261107,0,1200);
        var expected = Run();
        Assert.NotEqual(Outcome.Limit,expected.Result);
        Parallel.For(0,8,_ => Assert.Equal(expected,Run()));
    }

    [Fact]
    public void LaserDistanceMatchesGameplayAndIgnoresHarmlessBullets()
    {
        var b = BulletEntity.CreateAngle(100,300,0,0,BulletKind.Beam,5,BulletColor.Red);
        b.BeamLength = 200;
        var field = new BulletManager();
        field.AddEnemyBullet(b);
        var observation = new Observation();
        var history = new MotionHistory(Profile.Standard[4],1);
        b.Harmless = true;
        observation.Read(field,new BossEntity("Test",100),default,history);
        Assert.Empty(observation.Tracks);
        b.Harmless = false;
        observation.Read(field,new BossEntity("Test",100),default,history);
        var shape = Assert.Single(observation.Tracks).Shape;
        foreach (int x in new[] { 50,100,150,300,350 })
        foreach (int y in new[] { 298,300,320 })
            Assert.Equal(BulletManager.HitsPlayer(b,x,y,1.5),shape.Gap(x,y)<=0);
    }

    [Fact]
    public void DelayCannotSeeNewBulletsOrMutateTheActualField()
    {
        var b = BulletEntity.CreateAngle(240,220,.3,3,BulletKind.Rice,4,BulletColor.Red);
        b.OnUpdate = (_,_,_,_) => throw new Exception("AI ran a callback");
        var field = new BulletManager();
        field.AddEnemyBullet(b);
        var observation = new Observation();
        observation.Read(field,new BossEntity("Test",100),default,new MotionHistory(Profile.Standard[4],1));
        var track = Assert.Single(observation.Tracks);
        track.Advance(30);
        Assert.Equal(240,b.X);
        Assert.NotEqual(b.X,track.Shape.X);
        b.X = -20;
        Assert.Equal(240,observation.Tracks[0].Shape.X);
    }

    [Fact]
    public void RejectsInvalidSelections()
    {
        Assert.Throws<ArgumentException>(() => Options.Parse(["--runs","0"]));
        Assert.Throws<ArgumentException>(() => Options.Parse(["--stage","5","--card","1"]).Select());
        Assert.Throws<ArgumentException>(() => Options.Parse(["--id","bad"]).Select());
        Assert.Single(Options.Parse(["--stage","1","--mid","--card","1"]).Select());
    }
}
