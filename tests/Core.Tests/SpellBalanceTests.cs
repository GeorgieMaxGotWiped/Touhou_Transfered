using System;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class SpellBalanceTests
{
    private const double Dt = 1.0 / 60;

    [Fact]
    public void QueenSplitsFromTheOppositeSideEachWaveAndCancelledSoulsStayGone()
    {
        var queen = new Stage1BossSpells.DarkQueenSoul();
        var boss = new BossEntity("Arachne", 1000, 288, 128);
        var field = new BulletManager();
        foreach (int t in new[] { 80, 160 })
        {
            queen.Tick(boss, field, t, Dt, 288, 590);
            var ring = field.EnemyBullets.Where(b => b.Split != null).ToArray();
            Assert.Equal(24, ring.Length);
            var bottom = ring.MaxBy(b => b.Y)!.Split!;
            var top = ring.MinBy(b => b.Y)!.Split!;
            Assert.Equal(t == 80 ? 90 : 108, bottom.Timer);
            Assert.Equal(t == 80 ? 108 : 90, top.Timer);
            field.CancelAllEnemyBullets();
            for (int frame = 0; frame < 120; frame++) field.Update(Dt, 288, 590);
            field.Compact();
            Assert.Empty(field.EnemyBullets);
        }
    }

    [Fact]
    public void WingPearlsAreTwoSeparatePairedRibbons()
    {
        var boss = new BossEntity("Dragon", 1000, 288, 120);
        var field = new BulletManager();
        int[] beats = [16, 25, 34, 43, 121, 130, 139, 148];
        for (int t = 0; t < Stage2Spells.WingBeat; t++)
        {
            field.Update(Dt, 288, 590);
            Stage2Spells.SpellOneWithTheDragons(boss, field, t + 1, Dt, 288, 590);
            var fresh = field.EnemyBullets.Where(b => b.Kind == BulletKind.Circle && b.Age == 0).ToArray();
            Assert.Equal(beats.Contains(t) ? 2 : 0, fresh.Length);
            if (fresh.Length == 2) Assert.Equal(2 * boss.X, fresh[0].X + fresh[1].X, 6);
        }
    }

    [Fact]
    public void IrisWarnsBeforeTheSnapAndTearsSeparateFromTheLids()
    {
        var boss = new BossEntity("Watcher", 1000, 288, 112);
        var field = new BulletManager();
        for (int t = 1; t <= 203; t++)
        {
            field.Update(Dt, 288, 590);
            Stage5Spells.WatcherAbyssalIris(boss, field, t, Dt, 288, 590);
            var iris = Assert.IsType<Stage5Spells.AbyssalIrisState>(boss.Stage5Pattern);
            if (t < 203)
            {
                Assert.Equal(Math.Max(0, t - 149) / 54.0, iris.BlinkWarning, 6);
                Assert.All(iris.EyelidBullets, slot => Assert.True(slot.Bullet.Harmless));
            }
        }
        Assert.Equal(20, field.EnemyBullets.Count(b => b.Kind == BulletKind.Knife && !b.Harmless && b.Accel == .027));
        var tears = field.EnemyBullets.Where(b => b.Alive && b.Color.R == 46 && b.Color.G == 224 && b.Color.B == 240).ToArray();
        Assert.NotEmpty(tears);
        for (int frame = 0; frame < 15; frame++) field.Update(Dt, 288, 590);
        Assert.All(tears, b => Assert.Equal(0, b.Accel));
        field.Update(Dt, 288, 590);
        Assert.All(tears, b => Assert.True(b.Accel > 0));
    }

    [Fact]
    public void BearDefeatAlsoCancelsUnarmedClawsAndPickingUpDoesNotResetTheirClock()
    {
        var state = new Stage5Spells.ZooState { Stage = Stage5Spells.ZooStage.Bear };
        var boss = new BossEntity("Thorn", 1000, 288, 120) { Stage5Pattern = state };
        var field = new BulletManager { DeferScreenCancel = true };
        var claw = BulletEntity.CreateAngle(288, 300, 0, 0, BulletKind.Knife, 2.5, BulletColor.Red);
        claw.Harmless = true;
        field.AddEnemyBullet(claw);
        field.AddEnemyBullet(BulletEntity.CreateAngle(80, 560, 0, 1, BulletKind.Rice, 2, BulletColor.Red));
        void Tick(int t, double x)
        {
            field.Update(Dt, x, 448);
            Stage5Spells.SpiritZoo(boss, field, t, Dt, x, 448);
            field.Compact();
        }
        Tick(2, 100);
        Assert.True(claw.CancelTimer > 0);
        Assert.Equal(65, state.BowTrickleClock);
        state.BowY = 448;
        Tick(3, state.BowX + 45);
        Assert.Equal(Stage5Spells.ZooStage.BowDrop, state.Stage);
        Tick(4, state.BowX + 44);
        Assert.Equal(Stage5Spells.ZooStage.BowReady, state.Stage);
        for (int t = 5; t < 67; t++) Tick(t, 288);
        Assert.DoesNotContain(field.EnemyBullets, b => b.Kind == BulletKind.Knife);
        Tick(67, 288);
        Assert.Equal(21, field.EnemyBullets.Count(b => b.Kind == BulletKind.Knife && b.Harmless));
        Assert.Equal(99, state.BowTrickleClock);
    }

    [Fact]
    public void NecronCrossLeavesRoomBeyondTheVisibleTip()
    {
        var boss = new BossEntity("Necron", 1000, 288, 120);
        var field = new BulletManager();
        for (int t = 1; t <= 165; t++)
        {
            field.Update(Dt, 288, 590);
            Stage5Spells.NecronFrenzy(boss, field, t, Dt, 288, 590);
            if (t <= 45) Assert.DoesNotContain(field.EnemyBullets, b => b.Kind == BulletKind.Beam);
        }
        var cross = Assert.IsType<Stage5Spells.FrenzyState>(boss.Stage5Pattern);
        Assert.Equal(4, cross.Beams.Count);
        var beam = cross.Beams[1];
        Assert.Equal(468, LaserMotion.Segment(beam).Length, 6);
        bool Hit(double d) => BulletManager.HitsPlayer(beam, beam.X + d * Math.Cos(beam.Angle),
            beam.Y + d * Math.Sin(beam.Angle), 1.5);
        Assert.True(Hit(460));
        Assert.False(Hit(480));
    }

    [Fact]
    public void SecondPhaseDragonSpearsFollowTheTelegraphedCrossing()
    {
        var boss = new BossEntity("Kaeman", 1000, 288, 106);
        var state = new Stage6Spells.DragonState { CycleIndex = 2, WavePhase2 = true };
        boss.Stage6Pattern = state;
        var field = new BulletManager();
        for (int t = 51; t < 88; t++)
            Stage6Spells.WitheredDragon(boss, field, t, Dt, 288, 590);
        var guides = state.SpearGuides.Where(g => g.Origin.Y == 14 && Math.Abs(g.Origin.X - 288) < 60).ToArray();
        Assert.Equal(2, guides.Length);
        Stage6Spells.WitheredDragon(boss, field, 88, Dt, 288, 590);
        foreach (var g in guides)
        {
            var spear = Assert.Single(field.EnemyBullets, b => b.X == g.Origin.X && b.Y == g.Origin.Y);
            var dir = g.End - g.Origin;
            Assert.Equal(Math.Atan2(dir.Y, dir.X), spear.Angle, 5);
            Assert.InRange(spear.Y + (288 - spear.X) * spear.Vy / spear.Vx, 540, 600);
        }
    }

    [Fact]
    public void EndCrystalResonanceBurstsIntoDifferentialSpeedCircleRingsAndHonorsBombCancel()
    {
        BossEntity dragon = StageCatalog2.Stage2().CreateBoss!.Invoke();
        dragon.Entering = false;
        dragon.ArmCombat(0);
        dragon.StartSpell(dragon.SpellCards[1]);
        var field = new BulletManager();

        var burstBaseSpeeds = new System.Collections.Generic.HashSet<int>();
        var burstBrakeFloors = new System.Collections.Generic.HashSet<int>();
        int burstCount = 0;

        for (int f = 0; f < 260; f++)
        {
            dragon.Update(Dt, field, 288, 560);
            field.Update(Dt, 288, 560);
            foreach (BulletEntity b in field.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                Assert.DoesNotMatch("^(Knife|Arrow)$", b.Kind.ToString());
                if (!b.Harmless && b.Kind == BulletKind.Circle && b.Brake > 0 && b.BrakeFloor > 0)
                {
                    burstCount++;
                    burstBaseSpeeds.Add((int)Math.Round(b.BaseSpeed * 100));
                    burstBrakeFloors.Add((int)Math.Round(b.BrakeFloor * 100));
                    Assert.Equal(168, b.Color.R);
                    Assert.Equal(84, b.Color.G);
                    Assert.Equal(244, b.Color.B);
                    Assert.Null(b.SpriteTint);
                    Assert.False(b.ModulateAtlasWithColor);
                    Assert.False(b.HasCustomSprite);
                }
            }
        }

        Assert.True(burstCount >= 18);
        Assert.True(burstBaseSpeeds.Count >= 4);
        Assert.True(burstBrakeFloors.Count >= 4);

        foreach (int cancelTimer in new[] { 80, 158 })
        {
            BossEntity bombDragon = StageCatalog2.Stage2().CreateBoss!.Invoke();
            bombDragon.Entering = false;
            bombDragon.ArmCombat(0);
            bombDragon.StartSpell(bombDragon.SpellCards[1]);
            var bombField = new BulletManager();

            while ((bombDragon.CurrentSpell?.Timer ?? 0) < cancelTimer)
            {
                bombDragon.Update(Dt, bombField, 288, 560);
                bombField.Update(Dt, 288, 560);
            }
            bombField.CancelAllEnemyBullets(288, 560);

            for (int f = 0; f < 80; f++)
            {
                bombDragon.Update(Dt, bombField, 288, 560);
                bombField.Update(Dt, 288, 560);
                foreach (BulletEntity b in bombField.EnemyBullets)
                {
                    if (!b.Alive || b.CancelTimer > 0 || b.Harmless)
                        continue;
                    Assert.False(b.Kind == BulletKind.Laser || b.TurnFrames > 0 || b.Kind == BulletKind.Circle,
                        $"Leaked bullet {b.Kind} at timer={bombDragon.CurrentSpell?.Timer} after cancel at {cancelTimer}");
                }
            }
        }
    }
}
