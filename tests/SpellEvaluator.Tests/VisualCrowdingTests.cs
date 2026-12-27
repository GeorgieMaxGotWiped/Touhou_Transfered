using System.Collections.Generic;
using System.Linq;
using SpellEvaluator;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using Xunit;

namespace SpellEvaluator.Tests;

public class VisualCrowdingTests
{
    static List<Track> Incoming(int count=10,bool parallel=false) =>
        Enumerable.Range(0,count).Select(i=>{
            double vx=parallel?0:i%2==0?.8:-.8;
            return new Track { Shape=new(288-26*vx+i-5,600,3),Vx=vx,Vy=2,Expire=int.MaxValue };
        }).ToList();

    [Fact]
    public void CrowdingRequiresMultipleDifferentIncomingBearings()
    {
        Assert.Equal(0,VisualCrowding.Measure(Incoming(4),288,654));
        Assert.Equal(0,VisualCrowding.Measure(Incoming(50,true),288,654));
        Assert.Equal(0,VisualCrowding.Measure(Incoming(),288,560));
        Assert.Equal(0,VisualCrowding.Measure(Incoming(),100,654));
        Assert.Equal(1,VisualCrowding.Measure(Incoming(),288,654));
    }

    [Fact]
    public void OneVolleyDoesNotImpairTrackingAndQuietTimeRestoresIt()
    {
        var observer=new VisualCrowding(7);
        var model=Profile.Standard[2];
        var p=new PlayerState(288,654);
        var first=Incoming();
        observer.Observe(first,9,p,model);
        Assert.Equal(0,observer.Load);
        Assert.Equal(Incoming(),first);
        for(int frame=18;frame<=72;frame+=9)
            observer.Observe(Incoming(),frame,p,model);
        Assert.Equal(1,observer.Load);
        for(int frame=81;frame<=144;frame+=9)
            observer.Observe([],frame,p,model);
        Assert.Equal(0,observer.Load);
    }

    [Fact]
    public void PerceptionOnlyOffsetsMovingLocalShotsAndRespectsSeed()
    {
        var source=Incoming();
        int count=source.Count;
        source.Add(new Track {Shape=Shape.Beam(200,600,.3,90,3),Vx=.3,Vy=2,Expire=int.MaxValue});
        source.Add(new Track {Shape=new(288,608,3),Vx=.3,Vy=2,Arm=10,Expire=int.MaxValue});
        source.Add(new Track {Shape=new(288,300,3),Vx=.3,Vy=2,Expire=int.MaxValue});
        source.Add(new Track {Shape=new(288,600,3),Expire=int.MaxValue});
        List<Track> Perceived(int seed)
        {
            var p=new PlayerState(288,654);
            var observer=new VisualCrowding(seed);
            var copy=source.ToList();
            for(int frame=6;frame<=72;frame+=6)
            {
                copy=source.ToList();
                observer.Observe(copy,frame,p,Profile.Standard[2]);
            }
            return copy;
        }
        var sample=Perceived(47);
        Assert.Equal(sample,Perceived(47));
        Assert.NotEqual(sample[0].Shape,Perceived(48)[0].Shape);
        Assert.Equal(source.Skip(count),sample.Skip(count));
        for(int i=0;i<count;i++)
        {
            var t=sample[i];
            Assert.InRange(System.Math.Abs(t.Shape.X-source[i].Shape.X),0,6);
            Assert.InRange(System.Math.Abs(t.Shape.Y-source[i].Shape.Y),0,6);
            Assert.Equal(source[i],t with {Shape=source[i].Shape});
        }
    }

    [Fact]
    public void CrowdedSpellUsesRealKeySpeedsAndReplaysTheSameContact()
    {
        var card=Card.All().Single(c=>c.Id=="6-17-02");
        var profile=Profile.Benchmark(false).Single(p=>p.Key=="skilled");
        var hero=PlayerCharacters.Get("mage");
        var path=new List<MotionPoint>();
        var tape=new InputTape();
        Trial Run(int? shift,List<MotionPoint>? trace=null)=>
            Simulation.Run(card,profile,"mage",20261107,0,1800,fit:Difficulty.Reference,
                trace:trace,commands:tape,offset:shift);
        var trial=Run(null,path);
        Assert.NotEqual(Outcome.Limit,trial.Result);
        Assert.Equal(trial,Run(0));
        Assert.True(path.Count>90);
        var player=new PlayerState(path[0].X,path[0].Y,hero.SpeedNormal,hero.SpeedFocused);
        foreach(var frame in path.Skip(1))
        {
            Assert.InRange(frame.Dx,-1,1);
            Assert.InRange(frame.Dy,-1,1);
            player.HandleInput(new Move(frame.Dx,frame.Dy,frame.Focus).Input);
            player.Step();
            Assert.Equal(frame.X,player.X);
            Assert.Equal(frame.Y,player.Y);
        }
    }
}
