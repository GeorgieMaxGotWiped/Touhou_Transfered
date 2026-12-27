using System;
using System.Collections.Generic;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage4SpellTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerX = 288.0;
    private const double PlayerY = 590.0;

    private static BossEntity StartPracticeCard(bool midBoss, int cardIndex) =>
        StageCatalog.MakePractice(StageCatalog4.Stage4(), midBoss: midBoss, cardIndex: cardIndex).CreateBoss!.Invoke();

    [Fact]
    public void DefeatedSoldierAndGolemUseCollisionSystemEmitHitFxAndDamageBoss()
    {
        var boss = StartPracticeCard(midBoss: false, cardIndex: 0);
        int drops = 0;
        boss.TerracottaDefeated = (_, _) => drops++;
        var bullets = new BulletManager();
        var collision = new CollisionSystem();
        void Step() => boss.Update(Dt, bullets, 288, 560);
        for (int frame = 0; frame < 120; frame++)
            Step();

        var army = boss.Stage4Pattern!.Army!;
        var golems = boss.Stage4Pattern!.Golems!;
        Assert.Equal(20, army.Length);
        Assert.Equal(2, golems.Length);

        var soldier = army[0];
        double hp = boss.Hp;
        bullets.AddPlayerBullet(new BulletEntity(soldier.X, soldier.Y, 0, 0) { Damage = 60 });
        collision.ResolvePlayerBullets(bullets, Stage4Spells.ActiveTerracottaTargets(boss).ToList());
        Step();

        Assert.NotEmpty(collision.HitFx);
        Assert.Equal(Stage4Spells.SoldierPhase.Down, soldier.Phase);
        Assert.Equal(hp - 100, boss.Hp);
        Assert.Equal(1, drops);

        collision.ClearEvents();
        bullets.Compact();
        var golem = golems[0];
        double hpBeforeGolem = boss.Hp;
        bullets.AddPlayerBullet(new BulletEntity(golem.X, golem.Y, 0, 0) { Damage = 200 });
        collision.ResolvePlayerBullets(bullets, Stage4Spells.ActiveTerracottaTargets(boss).ToList());
        Step();

        Assert.NotEmpty(collision.HitFx);
        Assert.Equal(Stage4Spells.GolemPhase.Down, golem.Phase);
        Assert.Equal(hpBeforeGolem - 160, boss.Hp);
        Assert.Equal(2, drops);

        for (int f = 0; f < Stage4Spells.Golem.DownDuration + Stage4Spells.Golem.ReviveDuration + 2; f++)
            Step();
        Assert.True(golem.Alive);
        Assert.Equal(golem.MaxHp, golem.Hp);
    }

    [Theory]
    [InlineData(true, 0, 960, 260, 4.10)]
    [InlineData(false, 0, 960, 260, 4.10)]
    [InlineData(false, 1, 960, 260, 4.10)]
    [InlineData(false, 2, 960, 460, 11.20)]
    public void ReworkedStage4SpellsAreNativeUntintedNormalSpeedAndPassable(
        bool midBoss, int cardIndex, int frames, int maxPeakBullets, double maxAllowedSpeed)
    {
        BossEntity boss = StartPracticeCard(midBoss, cardIndex);
        var bullets = new BulletManager();

        const int positions = 257;
        var reachable = new bool[positions];
        var next = new bool[positions];
        reachable[positions / 2] = true;

        bool nativeOnly = true;
        double maxSpeedSeen = 0.0;
        int peakActive = 0;
        int firstEmptyFrame = -1;

        for (int f = 0; f < frames; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            boss.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Compact();
            peakActive = Math.Max(peakActive, bullets.EnemyAlive);

            for (int i = 0; i < positions; i++)
                next[i] = reachable[i] || (i > 0 && reachable[i - 1]) || (i + 1 < positions && reachable[i + 1]);

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                if (b.SpriteTint != null || b.ModulateAtlasWithColor || b.HasCustomSprite)
                    nativeOnly = false;
                if (b.Harmless)
                    continue;

                double spd = Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy);
                maxSpeedSeen = Math.Max(maxSpeedSeen, spd);

                bool isBeam = b.Kind is BulletKind.Beam or BulletKind.Laser;
                if (!isBeam && Math.Abs(b.Y - PlayerY) > b.CollisionRadius + PlayerState.DefaultHitboxRadius)
                    continue;

                for (int i = 0; i < positions; i++)
                {
                    if (BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, PlayerY, PlayerState.DefaultHitboxRadius))
                        next[i] = false;
                }
            }

            if (firstEmptyFrame < 0 && !next.Any(open => open))
                firstEmptyFrame = f;
            (reachable, next) = (next, reachable);
        }

        Assert.True(nativeOnly, $"Card ({midBoss},{cardIndex}) used SpriteTint/ModulateAtlasWithColor/HasCustomSprite.");
        Assert.InRange(peakActive, 18, maxPeakBullets);
        Assert.True(maxSpeedSeen <= maxAllowedSpeed, $"Card ({midBoss},{cardIndex}) maxSpeed={maxSpeedSeen:F2}");
        Assert.True(reachable.Any(open => open), $"Card ({midBoss},{cardIndex}) left no reachable path at Y={PlayerY} (firstEmpty={firstEmptyFrame})");
    }

    [Theory]
    [InlineData(true, 0, 140)]
    [InlineData(true, 0, 320)]
    [InlineData(false, 0, 196)]
    [InlineData(false, 1, 220)]
    [InlineData(false, 2, 190)]
    public void ReworkedStage4SpellsDoNotLeakBulletsAfterBombCancel(bool midBoss, int cardIndex, int cancelFrame)
    {
        BossEntity boss = StartPracticeCard(midBoss, cardIndex);
        var bullets = new BulletManager();

        for (int f = 0; f < cancelFrame; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            boss.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Compact();
        }

        Assert.True(bullets.EnemyAlive > 0);
        bullets.CancelAllEnemyBullets(PlayerX, PlayerY);

        for (int f = 0; f < 90; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            bullets.Compact();
        }

        Assert.Equal(0, bullets.EnemyAlive);
    }

    [Fact]
    public void NecroticSquadMovesMembersUsesTetherAndUsesRoundBulletsOutsideWeaponClasses()
    {
        BossEntity scarf = StartPracticeCard(midBoss: true, cardIndex: 0);
        var bullets = new BulletManager();

        var seenKinds = new HashSet<BulletKind>();
        bool sawTether = false;
        bool sawNodeTether = false;
        bool sawVanguard = false;
        bool sawArcaneCrossfire = false;
        bool sawChevronBounce = false;
        double minWarriorX = double.MaxValue, maxWarriorX = double.MinValue;
        double minArcherX = double.MaxValue, maxArcherX = double.MinValue;
        double minMageX = double.MaxValue, maxMageX = double.MinValue;

        for (int f = 0; f < 720; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            scarf.Update(Dt, bullets, PlayerX, PlayerY);
            var squad = scarf.Stage4Pattern?.Squad;
            if (squad != null)
            {
                Assert.Equal(2, squad.Members.Count(m => m.Active));
                if (squad.Members[0].Active && squad.Members[3].Active)
                    sawVanguard = true;
                if (squad.Members[1].Active && squad.Members[2].Active)
                    sawArcaneCrossfire = true;
                if (squad.Tether is { } tether)
                {
                    sawTether = true;
                    if (tether.ShowNodes)
                        sawNodeTether = true;
                }
                minWarriorX = Math.Min(minWarriorX, squad.Members[0].X);
                maxWarriorX = Math.Max(maxWarriorX, squad.Members[0].X);
                minArcherX = Math.Min(minArcherX, squad.Members[1].X);
                maxArcherX = Math.Max(maxArcherX, squad.Members[1].X);
                minMageX = Math.Min(minMageX, squad.Members[2].X);
                maxMageX = Math.Max(maxMageX, squad.Members[2].X);
            }
            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (b.Alive && !b.Harmless)
                {
                    seenKinds.Add(b.Kind);
                    if (b.Kind == BulletKind.Circle && b.BounceLeft > 0)
                        sawChevronBounce = true;
                }
            }
        }

        Assert.True(sawVanguard, "Warrior + Priest formation should activate within 720 frames.");
        Assert.True(sawArcaneCrossfire, "Archer + Mage formation should activate within 720 frames.");
        Assert.True(sawTether, "Priest should project HealTether onto active allies.");
        Assert.True(sawNodeTether, "Priest Warrior tether should project condensation nodes.");
        Assert.True(maxWarriorX - minWarriorX > 200.0, $"Warrior should lunge across arena ({minWarriorX:F1}..{maxWarriorX:F1}).");
        Assert.True(maxArcherX - minArcherX > 120.0, $"Archer should reposition across arena ({minArcherX:F1}..{maxArcherX:F1}).");
        Assert.True(maxMageX - minMageX > 120.0, $"Mage should reposition across arena ({minMageX:F1}..{maxMageX:F1}).");
        Assert.True(sawChevronBounce, "Scarf Command Chevron should launch wall-bouncing Circles.");
        Assert.Contains(BulletKind.Knife, seenKinds);
        Assert.Contains(BulletKind.Arrow, seenKinds);
        Assert.Contains(BulletKind.Circle, seenKinds);
        Assert.DoesNotContain(BulletKind.Scale, seenKinds);
        Assert.DoesNotContain(BulletKind.Rice, seenKinds);
        Assert.DoesNotContain(BulletKind.Big, seenKinds);
    }

    [Fact]
    public void TerracottaArmyUsesColosseumWallsGolemsAndBouncingRoundOrbs()
    {
        BossEntity sadan = StartPracticeCard(midBoss: false, cardIndex: 0);
        var bullets = new BulletManager();

        var seenKinds = new HashSet<BulletKind>();
        bool sawBouncingRose = false;
        bool sawGolemWake = false;
        double maxSoldierY = 0.0;

        for (int f = 0; f < 480; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            sadan.Update(Dt, bullets, PlayerX, PlayerY);
            var army = sadan.Stage4Pattern?.Army;
            if (army != null)
            {
                foreach (var s in army)
                    maxSoldierY = Math.Max(maxSoldierY, s.Y);
            }
            var golems = sadan.Stage4Pattern?.Golems;
            if (golems != null && golems.Any(g => g.Phase != Stage4Spells.GolemPhase.Sleeping))
                sawGolemWake = true;
            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (b.Alive && !b.Harmless)
                {
                    seenKinds.Add(b.Kind);
                    if (b.Kind == BulletKind.Circle && b.BounceLeft > 0)
                        sawBouncingRose = true;
                }
            }
        }

        Assert.True(maxSoldierY <= 420.0, $"Colosseum soldiers should stay safely above bottom lane (maxY={maxSoldierY:F1}).");
        Assert.True(sawGolemWake, "Colosseum Sleeping Golems should wake and slam during cycle.");
        Assert.True(sawBouncingRose, "Wall Terracottas should throw bouncing round Flower of Truth orbs.");
        Assert.Contains(BulletKind.Circle, seenKinds);
        Assert.DoesNotContain(BulletKind.Scale, seenKinds);
        Assert.DoesNotContain(BulletKind.Rice, seenKinds);
        Assert.DoesNotContain(BulletKind.Knife, seenKinds);
        Assert.DoesNotContain(BulletKind.Arrow, seenKinds);
    }

    [Fact]
    public void PrecursorsReturnUsesPitAndFourRelicModifiersThatDisableOnGiantKill()
    {
        BossEntity sadan = StartPracticeCard(midBoss: false, cardIndex: 1);
        var bullets = new BulletManager();

        var seenKinds = new HashSet<BulletKind>();
        var basePitColors = new HashSet<(byte R, byte G, byte B)>();
        bool sawFourTargets = false;
        bool sawPlainPitOrb = false;
        bool sawRingedRelicOrb = false;
        int lassoedBefore = 0;
        int scannedBefore = 0;
        double maxY = 0.0;

        for (int f = 0; f < 420; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            sadan.Update(Dt, bullets, PlayerX, PlayerY);
            var state = sadan.Stage4Pattern?.Giants;
            if (state?.Phase == Stage4Spells.GiantPhase.Attack)
            {
                if (Stage4Spells.ActiveGiantTargets(sadan).Count() == 4)
                    sawFourTargets = true;
                foreach (var g in state.Roster)
                    maxY = Math.Max(maxY, g.Y);
                lassoedBefore = Math.Max(lassoedBefore, state.LassoedCount);
                scannedBefore = Math.Max(scannedBefore, state.ScannedCount);
            }
            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (b.Alive && !b.Harmless)
                {
                    seenKinds.Add(b.Kind);
                    if (b.Kind == BulletKind.Circle && b.SlotOverride == null)
                    {
                        sawPlainPitOrb = true;
                        basePitColors.Add((b.Color.R, b.Color.G, b.Color.B));
                    }
                    if (b.SlotOverride == "g02_00" || b.Kind == BulletKind.Big)
                        sawRingedRelicOrb = true;
                }
            }
        }

        Assert.True(sawFourTargets, "All 4 Precursor Giants should be targetable simultaneously.");
        Assert.True(maxY <= 240.0, $"Precursor Giants should hold the upper Colosseum arch (maxY={maxY:F1}).");
        Assert.True(lassoedBefore > 0, "Bigfoot's Lasso should curve shared pit orbs.");
        Assert.True(scannedBefore > 0, "L.A.S.R.'s Eye should scan and redirect shared pit orbs.");
        Assert.True(sawPlainPitOrb, "Base Sadan's Pit orbs should render as clean default Circles.");
        Assert.Single(basePitColors);
        Assert.True(sawRingedRelicOrb, "Relic-modified or relic-spawned orbs should stand out via ringed g02_00 or Big.");
        Assert.Contains(BulletKind.Circle, seenKinds);
        Assert.Contains(BulletKind.Big, seenKinds);
        Assert.DoesNotContain(BulletKind.Scale, seenKinds);
        Assert.DoesNotContain(BulletKind.Knife, seenKinds);
        Assert.DoesNotContain(BulletKind.Rice, seenKinds);
        Assert.DoesNotContain(BulletKind.Arrow, seenKinds);
        Assert.DoesNotContain(BulletKind.Beam, seenKinds);

        // Defeat Bigfoot (roster[0]) & L.A.S.R. (roster[2]) -> relic modifiers stop immediately
        var giantsState = sadan.Stage4Pattern!.Giants!;
        var roster = giantsState.Roster;
        roster[0].TakeDamage(1500);
        roster[2].TakeDamage(1500);
        Assert.Empty(giantsState.EyeLocks);
        int lassoMark = giantsState.LassoedCount;
        int scanMark = giantsState.ScannedCount;

        for (int f = 0; f < 160; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            sadan.Update(Dt, bullets, PlayerX, PlayerY);
            Assert.False(giantsState.LassoActive);
            Assert.False(giantsState.EyeActive);
            Assert.Empty(giantsState.EyeLocks);
        }
        Assert.Equal(lassoMark, giantsState.LassoedCount);
        Assert.Equal(scanMark, giantsState.ScannedCount);

        roster[1].TakeDamage(1500);
        roster[3].TakeDamage(1500);
        Assert.False(sadan.Alive);
        Assert.Equal(12000.0, sadan.Hp);
    }

    [Fact]
    public void TheGiantOneSweepsCrescentAndDropsShatteringBulletSwordWithTwoColors()
    {
        BossEntity sadan = StartPracticeCard(midBoss: false, cardIndex: 2);
        var bullets = new BulletManager();

        var seenKinds = new HashSet<BulletKind>();
        var distinctColors = new HashSet<(byte R, byte G, byte B)>();
        var cyanColors = new HashSet<(byte R, byte G, byte B)>();
        var goldColors = new HashSet<(byte R, byte G, byte B)>();
        var plungingSwordSpeeds = new HashSet<double>();
        double maxBossY = 0.0;
        double maxSwordTipY = 0.0;
        double maxSwordPlungeSpeed = 0.0;
        int firstBulletTimer = int.MaxValue;
        int peakActive = 0;
        bool allSpawnsSafe = true;
        bool allUntinted = true;

        int[] shardsSpawnedPerCycle = new int[4];
        bool sawFrozenCrescent = false;
        bool sawPosTurnWing = false;
        bool sawNegTurnWing = false;
        bool sawStraightInnerNeedle = false;
        bool sawSlamWarn = false;
        bool sawImpaleHold = false;
        bool sawBrakedWake = false;
        bool sawSlowStartShard = false;
        bool sawLeftShard = false;
        bool sawRightShard = false;
        bool sawUpperLeftCover = false;
        bool sawUpperRightCover = false;

        double[] testHeights = [590.0, 520.0, 460.0];
        const int positions = 257;
        bool[][] reach = testHeights.Select(_ =>
        {
            var r = new bool[positions];
            r[positions / 2] = true;
            return r;
        }).ToArray();
        bool[] nextBuf = new bool[positions];

        for (int f = 0; f < 980; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            sadan.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Compact();
            maxBossY = Math.Max(maxBossY, sadan.Y);
            peakActive = Math.Max(peakActive, bullets.EnemyAlive);

            var state = sadan.Stage4Pattern?.Giants;
            if (state == null || sadan.CurrentSpell is not { Timer: > 0 } card)
                continue;

            Assert.Empty(state.Roster);
            Assert.False(Stage4Spells.UsesGiantTargets(sadan));

            int elapsed = card.Timer - 1;
            int cycle = elapsed / 232;
            int local = elapsed % 232;
            if (local is >= 50 and < 90)
            {
                Assert.Equal((local - 49) / 40.0, state.SlamWarnProgress, 6);
                Assert.Equal(88.0, Math.Abs(sadan.TargetX - state.SlamX), 6);
                sawSlamWarn = true;
            }

            for (int h = 0; h < testHeights.Length; h++)
            {
                double hy = testHeights[h];
                bool[] r = reach[h];
                for (int i = 0; i < positions; i++)
                    nextBuf[i] = r[i] || (i > 0 && r[i - 1]) || (i + 1 < positions && r[i + 1]);
                foreach (BulletEntity b in bullets.EnemyBullets)
                {
                    if (!b.Alive || b.CancelTimer > 0 || b.Harmless)
                        continue;
                    if (Math.Abs(b.Y - hy) > b.CollisionRadius + PlayerState.DefaultHitboxRadius)
                        continue;
                    for (int i = 0; i < positions; i++)
                    {
                        if (BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, hy, PlayerState.DefaultHitboxRadius))
                            nextBuf[i] = false;
                    }
                }
                Array.Copy(nextBuf, r, positions);
            }

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.Harmless)
                    continue;

                firstBulletTimer = Math.Min(firstBulletTimer, card.Timer);
                if (b.SpriteTint != null || b.ModulateAtlasWithColor || b.HasCustomSprite)
                    allUntinted = false;

                seenKinds.Add(b.Kind);
                var rgb = (b.Color.R, b.Color.G, b.Color.B);
                distinctColors.Add(rgb);

                if (b.Y is >= 50.0 and <= 220.0)
                {
                    if (b.X < 150.0)
                        sawUpperLeftCover = true;
                    else if (b.X > 576.0 - 150.0)
                        sawUpperRightCover = true;
                }

                if (b.Kind == BulletKind.Knife && b.Age == 0)
                {
                    double dx = b.X - PlayerX;
                    double dy = b.Y - PlayerY;
                    if (dx * dx + dy * dy < 180.0 * 180.0)
                        allSpawnsSafe = false;
                }

                double speed = Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy);
                switch (b.Kind)
                {
                    case BulletKind.Knife:
                        cyanColors.Add(rgb);
                        if (local == 53 && speed < 0.01)
                            sawFrozenCrescent = true;
                        if (local == 114 && Math.Abs(b.Vx) < 0.01 && b.Vy > 0.5)
                        {
                            plungingSwordSpeeds.Add(Math.Round(b.Vy, 2));
                            maxSwordPlungeSpeed = Math.Max(maxSwordPlungeSpeed, b.Vy);
                        }
                        if (local is >= 114 and <= 165 && Math.Abs(b.Vx) < 0.01)
                            maxSwordTipY = Math.Max(maxSwordTipY, b.Y);
                        if (local == 148 && Math.Abs(b.Vx) < 0.01 && speed < 0.01 && b.Y >= 600.0)
                            sawImpaleHold = true;
                        if (b.TurnFrames > 0 && b.TurnRate > 0.0)
                            sawPosTurnWing = true;
                        if (b.TurnFrames > 0 && b.TurnRate < 0.0)
                            sawNegTurnWing = true;
                        if (b.TurnFrames == 0 && b.Accel > 0.05 && speed > 2.5)
                            sawStraightInnerNeedle = true;
                        break;
                    case BulletKind.Rice:
                        cyanColors.Add(rgb);
                        if (b.Brake > 0.0 && b.BrakeFloor > 0.0)
                            sawBrakedWake = true;
                        break;
                    case BulletKind.Scale:
                        goldColors.Add(rgb);
                        if (b.Age == 0 && cycle < shardsSpawnedPerCycle.Length)
                            shardsSpawnedPerCycle[cycle]++;
                        if (b.Age == 0 && speed < 1.8 && b.Accel > 0.04)
                            sawSlowStartShard = true;
                        if (b.Ay > 0.0 && b.Vx < -1.5)
                            sawLeftShard = true;
                        if (b.Ay > 0.0 && b.Vx > 1.5)
                            sawRightShard = true;
                        break;
                }
            }
        }

        Assert.True(maxBossY <= 170.0, $"The Giant One should stay in the upper Colosseum (maxY={maxBossY:F1}).");
        Assert.InRange(firstBulletTimer, 1, 10);
        Assert.True(peakActive >= 180, $"High-power Giant One should reach massive peak (got {peakActive}).");
        Assert.True(shardsSpawnedPerCycle[0] < shardsSpawnedPerCycle[1]
                    && shardsSpawnedPerCycle[1] < shardsSpawnedPerCycle[2]
                    && shardsSpawnedPerCycle[2] < shardsSpawnedPerCycle[3],
            $"The Giant One should exhibit a clear 4-tier difficulty gradient across cycles (shards={string.Join(",", shardsSpawnedPerCycle)}).");
        Assert.True(maxSwordTipY >= 600.0, $"Giant sword should plunge all the way to the bottom floor (maxTipY={maxSwordTipY:F1}).");
        Assert.True(maxSwordPlungeSpeed >= 8.0, $"Giant sword should slam with thunderbolt speed (got {maxSwordPlungeSpeed:F2}).");
        Assert.True(allSpawnsSafe, "All Knife bullets should spawn >=180px clear of the player.");
        Assert.True(allUntinted, "All bullets must use native atlas colors without tinting.");
        Assert.True(sawUpperLeftCover && sawUpperRightCover, "Upper-left and upper-right flanks should be pressured against upper-screen cheese.");
        for (int h = 0; h < testHeights.Length; h++)
            Assert.True(reach[h].Any(open => open), $"Should maintain reachable dodge lanes at Y={testHeights[h]}.");

        Assert.Equal(3, seenKinds.Count);
        Assert.Contains(BulletKind.Knife, seenKinds);
        Assert.Contains(BulletKind.Rice, seenKinds);
        Assert.Contains(BulletKind.Scale, seenKinds);
        Assert.DoesNotContain(BulletKind.Beam, seenKinds);
        Assert.DoesNotContain(BulletKind.Big, seenKinds);
        Assert.Equal(2, distinctColors.Count);
        Assert.Single(cyanColors);
        Assert.Single(goldColors);

        Assert.True(sawFrozenCrescent, "Crescent knives should freeze along the sweeping arc before slicing.");
        Assert.True(sawPosTurnWing && sawNegTurnWing, "Outer and mid crescent blades should curve counter to each other.");
        Assert.True(sawStraightInnerNeedle, "Inner crescent needles should pierce straight forward.");
        Assert.True(sawSlamWarn, "Falling sword should show vertical warning lines before plunge.");
        Assert.True(sawImpaleHold, "Giant sword should slam and impale cleanly into the bottom floor.");
        Assert.True(plungingSwordSpeeds.Count >= 4, $"Falling sword should have non-uniform velocity gradient (got {plungingSwordSpeeds.Count}).");
        Assert.True(sawBrakedWake, "Falling sword should shed decelerating Rice slipstream wake.");
        Assert.True(sawSlowStartShard, "Shatter shards should start slowly and accelerate smoothly so players have fair reaction time.");
        Assert.True(sawLeftShard && sawRightShard, "Shattering sword should blast golden Scale shards to both left and right.");

        // Bomb safety during frozen crescent & mid-plunge sword
        BossEntity bombTest = StartPracticeCard(midBoss: false, cardIndex: 2);
        var bombBullets = new BulletManager();
        for (int f = 0; f < 160; f++)
        {
            bombBullets.Update(Dt, PlayerX, PlayerY);
            bombTest.Update(Dt, bombBullets, PlayerX, PlayerY);
            // Sword now appears at timer 51. Cancel the crescent in isolation.
            if (bombTest.CurrentSpell is { Timer: 44 })
                break;
        }
        bombBullets.CancelAllEnemyBullets();
        for (int f = 0; f < 6; f++)
        {
            bombBullets.Update(Dt, PlayerX, PlayerY);
            bombTest.Update(Dt, bombBullets, PlayerX, PlayerY);
        }
        Assert.DoesNotContain(bombBullets.EnemyBullets, b => b.Alive && b.CancelTimer == 0 && b.Kind == BulletKind.Knife);

        for (int f = 0; f < 220; f++)
        {
            bombBullets.Update(Dt, PlayerX, PlayerY);
            bombTest.Update(Dt, bombBullets, PlayerX, PlayerY);
            if (bombTest.CurrentSpell is { Timer: 114 })
                break;
        }
        Assert.Contains(bombBullets.EnemyBullets, b => b.Alive && b.CancelTimer == 0 && b.Kind == BulletKind.Knife);
        bombBullets.CancelAllEnemyBullets();
        for (int f = 0; f < 85; f++)
        {
            bombBullets.Update(Dt, PlayerX, PlayerY);
            bombTest.Update(Dt, bombBullets, PlayerX, PlayerY);
        }
        Assert.DoesNotContain(bombBullets.EnemyBullets, b => b.Alive && b.Kind is BulletKind.Scale or BulletKind.Rice);
    }

    [Fact]
    public void CancelDuringSwordLockRemovesWarningAndPreventsWakeAndShards()
    {
        var boss = StartPracticeCard(midBoss: false, cardIndex: 2);
        var bullets = new BulletManager();
        void Step()
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            boss.Update(Dt, bullets, PlayerX, PlayerY);
            bullets.Compact();
        }
        for (int i = 0; i < 200 && boss.CurrentSpell?.Timer != 54; i++) Step();
        var giant = boss.Stage4Pattern!.Giants!;
        Assert.NotEmpty(giant.SwordBlades);
        Assert.True(giant.SlamWarnProgress > 0);
        bullets.CancelAllEnemyBullets();
        for (int i = 0; i < 150; i++)
        {
            Step();
            Assert.Equal(0, giant.SlamWarnProgress);
            Assert.DoesNotContain(bullets.EnemyBullets, b => b.Alive && b.CancelTimer == 0);
        }
    }

    [Fact]
    public void BridgeBetweenWorldsRevertedToOriginalCorridorAndCircleSpirals()
    {
        BossEntity bridge = StartPracticeCard(midBoss: false, cardIndex: 3);
        var bullets = new BulletManager();

        for (int f = 0; f < 120 && bridge.Stage4Pattern == null; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            bridge.Update(Dt, bullets, PlayerX, PlayerY);
        }
        Assert.Equal(2520, bullets.EnemyBullets.Count);

        for (int f = 0; f < 180; f++)
        {
            bullets.Update(Dt, PlayerX, PlayerY);
            bridge.Update(Dt, bullets, PlayerX, PlayerY);
        }
        Assert.Contains(bullets.EnemyBullets,
            b => b.Alive && b.Kind == BulletKind.Circle && b.SlotOverride == null && b.TurnFrames == 0 && Math.Abs(b.TurnRate) > 0.003);
        Assert.DoesNotContain(bullets.EnemyBullets, b => b.Alive && b.Kind == BulletKind.Scale);
    }
}
