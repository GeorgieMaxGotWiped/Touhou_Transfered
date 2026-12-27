using System;
using System.Collections.Generic;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Game;

public static partial class SelfTest
{
    private static void TestBreach()
    {
        const double dt = 1.0 / 60;
        var boss = StageCatalogEx.Extra().BossRush[^1].CreateBoss();
        var manager = new BulletManager();
        boss.Entering = false;
        boss.CurrentSpellIndex = boss.SpellCards.Count - 1;
        boss.StartSpell();
        boss.AutoBreakSpell();
        SpellCard? card = boss.CurrentSpell;
        bool followsHiveMind = card != null && boss.IsLastSpellActive() && boss.IsTimeSpellActive() && boss.Hp == 0;
        Check("智符结束后 Barry 正常连战进入裂符 Last Spell", followsHiveMind);
        if (!followsHiveMind || card == null)
            return;

        var other = StageCatalogEx.Extra().BossRush[^1].CreateBoss();
        var otherBullets = new BulletManager();
        other.Entering = false;
        other.StartSpell(other.LastSpell);

        int[] echoFrames = Enumerable.Range(0, ExtraSpells.BreachMemoryCount)
            .Select(ExtraSpells.BreachMemoryStartFrame).ToArray();
        var echoStarted = new bool[echoFrames.Length];
        var echoSignature = new bool[echoFrames.Length];

        int fans = 0, crosses = 0, pairedCrosses = 0;
        bool anchors = true, samePattern = true, plainSprites = true, overlap = false, quiet = true, centerCut = false;
        double leftTilt = 0, rightTilt = 0, finalWidth = 0;
        const int lanes = (int)(PlayerState.PlayRight - PlayerState.PlayLeft) / 2 + 1;
        const double routeY = 590;
        bool[][] paths = [new bool[lanes], new bool[lanes], new bool[lanes]];
        bool[][] nextPaths = [new bool[lanes], new bool[lanes], new bool[lanes]];
        paths[1][lanes / 2] = true;
        bool[] blocked = new bool[lanes];
        (double Y, bool[] Hit)[] fixedRows = [(518, new bool[lanes]), (routeY, new bool[lanes]), (646, new bool[lanes])];
        var sectors = new int[48];
        int fullFrames = 0, occupiedSectors = 0, peak = 0, sampledFrames = 0;
        double maxShift = 0;
        int minOpen = int.MaxValue, piercePulses = 0;
        bool edgeClear = true, pierceOrder = true, centerPierced = false;
        var pierceHits = new bool[3];
        var rainbowSlots = new HashSet<(BulletKind Kind, string Slot)>();
        var bodyPulses = new Dictionary<BulletEntity, int>();
        var aimedBullets = new HashSet<BulletEntity>();
        var otherAimedBullets = new HashSet<BulletEntity>();
        BulletEntity[] heldBody = [];
        (double X, double Y)[] gatherStart = [], gatherMid = [], gatherPrevious = [];
        bool gathersFromSides = true, pullFacing = true, fluidHover = false;
        // Constrain the route at each lock so it dodges columns genuinely aimed at its prior positions.
        double[] lockXs = [288, 432, 288];
        bool[] struckOldPositions = new bool[lockXs.Length];
        bool held = true, locked = true, released = true;
        bool aligned = true, drifting = false, boundedCorridor = true, noWobble = true;
        var columnKinds = new HashSet<BulletKind>();
        var detached = new HashSet<BulletEntity>();
        var lateralSign = new Dictionary<BulletEntity, int>();
        int[] detachSteps = new int[lockXs.Length];
        int[] holdFrames = new int[lockXs.Length];
        var peakSpeeds = new double[lockXs.Length, (int)BulletKind.Scale + 1];
        double[] lockHeadings = new double[lockXs.Length];
        double[] lockOriginX = new double[lockXs.Length];
        double[] lockOriginY = new double[lockXs.Length];
        int columns = 0, sideBursts = 0, smallestColumn = int.MaxValue;
        int firstBlockedFrame = 0;
        double span = 0, length = 0, lockedHeading = 0, maxFallingAcross = 0;
        var finaleAnchors = new Dictionary<BulletEntity, (double X, double Y)>();
        bool finaleFrozenStill = true, finaleShook = false, finaleAllBursted = false;
        double finaleMaxShake = 0;
        int finalVolleyFrame = 1484 + ExtraSpells.BreachPhaseShift;
        int sampleStart = 975 + ExtraSpells.BreachPhaseShift;
        int sampleEnd = 1636 + ExtraSpells.BreachPhaseShift;

        for (int step = 0; step < ExtraSpells.BreachDuration + 240 && boss.Alive; step++)
        {
            int upcoming = card.Timer + 1;
            double px = ExtraSpells.StartsBreachColumn(upcoming)
                ? lockXs[(upcoming - ExtraSpells.BreachColumnStart) / ExtraSpells.BreachColumnInterval] : 110;
            manager.Update(dt, px, routeY);
            otherBullets.Update(dt, 480, 490);
            boss.Update(dt, manager, px, routeY);
            other.Update(dt, otherBullets, 480, 490);
            boss.TakeDamage(1e6);
            manager.Compact();
            otherBullets.Compact();

            static (double, double, double, double, BulletKind, string?) Track(BulletEntity b) =>
                (b.X, b.Y, b.Vx, b.Vy, b.Kind, b.SlotOverride);
            int frame = card.Timer;
            var spawned = manager.EnemyBullets.Where(b => b.Age == 0).ToArray();
            var breach = boss.ExtraPattern as ExtraSpells.BreachState;

            if (breach != null)
            {
                if (breach.RiftRewindFrame > 0) echoSignature[0] = true;
                if (breach.VineAlpha > .5f) echoSignature[1] = true;
                if (breach.LeechRipples.Count > 0) echoSignature[2] = true;
                if (breach.MirrorImpacts.Count > 0) echoSignature[3] = true;
                if (breach.VoltRails.Count > 0) echoSignature[4] = true;
                if (breach.CampaignAlpha > .5f &&
                    manager.EnemyBullets.Any(b => b.Kind == BulletKind.Circle && b.Vx > 1) &&
                    manager.EnemyBullets.Any(b => b.Kind == BulletKind.Circle && b.Vx < -1))
                    echoSignature[5] = true;
                if (breach.CrystalSnakes.Exists(s => s.Broken > 0)) echoSignature[6] = true;
                if (breach.BacteAlpha > .5f) echoSignature[7] = true;
                if (breach.ManiaWarn > .5f) echoSignature[8] = true;
                if (breach.HiveFlipCount >= 2) echoSignature[9] = true;
            }

            bool columnStart = ExtraSpells.StartsBreachColumn(frame);
            bool release = breach?.Columns.Exists(c => c.Age == c.HoldFrames) == true;
            bool scatterEcho = breach?.Columns.Exists(c => c.Age == c.HoldFrames + ExtraSpells.BreachColumn.ScatterInterval) == true;
            if (columnStart || release || scatterEcho)
            {
                aimedBullets.UnionWith(spawned);
                otherAimedBullets.UnionWith(otherBullets.EnemyBullets.Where(b => b.Age == 0));
                if (columnStart)
                {
                    heldBody = spawned;
                    gatherStart = heldBody.Select(b => (b.X, b.Y)).ToArray();
                    gatherMid = new (double X, double Y)[heldBody.Length];
                    gatherPrevious = ((double X, double Y)[])gatherStart.Clone();
                    gathersFromSides &= gatherStart.All(p => p.X < 0 || p.X > BossEntity.AreaWidth) &&
                        gatherStart.Count(p => p.X < 0) >= 90 && gatherStart.Count(p => p.X > BossEntity.AreaWidth) >= 90;
                    foreach (var b in heldBody)
                    {
                        bodyPulses.Add(b, columns);
                        columnKinds.Add(b.Kind);
                    }
                    columns++;
                    smallestColumn = Math.Min(smallestColumn, heldBody.Length);
                    held &= heldBody.Count(b => b.Kind == BulletKind.BigOrb) == 6;
                    var column = breach?.Columns.LastOrDefault();
                    if (column == null) locked = false;
                    else
                    {
                        var (x, y) = column.Point(0, 0);
                        lockedHeading = Math.Atan2(routeY - y, px - x);
                        lockHeadings[columns - 1] = lockedHeading;
                        lockOriginX[columns - 1] = x;
                        lockOriginY[columns - 1] = y;
                        holdFrames[columns - 1] = column.HoldFrames;
                        locked &= y <= 0 && Math.Abs(column.Direction - lockedHeading) < .001;
                    }
                }
            }
            samePattern &= manager.EnemyBullets.Where(b => !aimedBullets.Contains(b)).Select(Track).SequenceEqual(
                otherBullets.EnemyBullets.Where(b => !otherAimedBullets.Contains(b)).Select(Track));
            plainSprites &= manager.EnemyBullets.All(b => b.SpriteTint == null && !b.ModulateAtlasWithColor);

            if (breach?.Columns.LastOrDefault() is { Holding: true } charging)
            {
                held &= heldBody.All(b => b.Harmless && b.Vx == 0 && b.Vy == 0);
                int movedThisFrame = 0;
                for (int i = 0; i < heldBody.Length; i++)
                {
                    BulletEntity b = heldBody[i];
                    var previous = gatherPrevious[i];
                    double vx = b.X - previous.X, vy = b.Y - previous.Y;
                    if (Math.Abs(vx) + Math.Abs(vy) > .001)
                    {
                        movedThisFrame++;
                        pullFacing &= Math.Abs(Math.IEEERemainder(b.Angle - Math.Atan2(vy, vx), Math.Tau)) < .001;
                    }
                    gatherPrevious[i] = (b.X, b.Y);
                    if (charging.Age == 14) gatherMid[i] = (b.X, b.Y);
                }
                if (charging.Age == charging.HoldFrames - 1)
                {
                    // Even right before release, particles keep settling fluidly rather than freezing solid.
                    fluidHover |= movedThisFrame >= heldBody.Length * 3 / 4;
                    var (x, y) = charging.Point(0, 0);
                    double dx = Math.Cos(charging.Direction), dy = Math.Sin(charging.Direction);
                    double Across(BulletEntity b) => (b.X - x) * dy - (b.Y - y) * dx;
                    double Along(BulletEntity b) => (b.X - x) * dx + (b.Y - y) * dy;
                    span = heldBody.Max(Across) - heldBody.Min(Across);
                    length = heldBody.Max(Along) - heldBody.Min(Along);
                    int leftArcs = 0, rightArcs = 0;
                    for (int i = 0; i < heldBody.Length; i++)
                    {
                        var start = gatherStart[i];
                        var mid = gatherMid[i];
                        double sx = heldBody[i].X - start.X, sy = heldBody[i].Y - start.Y;
                        double dist = double.Hypot(sx, sy);
                        if (dist < 1) continue;
                        double bow = Math.Abs((mid.X - start.X) * sy - (mid.Y - start.Y) * sx) / dist;
                        if (mid.X <= 0 || mid.X >= BossEntity.AreaWidth || bow < 12) continue;
                        if (start.X < 0) leftArcs++;
                        else rightArcs++;
                    }
                    gathersFromSides &= leftArcs >= 30 && rightArcs >= 30;
                    var alternate = (other.ExtraPattern as ExtraSpells.BreachState)?.Columns.LastOrDefault();
                    locked &= Math.Abs(charging.Direction - lockedHeading) < .001 && alternate != null &&
                        Math.Abs(alternate.Direction - Math.Atan2(490 - y, 480 - x)) < .001;
                }
            }
            if (release)
            {
                int firstBeads = heldBody.Count(b => !b.Harmless);
                released &= firstBeads > 0 && firstBeads < heldBody.Length / 4;
            }
            if (release || scatterEcho)
            {
                double sideX = Math.Sin(lockedHeading), sideY = -Math.Cos(lockedHeading);
                int sideCount = release ? 8 : 4;
                if (spawned.Count(b => b.Kind == BulletKind.Scale && b.Vx * sideX + b.Vy * sideY > 0) == sideCount &&
                    spawned.Count(b => b.Kind == BulletKind.Scale && b.Vx * sideX + b.Vy * sideY < 0) == sideCount &&
                    spawned.All(b => double.Hypot(b.Vx, b.Vy) > 4))
                    sideBursts++;
                aligned &= spawned.All(FacesVelocity);
            }
            if (frame > 0 && frame < ExtraSpells.BreachCollapse)
            {
                Array.Clear(blocked);
                Array.Clear(sectors);
                bool sample = frame >= sampleStart && frame < sampleEnd;
                bool passageOpen = frame >= ExtraSpells.BreachPassageStart;
                double center = ExtraSpells.BreachPassageX(frame);
                maxShift = Math.Max(maxShift, Math.Abs(center - ExtraSpells.BreachPassageX(frame - 1)));
                int visible = 0;
                foreach (BulletEntity b in manager.EnemyBullets)
                {
                    if (b.Harmless || b.CancelTimer > 0) continue;
                    if (bodyPulses.TryGetValue(b, out int pulse))
                    {
                        struckOldPositions[pulse] |= BulletManager.HitsPlayer(b, lockXs[pulse], routeY, PlayerState.DefaultHitboxRadius);
                        if (detached.Add(b))
                        {
                            int stepBit = Math.Clamp(b.Age - holdFrames[pulse], 0, 30);
                            detachSteps[pulse] |= 1 << stepBit;
                            released &= double.Hypot(b.Vx, b.Vy) is > 1.2 and < 3.4;
                        }
                        double speed = double.Hypot(b.Vx, b.Vy);
                        peakSpeeds[pulse, (int)b.Kind] = Math.Max(peakSpeeds[pulse, (int)b.Kind], speed);
                        double difference = Math.IEEERemainder(b.Angle - lockHeadings[pulse], Math.Tau);
                        drifting |= Math.Abs(difference) > .08;
                        aligned &= FacesVelocity(b) && Math.Abs(difference) < .30;
                        // Verify monotonic lateral motion (zero back-and-forth wobble) & strict corridor bounds.
                        double dx = Math.Cos(lockHeadings[pulse]), dy = Math.Sin(lockHeadings[pulse]);
                        double crossVel = b.Vx * dy - b.Vy * dx;
                        if (Math.Abs(crossVel) > .04)
                        {
                            int sign = crossVel > 0 ? 1 : -1;
                            if (lateralSign.TryGetValue(b, out int prevSign))
                                noWobble &= prevSign == sign;
                            else
                                lateralSign[b] = sign;
                        }
                        double across = Math.Abs((b.X - lockOriginX[pulse]) * dy - (b.Y - lockOriginY[pulse]) * dx);
                        maxFallingAcross = Math.Max(maxFallingAcross, across);
                        boundedCorridor &= across <= ExtraSpells.BreachColumn.BoundHalfWidth + 16;
                    }
                    MarkBreachLane(b, routeY, blocked, passageOpen ? 4 : 0);
                    if (passageOpen)
                    {
                        if (b.Kind == BulletKind.Circle)
                        {
                            for (int lane = 0; lane < pierceHits.Length; lane++)
                                pierceHits[lane] |= BulletManager.HitsPlayer(b, center + (lane - 1) * 20, routeY,
                                    PlayerState.DefaultHitboxRadius);
                            centerPierced |= BulletManager.HitsPlayer(b, center, routeY, PlayerState.DefaultHitboxRadius);
                        }
                        else
                        {
                            double margin = b.CollisionRadius + PlayerState.DefaultHitboxRadius;
                            edgeClear &= Math.Abs(b.Y - routeY) > ExtraSpells.BreachPassageHalfHeight + margin ||
                                Math.Abs(b.X - center) > ExtraSpells.BreachPassageHalfWidth + margin;
                        }
                    }
                    if (!sample) continue;
                    foreach (var (y, hit) in fixedRows)
                        MarkBreachLane(b, y, hit);
                    if (b.X < 0 || b.X >= BossEntity.AreaWidth || b.Y < 0 || b.Y >= BossEntity.AreaHeight) continue;
                    int col = (int)(6 * b.X / BossEntity.AreaWidth);
                    int row = (int)(8 * b.Y / BossEntity.AreaHeight);
                    sectors[6 * row + col]++;
                    visible++;
                }
                if (sample)
                {
                    sampledFrames++;
                    int occupied = sectors.Count(count => count > 0);
                    if (occupied == sectors.Length) fullFrames++;
                    occupiedSectors += occupied;
                    peak = Math.Max(peak, visible);
                }

                // Model a player who holds each direction for at least a fifth of a second.
                const int inputHold = 12;
                bool turn = (frame - 1) % inputHold == 0;
                int available = 0;
                for (int lane = 0; lane < blocked.Length; lane++)
                {
                    double x = PlayerState.PlayLeft + 2 * lane;
                    bool insideOpening = Math.Abs(x - center) <= ExtraSpells.BreachPassageHalfWidth;
                    bool allowed = !blocked[lane] && (!passageOpen || insideOpening) && (!columnStart || Math.Abs(x - px) < .001);
                    if (allowed) available++;
                    for (int action = 0; action < paths.Length; action++)
                    {
                        int from = lane - (action - 1);
                        bool reachable = from >= 0 && from < blocked.Length &&
                            (turn ? paths[0][from] || paths[1][from] || paths[2][from] : paths[action][from]);
                        nextPaths[action][lane] = allowed && reachable;
                    }
                }
                (paths, nextPaths) = (nextPaths, paths);
                if (firstBlockedFrame == 0 && !paths.Any(row => row.Any(open => open))) firstBlockedFrame = frame;
                if (passageOpen) minOpen = Math.Min(minOpen, available);
            }
            if (frame >= ExtraSpells.BreachPassageStart)
            {
                foreach (var bullet in spawned)
                    if (bullet.SlotOverride is { } slot) rainbowSlots.Add((bullet.Kind, slot));
                var beads = spawned.Where(b => b.Kind == BulletKind.Circle).ToArray();
                if (beads.Length > 0)
                {
                    pierceOrder &= beads.Length == 4 && frame == ExtraSpells.BreachPierceStart + piercePulses * ExtraSpells.BreachPierceInterval &&
                        beads.All(b => b.Color.Equals(ExtraSpells.BreachRainbowColor(piercePulses)));
                    piercePulses++;
                }
            }
            for (int e = 0; e < echoFrames.Length; e++)
                if (frame >= echoFrames[e] && frame <= echoFrames[e] + 6 && spawned.Length > 0)
                    echoStarted[e] = true;
            if (frame >= ExtraSpells.BreachCollapse) quiet &= manager.EnemyAlive == 0;
            if (frame == ExtraSpells.BreachCollapse)
            {
                foreach (var b in manager.EnemyBullets)
                    if (b.Alive && b.CancelTimer == 0)
                        finaleAnchors[b] = (b.X, b.Y);
            }
            else if (frame > ExtraSpells.BreachCollapse && frame < ExtraSpells.BreachShakeStart)
            {
                foreach (var (b, pos) in finaleAnchors)
                    finaleFrozenStill &= b.Alive && b.Harmless && b.Vx == 0 && b.Vy == 0 &&
                        Math.Abs(b.X - pos.X) < 1e-6 && Math.Abs(b.Y - pos.Y) < 1e-6;
            }
            else if (frame >= ExtraSpells.BreachShakeStart && frame < ExtraSpells.BreachFlash)
            {
                foreach (var (b, pos) in finaleAnchors)
                {
                    double disp = double.Hypot(b.X - pos.X, b.Y - pos.Y);
                    finaleMaxShake = Math.Max(finaleMaxShake, disp);
                    if (disp > 2.5) finaleShook = true;
                }
            }
            else if (frame == ExtraSpells.BreachFlash)
            {
                finaleAllBursted = finaleAnchors.Count >= 300 &&
                    finaleAnchors.Keys.All(b => b.CancelTimer > 0);
            }
            if (frame <= ExtraSpells.BreachColumnStart || boss.ExtraPattern is not ExtraSpells.BreachState state) continue;
            centerCut |= manager.EnemyBullets.Any(b => b.Kind == BulletKind.Knife &&
                BulletManager.HitsPlayer(b, BossEntity.AreaWidth / 2, BossEntity.AreaHeight * .86, 1.5));
            var pose = state.Pose;
            leftTilt = Math.Min(leftTilt, pose.Tilt);
            rightTilt = Math.Max(rightTilt, pose.Tilt);
            if (frame == finalVolleyFrame) finalWidth = pose.Width;

            var fansNow = spawned.Where(b => b.Kind == BulletKind.Rice && !bodyPulses.ContainsKey(b)).ToArray();
            var crossesNow = spawned.Where(b => b.Kind == BulletKind.Knife).ToArray();
            if (crossesNow.Length > 0) crosses++;
            if (crossesNow.Any(b => b.Vx > 0) && crossesNow.Any(b => b.Vx < 0)) pairedCrosses++;
            if (fansNow.Length == 0) continue;
            fans++;
            foreach (int side in new[] { -1, 1 })
            {
                var (x, y) = pose.Emitter(side);
                anchors &= fansNow.Count(b => b.X == x && b.Y == y) is >= 5 and <= 21;
            }
            if (frame == finalVolleyFrame)
                overlap = new[] { 0, 45, 90 }.All(age => manager.EnemyBullets.Count(b => b.Kind == BulletKind.Rice && b.Age == age) >= 20);
        }

        Check("裂符十张前序符卡概念依次登场且各具标志机制，常规弹道固定，弹图使用原色",
            echoStarted.All(started => started) && echoSignature.All(sig => sig) && samePattern && plainSprites,
            $"起手={string.Join(',', echoStarted)}，特征={string.Join(',', echoSignature)}，固定={samePattern}，原色={plainSprites}");
        Check($"引力炫彩弹流从顶端展开三轮，宽 {span:F0}px，长 {length:F0}px，每轮 {smallestColumn} 发混种实弹",
            held && columns == ExtraSpells.BreachColumnCount && span is >= 165 and <= 215 &&
            length >= 340 && smallestColumn >= 240 && columnKinds.Count == 5);
        Check("引力炫彩弹从两侧屏外沿弧线汇入且不僵硬停死，途中无判定、朝向跟随轨迹",
            gathersFromSides && pullFacing && fluidHover && held,
            $"双侧弧线={gathersFromSides}，朝向={pullFacing}，持续浮移={fluidHover}");
        Check("引力弹流首轮蓄势多停 12 帧，后两轮保持原节拍",
            holdFrames.SequenceEqual(new[] { 38, 26, 26 }) && held && detachSteps.All(steps => (steps & 1) != 0));
        Check("引力弹流锁定生成时的自机位置，每轮两次轻羽侧溅",
            locked && struckOldPositions.All(hit => hit) && sideBursts == columns * 2,
            $"锁定={locked}，击中旧站位={string.Join(',', struckOldPositions)}，侧溅={sideBursts}");
        Check($"引力炫彩弹错拍撒落、差速分层、无横向晃动且始终受限于引力带（最大偏离 {maxFallingAcross:F1}px）",
            released && drifting && aligned && noWobble && boundedCorridor &&
            detachSteps.All(steps => System.Numerics.BitOperations.PopCount((uint)steps) >= 18) &&
            Enumerable.Range(0, lockXs.Length).All(pulse =>
            {
                double scale = pulse == 0 ? 1.12 : 1;
                return peakSpeeds[pulse, (int)BulletKind.Arrow] > 9.5 * scale &&
                    peakSpeeds[pulse, (int)BulletKind.Rice] > 8.4 * scale &&
                    peakSpeeds[pulse, (int)BulletKind.BigOrb] > 7.2 * scale &&
                    peakSpeeds[pulse, (int)BulletKind.Arrow] > peakSpeeds[pulse, (int)BulletKind.BigOrb] + 1.5;
            }),
            $"逐颗释放={released}，单向散开={drifting}，无晃动={noWobble}，朝向={aligned}，限宽={boundedCorridor}");
        Check("裂隙两端随倾角移动，发射 41 层双侧扇弹和 14 组交叉弹",
            anchors && centerCut && fans == 41 && crosses == 14 && pairedCrosses >= 10 && leftTilt < -.3 && rightTilt > .3,
            $"扇弹={fans}，交叉={crosses}，双向={pairedCrosses}");
        Check($"裂符收束先骤停 {finaleAnchors.Count} 发弹幕、剧烈抖动（峰幅 {finaleMaxShake:F1}px）后全部爆裂清场",
            overlap && quiet && finaleAnchors.Count >= 300 && finaleFrozenStill && finaleShook &&
            finaleMaxShake is >= 3.0 and <= 9.0 && finaleAllBursted && manager.EnemyBullets.Count == 0 &&
            Math.Abs(finalWidth - BossEntity.AreaWidth * .025) < .001 &&
            !boss.Alive && boss.ExtraPattern == null && card.Timer == ExtraSpells.BreachDuration,
            $"冻结={finaleAnchors.Count}，静止={finaleFrozenStill}，抖动={finaleShook}({finaleMaxShake:F1}px)，全爆={finaleAllBursted}，残弹={manager.EnemyBullets.Count}");
        double fieldCoverage = (double)occupiedSectors / (sampledFrames * sectors.Length);
        Check($"裂符后半段平均覆盖 {fieldCoverage:P1} 的分区，满场 {fullFrames}/{sampledFrames} 帧，屏内峰值 {peak} 发",
            fieldCoverage >= .96 && peak >= 450);
        int safeSpots = fixedRows.Sum(row => row.Hit.Count(hit => !hit));
        Check("裂符后半段五种弹形各有七个彩虹原色槽位，小玉逐轮换色",
            rainbowSlots.GroupBy(slot => slot.Kind).Count(kind => kind.Count() == 7) == 5 && pierceOrder && piercePulses == 8);
        Check("八次实弹穿过下场缺口，中央和两侧都需躲避", centerPierced && pierceHits.All(hit => hit) && safeSpots == 0,
            $"中央={centerPierced} 命中={string.Join(',', pierceHits)} 安地数={safeSpots}");
        Check($"可低速躲完十重记忆、三轮引力弹流与八轮穿隙弹，后半段缺口最少有 {minOpen} 个避弹位置",
            edgeClear && maxShift < PlayerState.DefaultSpeedFocused * .8 && minOpen >= 10 && paths.Any(row => row.Any(open => open)),
            $"边缘净空={edgeClear}，首次断路帧={firstBlockedFrame}");
    }

    private static bool FacesVelocity(BulletEntity bullet) =>
        Math.Abs(Math.IEEERemainder(bullet.Angle - Math.Atan2(bullet.Vy, bullet.Vx), Math.Tau)) < .001;

    private static void MarkBreachLane(BulletEntity bullet, double y, bool[] blocked, double padding = 0)
    {
        double playerRadius = PlayerState.DefaultHitboxRadius + padding;
        double radius = bullet.CollisionRadius + playerRadius;
        if (Math.Abs(bullet.Y - y) > radius) return;
        double span = Math.Sqrt(Math.Max(0, radius * radius - (bullet.Y - y) * (bullet.Y - y)));
        int first = Math.Max(0, (int)Math.Ceiling((bullet.X - span - PlayerState.PlayLeft) / 2));
        int last = Math.Min(blocked.Length - 1, (int)Math.Floor((bullet.X + span - PlayerState.PlayLeft) / 2));
        for (int lane = first; lane <= last; lane++)
            blocked[lane] |= BulletManager.HitsPlayer(bullet, PlayerState.PlayLeft + lane * 2, y, playerRadius);
    }
}
