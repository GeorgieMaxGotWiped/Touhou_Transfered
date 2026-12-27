using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using TouhouTransfered.Core.Audio;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Config;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Game;

/// <summary>
/// Godot 集成自检。--selftest-filter 支持模块名和方法名，多项用逗号分隔。
/// </summary>
public static partial class SelfTest
{
    private static int _pass;
    private static int _fail;

    public static int Run(GameRoot root, bool report, string? filter)
    {
        _pass = _fail = 0;
        int selected = 0;
        string[] keywords = filter?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        GD.Print($"=== Godot 自检（筛选 {filter ?? "全部"}）===");

        void RunCase(string module, Action run, [CallerArgumentExpression(nameof(run))] string name = "")
        {
            if (filter != null && !keywords.Any(k => module.Contains(k, StringComparison.OrdinalIgnoreCase)
                || name.Contains(k, StringComparison.OrdinalIgnoreCase)))
                return;

            selected++;
            GD.Print($"[RUN] {module} / {name}");
            try
            {
                run();
            }
            catch (Exception ex)
            {
                _fail++;
                GD.PrintErr($"[FAIL] {module} / {name}\n{ex}");
            }
        }

        void WithRoot(string module, Action<GameRoot> test) =>
            RunCase(module, () => test(root), test.Method.Name);
        void WithView(string name, Action<Battle.BattleView> test) =>
            RunCase("BattleDetails.Sprites", () => WithBattleView(root, test), name);
        void Stage5Sprites(Action<Battle.BattleView, StageTimeline> test) =>
            WithView(test.Method.Name, view =>
            {
                var plan = Battle.StagePlan.Stage5();
                view.SetupBackground(plan.Layers, catacombsStage: 5);
                test(view, plan.Timeline);
            });

        WithRoot("Config", TestConfig);
        WithRoot("Audio", TestAudioMusicLoop);
        RunCase("Display", TestFont);
        RunCase("Stage2", TestStage2MidBossSpell);
        RunCase("Stage2", TestStage2DragonNonSpells);
        RunCase("Stage2", TestStage2FireballSpell);
        RunCase("Stage2", TestStage2CrystalSpell);
        RunCase("Stage2", TestStage2DragonWings);
        RunCase("Stage3", TestStage3Bosses);
        RunCase("Stage4", TestStage4);
        RunCase("Stage5", TestStage5);
        RunCase("Stage5", TestStage5ThornSpiritZoo);
        RunCase("Stage5", TestStage5NecronNuclearFrenzy);
        RunCase("Stage5", TestStage5NecronFrenzy);
        RunCase("Stage6", TestStage6);
        RunCase("ExtraStage", TestExtraStage);
        RunCase("ExtraStage", TestVoltRoute);
        RunCase("ExtraStage", TestBacteCounterplay);
        RunCase("ExtraStage", TestBacteMissedKick);
        RunCase("ExtraStage", TestManiaEscapeGates);
        RunCase("ExtraStage", TestHiveMind);
        RunCase("ExtraStage", TestBreach);
        WithRoot("LastSpells", TestLastSpellRules);
        WithRoot("PracticeRecording", TestPracticeRecording);
        RunCase("BattleDetails.Sprites", TestLatestDialogueExpressions);
        WithRoot("BattleDetails.Sprites", TestBossBattleSprites);
        Stage5Sprites(TestStage5MidBossAnimations);
        Stage5Sprites(TestStage5LordsSprites);
        WithView(nameof(TestEnderDragonAnimation), view => TestEnderDragonAnimation(view, StageCatalog2.Stage2()));
        WithView(nameof(TestStoneProtectorAnimation), view => TestStoneProtectorAnimation(view, StageCatalog2.Stage2()));
        WithView(nameof(TestWizardmanAnimation), TestWizardmanAnimation);
        WithView(nameof(TestBarryAnimation), TestBarryAnimation);
        WithView(nameof(TestArachneAnimation), view => TestArachneAnimation(view, Battle.StagePlan.Stage1().Timeline));
        WithView(nameof(TestKaemanAnimation), view => TestKaemanAnimation(view, StageCatalog6.Stage6()));
        WithView(nameof(TestSadanAndBonzoAnimation), view => TestSadanAndBonzoAnimation(view,
            StageCatalog3.Stage3(), StageCatalog4.Stage4()));
        RunCase("BattleDetails", TestBullet2Atlas);
        RunCase("BattleDetails", TestEtamaDots);
        WithRoot("BattleDetails", TestMcCombatFx);
        WithRoot("BattleDetails", TestBattleDetails);
        WithRoot("Rendering", TestPlayerBulletRendering);
        WithRoot("Rendering", TestPlayerOptionsRendering);
        RunCase("EquipmentSkills", TestEquipmentSkills);
        WithRoot("CharacterAbilities", TestCharacterAbilities);
        if (report)
            RunCase("Display", PrintDisplayReport);

        if (selected == 0)
            Check("没有匹配的自检项", false, $"--selftest-filter '{filter}'");
        GD.Print($"=== 结果：{_pass} 通过 / {_fail} 失败 ===");
        GD.Print($"CHECK_RESULT selftest {(_fail == 0 ? "PASS" : "FAIL")}");
        return _fail == 0 ? 0 : 1;
    }

    private static void TestExtraStage()
    {
        const double dt = 1.0 / 60;
        var timeline = StageCatalogEx.Extra();
        var enemies = new EnemyManager();
        var director = new StageDirector(timeline);
        director.Start(enemies);
        Check("Ex 面无小怪波次，Wizardman 后接 Barry，最终通关",
            enemies.TimedWaves.Count == 0 &&
            director.Tick(enemies, false, false) == StageSignal.BossSpawn &&
            timeline.BossRush[director.EncounterIndex].Name == "Wizardman" &&
            director.Tick(enemies, false, false) == StageSignal.BossSpawn &&
            timeline.BossRush[director.EncounterIndex].Name == "Barry" &&
            director.Tick(enemies, false, false) == StageSignal.Cleared);

        var entries = PracticeCatalog.Entries.Where(entry => entry.StageNum == StageCatalogEx.Number).ToArray();
        int[] counts = [3, 11];
        int[] timedFrames = [1320, 1500, 1620, ExtraSpells.MirrorDuration, ExtraSpells.VoltDuration, 1800, 1800, 1800, 0, ExtraSpells.HiveMindState.Duration, ExtraSpells.BreachDuration];
        Check("Ex 面练习目录列出 Wizardman 三张与 Barry 十张通常符及 Last Spell",
            entries.Select(entry => entry.Cards.Count).SequenceEqual(counts) && entries[^1].Cards[^1].Last);
        foreach (PracticeEntry entry in entries)
        {
            for (int index = 0; index < entry.Cards.Count; index++)
            {
                PracticeInfo info = PracticeCatalog.MakeInfo(entry, index);
                var plan = Battle.StagePlan.ForPractice(info);
                BossEntity boss = plan.Timeline.CreateBoss!();
                SpellCard card = boss.CurrentSpell!;
                var bullets = new BulletManager();
                bool emitted = false, mechanic = false, shotDown = false, mirrorClockRuns = true, mirrorCrossed = false;
                int drops = 0, links = 0, mirrorCenterHits = 0;
                int mirrorStageMask = 0, mirrorMinWarning = int.MaxValue;
                double mirrorFastestVertical = 0, mirrorSlowestHorizontal = double.PositiveInfinity;
                var mirrorSlots = new HashSet<string>();
                var mirrorLowerPasses = new HashSet<(int Launch, bool Reflected)>();
                bool mirrorOpenCrossings = true;
                bool mirrorOriginalColors = true;
                int freezes = 0, heartbeats = 0;
                bool staggeredBreak = false, crystalWallsMatch = true;
                int reversals = 0, lastDirection = 0;
                double lastAngle = 0;
                bool stockBullets = true, sawSpikes = false, completeTrajectories = true;
                int[] lowerFieldCounts = new int[3];
                int exits = 0;
                int lastClaw = 0, warningStart = 0;
                bool pairedRings = false, warned = true, normalClaw = false, crimsonEcho = false;
                for (int frame = 0; frame < 3600 && boss.Alive; frame++)
                {
                    bullets.Update(dt, 288, 560);
                    int previousTimer = card.Timer;
                    boss.Update(dt, bullets, 288, 560);
                    emitted |= bullets.EnemyAlive > 0;
                    switch (boss.ExtraPattern)
                    {
                        case ExtraSpells.TemporalState temporal:
                            mechanic |= temporal.Rewind > 0;
                            if (temporal.Flash > 0)
                                boss.TakeDamage(1e6);
                            break;
                        case ExtraSpells.BrawlState brawl:
                            if (!shotDown && bullets.EnemyBullets.Find(bullet => bullet.ShootableHp > 0) is { } orb)
                            {
                                var shot = new BulletEntity(orb.X, orb.Y, 0, 0) { Damage = 100 };
                                bullets.AddPlayerBullet(shot);
                                new CollisionSystem().ResolveShootableOrbs(bullets, new PlayerState(288, 560));
                                shotDown = orb.ShootableHp <= 0 && orb.CancelTimer > 0;
                                bullets.PlayerBullets.Clear();
                            }
                            mechanic |= shotDown && brawl.Cycles > 0;
                            if (mechanic)
                                boss.TakeDamage(1e6);
                            break;
                        case ExtraSpells.QuadState board:
                            drops = Math.Max(drops, board.Drops);
                            links = Math.Max(links, board.Links);
                            mechanic |= board.Phase == ExtraSpells.QuadPhase.Finale && board.Lines.Count >= 2;
                            break;
                        case ExtraSpells.RiftState rift:
                            mechanic |= rift.Skip > 0 && bullets.EnemyPauseFrames > 0 && rift.Platforms.Count > 0;
                            break;
                        case ExtraSpells.LeechState leech:
                            mechanic |= leech.Waves > 0 && leech.Splashes.Count > 0;
                            break;
                        case ExtraSpells.MirrorState mirror:
                            foreach (var sweep in mirror.Sweeps)
                            {
                                if (sweep.Cross)
                                {
                                    double origin = sweep.Origin(mirror.Frame);
                                    double x = sweep.Gap(origin);
                                    double y = sweep.ReflectedDistance(origin, x);
                                    if (y is >= 350 and <= 643)
                                    {
                                        mirrorLowerPasses.Add((sweep.Launch, sweep.IsReflected(origin, x)));
                                        mirrorOpenCrossings &= MirrorOpeningIsClear(mirror, sweep, origin, x);
                                    }
                                }
                                if (sweep.Launch == mirror.Frame)
                                {
                                    mirrorMinWarning = Math.Min(mirrorMinWarning, sweep.WarningFrames);
                                    if (sweep.Cross)
                                        mirrorSlowestHorizontal = Math.Min(mirrorSlowestHorizontal, sweep.Speed);
                                    else
                                    {
                                        mirrorFastestVertical = Math.Max(mirrorFastestVertical, sweep.Speed);
                                        mirrorStageMask |= 1 << ExtraSpells.MirrorStageAt(sweep.Launch);
                                    }
                                }
                                foreach (var piece in sweep.Pieces)
                                {
                                    if (!piece.Alive || piece.Harmless)
                                        continue;
                                    mirrorSlots.Add(piece.ResolvedSlot);
                                    mirrorOriginalColors &= piece.SpriteTint == null && !piece.ModulateAtlasWithColor;
                                }
                            }
                            mechanic |= mirror.Cycle >= 2 && mirror.Sweeps.Exists(sweep =>
                                sweep.Pieces.Any(piece => piece.Alive && !piece.Harmless && piece.Color.Equals(ExtraSpells.MirrorCyan)) &&
                                sweep.Pieces.Any(piece => piece.Alive && !piece.Harmless && piece.Color.Equals(ExtraSpells.MirrorRose))) &&
                                bullets.EnemyBullets.Exists(bullet => bullet.Kind == BulletKind.Arrow && bullet.Color.Equals(ExtraSpells.MirrorRose));
                            mirrorCrossed |= mirror.CrossCycle == 3 && mirror.Sweeps.Exists(sweep => sweep.Cross &&
                                sweep.Pieces.Any(piece => piece.Alive && !piece.Harmless && piece.Color.Equals(ExtraSpells.MirrorBlue)));
                            mirrorClockRuns &= card.Timer == previousTimer + 1 && bullets.EnemyPauseFrames == 0;
                            if (bullets.EnemyBullets.Exists(bullet => bullet.Alive && !bullet.Harmless &&
                                bullet.CancelTimer == 0 && BulletManager.HitsPlayer(bullet, 288, 560, PlayerState.DefaultHitboxRadius)))
                                mirrorCenterHits++;
                            break;
                        case ExtraSpells.VoltState volt:
                            mechanic |= volt is { Turn: >= 2, Waves.Count: 2 } &&
                                volt.Waves[0].Side != volt.Waves[1].Side &&
                                volt.Waves.TrueForAll(wave => wave.Tracks.Length == 6 &&
                                    wave.Terminal(-1).Vx * wave.Side < 0 && wave.Terminal(1).Vy > 0) &&
                                bullets.EnemyBullets.Count(bullet => bullet.Age == 0 &&
                                    bullet.Kind == BulletKind.Arrow && bullet.Vy > 0) == 10;
                            break;
                        case ExtraSpells.CampaignState campaign:
                            mechanic |= campaign.Balance > .95 && bullets.EnemyBullets.Exists(bullet => bullet.Y > 600);
                            break;
                        case ExtraSpells.StillnessState cave:
                            if (cave.Flute) freezes++;
                            if (cave.Heartbeat) heartbeats++;
                            staggeredBreak |= cave.Snakes.Count == 2 && cave.Snakes[0].Broken >= 3 &&
                                cave.Snakes[1].Broken == 0 && bullets.EnemyPauseFrames == 0;
                            int visibleScales = cave.Snakes.Sum(s => s.Scales.Count(b => b.Alive && !b.Harmless));
                            crystalWallsMatch &= visibleScales == bullets.EnemyBullets.Count(b =>
                                b.DrawnBySpell && b.Alive && !b.Harmless);
                            mechanic = crystalWallsMatch && staggeredBreak && freezes == 5 && heartbeats == 2 &&
                                cave.Snakes.All(s => s.Broken == s.Scales.Length);
                            break;
                        case ExtraSpells.BacteState bacte:
                            // Measure the passive route from opening to the final release.
                            int sample = card.Timer switch { <= 324 => 0, <= 1080 => 1, <= 1598 => 2, _ => -1 };
                            if (sample >= 0)
                                lowerFieldCounts[sample] += bullets.EnemyBullets.Count(b => b.Alive && !b.Harmless &&
                                    b.CancelTimer == 0 && b.X is >= 0 and <= 576 && b.Y is >= 470 and <= 660);
                            int direction = Math.Sign(bacte.Angle - lastAngle);
                            if (direction != 0)
                            {
                                if (lastDirection != 0 && lastDirection != direction) reversals++;
                                lastDirection = direction;
                            }
                            lastAngle = bacte.Angle;
                            stockBullets &= bullets.EnemyBullets.All(b => !b.DrawnBySpell &&
                                !b.HasCustomSprite && b.SlotOverride == null);
                            sawSpikes |= bullets.EnemyBullets.Any(b => b.Alive && b.Kind == BulletKind.Arrow);
                            mechanic = reversals == 4 && sawSpikes && stockBullets;
                            break;
                        case ExtraSpells.ManiaState mania:
                            if (mania.WarningLeft == ExtraSpells.ManiaState.WarningFrames)
                                warningStart = card.Timer;
                            if (bullets.EnemyBullets.Any(b => b.Kind == BulletKind.Arrow && b.Age == 0))
                            {
                                warned &= card.Timer - warningStart == 36 &&
                                    bullets.EnemyBullets.Count(b => b.Kind == BulletKind.Arrow && b.Age == 0) == 54;
                                normalClaw |= mania.Phase == ExtraSpells.ManiaPhase.Mania;
                                crimsonEcho |= mania.Phase == ExtraSpells.ManiaPhase.Crimson && card.Timer - lastClaw == 48;
                                lastClaw = card.Timer;
                            }
                            pairedRings |= bullets.EnemyBullets.Any(b => b.IgnoreOffscreen && b.Y < 0) &&
                                bullets.EnemyBullets.Any(b => !b.IgnoreOffscreen && b.Vy > 0 && b.Kind == BulletKind.Circle);
                            if (card.Timer is 430 or 770) boss.TakeDamage(1e6);
                            mechanic = pairedRings && warned && normalClaw && crimsonEcho;
                            if (mechanic) boss.TakeDamage(1e6);
                            break;
                        case ExtraSpells.HiveMindState hive:
                            mechanic |= hive.Round == 4 && hive.ToggleCount >= 18;
                            break;
                        case ExtraSpells.BreachState breach:
                            mechanic |= boss.IsLastSpellActive() && breach.Frame == ExtraSpells.BreachFlash &&
                                breach.Pose.Width == 0 && bullets.EnemyAlive == 0;
                            break;
                        default:
                            if (entry.BossName == "Barry" && index == 1)
                                mechanic |= bullets.EnemyBullets.Exists(bullet => bullet.Kind == BulletKind.Scale);
                            break;
                    }
                    if (card.BgStyle == "bacte")
                        foreach (var b in bullets.EnemyBullets)
                        {
                            if (b.Alive && b.CancelTimer == 0) continue;
                            exits++;
                            double r = b.VisualRadius;
                            completeTrajectories &= b.X + r < 0 || b.X - r > BossEntity.AreaWidth ||
                                b.Y + r < 0 || b.Y - r > BossEntity.AreaHeight;
                        }
                    bullets.Compact();
                }
                if (card.BgStyle == "bacte")
                {
                    Check("瘴符所有弹体飞出画面后回收，结符无需清除场内弹", completeTrajectories &&
                        exits >= 800 && bullets.EnemyBullets.Count == 0, $"离场弹数={exits}");
                    double opening = lowerFieldCounts[0] / 324.0, middle = lowerFieldCounts[1] / 756.0;
                    double peak = lowerFieldCounts[2] / 518.0;
                    Check($"瘴符：开场、中段、高潮的下场平均威胁弹数为 {opening:F1}、{middle:F1}、{peak:F1}",
                        opening > 0 && opening < middle && middle < peak);
                }
                bool timed = entry.BossName == "Barry" && timedFrames[index] > 0;
                bool completed = !boss.Alive && boss.ExtraPattern == null && boss.SpellTimerHold == 0;
                Check($"Ex 练习 {entry.Cards[index].Name} 可开局、运行机制并结符",
                    boss.PracticeMode && card.Name == entry.Cards[index].Name && emitted && mechanic && completed &&
                    (!timed || card is { TimeSpell: true } && card.Timer == timedFrames[index] &&
                        (card.Pattern != ExtraSpells.Mirrorverse || mirrorClockRuns && mirrorCrossed && mirrorCenterHits > 0)) &&
                    (entry.BossName != "Wizardman" || index != 2 || drops == 80 && links >= 12),
                    $"timer={card.Timer}, alive={boss.Alive}, emitted={emitted}, mechanic={mechanic}, drops={drops}, links={links}");
                if (card.Pattern == ExtraSpells.Mirrorverse)
                {
                    var atlas = new Assets.BulletAtlas();
                    Check("镜符经过三段并使用 etama HD 第一行的四种激光原色",
                        mirrorStageMask == 0b111 && mirrorOriginalColors &&
                        mirrorSlots.SetEquals([ExtraSpells.MirrorCyanSlot, ExtraSpells.MirrorRoseSlot,
                            ExtraSpells.MirrorGoldSlot, ExtraSpells.MirrorBlueSlot]) &&
                        mirrorSlots.All(slot => atlas.Get(slot)?.GetImage()?.GetWidth() == 64));
                    Check("镜符各阶段竖束均慢于横束，入场预告至少一秒",
                        mirrorFastestVertical > 0 && double.IsFinite(mirrorSlowestHorizontal) &&
                        mirrorFastestVertical < mirrorSlowestHorizontal && mirrorMinWarning >= 60,
                        $"竖向最快={mirrorFastestVertical} 横向最慢={mirrorSlowestHorizontal} 预告={mirrorMinWarning}");
                    Check("镜符横束三轮去回程的下半场缺口中央均留有通道",
                        mirrorLowerPasses.Count == 6 && mirrorOpenCrossings,
                        $"通道数={mirrorLowerPasses.Count} 净空={mirrorOpenCrossings}");
                }
            }
        }
    }

    private static bool MirrorOpeningIsClear(ExtraSpells.MirrorState mirror, ExtraSpells.MirrorSweep crossing,
        double origin, double center)
    {
        const double sampleSpacing = 22;
        const double clearance = PlayerState.DefaultHitboxRadius + 16;
        foreach (var sweep in mirror.Sweeps)
        {
            if (sweep == crossing)
                continue;
            foreach (var beam in sweep.Pieces)
            {
                if (!beam.Alive || beam.Harmless || beam.CancelTimer > 0)
                    continue;
                for (int side = -1; side <= 1; side++)
                {
                    double x = center + side * sampleSpacing;
                    double y = crossing.ReflectedDistance(origin, x);
                    if (BulletManager.HitsPlayer(beam, x, y, clearance))
                        return false;
                }
            }
        }
        return true;
    }

    private static void TestVoltRoute()
    {
        var entry = PracticeCatalog.Entries.Single(e => e.BossName == "Barry");
        PracticeInfo info = PracticeCatalog.MakeInfo(entry, entry.Cards.FindIndex(c => c.Name.Contains("Volt Harvest")));
        const double dt = 1.0 / 60;
        const double y = 560;
        var boss = Battle.StagePlan.ForPractice(info).Timeline.CreateBoss!();
        SpellCard card = boss.CurrentSpell!;
        // The slowest character still has time for each change of side.
        var player = new PlayerState(288, y, speedNormal: 4.5, speedFocused: 1.8);
        var bullets = new BulletManager();
        var collision = new CollisionSystem();
        var idle = new List<double>();
        for (double x = PlayerState.PlayLeft; x <= PlayerState.PlayRight; x += 4)
            idle.Add(x);
        int hits = 0, firstSparkCount = 0, strongestSparkCount = 0;
        int firstSpiralFrame = 0, openingSpirals = 0, closingSpirals = 0;
        bool originalColors = true, fullSpirals = true;
        var spiralColors = new HashSet<BulletColor>();
        for (int frame = 0; frame < 2000 && boss.Alive; frame++)
        {
            if (boss.ExtraPattern is ExtraSpells.VoltState volt &&
                volt.Waves.Find(wave => wave.Tracks[4][0].Y <= y + 13) is { } crossing)
            {
                BulletEntity left = crossing.Terminal(-1), right = crossing.Terminal(1);
                double gate = (left.X + right.X) / 2 + left.Vx * (y - left.Y) / left.Vy;
                double offset = gate - player.X;
                // Leave room for the curved rice bullets by using the inner half of the gate.
                if (volt.Frame >= ExtraSpells.VoltSpiralStart)
                    offset -= 12 * crossing.Side;
                player.HandleInput(new PlayerInput
                {
                    Left = offset < -1,
                    Right = offset > 1,
                    Focus = Math.Abs(offset) < 22,
                });
            }
            else
                player.HandleInput(default);
            player.Step();
            bullets.Update(dt, player.X, player.Y);
            boss.Update(dt, bullets, player.X, player.Y);
            if (collision.ResolvePlayerHit(bullets, player) != null)
                hits++;
            int newSparks = 0, newSpirals = 0;
            foreach (BulletEntity bullet in bullets.EnemyBullets)
            {
                originalColors &= bullet.SpriteTint == null && !bullet.ModulateAtlasWithColor;
                if (!ExtraSpells.VoltConducts(bullet))
                    continue;
                if (bullet is { Kind: BulletKind.Arrow, Age: 0 })
                    newSparks++;
                if (bullet is { Kind: BulletKind.Rice, Age: 0 })
                {
                    newSpirals++;
                    spiralColors.Add(bullet.Color);
                    fullSpirals &= bullet.TurnRate > 0;
                }
                if (Math.Abs(bullet.Y - y) < 8)
                    idle.RemoveAll(x => BulletManager.HitsPlayer(bullet, x, y, player.HitboxRadius));
            }
            if (newSparks > 0)
            {
                if (firstSparkCount == 0) firstSparkCount = newSparks;
                strongestSparkCount = Math.Max(strongestSparkCount, newSparks);
            }
            if (newSpirals > 0)
            {
                if (firstSpiralFrame == 0) firstSpiralFrame = card.Timer;
                fullSpirals &= newSpirals == ExtraSpells.VoltSpiralColors.Length;
                if (card.Timer < ExtraSpells.VoltSpiralStart + ExtraSpells.VoltSpiralCharge + 240) openingSpirals++;
                if (card.Timer >= ExtraSpells.VoltDuration - 240) closingSpirals++;
            }
            bullets.Compact();
        }
        var atlas = new Assets.BulletAtlas();
        int spiralVariants = spiralColors.Select(color => atlas.PickColorSlot("g04_00", color)).Distinct().Count();
        Check("电符前段放电由疏到密，后半程六色旋转米弹加快，弹图使用原色",
            firstSparkCount == 6 && strongestSparkCount == 10 &&
            firstSpiralFrame == ExtraSpells.VoltSpiralStart + ExtraSpells.VoltSpiralCharge &&
            fullSpirals && spiralVariants == 6 && openingSpirals > 0 && closingSpirals > openingSpirals && originalColors,
            $"金针={firstSparkCount}→{strongestSparkCount}，旋转起始帧={firstSpiralFrame}，米弹色数={spiralVariants}，两段各四秒发射={openingSpirals}/{closingSpirals} 轮");
        Check("电符用最慢机体的移速换位可无伤结符，下半屏定点无法躲完整张卡",
            !boss.Alive && hits == 0 && idle.Count == 0,
            $"被弹帧数={hits}，能全程站定的抽样位置={idle.Count}");
    }

    private static void TestHiveMind()
    {
        var boss = StageCatalogEx.Extra().BossRush[^1].CreateBoss();
        var manager = new BulletManager();
        const double dt = 1.0 / 60;
        boss.Entering = false;
        boss.CurrentSpellIndex = 7;
        boss.StartSpell();
        boss.AutoBreakSpell();
        for (int i = 0; i < 1500 && boss.CurrentSpellIndex < 9; i++)
        {
            manager.Update(dt, 288, 560);
            boss.Update(dt, manager, 288, 560);
            boss.TakeDamage(1e6);
            manager.Compact();
        }
        int totalFrames = ExtraSpells.HiveMindState.Duration;
        int totalSeconds = totalFrames / 60;
        Check("Barry 九符击破后直接进入 45 秒智符", boss.CurrentSpellIndex == 9 && boss.TimeSpellSecondsLeft() == totalSeconds &&
            boss.ExtraPattern is ExtraSpells.HiveMindState && !boss.IsLastSpellActive());
        if (boss.ExtraPattern is not ExtraSpells.HiveMindState hive) return;

        bool immune = true, nativeColors = true, sawDimGhosts = false, sawToggleWarn = false;
        var seenPersonas = new HashSet<string>();
        int peakLit = 0, peakDim = 0;
        int[] idleHits = new int[5];
        double[] idleXs = [120, 204, 288, 372, 456];
        bool[][] paths = [new bool[181], new bool[181], new bool[181]];
        bool[][] nextPaths = [new bool[181], new bool[181], new bool[181]];
        bool[] blocked = new bool[181];
        paths[1][90] = true;
        var card = boss.CurrentSpell!;
        for (int frame = 0; frame < totalFrames + 300 && boss.Alive; frame++)
        {
            double x = 288 + 200 * Math.Sin(card.Timer * .04);
            manager.Update(dt, x, 550);
            boss.Update(dt, manager, x, 550);
            manager.Compact();
            if (!ReferenceEquals(boss.CurrentSpell, card)) break;
            int t = card.Timer;
            if (t == 0) continue;
            if (t < totalFrames)
            {
                double hp = boss.Hp;
                boss.TakeDamage(1e6);
                immune &= boss.Alive && boss.Hp == hp && boss.TimeSpellSecondsLeft() == (totalFrames - t + 59) / 60;
            }
            seenPersonas.Add(hive.Shen);
            sawDimGhosts |= hive.DimGhosts.Count > 0;
            sawToggleWarn |= hive.ToggleWarning;
            peakDim = Math.Max(peakDim, hive.DimGhosts.Count);
            int litCount = 0;
            Array.Clear(blocked);
            foreach (var b in manager.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0) continue;
                nativeColors &= b.SpriteTint == null && !b.ModulateAtlasWithColor && !b.HasCustomSprite;
                if (b.Harmless) continue;
                litCount++;
                for (int k = 0; k < idleXs.Length; k++)
                    if (BulletManager.HitsPlayer(b, idleXs[k], 580, PlayerState.DefaultHitboxRadius))
                        idleHits[k]++;
                if (Math.Abs(b.Y - 600) > b.CollisionRadius + 2.0)
                    continue;
                for (int j = 0; j < blocked.Length; j++)
                    if (BulletManager.HitsPlayer(b, 108 + 2 * j, 600, 2.0))
                        blocked[j] = true;
            }
            peakLit = Math.Max(peakLit, litCount);
            bool canTurn = (t - 1) % 4 == 0;
            for (int action = 0; action < 3; action++)
                for (int j = 0; j < blocked.Length; j++)
                {
                    int from = j - (action - 1);
                    nextPaths[action][j] = !blocked[j] && from >= 0 && from < blocked.Length &&
                        (canTurn ? paths[0][from] || paths[1][from] || paths[2][from] : paths[action][from]);
                }
            (paths, nextPaths) = (nextPaths, paths);
        }
        bool noIdleSafeSpot = idleHits.All(h => h >= 4);
        Check("智符完整经历五阶炼金人格与亮灭联动翻转，全原生图集原色且无站桩安地",
            seenPersonas.Count == 5 && sawDimGhosts && sawToggleWarn && hive.ToggleCount >= 22 &&
            peakLit >= 80 && peakDim >= 80 && nativeColors && noIdleSafeSpot,
            $"personas={seenPersonas.Count} toggles={hive.ToggleCount} peakLit={peakLit} peakDim={peakDim} idleMin={idleHits.Min()}");
        Check("智符存在可通关的 45 秒低速避弹路径", paths.Any(row => row.Any(p => p)));
        Check("智符免疫射击伤害并按秒倒数，到时自动结符并切入裂符", immune && card.Timer == totalFrames &&
            boss.IsLastSpellActive() && boss.ExtraPattern == null);
    }
    private static void TestManiaEscapeGates()
    {
        var boss = StageCatalog.BuildPracticeBoss(StageCatalogEx.Extra().BossRush[^1].CreateBoss, 8);
        var manager = new BulletManager();
        var card = boss.CurrentSpell!;
        int[] waves = new int[3];
        bool open = true, obeyed = false, missed = false, shattered = false, ruptured = false;
        bool pushed = false, counterClear = false, guarded = true, cleanExit = false;
        double playerY = PlayerState.PlayTop;
        for (int frame = 0; frame < 4700 && boss.Alive; frame++)
        {
            var state = (ExtraSpells.ManiaState)boss.ExtraPattern!;
            if (!obeyed && state.ImpelDirection != 0)
                playerY = Math.Clamp(playerY + 1.8 * state.ImpelDirection, PlayerState.PlayTop, PlayerState.PlayBottom);
            manager.Update(1.0 / 60, 288, playerY);
            boss.Update(1.0 / 60, manager, 288, playerY);
            if (card.Timer is 1300 or 2600)
            {
                boss.TakeDamage(1e6);
                guarded &= boss.Alive && boss.Hp == boss.MaxHp * (card.Timer == 1300 ? .65 : .30);
            }
            if (card.Timer == 3100) boss.TakeDamage(.25 * boss.MaxHp / boss.Resistance);
            if (!shattered && state.Ichor is { } clot && !state.IchorPushed)
            {
                var shot = new BulletEntity(clot.X, clot.Y, 0, -6);
                manager.AddPlayerBullet(shot);
                state.ResolveIchorShots(manager);
                pushed |= !shot.Alive && clot.Alive && state.IchorPushed;
            }
            obeyed |= state.Result == ExtraSpells.ManiaResult.Obeyed;
            missed |= state.Result == ExtraSpells.ManiaResult.Disobeyed &&
                manager.EnemyBullets.Count(b => b.Kind == BulletKind.Rice && b.Age == 0) == 10;
            shattered |= state.Result == ExtraSpells.ManiaResult.Shattered;
            counterClear |= shattered && manager.EnemyBullets.Any(b => b.Kind == BulletKind.Arrow && b.CancelTimer > 0);
            ruptured |= state.Result == ExtraSpells.ManiaResult.Ruptured &&
                manager.EnemyBullets.Count(b => b.Kind == BulletKind.Rice && b.Age == 0) == 16;
            var pair = manager.EnemyBullets.Where(b => b.Age == 0 && b.Alive && b.Kind == BulletKind.Circle)
                .ToArray();
            if (pair.Length > 0)
            {
                waves[(int)state.Phase]++;
                var angles = pair.Select(b => Math.Atan2(b.Y - ExtraSpells.ManiaState.HubY,
                    b.X - BossEntity.AreaWidth / 2) * 180 / Math.PI).ToArray();
                // Project BOTH rings onto the same circle: the opening must
                // survive their overlap, with at least 24 degrees clear.
                bool GapBetween(int first, int last) => Enumerable.Range(first, last - first + 1)
                    .Any(center => angles.All(a => Math.Abs(Math.IEEERemainder(a - center, 360)) >= 12));
                open &= pair.Any(b => b.IgnoreOffscreen) && pair.Any(b => !b.IgnoreOffscreen)
                    && GapBetween(42, 138) && GapBetween(-28, 20);
            }
            if (waves[2] >= 20 && ruptured && state.Ichor is { } pending)
            {
                boss.TakeDamage(1e6);
                cleanExit = !pending.Alive && boss.ExtraPattern == null && !boss.Alive;
            }
            manager.Compact();
        }
        Check("血符：三个阶段各完成一轮缺口往返，红银弹环交汇处始终保留两条通路",
            guarded && waves.All(n => n >= 20) && open);
        Check("血令：贴顶时可向下解令，逾时才展开两束血弹", obeyed && missed);
        Check("血凝物：射击推入爪道后碎裂消弹，漏处理会破裂，结符会回收机关",
            pushed && shattered && counterClear && ruptured && cleanExit);
    }

    private static void TestBacteCounterplay()
    {
        var boss = StageCatalog.BuildPracticeBoss(StageCatalogEx.Extra().BossRush[^1].CreateBoss, 7);
        var card = boss.CurrentSpell!;
        var manager = new BulletManager();
        BulletEntity? foot = null, ball = null, lateFoot = null;
        BulletEntity[] lobes = [];
        bool held = false, pushed = false, brokeRoot = false, hitCore = false, shortArm = false, drained = true;
        int nextTips = 0, restoredTips = 0, impact = -1;
        HashSet<BulletEntity> crests = [], arrivals = [];
        for (int frame = 0; boss.Alive && frame < 2200; frame++)
        {
            int t = card.Timer;
            // The player stays in the first lane, then lines up under the final root.
            double x = t < 1100 ? 288 : 199;
            if ((t is >= 186 and <= 320 or >= 1190 and <= 1410) && t % 5 == 0)
                manager.AddPlayerBullet(new BulletEntity(x, 610, 0, -10) { Damage = 5, CollisionRadius = 3 });
            manager.Update(1.0 / 60, x, 610);
            boss.Update(1.0 / 60, manager, x, 610);
            if (boss.ExtraPattern is ExtraSpells.BacteState state)
            {
                t = card.Timer;
                if (t == 100)
                {
                    foot = manager.EnemyBullets.Find(b => b.IgnoreOffscreen && b.Kind == BulletKind.Big);
                    ball = manager.EnemyBullets.Find(b => b.Harmless && !b.IgnoreOffscreen && b.Kind == BulletKind.Big);
                    lobes = manager.EnemyBullets.Where(b => !b.IgnoreOffscreen && !b.Harmless && b.Kind == BulletKind.Big).ToArray();
                }
                if (t == 186) held = foot is { IgnoreOffscreen: true } && ball != null &&
                    Math.Abs(ball.X - foot.X) < 2 && ball.Y - foot.Y > 100;
                brokeRoot |= foot is { IgnoreOffscreen: false } && foot.Color.Equals(BulletColor.Purple);
                state.ResolveShots(manager);
                pushed |= ball is { Vy: < -4 };
                hitCore |= t < 350 && lobes.Any(b => b.Vx != 0 || b.Vy != 0);
                if (t == 433 || t == 757)
                {
                    int count = manager.EnemyBullets.Count(b => b.Age == 0 && b.Kind == BulletKind.Circle);
                    if (t == 433) nextTips = count; else restoredTips = count;
                }
                if (t == 1180)
                    lateFoot = manager.EnemyBullets.Find(b => b.IgnoreOffscreen && b.Kind == BulletKind.Big);
                if (impact < 0 && lateFoot is { IgnoreOffscreen: false }) impact = t;
                int age = t - impact - 1;
                if (impact > 0 && age is >= 0 and <= 108 && age % 36 == 0)
                    foreach (var b in manager.EnemyBullets)
                        if (b.Age == 0 && b.Kind == BulletKind.Scale && !b.Harmless &&
                            Math.Abs(Math.Atan2(610 - b.Y, x - b.X) - b.Angle) < .001)
                            crests.Add(b);
                foreach (var b in crests)
                    if (b.Alive && Math.Abs(b.X - x) < 8 && Math.Abs(b.Y - 610) < 8) arrivals.Add(b);
                if (impact > 0 && age == 85)
                {
                    var arm = manager.EnemyBullets.Where(b => b.IgnoreOffscreen && b.Alive).ToArray();
                    shortArm = arm.Length >= 40 && arm.All(b => Math.Pow(b.X - 288, 2) + Math.Pow(b.Y - 246, 2) < 175 * 175);
                }
            }
            foreach (var b in manager.EnemyBullets)
                if (!b.Alive || b.CancelTimer > 0)
                    drained &= b.X + b.VisualRadius < 0 || b.X - b.VisualRadius > BossEntity.AreaWidth ||
                        b.Y + b.VisualRadius < 0 || b.Y - b.VisualRadius > BossEntity.AreaHeight;
            manager.Compact();
        }
        Check("Bacte：第一颗黄玉停在紫根下，直射将它打回，清囊后下一朵花少一瓣", held && pushed &&
            brokeRoot && hitCore && nextTips == 2 && restoredTips == 3,
            $"held={held}, push={pushed}, root={brokeRoot}, core={hitCore}, tips={nextTips}/{restoredTips}");
        Check("Bacte：末段撞根能缩臂，四道回流到达下场", shortArm && crests.Count == 4 && arrivals.Count == 4,
            $"impact={impact}, arm={shortArm}, crests={crests.Count}, arrivals={arrivals.Count}");
        Check("Bacte：反击路线在三十秒结符，撞击双方的弹粒都自然离场", card.Timer == 1800 && !boss.Alive &&
            drained && manager.EnemyBullets.Count == 0);
    }

    private static void TestBacteMissedKick()
    {
        var boss = StageCatalog.BuildPracticeBoss(StageCatalogEx.Extra().BossRush[^1].CreateBoss, 7);
        var card = boss.CurrentSpell!;
        var manager = new BulletManager();
        BulletEntity? first = null, retry = null, root = null;
        int linger = 0;
        bool missed = false, connected = false, clearLane = true;
        for (int frame = 0; boss.Alive && card.Timer < 342 && frame < 600; frame++)
        {
            manager.Update(1.0 / 60, 224, 610);
            boss.Update(1.0 / 60, manager, 224, 610);
            if (boss.ExtraPattern is not ExtraSpells.BacteState state) continue;
            int t = card.Timer;
            if (t == 84)
            {
                first = manager.EnemyBullets.Find(b => b.Age == 0 && b.Kind == BulletKind.Big);
                root = manager.EnemyBullets.Find(b => b.IgnoreOffscreen && b.Kind == BulletKind.Big);
            }
            if (t == 210) retry = manager.EnemyBullets.Find(b => b.Age == 0 && b.Kind == BulletKind.Big);
            if (t == 96 && first != null)
                manager.AddPlayerBullet(new BulletEntity(first.X, first.Y, 0, -10));
            if (!connected && t < 325)
                clearLane &= !manager.EnemyBullets.Any(b => b.Alive && !b.Harmless && b.Y > 495 && Math.Abs(b.X - 224) < 60);
            if (retry != null && Math.Abs(retry.X - 224) < 3 && root is { IgnoreOffscreen: true })
            {
                linger++;
                if (linger == 19) manager.AddPlayerBullet(new BulletEntity(224, 610, 0, -10));
            }
            state.ResolveShots(manager);
            if (t == 200) missed = first is { Vy: < -4 } && root is { IgnoreOffscreen: true };
            connected |= root is { IgnoreOffscreen: false, Vy: < 0 } && root.Color.Equals(BulletColor.Purple);
            manager.Compact();
        }
        Check("Bacte：开场下场留出射击通道，早击打空后反向来玉可再次撞根",
            clearLane && missed && linger >= 19 && connected,
            $"lane={clearLane}, miss={missed}, linger={linger}, root={connected}");
    }

    private static void TestStage6()
    {
        const double dt = 1.0 / 60;
        var plan = Battle.StagePlan.ForStage(6);
        var director = new StageDirector(plan.Timeline);
        var enemies = new EnemyManager();
        var bullets = new BulletManager();
        var approach = new Stage6Approach();
        director.Start(enemies);
        var ghosts = new List<string>();
        string? lastGhost = null;
        bool blocked = true;
        bool sawSkull = false;
        for (int frame = 1; frame <= StageCatalog6.FinalDefense; frame++)
        {
            bullets.Update(dt, 288, 560);
            enemies.Update(dt, bullets, 288, 560);
            approach.Tick(frame, enemies, bullets, 288, 560);
            sawSkull |= approach.Skull is { Alive: true };
            string? ghost = approach.CurrentGhost?.Name;
            if (ghost != null && ghost != lastGhost)
                ghosts.Add(ghost);
            lastGhost = ghost;
            blocked &= director.Tick(enemies, false, false) == StageSignal.None;
            if (frame < StageCatalog6.FinalDefense)
                foreach (EnemyEntity enemy in enemies.ActiveEnemies)
                    if (enemy is not KaemanWatchSkull)
                        enemy.Alive = false;
        }
        Check("第六面经过巨颅注视和四位残影，100 秒仍须突破最后防线",
            sawSkull && blocked && ghosts.SequenceEqual(new[] { "Maxor", "Storm", "Goldor", "Necron" }) &&
            enemies.TimedWaves.Count >= 40 && enemies.TimedWaves[^1].Wave is { Spawned: true, AllDead: false });
        foreach (EnemyEntity enemy in enemies.TimedWaves[^1].Wave.Enemies)
            enemy.Alive = false;
        Check("第六面清掉最后防线后才进入 Kaeman",
            director.Tick(enemies, false, false) == StageSignal.BossSpawn && director.BossRequested);

        BossEntity kaeman = plan.Timeline.CreateBoss!();
        kaeman.EntryTimer = 1;
        kaeman.ArmCombat(0);
        kaeman.Update(dt, bullets, 288, 560);
        bool sequential = true;
        for (int i = 0; i < 5; i++)
        {
            sequential &= kaeman.Alive && kaeman.Phase == BossPhase.NonSpell && kaeman.CurrentSpellIndex == i;
            kaeman.Invincible = false;
            kaeman.TakeDamage(1e6);
            bool emitted = false;
            for (int f = 0; f < Math.Max(1, kaeman.NonSpellMinDuration); f++)
            {
                bullets.Update(dt, 288, 560);
                kaeman.Update(dt, bullets, 288, 560);
                emitted |= bullets.EnemyAlive > 0;
            }
            sequential &= emitted && kaeman.Alive && kaeman.Phase == BossPhase.Spell &&
                          kaeman.CurrentSpellIndex == i && kaeman.CurrentSpell == kaeman.SpellCards[i];
            kaeman.Invincible = false;
            kaeman.TakeDamage(1e6);
        }
        Check("Kaeman 五组非符与通常符按序衔接并补充终仪独立血量", sequential && kaeman.LastSpellActive && kaeman.Hp == 10400,
            $"衔接={sequential} 终符={kaeman.LastSpellActive} HP={kaeman.Hp}");
        kaeman.Invincible = false;
        kaeman.TakeDamage(1e6);
        Check("终仪击破后第六面通关", !kaeman.Alive &&
            director.Tick(enemies, false, kaeman.Alive) == StageSignal.Cleared);

        PracticeEntry entry = PracticeCatalog.Entries.Single(item => item.StageNum == 6);
        Type[] states =
        [
            typeof(Stage6Spells.DominionState), typeof(Stage6Spells.RelicState), typeof(Stage6Spells.DragonState),
            typeof(Stage6Spells.SlashState), typeof(Stage6Spells.RayState), typeof(Stage6Spells.SlumberState),
        ];
        Check("第六面练习目录含六张符卡且末张为 Last Spell", entry.Cards.Count == states.Length && entry.Cards[^1].Last,
            $"数量={entry.Cards.Count} Last={entry.Cards.LastOrDefault().Last}");
        bool slashMark = false;
        bool slashBeamHit = false;
        for (int i = 0; i < entry.Cards.Count; i++)
        {
            var practice = Battle.StagePlan.ForPractice(PracticeCatalog.MakeInfo(entry, i)).Timeline;
            var testBoss = practice.CreateBoss!();
            var shots = new BulletManager();
            bool emitted = false;
            bool dive = false;
            bool release = false;
            for (int frame = 0; frame < 860; frame++)
            {
                shots.Update(dt, 288, 560);
                testBoss.Update(dt, shots, 288, 560);
                emitted |= shots.EnemyAlive > 0;
                dive |= testBoss.Stage6Pattern is Stage6Spells.DragonState { Dive: > 0 };
                release |= testBoss.Stage6Pattern is Stage6Spells.SlumberState { Releasing: true };
                if (testBoss.Stage6Pattern is Stage6Spells.SlashState && (!slashMark || !slashBeamHit))
                {
                    foreach (BulletEntity shot in shots.EnemyBullets)
                    {
                        slashMark |= shot.Kind == BulletKind.Circle && shot.Harmless;
                        if (shot.Kind != BulletKind.Beam || !shot.Alive || shot.BeamLength < 20)
                            continue;
                        double half = shot.BeamLength / 2;
                        double x = shot.X + Math.Cos(shot.Angle) * half;
                        double y = shot.Y + Math.Sin(shot.Angle) * half;
                        slashBeamHit |= BulletManager.HitsPlayer(shot, x, y, 1) &&
                            !BulletManager.HitsPlayer(shot, x - Math.Sin(shot.Angle) * 12, y + Math.Cos(shot.Angle) * 12, 1);
                    }
                }
            }
            Check($"第六面练习 {entry.Cards[i].Name} 发弹并进入对应机制",
                i < states.Length && emitted && testBoss.PracticeMode &&
                testBoss.CurrentSpell?.Name == entry.Cards[i].Name && testBoss.Stage6Pattern?.GetType() == states[i] &&
                (i != 2 || dive) && (i != 4 || testBoss.Stage6Pattern is Stage6Spells.RayState { Active: true, Count: 2 }) &&
                (i != 5 || release),
                $"实际={testBoss.CurrentSpell?.Name}/{testBoss.Stage6Pattern?.GetType().Name} 练习={testBoss.PracticeMode} " +
                $"发弹={emitted} 俯冲={dive} 释放={release}");
        }
        Check("裂符预警无伤害，斩击按整段光束碰撞", slashMark && slashBeamHit, $"预警={slashMark} 判定={slashBeamHit}");
    }

    private static void TestStage5()
    {
        StageTimeline timeline = Battle.StagePlan.ForStage(5).Timeline;
        var director = new StageDirector(timeline);
        var enemies = new EnemyManager();
        director.Start(enemies);
        bool ordered = timeline.BossRush.Select(e => e.Name).SequenceEqual(
            new[] { "The Watcher", "The Professor", "Thorn", "Livid", "Maxor", "Storm", "Goldor", "Necron" });
        for (int i = 0; i < timeline.BossRush.Length; i++)
        {
            ordered &= director.Tick(enemies, false, false) == StageSignal.BossSpawn && director.EncounterIndex == i;
            ordered &= director.Tick(enemies, false, false, midBossDialogue: true) == StageSignal.None;
            ordered &= director.Tick(enemies, false, true) == StageSignal.None;
        }
        Check("第五面八场 Boss 按顺序推进，转场对白期间不跳战", ordered &&
            director.Tick(enemies, false, false) == StageSignal.Cleared &&
            director.Tick(enemies, false, false) == StageSignal.None);

        PracticeEntry[] entries = PracticeCatalog.Entries.Where(entry => entry.StageNum == 5).ToArray();
        int practiceCards = 0;
        bool practicesMatch = entries.Length == 8;
        foreach (PracticeEntry entry in entries)
        {
            for (int i = 0; i < entry.Cards.Count; i++)
            {
                StageTimeline practice = Battle.StagePlan.ForPractice(PracticeCatalog.MakeInfo(entry, i)).Timeline;
                BossEntity boss = practice.CreateBoss!.Invoke();
                practicesMatch &= practice.BossRush.Length == 0 && boss.Name == entry.BossName &&
                    boss.CurrentSpell?.Name == entry.Cards[i].Name;
                practiceCards++;
            }
        }
        Check("第五面十张符卡可单独进入练习", practicesMatch && practiceCards == 10,
            $"入口匹配={practicesMatch} 符卡数={practiceCards}");

        var rng = new RandomSource();
        var color = new Stage5Spells.TerminalPuzzle(Stage5Spells.PuzzleKind.Color, rng);
        var order = new Stage5Spells.TerminalPuzzle(Stage5Spells.PuzzleKind.Order, rng);
        var panes = new Stage5Spells.TerminalPuzzle(Stage5Spells.PuzzleKind.Panes, rng);
        for (int i = 0; i < color.Cells.Length; i++)
        {
            if (color.Cells[i] != color.TargetColor)
                continue;
            var (x, y) = color.CellPoint(i);
            color.Click(x + 1, y + 1);
        }
        foreach (int direction in order.Cells)
            order.Move(direction);
        for (int i = 0; i < panes.Cells.Length; i++)
            if (panes.Cells[i] == 1)
                panes.Activate(i);
        Check("Goldor 的选色、方向序列及变色谜题可完成", color.Complete && order.Complete && panes.Complete);

        var bullets = new BulletManager();
        BossEntity goldor = timeline.BossRush.Single(e => e.Name == "Goldor").CreateBoss();
        goldor.Entering = false;
        goldor.StartSpell();
        const double dt = 1.0 / 60;
        for (int i = 0; i < 160; i++)
            goldor.Update(dt, bullets, 104, 564);
        if (goldor.Stage5Pattern is Stage5Spells.TerminalState approach)
        {
            approach.BossDistance = 368;
            goldor.Update(dt, bullets, 104, 232);
        }

        if (goldor.Stage5Pattern is Stage5Spells.TerminalState terminal && terminal.Puzzle is { } device)
        {
            foreach (int cell in new[] { 1, 2, 3, 4, 9, 14, 19 })
            {
                int direction = cell < 4 ? 1 : 2;
                while (!device.Complete && device.Cells[cell] != direction)
                    device.Activate(cell);
            }
            goldor.Update(dt, bullets, 104, 232);
            var blocked = Stage5Spells.ConstrainToCorridor(terminal, 169, 270, 270);
            var throughDoor = Stage5Spells.ConstrainToCorridor(terminal, 169, 340, 340);
            Check("DEVICE 通关后只从中央入口进入走廊内室",
                device.Complete && terminal.CenterOpen && blocked.X < 168 && throughDoor.X == 169);
            for (int i = 0; i < 72; i++)
                goldor.Update(dt, bullets, 288, 335);
            Check("Goldor 从机械符直接进入第二符并保留整条血量",
                goldor.CurrentSpellIndex == 1 && goldor.Hp == goldor.MaxHp && goldor.Stage5Pattern == null);
        }
        else
        {
            Check("Goldor 抵达 DEVICE 时可启动谜题", false);
        }

        BossEntity necron = timeline.BossRush[^1].CreateBoss();
        necron.Entering = false;
        necron.StartSpell();
        for (int i = 0; i < 65; i++)
            necron.Update(dt, bullets, 288, 560);
        necron.TakeDamage(10000);
        Check("Necron 一符半血结符并立即进入终符", necron.CurrentSpellIndex == 1 &&
            necron.CurrentSpell?.Pattern == Stage5Spells.NecronFrenzy && necron.Stage5Pattern == null);
    }

    private static void TestStage5ThornSpiritZoo()
    {
        StageTimeline timeline = Battle.StagePlan.ForStage(5).Timeline;
        const double dt = 1.0 / 60.0;
        BossEntity thorn = timeline.BossRush.Single(e => e.Name == "Thorn").CreateBoss();
        SpellCard zooCard = thorn.SpellCards[0];
        bool metadataOk = zooCard.Name == "灵符「Spirit Zoo」"
                          && !zooCard.TimeSpell
                          && zooCard.AutoBreakFrames == 4200
                          && zooCard.BgStyle == "thorn";

        thorn.Entering = false;
        thorn.Y = thorn.TargetY;
        thorn.ArmCombat(0);
        thorn.StartSpell(zooCard);

        var bullets = new BulletManager();
        // 先推进到开符站稳并进入 Phase 1
        for (int f = 0; f < 20; f++)
        {
            thorn.Update(dt, bullets, 288, 560);
            bullets.Update(dt, 288, 560);
        }

        // 1) 普通伤害打不动 Thorn（仅灵箭可伤）
        double hpBeforeDirect = thorn.Hp;
        bool directBlocked = !thorn.TakeDamage(500) && Math.Abs(thorn.Hp - hpBeforeDirect) < 1e-6 && thorn.Invincible;

        bool untinted = true;
        bool sawBounceStar = false;
        bool sawHarmlessClaw = false;
        bool missRecoveryOk = false;
        int[] phasePeaks = new int[4];
        double[] phaseSpeeds = new double[4];
        double[] probeX = [48.0, 168.0, 288.0, 408.0, 528.0];
        bool[] probeCovered = new bool[probeX.Length];

        void Step(double px, double py)
        {
            thorn.Update(dt, bullets, px, py);
            bullets.Update(dt, px, py);
            if (thorn.Stage5Pattern is Stage5Spells.ZooState s && s.Phase is >= 0 and < 4)
            {
                phasePeaks[s.Phase] = Math.Max(phasePeaks[s.Phase], bullets.EnemyAlive);
                phaseSpeeds[s.Phase] = Math.Max(phaseSpeeds[s.Phase], thorn.MoveSpeed);
            }
            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                if (b.SpriteTint != null || b.ModulateAtlasWithColor)
                    untinted = false;
                if (b.SlotOverride == "star0" && b.BounceLeft == 0 && b.Kind == BulletKind.Circle)
                    sawBounceStar = true;
                if (b.Harmless && b.Kind == BulletKind.Knife)
                    sawHarmlessClaw = true;
                if (!b.Harmless && Math.Abs(b.Y - 560.0) <= 28.0)
                {
                    for (int i = 0; i < probeX.Length; i++)
                        if (Math.Abs(b.X - probeX[i]) <= 38.0)
                            probeCovered[i] = true;
                }
            }
        }

        // 2) 走通全部 4 阶段（并在第 1 阶段先故意射偏一次，验证 2 只灵兽补打重唤灵熊）
        bool testedMiss = false;
        for (int phase = 0; phase < 4 && thorn.Alive; phase++)
        {
            // 等待喘息期结束进入牧群
            for (int w = 0; w < 60 && thorn.Stage5Pattern is Stage5Spells.ZooState { Stage: Stage5Spells.ZooStage.Breather }; w++)
                Step(288, 560);

            // 让当前阶段灵兽充分展开弹幕，校验单轴密度与底区覆盖
            for (int f = 0; f < 220 && thorn.Alive; f++)
                Step(288, 560);

            if (thorn.Stage5Pattern is not Stage5Spells.ZooState zoo)
                break;

            // 清空本阶段灵兽 → 唤出灵熊
            foreach (var beast in zoo.Beasts)
                beast.Target.TakeDamage(9999, DamageSource.Main);
            Step(288, 560);

            // 让灵熊展示熊爪裂痕（含无害预警）
            for (int f = 0; f < 105 && thorn.Alive; f++)
                Step(288, 560);

            // 击破灵熊 → 掉落灵弓
            zoo.Bear?.Target.TakeDamage(9999, DamageSource.Main);
            Step(288, 560);
            for (int f = 0; f < 110 && zoo.Stage == Stage5Spells.ZooStage.BowDrop; f++)
                Step(288, 560);

            // 首次故意偏离 Thorn 按 X 射偏，验证不按 X 不会自动发射，且射偏后补打 2 只灵兽即可重唤灵熊
            if (!testedMiss)
            {
                testedMiss = true;
                double missX = thorn.X > 288 ? 48.0 : 528.0;
                // 拾取灵弓进入 BowReady，等待 20 帧确认不会自动射箭
                Step(zoo.BowX, zoo.BowY);
                for (int f = 0; f < 20; f++)
                    Step(missX, 520);
                bool waitsForX = zoo.Stage == Stage5Spells.ZooStage.BowReady;
                bool fired = Stage5Spells.TryFireSpiritBow(thorn, missX, 520);
                for (int f = 0; f < 50 && zoo.Stage == Stage5Spells.ZooStage.ArrowFly; f++)
                    Step(missX, 520);

                missRecoveryOk = waitsForX
                                 && fired
                                 && zoo.Stage == Stage5Spells.ZooStage.Herd
                                 && zoo.Beasts.Count == 2
                                 && zoo.HitsLanded == 0;

                // 清掉 2 只补打灵兽 → 灵熊 → 掉弓
                foreach (var beast in zoo.Beasts)
                    beast.Target.TakeDamage(9999, DamageSource.Main);
                Step(288, 560);
                for (int f = 0; f < 30; f++)
                    Step(288, 560);
                zoo.Bear?.Target.TakeDamage(9999, DamageSource.Main);
                Step(288, 560);
                for (int f = 0; f < 110 && zoo.Stage == Stage5Spells.ZooStage.BowDrop; f++)
                    Step(288, 560);
            }

            // 正常拾取灵弓，瞄准 Thorn 提前量后按 X 立刻射箭命中 Thorn
            Step(zoo.BowX, zoo.BowY);
            Step(thorn.X, 520);
            double remain = zoo.PatrolTargetX - thorn.X;
            double lead = zoo.PatrolPause > 0
                ? thorn.X
                : thorn.X + Math.CopySign(Math.Min(Math.Abs(remain), thorn.MoveSpeed * 16.0), remain);
            double aimX = Math.Clamp(lead, 48.0, BossEntity.AreaWidth - 48.0);
            Stage5Spells.TryFireSpiritBow(thorn, aimX, 520);
            for (int f = 0; f < 40 && thorn.Alive && zoo.Stage == Stage5Spells.ZooStage.ArrowFly; f++)
                Step(aimX, 520);
        }

        // 3) Bomb 消弹安全：在灵鸡下蛋悬停待破壳阶段清屏，确认被消掉的蛋不会在空气中继续孵化碎壳
        BossEntity bombThorn = timeline.BossRush.Single(e => e.Name == "Thorn").CreateBoss();
        bombThorn.Entering = false;
        bombThorn.Y = bombThorn.TargetY;
        bombThorn.ArmCombat(0);
        bombThorn.StartSpell(bombThorn.SpellCards[0]);
        var bombBullets = new BulletManager();
        for (int f = 0; f < 72; f++)
        {
            bombThorn.Update(dt, bombBullets, 288, 560);
            bombBullets.Update(dt, 288, 560);
        }
        int eggsBeforeCancel = bombBullets.EnemyBullets.Count(b => b.Alive && b.Kind == BulletKind.Big);
        bombBullets.CancelAllEnemyBullets();
        // 立刻停掉灵鸡，只让被消掉的蛋跑完剩余帧，确认没有任何碎壳鳞弹冒出来
        if (bombThorn.Stage5Pattern is Stage5Spells.ZooState bombZoo)
            foreach (var beast in bombZoo.Beasts)
                beast.Target.TakeDamage(9999, DamageSource.Main);
        for (int f = 0; f < 90; f++)
            bombBullets.Update(dt, 288, 560);
        bool bombClean = eggsBeforeCancel > 0 && bombBullets.EnemyAlive == 0;

        bool speedEscalated = phaseSpeeds[0] < phaseSpeeds[1]
                              && phaseSpeeds[1] < phaseSpeeds[2]
                              && phaseSpeeds[2] < phaseSpeeds[3];
        bool densityOk = phasePeaks[0] is >= 70 and <= 130
                         && phasePeaks[1] is >= 95 and <= 160
                         && phasePeaks[2] is >= 115 and <= 185
                         && phasePeaks[3] is >= 140 and <= 220;
        bool endedCleanly = !thorn.Alive && thorn.Phase == BossPhase.Defeated && !thorn.Invincible;
        bool fullBottomCoverage = probeCovered.All(hit => hit);

        Check("Thorn 新版 Spirit Zoo 还原 4 箭灵弓机制、提速梯度、射偏补打与原色无染色",
            metadataOk && directBlocked && untinted && sawBounceStar && sawHarmlessClaw
            && missRecoveryOk && speedEscalated && endedCleanly,
            $"meta={metadataOk} invul={directBlocked} untinted={untinted} star={sawBounceStar} claw={sawHarmlessClaw} miss={missRecoveryOk} speeds={string.Join("/", phaseSpeeds)} ended={endedCleanly}");
        Check("Thorn 新版 Spirit Zoo 四阶段难度密度到位、覆盖全底区且 Bomb 消蛋不空气孵化",
            densityOk && fullBottomCoverage && bombClean,
            $"peaks={string.Join("/", phasePeaks)} probes=[{string.Join(",", probeCovered)}] bombClean={bombClean} (eggs={eggsBeforeCancel})");
    }

    private static void TestStage5NecronNuclearFrenzy()
    {
        StageTimeline timeline = Battle.StagePlan.ForStage(5).Timeline;
        const double dt = 1.0 / 60.0;
        BossEntity necron = timeline.BossRush.Single(e => e.Name == "Necron").CreateBoss();
        SpellCard nuclearCard = necron.SpellCards[0];
        bool metadataOk = nuclearCard.Name == "焚符「Nuclear Frenzy」"
                          && nuclearCard.HpThreshold == 1.0
                          && nuclearCard.EndHpThreshold == 0.5
                          && nuclearCard.BgStyle == "necron"
                          && nuclearCard.DirectNext;

        necron.Entering = false;
        necron.ArmCombat(0);
        necron.StartSpell(nuclearCard);

        var bullets = new BulletManager();
        for (int f = 0; f < 40 && necron.Stage5Pattern == null; f++)
        {
            necron.Update(dt, bullets, 288, 560);
            bullets.Update(dt, 288, 560);
        }
        bool untinted = true;
        bool onlyRoundOrbs = true;
        bool yellowRedOnly = true;
        bool allAdditiveGlow = true;
        bool sunAligned = true;
        bool sawImplosion = false;
        bool sawShockwave = false;
        bool sawFormationHold = false;
        bool sawBigOrb = false;
        bool sawMediumOrb = false;
        bool sawSmallOrb = false;
        bool sawBounceOrb = false;
        var bounceOrbIds = new HashSet<int>();
        double[] tierSun = new double[3];
        int[] tierPeaks = new int[3];
        int[] lowerFlarePeaks = new int[3];
        double[] probeX = [48.0, 168.0, 288.0, 408.0, 528.0];
        bool[] probeCovered = new bool[probeX.Length];

        // 分三段（HP 92% / 74% / 58%）各推进 420 帧，验证大型太阳梯度、红黄圆弹、超级高亮与全底区覆盖
        double[] targetHpFractions = [0.92, 0.74, 0.58];
        for (int tier = 0; tier < 3; tier++)
        {
            necron.Hp = necron.MaxHp * targetHpFractions[tier];
            for (int f = 0; f < 420; f++)
            {
                necron.Update(dt, bullets, 288, 560);
                bullets.Update(dt, 288, 560);

                if (necron.Stage5Pattern is Stage5Spells.NuclearState nuclear)
                {
                    if (Math.Abs(nuclear.Radius - nuclear.SunRadius * 0.85) > 1e-6 || nuclear.Radius > 194.0)
                        sunAligned = false;
                    if (nuclear.Shockwaves.Count > 0)
                        sawShockwave = true;
                    tierSun[tier] = Math.Max(tierSun[tier], nuclear.BaseRadius);
                }
                else
                {
                    sunAligned = false;
                }

                tierPeaks[tier] = Math.Max(tierPeaks[tier], bullets.EnemyAlive);
                int lowerFlares = 0;
                foreach (BulletEntity b in bullets.EnemyBullets)
                {
                    if (!b.Alive || b.CancelTimer > 0)
                        continue;
                    if (b.SpriteTint != null || b.ModulateAtlasWithColor || b.HasCustomSprite)
                        untinted = false;
                    if (b.Kind is not (BulletKind.Circle or BulletKind.Big or BulletKind.BigOrb))
                        onlyRoundOrbs = false;
                    var rgb = (b.Color.R, b.Color.G, b.Color.B);
                    if (rgb != (255, 232, 48) && rgb != (255, 42, 48))
                        yellowRedOnly = false;
                    if (!b.AdditiveGlow)
                        allAdditiveGlow = false;
                    if (b.Harmless && ((necron.X - b.X) * b.Vx + (necron.Y - b.Y) * b.Vy > 0))
                        sawImplosion = true;
                    if (!b.Harmless && Math.Abs(b.Vx) < 1e-6 && Math.Abs(b.Vy) < 1e-6)
                        sawFormationHold = true;
                    if (b.Kind == BulletKind.BigOrb)
                        sawBigOrb = true;
                    if (b.Kind == BulletKind.Big)
                        sawMediumOrb = true;
                    if (b.Kind == BulletKind.Circle)
                        sawSmallOrb = true;
                    if (b.BounceLeft > 0)
                        bounceOrbIds.Add(b.Id);
                    else if (bounceOrbIds.Contains(b.Id))
                        sawBounceOrb = true;

                    // 仅统计进入下方可移动区域的高速日珥，排除太阳附近摆阵和慢速护卫弹。
                    if (!b.Harmless && b.Kind == BulletKind.Circle && b.MaxSpeed >= 3.0
                        && b.X is >= PlayerState.PlayLeft and <= PlayerState.PlayRight
                        && b.Y is >= 480.0 and <= PlayerState.PlayBottom)
                        lowerFlares++;

                    if (!b.Harmless && Math.Abs(b.Y - 560.0) <= 24.0)
                    {
                        for (int i = 0; i < probeX.Length; i++)
                        {
                            if (Math.Abs(b.X - probeX[i]) <= 36.0)
                                probeCovered[i] = true;
                        }
                    }
                }
                lowerFlarePeaks[tier] = Math.Max(lowerFlarePeaks[tier], lowerFlares);
            }
        }

        // Bomb 消弹安全：在三阶星阵摆形停驻期清屏，确认不会在空气中继续发射或派生
        BossEntity bombNecron = timeline.BossRush.Single(e => e.Name == "Necron").CreateBoss();
        bombNecron.Entering = false;
        bombNecron.Y = bombNecron.TargetY;
        bombNecron.ArmCombat(0);
        bombNecron.StartSpell(bombNecron.SpellCards[0]);
        bombNecron.Hp = bombNecron.MaxHp * 0.58;
        var bombBullets = new BulletManager();
        for (int f = 0; f < 60; f++)
        {
            bombNecron.Update(dt, bombBullets, 288, 560);
            bombBullets.Update(dt, 288, 560);
        }
        int poisedBeforeCancel = bombBullets.EnemyAlive;
        bombBullets.CancelAllEnemyBullets();
        for (int f = 0; f < 60; f++)
            bombBullets.Update(dt, 288, 560);
        bool bombClean = poisedBeforeCancel > 0 && bombBullets.EnemyAlive == 0;

        bool sunEscalated = tierSun[0] < tierSun[1] && tierSun[1] < tierSun[2] && tierSun[2] >= 175.0;
        bool densityEscalated = tierPeaks[0] >= 70 && tierPeaks[0] < tierPeaks[1]
                                && tierPeaks[1] < tierPeaks[2] && tierPeaks[2] <= 260;
        bool fullBottomCoverage = probeCovered.All(hit => hit);

        Check("Necron 新版 Nuclear Frenzy 全红黄圆弹+加法高亮、坍缩冲击波与三阶梯度清晰",
            metadataOk && untinted && onlyRoundOrbs && yellowRedOnly && allAdditiveGlow
            && sunAligned && sunEscalated && densityEscalated
            && sawImplosion && sawShockwave && sawFormationHold
            && sawBigOrb && sawMediumOrb && sawSmallOrb && sawBounceOrb,
            $"meta={metadataOk} untinted={untinted} orbs={onlyRoundOrbs} yr={yellowRedOnly} glow={allAdditiveGlow} sun={sunAligned} sunR={string.Join("/", tierSun)} peaks={string.Join("/", tierPeaks)} impl={sawImplosion} wave={sawShockwave} hold={sawFormationHold} sizes={sawBigOrb}/{sawMediumOrb}/{sawSmallOrb} bounce={sawBounceOrb}");
        Check("Necron Nuclear Frenzy 三个阶段的下方区域均有至少 30 颗日珥圆弹同时在场",
            lowerFlarePeaks.All(peak => peak >= 30),
            $"lowerFlarePeaks={string.Join("/", lowerFlarePeaks)}");
        Check("Necron 新版 Nuclear Frenzy 覆盖全底区且摆形停驻期 Bomb 消弹不派生虚空弹",
            fullBottomCoverage && bombClean,
            $"probes=[{string.Join(",", probeCovered)}] bombClean={bombClean} (poised={poisedBeforeCancel})");
    }

    private static void TestStage5NecronFrenzy()
    {
        StageTimeline timeline = Battle.StagePlan.ForStage(5).Timeline;
        const double dt = 1.0 / 60, deg = Math.PI / 180;
        var boss = StageCatalog.BuildPracticeBoss(timeline.BossRush[^1].CreateBoss, 1);
        boss.Y = boss.TargetY;
        var bullets = new BulletManager { DeferScreenCancel = true };
        int frame = -1;
        bool aimedShots = false;
        void Until(int target)
        {
            while (frame < target)
            {
                double px = frame % 120 < 60 ? 220 : 356;
                bullets.Update(dt, px, 560);
                boss.Update(dt, bullets, px, 560);
                aimedShots |= bullets.EnemyBullets.Any(b => b.Kind is BulletKind.Arrow or BulletKind.Rice);
                bullets.Compact();
                frame++;
            }
        }
        static bool Near(double x, double y) => Math.Abs(x - y) < 1e-6;
        BulletEntity[] Fresh(BulletKind kind) =>
            bullets.EnemyBullets.Where(b => b.Kind == kind && b.Age == 0).ToArray();

        Until(0);
        if (boss.Stage5Pattern is not Stage5Spells.FrenzyState state)
        {
            Check("Necron 终符进入狂暴状态", false);
            return;
        }
        var first = Fresh(BulletKind.Big);
        var embers = Fresh(BulletKind.Dot);
        var atlas = new Assets.BulletAtlas();
        Check("Necron 终符每批 10 枚余烬使用红色小圆点，直径 12、判定半径 2",
            embers.Length == 10 && embers.All(b => Near(b.VisualRadius, 6) && Near(b.CollisionRadius, 2)
                && atlas.PickColorSlot(b.ResolvedSlot, b.Color) is "dot1" or "dot2"));
        boss.TakeDamage(100); // 开符无敌期间不能压圈
        Check("Necron 终符保留 Easy 入口，从圈沿发射 24 枚火球",
            boss.CurrentSpell?.Name == "核爆「Necron's Frenzy」" && boss.X == 288 && boss.Y == 120 &&
            Near(state.Radius, 70.4) && first.Length == 24 && Fresh(BulletKind.Circle).Length == 0 &&
            first.Select((b, i) => Near(b.X, 288 + 70.4 * Math.Cos(i * Math.PI / 12)) &&
                Near(b.Y, 120 + 70.4 * Math.Sin(i * Math.PI / 12)) && Near(b.BaseSpeed, 3)).All(x => x));

        Until(28);
        var second = Fresh(BulletKind.Big);

        const int warningFrames = Stage5Spells.FrenzyState.WarningFrames;
        const int cycle = warningFrames + Stage5Spells.FrenzyState.SweepFrames;
        Until(warningFrames - 1);
        bool warning = Near(state.BeamAngle, 45 * deg) && bullets.EnemyBullets.All(b => b.Kind != BulletKind.Beam);
        Until(warningFrames);
        bool cross = state.Beams.Count == 4 && state.Beams.Select((b, i) =>
            Near(b.Angle, (45 + i * 90) * deg) && b.BeamLength < 10 && !b.Harmless).All(x => x);
        Until(warningFrames + 8);
        bool opening = state.Beams.Count == 4 && Near(state.BeamReach, .5) &&
            BulletManager.HitsPlayer(state.Beams[0], 388, 220, 1.5) &&
            !BulletManager.HitsPlayer(state.Beams[0], 478, 310, 1.5);
        Until(warningFrames + 17);
        Check("Necron 预告 45 帧后沿四个方向逐渐伸长，到达前无远端判定",
            warningFrames == 45 && warning && cross && opening && Near(state.BeamAngle, 45 * deg) &&
            BulletManager.HitsPlayer(state.Beams[0], 478, 310, 1.5));
        Until(94);
        Check("Necron 核爆环每 28 帧错转 17°，火球减速到 1.6，图集保留原色",
            second.Length == 24 && Near(second[0].Angle, 17 * deg) && first.Length == 24 &&
            Near(first[0].Vx, 1.6) && bullets.EnemyBullets.All(b => b.SpriteTint == null && !b.ModulateAtlasWithColor));
        Until(warningFrames + 119);
        bool middle = Near(state.BeamAngle, 15 * deg);
        Until(cycle - 19);
        double x = 288 + 400 * Math.Cos(75 * deg), y = 120 + 400 * Math.Sin(75 * deg);
        Check("Necron 完整展开后只扫 60°，满宽 10px",
            middle && Near(state.BeamAngle, -15 * deg) && state.Beams.Count == 4 &&
            Near(state.Beams[1].CollisionRadius, 5) &&
            BulletManager.HitsPlayer(state.Beams[1], x + 6, y, 1.5) &&
            !BulletManager.HitsPlayer(state.Beams[1], x + 8, y, 1.5));
        Until(cycle - 9);
        bool closing = Near(state.BeamReach, .5) && state.Beams.Count == 4 &&
            !BulletManager.HitsPlayer(state.Beams[1], x, y, 1.5);
        Until(cycle);
        bool off = bullets.EnemyBullets.All(b => b.Kind != BulletKind.Beam);
        Until(cycle + warningFrames);
        bool reversed = state.Beams.Count == 4 && Near(state.Beams[0].Angle, -15 * deg);
        Until(cycle + warningFrames + 119);
        reversed &= Near(state.BeamAngle, 15 * deg);
        bullets.CancelAllEnemyBullets();
        Until(cycle * 2 - 1);
        Check("Necron 终符两轮内均无紫色自机狙箭弹和米弹", !aimedShots);
        Check("Necron 光束熄灭换向，Bomb 消除后同轮不补发",
            closing && off && reversed && Near(state.BeamAngle, 45 * deg) && bullets.EnemyBullets.All(b => b.Kind != BulletKind.Beam));

        bool capped = state.Radius == 165;
        boss.TakeDamage(100);
        boss.TakeDamage(1);
        boss.TakeDamage(0);
        bool hitTicks = Near(state.Radius, 163.5);
        for (int i = 0; i < 160; i++)
            boss.TakeDamage(1);
        Check("Necron 仅按有效命中次数压圈，半径限制 50～165px", capped && hitTicks && state.Radius == 50);
        Until(cycle * 2 + warningFrames);
        bool resumed = state.Beams.Count == 4 && Near(state.Radius, 50 + (warningFrames + 1) * .4);
        boss.TakeDamage(100000);
        Check("Necron 下一轮恢复十字，练习结符清除残留判定",
            resumed && !boss.Alive && boss.Stage5Pattern == null && !bullets.EnemyBullets.Any(b => b.Alive && b.Kind == BulletKind.Beam));
    }

    private static void TestStage2MidBossSpell()
    {
        const double dt = 1.0 / 60.0;

        // 1) 验证二面道中非符（开合磐石织廊）
        BossEntity nonSpellBoss = Battle.StagePlan.ForStage(2).Timeline.CreateMidBoss!.Invoke();
        var nonBullets = new BulletManager();
        nonSpellBoss.Entering = false;
        nonSpellBoss.ArmCombat(0);
        nonSpellBoss.Phase = BossPhase.NonSpell;

        bool nsNativeOnly = true, nsKinds = true;
        bool nsGold = false, nsPoised = false, nsEmerald = false, nsCrimson = false;
        for (int f = 0; f < 360; f++)
        {
            nonSpellBoss.Update(dt, nonBullets, 288, 560);
            nonBullets.Update(dt, 288, 560);
            foreach (BulletEntity b in nonBullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                if (b.SpriteTint != null || b.ModulateAtlasWithColor || b.HasCustomSprite)
                    nsNativeOnly = false;
                if (b.Kind is not (BulletKind.Scale or BulletKind.Arrow))
                    nsKinds = false;
                double spd = Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy);
                var rgb = (b.Color.R, b.Color.G, b.Color.B);
                if (rgb == (248, 212, 64) && spd > 0.2) nsGold = true;
                if (spd < 1e-6 && (rgb == (48, 224, 96) || rgb == (236, 52, 62))) nsPoised = true;
                if (rgb == (48, 224, 96) && spd >= 2.0 && b.Vx > 0.05) nsEmerald = true;
                if (rgb == (236, 52, 62) && spd >= 2.0 && b.Vx < -0.05) nsCrimson = true;
            }
        }
        Check("二面道中非符已切换为原色单主轴开合磐石织廊",
            nsNativeOnly && nsKinds && nsGold && nsPoised && nsEmerald && nsCrimson);

        // 2) 验证二面道中符卡（重砸掀石 · 震地连弹）
        BossEntity protector = Battle.StagePlan.ForStage(2).Timeline.CreateMidBoss!.Invoke();
        var bullets = new BulletManager();
        protector.Entering = false;
        protector.ArmCombat(0);
        protector.StartSpell(protector.SpellCards[0]);

        bool immobileX = true;
        bool untinted = true;
        bool sawRisingEndStone = false;
        bool sawApexGoldShard = false;
        bool sawSeismicHeave = false;
        double[] probeX = { 48.0, 168.0, 288.0, 408.0, 528.0 };
        bool[] probeCovered = new bool[probeX.Length];
        int peakActive = 0;

        for (int f = 0; f < 640; f++)
        {
            protector.Update(dt, bullets, 288, 560);
            bullets.Update(dt, 288, 560);
            peakActive = Math.Max(peakActive, bullets.EnemyAlive);
            if (Math.Abs(protector.TargetX - BossEntity.AreaWidth / 2.0) > 1e-6)
                immobileX = false;

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                if (b.SpriteTint != null || b.ModulateAtlasWithColor)
                    untinted = false;

                var rgb = (b.Color.R, b.Color.G, b.Color.B);
                if (b.HasCustomSprite && b.SpritePath == "backgrounds/stage2/Enchanted_End_Stone.png"
                    && b.Vy < -0.5 && b.Ay > 1.0)
                    sawRisingEndStone = true;
                if (!b.HasCustomSprite && b.SlotOverride == "g02_00"
                    && rgb == (248, 212, 64) && b.Ay > 1.0)
                    sawApexGoldShard = true;
                if (!b.HasCustomSprite && b.SlotOverride == "g02_00"
                    && rgb == (192, 92, 248) && b.Vy < -0.3)
                    sawSeismicHeave = true;

                if (Math.Abs(b.Y - 560.0) <= 24.0)
                {
                    for (int i = 0; i < probeX.Length; i++)
                    {
                        if (Math.Abs(b.X - probeX[i]) <= 32.0)
                            probeCovered[i] = true;
                    }
                }
            }
        }

        // Bomb 消弹安全：在母石尚未到顶点时清屏，确认不会在空气中继续裂出碎石
        bullets.CancelAllEnemyBullets();
        for (int f = 0; f < 50; f++)
            bullets.Update(dt, 288, 560);
        bool cleanCancel = bullets.EnemyAlive == 0;
        bool fullBottomCoverage = probeCovered.All(hit => hit);

        Check("二面道中石符体现不动守卫者、末地石抛射、顶点崩裂与震地二次掀飞且无染色",
            immobileX && untinted && sawRisingEndStone && sawApexGoldShard && sawSeismicHeave,
            $"immobile={immobileX} untinted={untinted} rising={sawRisingEndStone} shard={sawApexGoldShard} heave={sawSeismicHeave}");
        Check("二面道中石符密度适中、覆盖全底区且消弹无残留",
            peakActive is >= 45 and <= 150 && fullBottomCoverage && cleanCancel,
            $"peak={peakActive} probes=[{string.Join(",", probeCovered)}] clean={cleanCancel}");
    }

    private static void TestStage2DragonNonSpells()
    {
        const double dt = 1.0 / 60.0;
        const double playerY = 590.0;

        BossEntity metaBoss = Battle.StagePlan.ForStage(2).Timeline.CreateBoss!.Invoke();
        bool wired = metaBoss.NonSpellFuncs.ContainsKey(0)
                     && metaBoss.NonSpellFuncs.ContainsKey(1)
                     && metaBoss.NonSpellFuncs.ContainsKey(2);

        bool allNativeOnly = true;
        bool allKinematicsOk = true;
        bool allShapeSingle = true;
        bool allFair = true;

        (int Index, int Frames)[] specs = { (0, 2400), (1, 2400), (2, 2400) };
        string summary = string.Empty;

        foreach ((int index, int frames) in specs)
        {
            BossEntity dragon = Battle.StagePlan.ForStage(2).Timeline.CreateBoss!.Invoke();
            var bullets = new BulletManager();
            dragon.Entering = false;
            dragon.ArmCombat(0);
            dragon.CurrentSpellIndex = index;
            dragon.Phase = BossPhase.NonSpell;
            dragon.NonSpellTimer = 0;

            const int positions = 257;
            var reachable = new bool[positions];
            var next = new bool[positions];
            var reachableComfy = new bool[positions];
            var nextComfy = new bool[positions];
            var threatened = new bool[positions];
            reachable[positions / 2] = true;
            reachableComfy[positions / 2] = true;

            bool nativeOnly = true;
            bool shapeOk = true;
            bool sawPrimary = false;
            bool sawSecondary = false;
            double maxSpeedAtPlayer = 0.0;
            int peakActive = 0;

            for (int f = 0; f < frames; f++)
            {
                bullets.Update(dt, 288.0, playerY);
                dragon.Update(dt, bullets, 288.0, playerY);
                bullets.Compact();
                peakActive = Math.Max(peakActive, bullets.EnemyAlive);

                for (int i = 0; i < positions; i++)
                {
                    next[i] = reachable[i] || (i > 0 && reachable[i - 1]) || (i + 1 < positions && reachable[i + 1]);
                    nextComfy[i] = reachableComfy[i] || (i > 0 && reachableComfy[i - 1]) || (i + 1 < positions && reachableComfy[i + 1]);
                }

                foreach (BulletEntity b in bullets.EnemyBullets)
                {
                    if (!b.Alive || b.CancelTimer > 0)
                        continue;

                    if (b.SpriteTint != null || b.ModulateAtlasWithColor || b.HasCustomSprite)
                        nativeOnly = false;

                    switch (index)
                    {
                        case 0:
                            if (b.Kind is not (BulletKind.Scale or BulletKind.Big))
                                shapeOk = false;
                            if (b.Kind == BulletKind.Scale && b.TurnFrames > 0)
                                sawPrimary = true;
                            if (b.Kind == BulletKind.Big && b.SlotOverride == "big24" && b.Brake > 0.0)
                                sawSecondary = true;
                            break;
                        case 1:
                            if (b.Kind is not (BulletKind.Rice or BulletKind.Circle))
                                shapeOk = false;
                            if (b.Kind == BulletKind.Rice && b.SlotOverride == null && b.Accel > 0.0)
                                sawPrimary = true;
                            if (b.Kind == BulletKind.Circle && b.SlotOverride == "g02_00" && b.BounceLeft == 0)
                                sawSecondary = true;
                            break;
                        case 2:
                            if (b.Kind is not (BulletKind.Arrow or BulletKind.Scale))
                                shapeOk = false;
                            if (b.Kind == BulletKind.Arrow && b.TurnFrames > 0)
                                sawPrimary = true;
                            if (b.Kind == BulletKind.Scale && b.SlotOverride == null && b.Color.R == 255 && b.Accel > 0.0)
                                sawSecondary = true;
                            break;
                    }

                    if (Math.Abs(b.Y - playerY) <= b.CollisionRadius + PlayerState.DefaultHitboxRadius + 12.0)
                    {
                        for (int i = 0; i < positions; i++)
                        {
                            if (BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, playerY, PlayerState.DefaultHitboxRadius + 12.0))
                                nextComfy[i] = false;
                        }
                    }

                    if (Math.Abs(b.Y - playerY) > b.CollisionRadius + PlayerState.DefaultHitboxRadius)
                        continue;

                    maxSpeedAtPlayer = Math.Max(maxSpeedAtPlayer, Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy));
                    for (int i = 0; i < positions; i++)
                    {
                        if (!BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, playerY, PlayerState.DefaultHitboxRadius))
                            continue;
                        threatened[i] = true;
                        next[i] = false;
                    }
                }

                (reachable, next) = (next, reachable);
                (reachableComfy, nextComfy) = (nextComfy, reachableComfy);
            }

            bool fullCoverage = threatened.All(hit => hit);
            bool hasPath = reachable.Any(open => open);
            bool hasComfyPath = reachableComfy.Any(open => open);
            bool fair = peakActive is >= 40 and <= 180 && maxSpeedAtPlayer <= 3.2
                        && fullCoverage && hasPath && hasComfyPath;

            allNativeOnly &= nativeOnly;
            allShapeSingle &= shapeOk;
            allKinematicsOk &= sawPrimary && sawSecondary;
            allFair &= fair;
            summary += $" ns{index + 1}(peak={peakActive},spd={maxSpeedAtPlayer:F2},cov={fullCoverage},comfy={hasComfyPath},kin={sawPrimary}/{sawSecondary})";
        }

        // Bomb 消弹安全：二非/三非在定型停顿期清屏后，不得继续在空气中改向加速
        bool CheckBombClean(int index, int cancelAtFrame)
        {
            BossEntity dragon = Battle.StagePlan.ForStage(2).Timeline.CreateBoss!.Invoke();
            var bullets = new BulletManager();
            dragon.Entering = false;
            dragon.ArmCombat(0);
            dragon.CurrentSpellIndex = index;
            dragon.Phase = BossPhase.NonSpell;
            dragon.NonSpellTimer = 0;
            for (int f = 0; f < cancelAtFrame; f++)
            {
                bullets.Update(dt, 288.0, playerY);
                dragon.Update(dt, bullets, 288.0, playerY);
                bullets.Compact();
            }
            bullets.CancelAllEnemyBullets(288.0, playerY);
            for (int f = 0; f < 40; f++)
            {
                bullets.Update(dt, 288.0, playerY);
                bullets.Compact();
            }
            return bullets.EnemyAlive == 0;
        }

        bool bombClean = CheckBombClean(1, 48) && CheckBombClean(2, 106);

        Check("二面末影龙三段非符已接入且保持纯原色图集与单一部分单一弹形",
            wired && allNativeOnly && allShapeSingle && allKinematicsOk,
            $"wired={wired} native={allNativeOnly} shape={allShapeSingle} kin={allKinematicsOk}{summary}");
        Check("二面末影龙三段非符密度适中、无固定安地、留有宽裕低速通路且消弹无残留",
            allFair && bombClean,
            $"fair={allFair} bomb={bombClean}{summary}");
    }

    private static void TestStage2FireballSpell()
    {
        BossEntity dragon = Battle.StagePlan.ForStage(2).Timeline.CreateBoss!.Invoke();
        SpellCard fireSpell = dragon.SpellCards[0];
        bool metadataOk = fireSpell.Name == "燃符「Fireball Barrage」"
                          && fireSpell.BgStyle == "fire";

        var bullets = new BulletManager();
        dragon.Entering = false;
        dragon.ArmCombat(0);
        dragon.StartSpell(fireSpell);

        const double dt = 1.0 / 60.0;
        bool nativeOnly = true;
        bool singleShapePerPart = true;
        bool sawFireballSlot = false;
        bool sawWhiteWarning = false;
        bool sawCurvedCircle = false;
        bool sawFlankMagenta = false;
        bool sawFlankBounced = false;
        bool sawCruiseLeft = false;
        bool sawCruiseRight = false;
        bool sawEmberPaused = false;
        bool sawEmberLaunched = false;
        bool topEntryOnlyInPhase2 = true;
        double[] probeX = { 48.0, 168.0, 288.0, 408.0, 528.0 };
        bool[] probeCovered = new bool[probeX.Length];
        int peakActive = 0;

        for (int f = 0; f < 900; f++)
        {
            dragon.Update(dt, bullets, 288, 560);
            bullets.Update(dt, 288, 560);
            peakActive = Math.Max(peakActive, bullets.EnemyAlive);

            int spellTimer = fireSpell.Timer;
            int cycle = Math.Max(0, spellTimer - 1) % 720;
            int phase = cycle / 360;
            if (phase == 1)
            {
                if (dragon.X < 130.0)
                    sawCruiseLeft = true;
                if (dragon.X > BossEntity.AreaWidth - 130.0)
                    sawCruiseRight = true;
            }

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                if (b.SpriteTint != null || b.ModulateAtlasWithColor || b.HasCustomSprite)
                    nativeOnly = false;
                if (b.Kind is not (BulletKind.Big or BulletKind.Circle or BulletKind.Arrow))
                    singleShapePerPart = false;
                if (b.SlotOverride == "big24")
                    sawFireballSlot = true;

                var rgb = (b.Color.R, b.Color.G, b.Color.B);
                if (b.Kind == BulletKind.Big && rgb == (255, 252, 230))
                    sawWhiteWarning = true;
                if (b.Kind == BulletKind.Circle && b.TurnFrames > 0)
                    sawCurvedCircle = true;
                if (b.Kind == BulletKind.Big && rgb == (244, 68, 212))
                {
                    if (b.BounceLeft == 1)
                        sawFlankMagenta = true;
                    else if (b.BounceLeft == 0)
                        sawFlankBounced = true;
                }

                if (b.Kind == BulletKind.Arrow)
                {
                    double spd = Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy);
                    if (spd < 1e-6 && rgb == (255, 92, 28))
                        sawEmberPaused = true;
                    if (spd >= 2.0 && b.Vy > 0.5)
                        sawEmberLaunched = true;
                }

                if (phase == 1 && b.Kind == BulletKind.Big && b.Age == 1 && b.Y >= 10.0)
                    topEntryOnlyInPhase2 = false;

                if (Math.Abs(b.Y - 560.0) <= 22.0)
                {
                    for (int i = 0; i < probeX.Length; i++)
                    {
                        if (Math.Abs(b.X - probeX[i]) <= 28.0)
                            probeCovered[i] = true;
                    }
                }
            }
        }

        bool fullBottomCoverage = probeCovered.All(hit => hit);
        Check("二面末影龙一符元数据、纯原色图集与两幕运动学完整",
            metadataOk && nativeOnly && singleShapePerPart && sawFireballSlot && sawWhiteWarning
            && sawCurvedCircle && sawFlankMagenta && sawFlankBounced
            && sawCruiseLeft && sawCruiseRight && sawEmberPaused && sawEmberLaunched
            && topEntryOnlyInPhase2,
            $"meta={metadataOk} native={nativeOnly} shape={singleShapePerPart} slot={sawFireballSlot} warn={sawWhiteWarning} "
            + $"curve={sawCurvedCircle} flank={sawFlankMagenta}/{sawFlankBounced} "
            + $"cruise={sawCruiseLeft}/{sawCruiseRight} ember={sawEmberPaused}/{sawEmberLaunched} top={topEntryOnlyInPhase2}");
        Check("二面末影龙一符密度适中且底部无固定安地",
            peakActive is >= 45 and <= 260 && fullBottomCoverage,
            $"peak={peakActive} probes=[{string.Join(",", probeCovered)}]");

        bool CheckBombClean(int targetTimer)
        {
            BossEntity bombDragon = Battle.StagePlan.ForStage(2).Timeline.CreateBoss!.Invoke();
            var bombBullets = new BulletManager();
            bombDragon.Entering = false;
            bombDragon.ArmCombat(0);
            bombDragon.StartSpell(bombDragon.SpellCards[0]);
            while ((bombDragon.CurrentSpell?.Timer ?? 0) < targetTimer)
            {
                bombDragon.Update(dt, bombBullets, 288, 560);
                bombBullets.Update(dt, 288, 560);
            }
            bombBullets.CancelAllEnemyBullets(288, 560);
            for (int f = 0; f < 40; f++)
                bombBullets.Update(dt, 288, 560);
            return bombBullets.EnemyAlive == 0;
        }

        bool cleanPhase1 = CheckBombClean(92);
        bool cleanPhase2 = CheckBombClean(445);
        Check("二面末影龙一符两幕 Bomb 消弹后均无空气派生",
            cleanPhase1 && cleanPhase2,
            $"cleanPhase1={cleanPhase1} cleanPhase2={cleanPhase2}");
    }

    private static void TestStage2CrystalSpell()
    {
        BossEntity dragon = Battle.StagePlan.ForStage(2).Timeline.CreateBoss!.Invoke();
        SpellCard crystalSpell = dragon.SpellCards[1];
        bool metadataOk = crystalSpell.Name == "晶符「End Crystal Resonance」"
                          && crystalSpell.BgStyle == "crystal"
                          && crystalSpell.AutoBreakFrames == null;

        var bullets = new BulletManager();
        dragon.Entering = false;
        dragon.ArmCombat(0);
        dragon.StartSpell(crystalSpell);

        const double dt = 1.0 / 60.0;
        bool nativeOnly = true;
        bool sawAnchor = false;
        bool sawWarning = false;
        bool sawLaser = false;
        bool sawCurvedBlade = false;
        int burstCircleCount = 0;
        var burstBrakeFloors = new HashSet<int>();
        bool sawLegacyShards = false;
        double[] probeX = { 48.0, 168.0, 288.0, 408.0, 528.0 };
        bool[] probeCovered = new bool[probeX.Length];
        int peakActive = 0;

        for (int f = 0; f < 720; f++)
        {
            dragon.Update(dt, bullets, 288, 560);
            bullets.Update(dt, 288, 560);
            peakActive = Math.Max(peakActive, bullets.EnemyAlive);

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;
                if (b.SpriteTint != null || b.ModulateAtlasWithColor || b.HasCustomSprite)
                    nativeOnly = false;
                if (b.SlotOverride == "star0")
                    sawAnchor = true;
                if (b.Harmless)
                    sawWarning = true;
                if (b.Kind == BulletKind.Laser)
                    sawLaser = true;
                if (b.TurnFrames > 0)
                    sawCurvedBlade = true;
                if (b.Kind is BulletKind.Knife or BulletKind.Arrow)
                    sawLegacyShards = true;
                if (!b.Harmless && b.Kind == BulletKind.Circle && b.Brake > 0 && b.BrakeFloor > 0)
                {
                    burstCircleCount++;
                    burstBrakeFloors.Add((int)Math.Round(b.BrakeFloor * 100));
                }

                if (!b.Harmless && Math.Abs(b.Y - 560.0) <= 22.0)
                {
                    for (int i = 0; i < probeX.Length; i++)
                    {
                        if (Math.Abs(b.X - probeX[i]) <= 28.0)
                            probeCovered[i] = true;
                    }
                }
            }
        }

        bool sawDifferentialRings = burstCircleCount >= 18 && burstBrakeFloors.Count >= 5;
        bool fullBottomCoverage = probeCovered.All(hit => hit);
        Check("二面末影龙二符元数据、纯原色图集与多圈差速圆弹爆裂完整",
            metadataOk && nativeOnly && sawAnchor && sawWarning && sawLaser
            && sawCurvedBlade && sawDifferentialRings && !sawLegacyShards,
            $"burstCount={burstCircleCount} tiers={burstBrakeFloors.Count} legacy={sawLegacyShards}");
        Check("二面末影龙二符密度适中且底部无固定安地",
            peakActive is >= 120 and <= 640 && fullBottomCoverage,
            $"peak={peakActive} probes=[{string.Join(",", probeCovered)}]");

        // Bomb 消弹安全测试：蓄能期清弹后，已消水晶不得继续触发激光或衍生弹
        BossEntity bombDragon = Battle.StagePlan.ForStage(2).Timeline.CreateBoss!.Invoke();
        var bombBullets = new BulletManager();
        bombDragon.Entering = false;
        bombDragon.ArmCombat(0);
        bombDragon.StartSpell(bombDragon.SpellCards[1]);
        while ((bombDragon.CurrentSpell?.Timer ?? 0) < 80)
        {
            bombDragon.Update(dt, bombBullets, 288, 560);
            bombBullets.Update(dt, 288, 560);
        }
        bombBullets.CancelAllEnemyBullets(288, 560);

        bool leakedAfterCancel = false;
        for (int f = 0; f < 100; f++)
        {
            bombDragon.Update(dt, bombBullets, 288, 560);
            bombBullets.Update(dt, 288, 560);
            foreach (BulletEntity b in bombBullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0 || b.Harmless)
                    continue;
                if (b.Kind == BulletKind.Laser || b.TurnFrames > 0 || b.Kind == BulletKind.Circle)
                    leakedAfterCancel = true;
            }
        }

        // 结符无残留测试：预警期结符不得留下无害预警弹
        BossEntity endDragon = Battle.StagePlan.ForStage(2).Timeline.CreateBoss!.Invoke();
        var endBullets = new BulletManager();
        endDragon.Entering = false;
        endDragon.ArmCombat(0);
        endDragon.StartSpell(endDragon.SpellCards[1]);
        while ((endDragon.CurrentSpell?.Timer ?? 0) < 84)
        {
            endDragon.Update(dt, endBullets, 288, 560);
            endBullets.Update(dt, 288, 560);
        }
        endDragon.EndSpell();
        bool noHarmlessLeak = endBullets.EnemyBullets.All(b => !b.Alive || !b.Harmless);

        Check("二面末影龙二符 Bomb 消弹不空气派生且结符无预警弹残留",
            !leakedAfterCancel && noHarmlessLeak,
            $"leaked={leakedAfterCancel} noHarmlessLeak={noHarmlessLeak}");
    }

    private static void TestStage2DragonWings()
    {
        BossEntity dragon = StageCatalog2.Stage2().CreateBoss!.Invoke();
        var bullets = new BulletManager();
        dragon.Entering = false;
        dragon.ArmCombat(0);
        dragon.CurrentSpellIndex = 2;
        dragon.StartSpell();
        SpellCard spell = dragon.SpellCards[2];
        const double dt = 1.0 / 60;
        const int beat = Stage2Spells.WingBeat;
        void Step()
        {
            bullets.Update(dt, 288, 590);
            dragon.Update(dt, bullets, 288, 590);
            bullets.Compact();
        }

        // 弓手保持低速，仅横移。逐帧保留从上一帧可达且未中弹的位置，同时验证 +12px 宽裕穿行通道。
        const int positions = 257; // x = 32..544，每帧 2px
        var reachable = new bool[positions];
        var next = new bool[positions];
        var reachableComfy = new bool[positions];
        var nextComfy = new bool[positions];
        var threatened = new bool[positions];
        reachable[positions / 2] = true;
        reachableComfy[positions / 2] = true;
        bool formed = false, original = true, weaving = false;
        double maxSpeedAtPlayer = 0.0;
        int maxActiveBullets = 0;
        int[] firstDive = new int[3];
        for (int frame = 0; frame < 8 * beat; frame++)
        {
            Step();
            maxActiveBullets = Math.Max(maxActiveBullets, bullets.EnemyBullets.Count);
            for (int i = 0; i < positions; i++)
            {
                next[i] = reachable[i] || (i > 0 && reachable[i - 1]) || (i + 1 < positions && reachable[i + 1]);
                nextComfy[i] = reachableComfy[i] || (i > 0 && reachableComfy[i - 1]) || (i + 1 < positions && reachableComfy[i + 1]);
            }

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                original &= !b.HasCustomSprite && b.SpriteTint == null && !b.ModulateAtlasWithColor;
                weaving |= b.Kind == BulletKind.Circle && Math.Abs(b.TurnRate) > 0.01;
                if (b.Kind == BulletKind.Scale && b.TurnFrames > 0 && spell.Timer % beat == 85)
                    firstDive[spell.Timer / beat % 3] |= b.X < 288 ? 1 : 2;
                if (Math.Abs(b.Y - 590) <= b.CollisionRadius + PlayerState.DefaultHitboxRadius + 12.0)
                {
                    for (int i = 0; i < positions; i++)
                    {
                        if (BulletManager.HitsPlayer(b, 32 + 2 * i, 590, PlayerState.DefaultHitboxRadius + 12.0))
                            nextComfy[i] = false;
                    }
                }
                if (Math.Abs(b.Y - 590) > b.CollisionRadius + PlayerState.DefaultHitboxRadius)
                    continue;
                maxSpeedAtPlayer = Math.Max(maxSpeedAtPlayer, Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy));
                for (int i = 0; i < positions; i++)
                {
                    if (!BulletManager.HitsPlayer(b, 32 + 2 * i, 590, PlayerState.DefaultHitboxRadius))
                        continue;
                    threatened[i] = true;
                    next[i] = false;
                }
            }
            (reachable, next) = (next, reachable);
            (reachableComfy, nextComfy) = (nextComfy, reachableComfy);
            if (spell.Timer == 50)
            {
                var wings = bullets.EnemyBullets.Where(b => b.Kind == BulletKind.Scale).ToArray();
                formed = wings.Any(b => b.X < 32) && wings.Any(b => b.X > 544)
                    && wings.All(b => Math.Abs(b.Vx) + Math.Abs(b.Vy) < 1e-6);
            }
        }
        Check("末影龙三符原色鳞弹定翼、左右领飞后合拍，青玉走弯道",
            original && formed && weaving && firstDive.SequenceEqual(new[] { 1, 2, 3 }));
        Check("末影龙三符弓手起始高度无固定安地，低速横移有通路",
            threatened.All(hit => hit) && reachable.Any(open => open));
        Check("末影龙三符弹速与密度合理，留有宽裕低速穿行空间",
            reachableComfy.Any(open => open) && maxSpeedAtPlayer <= 2.8 && maxActiveBullets <= 150,
            $"comfy={reachableComfy.Count(open => open)} maxSpd={maxSpeedAtPlayer:F2} maxBullets={maxActiveBullets}");

        // 在变色预警期间消弹，继续推进到本应下扑的时刻。
        for (int i = 0; i < beat && spell.Timer % beat != 70; i++)
            Step();
        bullets.CancelAllEnemyBullets();
        for (int i = 0; i < 40; i++)
            Step();
        bool cleared = !bullets.EnemyBullets.Any(b => b.Kind == BulletKind.Scale);
        dragon.EndSpell();
        for (int i = 0; i < 32; i++)
            bullets.Update(dt, 288, 590);
        Check("末影龙三符 Bomb 后无残翼下扑，结符后无残弹",
            cleared && bullets.EnemyBullets.All(b => !b.Alive));
    }

    private static void TestStage3Bosses()
    {
        PracticeEntry[] entries = PracticeCatalog.Entries.Where(entry => entry.StageNum == 3).ToArray();
        Check("第三面两位 Boss 的六张符卡可练习",
            entries.Length == 2 && entries[0].Cards.Count == 1 && entries[1].Cards.Count == 5);
        if (entries.Length != 2 || entries[0].Cards.Count != 1 || entries[1].Cards.Count != 5)
            return;

        Battle.StagePlan watcher = Battle.StagePlan.ForPractice(PracticeCatalog.MakeInfo(entries[0], 0));
        Check("The Watcher 练习使用道中立绘",
            watcher.Timeline.BossSprite == watcher.Timeline.MidBossSprite
            && watcher.Timeline.CreateBoss?.Invoke().Name == "The Watcher");
        BossEntity balloon = Battle.StagePlan.ForPractice(PracticeCatalog.MakeInfo(entries[1], 3))
            .Timeline.CreateBoss!.Invoke();
        BossEntity showtime = Battle.StagePlan.ForPractice(PracticeCatalog.MakeInfo(entries[1], 4))
            .Timeline.CreateBoss!.Invoke();
        Check("Bonzo 二阶段练习使用复活后的血量",
            balloon.MaxHp == 10000 && balloon.Hp == balloon.MaxHp &&
            showtime.MaxHp == 10000 && showtime.Hp == 4000 && showtime.IsLastSpellActive());

        BossEntity bonzo = Battle.StagePlan.ForStage(3).Timeline.CreateBoss!.Invoke();
        var bullets = new BulletManager();
        bonzo.Entering = false;
        bonzo.CurrentSpellIndex = 2;
        bonzo.StartSpell(bonzo.SpellCards[2]);
        bonzo.EndSpell();
        bonzo.HoldCombat();
        bonzo.Update(1.0 / 60, bullets, 288, 560);
        Check("Bonzo 复活对白暂停倒计时",
            bonzo.Phase == BossPhase.Reviving && bonzo.ReviveTimer == bonzo.ReviveDuration);

        bonzo.ArmCombat(0);
        for (int i = 0; i < bonzo.ReviveDuration; i++)
            bonzo.Update(1.0 / 60, bullets, 288, 560);
        Check("Bonzo 复活后以满血直接进入气符",
            bonzo.Phase == BossPhase.Spell && bonzo.CurrentSpell == bonzo.SpellCards[3] && bonzo.Hp == balloon.Hp);

        // 3 面与 5 面 The Watcher 符卡独立性、视觉与消弹安全验证
        BossEntity watcher3 = Battle.StagePlan.ForStage(3).Timeline.CreateMidBoss!.Invoke();
        BossEntity watcher5 = Battle.StagePlan.ForStage(5).Timeline.BossRush
            .Single(e => e.Name == "The Watcher").CreateBoss();
        Check("3面与5面 Watcher 使用两张不同的符卡",
            watcher3.SpellCards.Count == 1 && watcher5.SpellCards.Count == 1
            && watcher3.SpellCards[0].Name != watcher5.SpellCards[0].Name
            && watcher3.SpellCards[0].Pattern != watcher5.SpellCards[0].Pattern);

        const double dt = 1.0 / 60;
        var w3Bullets = new BulletManager();
        watcher3.Entering = false;
        watcher3.ArmCombat(0);
        watcher3.StartSpell(watcher3.SpellCards[0]);
        bool w3Pedestals = false, w3Telegraph = false, w3Untinted = true;
        for (int f = 0; f < 380; f++)
        {
            watcher3.Update(dt, w3Bullets, 288, 560);
            w3Bullets.Update(dt, 288, 560);
            if (Stage3Spells.ExhibitionFx(watcher3) is { } fx3)
            {
                w3Pedestals |= fx3.Pedestals.Count == 4;
                w3Telegraph |= fx3.Telegraphs.Count > 0 || fx3.FoldHints.Count > 0;
            }
            foreach (BulletEntity b in w3Bullets.EnemyBullets)
                if (b.SpriteTint != null || b.ModulateAtlasWithColor)
                    w3Untinted = false;
        }
        w3Bullets.CancelAllEnemyBullets();
        watcher3.Update(dt, w3Bullets, 288, 560);
        Check("3面 Watcher 展符生成画廊座台、预警且原色无染色",
            w3Pedestals && w3Telegraph && w3Untinted && w3Bullets.EnemyBullets.Count > 0);

        var w5Bullets = new BulletManager();
        watcher5.Entering = false;
        watcher5.ArmCombat(0);
        watcher5.StartSpell(watcher5.SpellCards[0]);
        bool w5Iris = false, w5PupilOrb = false, w5Refracted = false, w5Amber = false, w5CyanTear = false, w5BlinkKnife = false, w5Untinted = true;
        for (int f = 0; f < 460; f++)
        {
            watcher5.Update(dt, w5Bullets, 288, 560);
            w5Bullets.Update(dt, 288, 560);
            var fx5 = Stage5Spells.AbyssalIrisFx(watcher5);
            if (fx5 is { Radius: > 100 })
                w5Iris = true;
            foreach (BulletEntity b in w5Bullets.EnemyBullets)
            {
                if (!b.Alive)
                    continue;
                var rgb = (b.Color.R, b.Color.G, b.Color.B);
                if (b.Kind == BulletKind.BigOrb && b.Harmless)
                    w5PupilOrb = true;
                if (!b.Harmless && rgb == (48, 224, 96) && Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy) < 1.35)
                    w5Refracted = true;
                if (!b.Harmless && rgb == (248, 176, 42))
                    w5Amber = true;
                if (!b.Harmless && rgb == (46, 224, 240))
                    w5CyanTear = true;
                if (!b.Harmless && b.Kind == BulletKind.Knife && rgb == (242, 240, 236))
                    w5BlinkKnife = true;
                if (b.SpriteTint != null || b.ModulateAtlasWithColor)
                    w5Untinted = false;
            }
        }
        w5Bullets.CancelAllEnemyBullets();
        watcher5.Update(dt, w5Bullets, 288, 560);
        watcher5.ClearSpellEffects();
        bool w5ConstructCleared = w5Bullets.EnemyBullets.All(b => !b.Alive || !b.Harmless);
        Check("5面 Watcher 瞳界符以弹幕拼合巨瞳并触发折射、眨眼骨刃、泪弹迸发与清场回收",
            w5Iris && w5PupilOrb && w5Refracted && w5Amber && w5CyanTear && w5BlinkKnife && w5Untinted && w5ConstructCleared,
            $"虹膜={w5Iris} 瞳孔={w5PupilOrb} 折射={w5Refracted} 琥珀={w5Amber} 泪弹={w5CyanTear} " +
            $"骨刃={w5BlinkKnife} 原色={w5Untinted} 清场={w5ConstructCleared}");
    }

    private static void TestStage4()
    {
        StageTimeline timeline = Battle.StagePlan.ForStage(4).Timeline;
        var enemies = new EnemyManager();
        var director = new StageDirector(timeline);
        director.Start(enemies);
        Check("第四面加载东方原作道中：42s+ 前半高密波次与无对话中 Boss",
            timeline.StageNum == 4 && timeline.MidBossFrame == StageCatalog4.ScarfFrame &&
            timeline.SkipMidBossDialogue && enemies.TimedWaves.Count > 40);

        var afterScarf = new EnemyManager();
        EnemyWave[] post = timeline.BuildPostWaves(afterScarf, 8000);
        Check("第四面 Scarf 退场后按相对帧生成后半高密波次",
            timeline.PostMidBossMinDuration == StageCatalog4.PostStageDurationFrames && post.Length > 20 &&
            afterScarf.TimedWaves[0].StartTime == 8090);
        var resetWaves = new EnemyManager();
        director.Start(resetWaves);
        Check("第四面重建波次时生成独立敌人",
            resetWaves.TimedWaves.Count == enemies.TimedWaves.Count &&
            !ReferenceEquals(enemies.TimedWaves[0].Wave.Enemies[0], resetWaves.TimedWaves[0].Wave.Enemies[0]));

        var bullets = new BulletManager();
        var skeletor = new SkeletorEnemy(200, 120, MovePattern.Strafe);
        bool soulKilled = skeletor.TakeDamage(200);
        skeletor.EmitTransformationBurst(bullets);
        Check("Skeletor 初次击倒变身并释放两圈弹幕",
            !soulKilled && skeletor.Alive && skeletor.Hp == 260 && bullets.EnemyBullets.Count == 26 &&
            skeletor.SpriteSetName == "stage4/skeletor" && skeletor.TakeDamage(520));

        PracticeEntry[] entries = PracticeCatalog.Entries.Where(entry => entry.StageNum == 4).ToArray();
        bool hasCards = entries.Length == 2 && entries[0].Cards.Count == 1 && entries[1].Cards.Count == 4;
        Check("第四面五张符卡可分别练习", hasCards);
        if (!hasCards)
            return;

        const double dt = 1.0 / 60;
        BossEntity scarf = Battle.StagePlan.ForPractice(PracticeCatalog.MakeInfo(entries[0], 0)).Timeline.CreateBoss!.Invoke();
        bullets = new BulletManager();
        for (int i = 0; i < 360; i++)
        {
            bullets.Update(dt, 288, 560);
            scarf.Update(dt, bullets, 288, 560);
        }
        Check("亡灵小队四名成员登场、两名主攻并发弹",
            scarf.Stage4Pattern?.Squad is { } squad && squad.Members.Count(member => member.Active) == 2 &&
            bullets.EnemyBullets.Any(bullet => bullet.Alive && !bullet.Harmless));

        BossEntity army = Battle.StagePlan.ForPractice(PracticeCatalog.MakeInfo(entries[1], 0)).Timeline.CreateBoss!.Invoke();
        bullets = new BulletManager();
        for (int i = 0; i < 120; i++)
            army.Update(dt, bullets, 288, 560);
        Stage4Spells.Soldier? soldier = army.Stage4Pattern?.Army?.FirstOrDefault();
        double hp = army.Hp;
        var armyCollision = new CollisionSystem();
        if (soldier != null)
        {
            bullets.AddPlayerBullet(new BulletEntity(soldier.X, soldier.Y, 0, 0) { Damage = 60 });
            armyCollision.ResolvePlayerBullets(bullets, Stage4Spells.ActiveTerracottaTargets(army).ToList());
            army.Update(dt, bullets, 288, 560);
        }
        Check("兵符角斗场 20 兵与双石像走标准碰撞并触发受击特效，击倒兵马俑可削减 Sadan 血量",
            army.Stage4Pattern?.Army?.Length == 20 && army.Stage4Pattern?.Golems?.Length == 2 &&
            soldier?.Phase == Stage4Spells.SoldierPhase.Down && army.Hp == hp - 100 &&
            armyCollision.HitFx.Count > 0);

        BossEntity giantBoss = Battle.StagePlan.ForPractice(PracticeCatalog.MakeInfo(entries[1], 1)).Timeline.CreateBoss!.Invoke();
        bullets = new BulletManager();
        var clearedGiants = new List<string>();
        int maxSimultaneousTargets = 0;
        int lassoedCount = 0;
        int scannedCount = 0;
        for (int i = 0; i < 1800 && giantBoss.Alive; i++)
        {
            bullets.Update(dt, 288, 560);
            giantBoss.Update(dt, bullets, 288, 560);
            Stage4Spells.Giants? state = giantBoss.Stage4Pattern?.Giants;
            if (state?.Phase == Stage4Spells.GiantPhase.Attack)
            {
                maxSimultaneousTargets = Math.Max(maxSimultaneousTargets, Stage4Spells.ActiveGiantTargets(giantBoss).Count());
                lassoedCount = Math.Max(lassoedCount, state.LassoedCount);
                scannedCount = Math.Max(scannedCount, state.ScannedCount);

                if (state.Age >= 180 && Stage4Spells.CurrentGiantTarget(giantBoss) is { } nextGiant)
                {
                    clearedGiants.Add(nextGiant.Label);
                    nextGiant.TakeDamage(1500);
                }
            }
        }
        Check("巨符四名先驱巨人同台并通过遗物域改写深坑弹道，击破全部后可结束练习",
            maxSimultaneousTargets == 4 && lassoedCount > 0 && scannedCount > 0 &&
            clearedGiants.Count == 4 && !giantBoss.Alive && giantBoss.Hp == 12000,
            $"同台={maxSimultaneousTargets} 套索={lassoedCount} 扫描={scannedCount} 击破={string.Join(",", clearedGiants)} HP={giantBoss.Hp}");

        BossEntity giantOne = Battle.StagePlan.ForPractice(PracticeCatalog.MakeInfo(entries[1], 2)).Timeline.CreateBoss!.Invoke();
        bullets = new BulletManager();
        var giantOneKinds = new HashSet<BulletKind>();
        var giantOneColors = new HashSet<(byte R, byte G, byte B)>();
        bool giantOneUntinted = true;
        for (int i = 0; i < 360; i++)
        {
            bullets.Update(dt, 288, 560);
            giantOne.Update(dt, bullets, 288, 560);
            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.Harmless)
                    continue;
                giantOneKinds.Add(b.Kind);
                giantOneColors.Add((b.Color.R, b.Color.G, b.Color.B));
                if (b.SpriteTint != null || b.ModulateAtlasWithColor)
                    giantOneUntinted = false;
            }
        }
        Check("王符化身为 The Giant One 演绎冰青巨剑斩痕与坠剑碎爆金鳞，原色双色且本体可以直接命中",
            giantOne.Stage4Pattern?.Giants is { Roster.Length: 0 } &&
            !Stage4Spells.UsesGiantTargets(giantOne) &&
            giantOneUntinted &&
            giantOneColors.Count == 2 &&
            giantOneKinds.Count == 3 &&
            giantOneKinds.Contains(BulletKind.Knife) &&
            giantOneKinds.Contains(BulletKind.Rice) &&
            giantOneKinds.Contains(BulletKind.Scale));

        BossEntity bridge = Battle.StagePlan.ForPractice(PracticeCatalog.MakeInfo(entries[1], 3)).Timeline.CreateBoss!.Invoke();
        bullets = new BulletManager();
        for (int i = 0; i < 120 && bridge.Stage4Pattern == null; i++)
            bridge.Update(dt, bullets, 288, 560);
        Check("终符首帧生成 2520 发上升弹，25 秒倒计时",
            bridge.IsTimeSpellActive() && bridge.TimeSpellSecondsLeft() == 25 && bullets.EnemyBullets.Count == 2520 &&
            bridge.Stage4Pattern?.DarknessFront is { } front && Math.Abs(front - 669.7022222222) < 1e-6);
        for (int i = 1; i < Stage4Spells.BridgeDuration; i++)
        {
            bullets.Update(dt, 288, 560);
            bridge.Update(dt, bullets, 288, 560);
        }
        Check("终符计时归零后击破并清理黑暗遮罩", !bridge.Alive && bridge.Stage4Pattern == null);
    }

    private static void Check(string name, bool ok, string detail = "",
        [CallerArgumentExpression(nameof(ok))] string condition = "",
        [CallerMemberName] string test = "", [CallerLineNumber] int line = 0)
    {
        if (ok)
        {
            _pass++;
            GD.Print($"  [PASS] {name}");
        }
        else
        {
            _fail++;
            GD.PrintErr($"  [FAIL] {test} L{line} {name} — {condition}" +
                        (detail.Length > 0 ? $" | {detail}" : ""));
        }
    }

    private static void TestAudioMusicLoop(GameRoot root)
    {
        GD.Print("-- 音频无缝循环 --");
        try
        {
            Check("音频服务已初始化", root.Audio.Available);

            Check("单曲循环 1_1.wav 播放成功", root.Audio.PlayMusic("sounds/musics/1_1.wav"));
            var single = root.Audio.CurrentMusicStream as AudioStreamWav;
            Check("单曲循环 1_1.wav 为正向全曲循环",
                single != null &&
                single.LoopMode == AudioStreamWav.LoopModeEnum.Forward &&
                single.LoopBegin == 0 &&
                single.LoopEnd == 5745100 &&
                !root.Audio.HasPendingMusicLoop,
                single == null ? "null" : $"mode={single.LoopMode} begin={single.LoopBegin} end={single.LoopEnd}");

            root.Audio.PlayMusicSequence("sounds/musics/4_2.wav", "sounds/musics/4_2.wav");
            var sameFile = root.Audio.CurrentMusicStream as AudioStreamWav;
            Check("同文件序列 4_2.wav 直接走单轨正向循环",
                sameFile != null &&
                sameFile.LoopMode == AudioStreamWav.LoopModeEnum.Forward &&
                sameFile.LoopBegin == 0 &&
                sameFile.LoopEnd == 4607152 &&
                !root.Audio.HasPendingMusicLoop,
                sameFile == null ? "null" : $"mode={sameFile.LoopMode} begin={sameFile.LoopBegin} end={sameFile.LoopEnd}");

            root.Audio.PreloadMusicSequence("sounds/musics/1_2_start.wav", "sounds/musics/1_2_loop.wav");
            Check("预载序列 1_2_start -> 1_2_loop 已进入缓存",
                root.Audio.IsMusicSequenceCached("sounds/musics/1_2_start.wav", "sounds/musics/1_2_loop.wav"));

            root.Audio.PlayMusicSequence("sounds/musics/1_2_start.wav", "sounds/musics/1_2_loop.wav");
            var stitched = root.Audio.CurrentMusicStream as AudioStreamWav;
            const int expectedBegin = 4498200;
            const int expectedEnd = 4498200 + 4299061;
            double expectedLen = expectedEnd / 44100.0;
            Check("拼接序列 1_2_start -> 1_2_loop 单轨采样级循环配置正确",
                stitched != null &&
                stitched.LoopMode == AudioStreamWav.LoopModeEnum.Forward &&
                stitched.LoopBegin == expectedBegin &&
                stitched.LoopEnd == expectedEnd &&
                stitched.MixRate == 44100 &&
                stitched.Stereo &&
                !root.Audio.HasPendingMusicLoop &&
                Math.Abs(stitched.GetLength() - expectedLen) < 0.01,
                stitched == null
                    ? "null"
                    : $"mode={stitched.LoopMode} begin={stitched.LoopBegin} end={stitched.LoopEnd} rate={stitched.MixRate} stereo={stitched.Stereo} len={stitched.GetLength():0.000}s pending={root.Audio.HasPendingMusicLoop}");

            string musicDir = Assets.AssetLibrary.Path("sounds/musics");
            string[] wavFiles = System.IO.Directory.GetFiles(musicDir, "*.wav");
            Array.Sort(wavFiles, StringComparer.OrdinalIgnoreCase);
            bool allValid = wavFiles.Length == 18;
            string bad = string.Empty;
            foreach (string path in wavFiles)
            {
                if (!WavPcmReader.TryReadPcm16File(path, out WavPcmHeader h) || h.FrameCount <= 0)
                {
                    allValid = false;
                    bad = System.IO.Path.GetFileName(path);
                    break;
                }
            }
            Check("全部 18 个音乐 WAV 均能解析为有效 PCM16", allValid, $"count={wavFiles.Length} bad={bad}");

            StageTimeline s6 = StageCatalog6.Stage6();
            Check("6 面道中 BgmLoop 已接入 6_1_loop.wav", s6.BgmLoop == "sounds/musics/6_1_loop.wav",
                $"bgm={s6.Bgm} loop={s6.BgmLoop}");
            root.Audio.PlayMusicSequence(s6.Bgm, s6.BgmLoop!);
            var s6Stream = root.Audio.CurrentMusicStream as AudioStreamWav;
            Check("6 面道中 6_1_start -> 6_1_loop 拼接循环配置正确",
                s6Stream != null &&
                s6Stream.LoopMode == AudioStreamWav.LoopModeEnum.Forward &&
                s6Stream.LoopBegin == 3099600 &&
                s6Stream.LoopEnd == 4914000 &&
                !root.Audio.HasPendingMusicLoop,
                s6Stream == null
                    ? "null"
                    : $"mode={s6Stream.LoopMode} begin={s6Stream.LoopBegin} end={s6Stream.LoopEnd} pending={root.Audio.HasPendingMusicLoop}");
        }
        finally
        {
            root.Audio.StopMusic();
        }
    }

    private static void TestConfig(GameRoot root)
    {
        Check("启动配置已正确加载", root.ConfigError.Length == 0, root.ConfigError);
        GD.Print($"  当前生效配置：{(root.ConfigPath.Length == 0 ? "内存默认值" : root.ConfigPath)}");
        GD.Print($"    music={root.Config.MusicVolume:0.###} sfx={root.Config.SfxVolume:0.###} " +
                 $"speed={root.Config.GameSpeed:0.##} res={root.Config.ResolutionIndex} " +
                 $"scale={root.Config.ScaleMode} boss_art={root.Config.BossArt} " +
                 $"char={root.Config.PlayerCharacter} fullscreen={root.Config.Fullscreen}");
        if (root.ConfigError.Length > 0)
            GD.Print($"    （读取告警：{root.ConfigError}）");
    }

    private static void TestFont()
    {
        GD.Print("-- 字体 --");
        Font font = FontService.Ui;
        Check("字体链可用（font1 + font2 中文回退）", font != null, font?.GetType().Name ?? "null");
    }

    private static void PrintDisplayReport()
    {
        GD.Print("-- 显示报告（本机）--");
        Vector2I desktop = DisplayServer.ScreenGetSize();
        GD.Print($"  桌面 {desktop.X}×{desktop.Y}");

        foreach (StretchMode mode in new[] { StretchMode.Integer, StretchMode.Fill })
        {
            GD.Print($"  [{DisplayOptions.ScaleModeLabel(mode == StretchMode.Integer ? "integer" : "fill")}]");
            for (int i = 0; i < DisplayOptions.Resolutions.Length; i++)
            {
                (int w, int h) = DisplayOptions.Resolutions[i];
                int winW = Math.Max(DisplayOptions.LogicalWidth, Math.Min(w, desktop.X));
                int winH = Math.Max(DisplayOptions.LogicalHeight, Math.Min(h, desktop.Y));
                PresentRect rect = DisplayMath.Compute(winW, winH, DisplayOptions.LogicalWidth,
                                                       DisplayOptions.LogicalHeight, mode);
                GD.Print($"    {DisplayOptions.ResolutionLabels[i],-3} 窗口 {winW}×{winH,-5} " +
                         $"→ 画面 {rect.Width}×{rect.Height} @ ({rect.X},{rect.Y})  {rect.Scale:0.00}x");
            }
        }
    }
}

