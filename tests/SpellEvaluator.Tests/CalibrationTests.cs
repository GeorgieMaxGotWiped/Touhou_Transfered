using System;
using System.Linq;
using SpellEvaluator;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using Xunit;

namespace SpellEvaluator.Tests;

public class CalibrationTests
{
    private static PracticeFrame Frame(int index, int dx=0) =>
        new(index,Math.Max(0,index-1),dx,0,true,true,false,false,288,590,288,120,1000,1,0);

    private static PracticeInput Example() =>
        new(1,"a","test","mage","5th",400,false,true,false,false,"Hit",
            [new(4,3,288,590,"Scale")],[Frame(1),Frame(2),Frame(3,1),Frame(4),Frame(5) with { BombPressed=true }]);

    [Fact]
    public void KeepOnlyTheActivePrefixThroughFirstContact()
    {
        var input = Example();
        var route = PlayerRoute.Read(input,"mage","5th")!;
        Assert.True(route.Truncated);
        Assert.Equal(3,route.Points.Length);
        Assert.Equal(4,route.Source.Length);
        Assert.Equal("Scale",route.Hit);
        Assert.Equal("Hit",route.Result);
        Assert.Null(PlayerRoute.Read(input,"archer","5th"));
        Assert.Null(PlayerRoute.Read(input,"mage","new"));
        Assert.Null(PlayerRoute.Read(input with { DebugInvincible=true },"mage","5th"));
        input.Frames[1]=Frame(2) with { GameSpeed=.5 };
        Assert.Null(PlayerRoute.Read(input,"mage","5th"));
        input.Frames[1]=Frame(2) with { BombPressed=true };
        Assert.Null(PlayerRoute.Read(input,"mage","5th"));
    }

    private static PlayerRoute Path(string id,int hold,int height)
    {
        var frames = Enumerable.Range(0,60).Select(i=>
            new MotionPoint(i+1,288,height,290,100,200,i<3 ? 0 : i<3+hold ? 1 : i<30 ? 0 : -1,0,true)).ToArray();
        return new PlayerRoute(id,"Capture",null,false,frames);
    }

    [Fact]
    public void HoldoutExcludesEveryAttemptOnThatCard()
    {
        var a = Path("a",2,400);
        var b = Path("b",7,642);
        Assert.Null(MovementFit.Train([a,a],"a"));
        var fit = MovementFit.Train([a,b,a],"a")!;
        Assert.Equal(1,fit.Runs);
        Assert.Equal(7,Assert.Single(fit.Taps));
        Assert.Equal(10,fit.FirstInterval); // median of 7 and the capped 12-frame pause, rounded up
        Assert.All(Assert.Single(fit.Stances),s=>Assert.Equal(642,s.Height));
        var stats = new MotionStats();
        stats.Add(a.Points);
        stats.Add(b.Points);
        Assert.Equal(new[]{2,7},stats.Holds);
        Assert.Equal(new[]{25,20},stats.Pauses);
    }

    [Fact]
    public void CadenceRetainsLongHoldsAndTravelNeverCrossesAttempts()
    {
        var shortRoute = Path("short",3,590);
        var longRoute = Path("long",22,590);
        var style = MovementFit.Train([shortRoute,longRoute])!;
        Assert.Equal(new[]{3,12},style.Taps);
        Assert.Equal(new[]{5,12},style.Stops);
        var stats = new MotionStats();
        stats.Add([shortRoute.Points[0], shortRoute.Points[1] with { X=298 }]);
        stats.Add([longRoute.Points[0] with { X=70 }]);
        Assert.Equal(10,stats.Travel);
        Assert.Equal(230,stats.OffsetSum);
    }

    [Fact]
    public void DownAgainstBottomIsInputButNotTravel()
    {
        var stats=new MotionStats();
        var a=new MotionPoint(1,288,PlayerState.PlayBottom,288,100,1000,0,1,true);
        stats.Add([a,a with { T=2 },a with { T=3,Dx=1,X=289.5554 },
            a with { T=4,Dy=0,X=289.5554 }]);
        stats.Add([a with { Y=600 }]);
        Assert.Equal(4,stats.Bottom);
        Assert.Equal(3,stats.Steps);
        Assert.Equal(2,stats.Still);
        Assert.Equal(1,stats.PressedStill);
        Assert.Equal(1,stats.Idle);
        Assert.Equal(1.5554,stats.Travel,5);
    }

    [Fact]
    public void ShorteningFinalTapPreservesPrefixDownFocusAndFire()
    {
        PracticeFrame Bottom(int i,int dx=0)=>Frame(i,dx) with { Y=PlayerState.PlayBottom,Dy=1 };
        var keys=new RecordedInput([Bottom(1,-1),Bottom(2),Bottom(3,1),Bottom(4,1),Bottom(5,1),Bottom(6)]);
        var test=keys.CheckBottomRelease(input=>{
            Assert.Equal(keys.At(1),input.At(1));
            Assert.Equal(keys.At(2),input.At(2));
            for (int i=3;i<=10;i++)
            {
                var (move,shoot)=input.At(i);
                Assert.Equal(new Move(i<=input.ReleaseFrom?1:0,1,true),move);
                Assert.True(shoot);
            }
            return new Trial("skilled",1,0,288,590,input.ReleaseFrom==4?Outcome.Capture:Outcome.Hit,
                6,5,291,654,"Rice",0,0,0,0,null);
        })!;
        Assert.Equal(2,test.Start);
        Assert.Equal(3,test.Held);
        Assert.Equal(new[]{0,1,2,3},test.Results.Select(r=>r.Earlier));
        Assert.Equal(1,Assert.Single(test.Results,r=>r.Result==Outcome.Capture).Earlier);
        Assert.Equal(1,keys.At(5).Move.X);
        keys.Frames[5]=Bottom(6) with { Focus=false };
        Assert.Null(keys.CheckBottomRelease(_=>throw new InvalidOperationException()));
        keys.Frames[5]=Bottom(6);
        keys.Frames[1]=Frame(2);
        Assert.Null(keys.CheckBottomRelease(_=>throw new InvalidOperationException()));
    }

    [Fact]
    public void ObservedVelocityNeedsTwoVisibleSamplesAndIgnoresPlannedChanges()
    {
        var history = new MotionHistory(Profile.Standard[4],1,true);
        var field = new BulletManager();
        var boss = new BossEntity("Test",100);
        var bullet = BulletEntity.CreateAngle(-4,300,.7,7,BulletKind.Rice,4,BulletColor.Red);
        bullet.Accel=.5;
        bullet.TurnRate=.04;
        bullet.Lifetime=80;
        field.AddEnemyBullet(bullet);
        var obs = new Observation();
        obs.Read(field,boss,default,history);
        Assert.Empty(obs.Tracks);
        bullet.X=12;
        obs.Read(field,boss,default,history);
        Assert.Equal(0,Assert.Single(obs.Tracks).Vx);
        bullet.X+=3;
        bullet.Y-=2;
        obs.Read(field,boss,default,history);
        var track=Assert.Single(obs.Tracks);
        Assert.Equal(int.MaxValue,track.Expire);
        track.Advance(5);
        Assert.Equal(30,track.Shape.X,6);
        Assert.Equal(288,track.Shape.Y,6);
        Assert.Equal(15,bullet.X);
    }

    static Observation Arc(double center, double radius)
    {
        var seen = new Observation { BossX=288, BossY=180 };
        for (int deg=-90;deg<=90;deg+=5)
        {
            if (Math.Abs(deg-center)<15) continue;
            var (x,y)=Math.SinCos(deg*Math.PI/180);
            seen.Tracks.Add(new Track { Shape=new(288+x*radius,180+y*radius,3),Vx=x*3,Vy=y*3 });
        }
        return seen;
    }

    [Theory]
    [InlineData(35)]
    [InlineData(-30)]
    public void GuideRecognizesEitherSideFromTheVisibleRingAndLetsStaleGoalsExpire(int center)
    {
        var helper=new RingGuide();
        var obs=Arc(center,140);
        Assert.True(helper.FindOpening(obs.Tracks,288,180,out var bearing,out var radius,out var speed));
        Assert.Equal(center,bearing*180/Math.PI,6);
        Assert.Equal(140,radius,6);
        Assert.Equal(3,speed,6);
        var p=new PlayerState(288,540);
        var goal=helper.Choose(obs,80,10,p);
        Assert.True(goal.HasValue);
        Assert.Equal(Math.Sign(center),Math.Sign(goal.Value.X-288));
        Assert.Null(helper.Choose(Arc(200,140),250,10,p));
    }

    [Fact]
    public void GuideLeadsTowardTheNextObservedGateWithoutJumpingToIt()
    {
        var helper=new RingGuide();
        var p=new PlayerState(288,540);
        var start=helper.Choose(Arc(0,180),60,10,p);
        Assert.Equal(288,start!.Value.X,6);
        var lead=helper.Choose(Arc(30,180),120,10,p);
        Assert.InRange(lead!.Value.X,289,400);
        Assert.Null(new RingGuide().Choose(Arc(30,350),120,10,p));
    }

    [Fact]
    public void ReplayPreservesHazardCategoryWithoutForgivingDifferentShotsOrContactFrames()
    {
        var route = PlayerRoute.Read(Example(),"mage","5th")! with { Hit="Hazard" };
        var trial = new Trial("skilled",1,0,288,590,Outcome.Hit,4,3,288,590,"Ray",0,0,0,0,null);
        Assert.True(RecordedInput.Matches(route,trial,route.Points));
        Assert.False(RecordedInput.Matches(route,trial with { Cause="Rice" },route.Points));
        Assert.False(RecordedInput.Matches(route,trial with { Frame=5 },route.Points));
        var copy = route.Points.ToArray();
        copy[1] = copy[1] with { X=290 };
        Assert.False(RecordedInput.Matches(route,trial,copy));
        copy[1] = route.Points[1];
        copy[^1] = copy[^1] with { Hp=999 };
        Assert.False(RecordedInput.Matches(route,trial,copy));
    }

    [Fact]
    public void OnlyCalibratedMaxorPilotGoesForVisibleUncollectedCrystals()
    {
        var state = new Stage5Spells.MaxorState { Phase=Stage5Spells.MaxorPhase.Frenzy };
        var boss = new BossEntity("Dummy",1000,120,100) { Stage5Pattern=state, Invincible=true };
        var player = new PlayerState(288,590);
        Goal Aim(bool practice) => Goal.Choose(boss,[],player,555,practice);
        Assert.Equal(288,Aim(true).X);
        state.Crystals[0].Y = 350;
        state.Crystals[1].Y = 320;
        Assert.Equal(boss.X,Aim(false).X);
        Assert.Equal(state.Crystals[0].X,Aim(true).X);
        state.Crystals[0].Collected = true;
        Assert.Equal(state.Crystals[1].X,Aim(true).X);
        state.Phase = Stage5Spells.MaxorPhase.Spiral;
        Assert.Equal(boss.X,Aim(true).X);
    }

    [Theory]
    [InlineData(-1,2)]
    [InlineData(0,3)]
    [InlineData(1,4)]
    public void OffsetShiftsWholeSuffixWithoutResizingTaps(int offset,int first)
    {
        var keys = new RecordedInput([Frame(1),Frame(2),Frame(3,1),Frame(4,1),Frame(5,-1)],2,offset);
        Assert.Equal(0,keys.At(first-1).Move.X);
        Assert.Equal(1,keys.At(first).Move.X);
        Assert.Equal(1,keys.At(first+1).Move.X);
        Assert.Equal(-1,keys.At(first+2).Move.X);
        Assert.Equal(0,keys.At(first+3).Move.X);
    }

    [Fact]
    public void PersonalizedPilotIsDeterministicAndDoesNotModifyStandardTrial()
    {
        var card = new Options { Stage=3,Index=4 }.Select().Single();
        var model = Profile.Standard[2];
        var fit = MovementFit.Train([Path("other",6,648)])!;
        Trial Standard() => Simulation.Run(card,model,"mage",20261107,0,1000);
        Trial Personalized() => Simulation.Run(card,model with { Interval=1 },"mage",20261107,0,1000,fit:fit);
        var expected = Standard();
        Assert.Equal(Personalized(),Personalized());
        Assert.Equal(expected,Standard());
    }
}
