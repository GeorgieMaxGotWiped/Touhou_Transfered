using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using TouhouTransfered.Core.Assets;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Config;
using TouhouTransfered.Core.Dialogue;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Battle;
using TouhouTransfered.Game.Rendering;
using TouhouTransfered.Game.UI;

namespace TouhouTransfered.Game;

public static partial class SelfTest
{
    private static void TestBullet2Atlas()
    {
        var atlas = new BulletAtlas();
        using Image? svg = AssetLibrary.LoadImage("sprites/bullets/bullet2_hd.svg");
        bool slotsMatch = svg?.GetSize() == new Vector2I(1024, 1024);
        int slotsChecked = 0;
        foreach (var (name, slot) in BulletAtlasLayout.Slots)
        {
            if (slot.Atlas != BulletAtlasLayout.AtlasBullet2)
                continue;

            var size = new Vector2I(slot.Width, slot.Height);
            Texture2D? texture = atlas.Get(name);
            using Image? pixels = texture?.GetImage();
            using Image? expected = svg?.GetRegion(new Rect2I(new Vector2I(slot.X, slot.Y) * 4, size * 4));
            slotsMatch &= pixels?.GetSize() == size * 4
                && texture?.GetSize() == (Vector2)size
                && expected != null && pixels!.GetData().AsSpan().SequenceEqual(expected.GetData());
            slotsChecked++;
        }
        Check("bullet2 星弹与大玉从 SVG 取四倍纹理，显示尺寸沿用原槽位", slotsChecked == 12 && slotsMatch);
    }

    private static void TestEtamaDots()
    {
        var atlas = new BulletAtlas();
        using Image? hd = AssetLibrary.LoadImage("sprites/bullets/etama_hd.svg");
        bool slotsMatch = hd != null;
        for (int i = 0; i < 16; i++)
        {
            Texture2D? texture = atlas.Get($"dot{i}");
            using Image? pixels = texture?.GetImage();
            using Image? expected = hd?.GetRegion(new Rect2I(i % 8 * 32, 960 + i / 8 * 32, 32, 32));
            slotsMatch &= texture?.GetSize() == new Vector2(8, 8)
                && pixels?.GetSize() == new Vector2I(32, 32)
                && expected != null && pixels!.GetData().AsSpan().SequenceEqual(expected.GetData());
        }
        Check("etama 小圆点 16 格高清纹理与 SVG 一致，逻辑尺寸为 8×8", slotsMatch);

        using Image? red = atlas.Get("dot1")?.GetImage();
        Check("小圆点保留左上白芯和右下单侧彩边", red != null
            && red.GetPixel(6, 6).G8 > 220 && red.GetPixel(25, 25).G8 < 50
            && red.GetPixel(25, 25).R8 > 220);

        var dot = BulletEntity.CreateAngle(0, 0, 0, 1, BulletKind.Dot);
        Check("小圆点显示直径 12，判定半径 2.25", dot.VisualRadius == 6 && dot.CollisionRadius == 2.25);

        string slot = dot.ResolvedSlot;
        Check("小圆点可跨行选取原色彩边", slot == "dot0"
            && atlas.PickColorSlot(slot, BulletColor.Red) is "dot1" or "dot2"
            && atlas.PickColorSlot(slot, new BulletColor(72, 232, 112)) is "dot9" or "dot10" or "dot11");
    }

    private static void TestMcCombatFx(GameRoot root)
    {
        var fairy = new FairyEnemy(288, 200, MovePattern.Static);
        Texture2D? fairyTex = EnemySprites.Texture(fairy.SpriteSetName);
        var sampled = McParticleSprites.SampleSpriteColors(fairyTex);
        bool texturesOk = McParticleSprites.Poof.Length == 8
            && McParticleSprites.Crit.Length == 3
            && McParticleSprites.Crumb.Length == 4
            && McParticleSprites.DamageHeart != null
            && McParticleSprites.Explosion.Length == 6
            && McParticleSprites.Sparkle.Length == 3
            && sampled.Length > 0;
        Check("MC 像素粒子贴图集生成与敌机贴图采样正常", texturesOk);

        var view = new BattleView(root);
        view.Attach();
        try
        {
            const double dt = 1.0 / 60.0;
            CombatFx fx = view.CombatFx!;

            fx.AddHit(new HitFxEvent(fairy.X, fairy.Y, -Math.PI * 0.5, 24.0, 6.0, 1.3, 120, 220, 255, fairy));
            for (int i = 0; i < 24; i++)
                view.TickCombatFx(dt);
            bool hitDone = fx.Count == 0;

            view.SpawnDeathFx(fairy);
            bool smallStarted = fx.HasDeathEffect(fairy);
            for (int i = 0; i < 44; i++)
                view.TickCombatFx(dt);
            bool smallDone = !fx.HasDeathEffect(fairy) && fx.Count == 0;

            BossEntity boss = StagePlan.BossOnly(1).Timeline.CreateBoss!();
            view.BindBoss(boss, StagePlan.BossOnly(1).Timeline.BossSprite, StagePlan.BossOnly(1).Timeline.BossSpriteHeight);
            view.SpawnDeathFx(boss);
            bool bossStarted = fx.HasDeathEffect(boss);
            for (int i = 0; i < 112; i++)
                view.TickCombatFx(dt);
            bool bossDone = !fx.HasDeathEffect(boss) && fx.Count == 0;

            Check("MC 命中与击破粒子特效在规定帧数内完成并清理",
                hitDone && smallStarted && smallDone && bossStarted && bossDone,
                $"hitDone={hitDone} small=({smallStarted},{smallDone}) boss=({bossStarted},{bossDone}) count={fx.Count}");

            int missingBefore = AssetLibrary.MissingCount;
            bool cancelAssetsOk = CancelFx.AreMcTexturesLoaded() && AssetLibrary.MissingCount == missingBefore;
            var cancelBullets = new BulletManager();
            var testBullet = BulletEntity.CreateAngle(288, 220, Math.PI * 0.5, 2.0,
                BulletKind.Circle, 6.0, BulletColor.Blue);
            cancelBullets.AddEnemyBullet(testBullet);
            testBullet.StartCancel(288, 260, delay: 0, accent: BulletColor.Blue, render: true);
            view.SyncBullets(cancelBullets);
            CancelFx cancelFx = view.CancelFxLayer!;
            bool cancelTracked = cancelFx.TrackedCount == 1;
            int totalCancelFrames = testBullet.CancelDuration + 1;
            for (int i = 0; i < totalCancelFrames; i++)
            {
                cancelBullets.Update(dt, 288, 560);
                view.SyncBullets(cancelBullets);
            }
            bool cancelCleared = !testBullet.Alive && cancelFx.TrackedCount == 0 && cancelBullets.EnemyBullets.Count == 0;
            Check("消弹 MC 粒子贴图完整加载且动画播完后自动清理",
                cancelAssetsOk && cancelTracked && cancelCleared,
                $"assets={cancelAssetsOk} missingDelta={AssetLibrary.MissingCount - missingBefore} tracked={cancelTracked} cleared={cancelCleared} remaining={cancelFx.TrackedCount}");
        }
        finally
        {
            view.Detach();
        }
    }

    private static void TestBattleDetails(GameRoot root)
    {

        WithBattle(StagePlan.Stage1(), "undead_sword", stage =>
        {
            var fairy = new FairyEnemy(288, 200, MovePattern.Static) { Hp = 1000 };
            stage.Enemies.AddWave(new EnemyWave(new[] { fairy }));
            HitEnemy(stage, fairy.X, fairy.Y, 100);
            Check("Undead Sword 对小怪的 +10% 进入正式射击伤害", Math.Abs(fairy.Hp - 890) < 1e-6);

            HitEnemy(stage, fairy.X, fairy.Y, 1000);
            StepBattle(root, stage);
            Check("一面小怪击破加 500 分，只结算一次", !fairy.Alive && stage.Run.Score == 500 && stage.Kills == 1);
        });

        StagePlan protector = StagePlan.Stage2();
        protector.Timeline.MidBossTime = 0;
        WithBattle(protector, "catacombs_expert_ring", stage =>
        {
            BossEntity boss = OpenBoss(stage);
            double hp = boss.Hp;
            HitEnemy(stage, boss.X, boss.Y, 100);
            Check("Catacombs Expert Ring 对道中 Boss 的 +50% 进入正式射击伤害",
                Math.Abs(hp - boss.Hp - 150) < 1e-6);
        });

        WithBattle(StagePlan.BossOnly(6), "wither_relic", stage =>
        {
            BossEntity boss = OpenBoss(stage);
            StartSpell(boss, 0);
            boss.Invincible = false;
            boss.InvincibleTimer = 0;
            double hp = boss.Hp;
            HitEnemy(stage, boss.X, boss.Y, 100, homing: true);
            Check("Wither Relic 对凋零 Boss 的 +25% 同样适用于追踪弹",
                Math.Abs(hp - boss.Hp - 62.5) < 1e-6, $"实际扣血 {hp - boss.Hp:0.###}");
        });

        foreach (int number in new[] { 1, 2, 3, 4, StageCatalogEx.Number })
        {
            WithBattle(StagePlan.BossOnly(number), null, stage =>
            {
                BossEntity boss = OpenBoss(stage);
                boss.SpellCards.Clear();
                boss.LastSpell = null;
                HitEnemy(stage, boss.X, boss.Y, 1e6);
                StepBattle(root, stage);
                long expected = number == StageCatalogEx.Number ? 60000 : 10000;
                Check($"{boss.Name} 击破加 {expected} 分，只结算一次",
                    !boss.Alive && stage.Run.Score == expected && stage.Kills == 1);
            });
        }

        foreach (int bombs in new[] { 1, 2 })
        {
            WithBattle(StagePlan.Stage1(), "spider_artifact", stage =>
            {
                HitPlayer(root, stage);
                FinishMiss(stage);
                int lives = stage.Run.Lives;
                stage.Player.Invincible = 0;
                stage.Player.Bombs = stage.Run.Bombs = bombs;
                HitPlayer(root, stage);
                bool activated = stage.Player.SpellInvincible;
                for (int i = 0; i < 130; i++)
                    StepBattle(root, stage);
                Check($"Spider Artifact 剩余 {bombs} B 时扣 1 B 并发动决死版",
                    activated && stage.Player.SpellInvincible && stage.Run.Lives == lives &&
                    stage.Run.Bombs == bombs - 1 && stage.Player.Bombs == stage.Run.Bombs);
            });
        }

        WithBattle(StagePlan.Stage1(), null, stage =>
        {
            HitPlayer(root, stage);
            FinishMiss(stage);
            CheckInvincibleBomb(stage, "复活无敌期间可以按 X 放普通 Bomb");
        });

        WithBattle(StagePlan.Stage1(), "bonzos_mask", stage =>
        {
            HitPlayer(root, stage);
            CheckInvincibleBomb(stage, "Bonzo's Mask 无敌期间可以按 X 放普通 Bomb");
        });

        WithBattle(StagePlan.Stage1(), "maxors_boots", stage =>
        {
            Check("Maxor's Boots 高速和低速位移都增加 25%",
                MovedRight(stage, 1.25) && MovedRight(stage, 1.25, focused: true));
        });

        WithBattle(StagePlan.Stage1(), "heavy_armor_helmet", stage =>
        {
            Check("Heavy Armor Helmet 的高速位移减少 6%", MovedRight(stage, 0.94));
        });

        WithBattle(StagePlan.Stage1(), "tarantula_pet", stage =>
        {
            bool normal = MovedRight(stage, 1);
            stage.Bullets.AddEnemyBullet(BulletEntity.CreateAngle(stage.Player.X, stage.Player.Y - 30,
                0, 0, BulletKind.Circle, 4, BulletColor.White));
            Check("Tarantula Pet 只在擦弹范围有敌弹时增加位移",
                normal && MovedRight(stage, 1.2));
        });

        StagePlan goldor = StagePlan.BossOnly(5);
        goldor.Timeline.FirstEncounter = Array.FindIndex(goldor.Timeline.BossRush, encounter => encounter.Name == "Goldor");
        WithBattle(goldor, null, stage =>
        {
            BossEntity boss = OpenBoss(stage);
            StartSpell(boss, 0);
            StepBattle(root, stage);
            StepBattle(root, stage);
            (stage.Player.X, stage.Player.Y) = (510, 265);
            HitPlayer(root, stage);
            FinishMiss(stage);
            StepBattle(root, stage);
            Check("Goldor 机械符失机后留在走廊原位",
                boss.Stage5Pattern is Stage5Spells.TerminalState && stage.Run.Lives == stage.Run.Character.StartLives - 1 &&
                stage.Player.X == 510 && stage.Player.Y == 265 && stage.Player.Invincible > 0);
        });

        WithBattle(StagePlan.BossOnly(6), null, stage =>
        {
            BossEntity boss = OpenBoss(stage);
            StartSpell(boss, 3);
            StepBattle(root, stage);
            var slash = (Stage6Spells.SlashState)boss.Stage6Pattern!;
            slash.TentacleFrame = 39;
            (stage.Player.X, stage.Player.Y) = (boss.X + 50, boss.Y);
            StepBattle(root, stage);
            bool grabbed = slash.GrabHit && slash.Displacement != null;
            FinishMiss(stage);
            StepBattle(root, stage);
            Check("Kaeman 裂符失机清除触手和待执行位移，复活后留在起点",
                grabbed && stage.Run.Lives == stage.Run.Character.StartLives - 1 &&
                ReferenceEquals(slash, boss.Stage6Pattern) && slash.TentacleFrame == 0 &&
                !slash.GrabHit && slash.Displacement == null && stage.Player.X == 288 && stage.Player.Y == 590);
        });

        bool wasInvincible = root.Invincible;
        var menu = new MainMenuState(root);
        root.Machine.Push(menu);
        try
        {
            root.Invincible = false;
            TypeMenuKeys(Key.U, Key.B, Key.G);
            Check("主菜单乱序输入不会开启调试模式", !root.Invincible);
            TypeMenuKeys(Key.B);
            TypeMenuKeys(Key.U, Key.G);
            Check("主菜单依次输入 BUG 开启调试模式并显示提示",
                root.Invincible && root.NoticeText == "无敌调试模式已开启");

            root.Invincible = false;
            SetKey(Key.G, true);
            SetKey(Key.U, true);
            SetKey(Key.B, true);
            TypeMenuKeys(Key.B);
            Check("主菜单同时按住 B、U、G 也能开启调试模式", root.Invincible);
        }
        finally
        {
            SetKey(Key.B, false);
            SetKey(Key.U, false);
            SetKey(Key.G, false);
            root.Input.EndFrame();
            root.Machine.Pop();
        }

        try
        {
            WithBattle(StagePlan.Stage1(), null, stage =>
            {
                int lives = stage.Run.Lives;
                var bullet = BulletEntity.CreateAngle(stage.Player.X, stage.Player.Y,
                    0, 0, BulletKind.Circle, 4, BulletColor.White);
                stage.Bullets.AddEnemyBullet(bullet);
                StepBattle(root, stage);
                int first = stage.DebugHitFrames;
                StepBattle(root, stage);
                Check("调试中弹触发特效，持续压弹时不会逐帧重置",
                    first > 0 && stage.DebugHitFrames == first - 1);
                for (int i = 2; i < 30; i++)
                    StepBattle(root, stage);
                Check("主页调试模式下持续中弹保留残机，弹幕每帧推进",
                    stage.Hits == 0 && stage.Run.Lives == lives && stage.Player.CanBeHit() && bullet.Age == 30);
                Check("持续压弹可再次触发调试特效", stage.DebugHitFrames > 0);
                bullet.Harmless = true;
                for (int i = 0; i < first; i++)
                    StepBattle(root, stage);
                Check("脱离危险后调试特效消退", stage.DebugHitFrames == 0);
            });
        }
        finally
        {
            root.Invincible = wasInvincible;
        }

        void TypeMenuKeys(params Key[] keys)
        {
            foreach (Key key in keys)
            {
                using var input = new InputEventKey { Keycode = key, Pressed = true };
                root._UnhandledInput(input);
            }

            root.Input.EndFrame();
        }

        BossEntity OpenBoss(StageState stage)
        {
            StepBattle(root, stage);
            SkipBattleDialogue(root, stage);
            BossEntity boss = stage.Boss!;
            boss.Entering = false;
            boss.Invincible = false;
            boss.Phase = BossPhase.NonSpell;
            boss.ArmCombat(0);
            return boss;
        }

        static void StartSpell(BossEntity boss, int index)
        {
            boss.CurrentSpellIndex = index;
            boss.StartSpell(boss.SpellCards[index]);
            (boss.X, boss.Y) = (boss.TargetX, boss.TargetY);
        }

        void HitEnemy(StageState stage, double x, double y, double damage, bool homing = false)
        {
            stage.Bullets.AddPlayerBullet(new BulletEntity(x, y, 0, 0)
            {
                Damage = damage,
                CollisionRadius = 20,
                Homing = homing,
            });
            StepBattle(root, stage);
        }

        void FinishMiss(StageState stage)
        {
            int lives = stage.Run.Lives;
            for (int i = 0; i < 25 && stage.Run.Lives == lives; i++)
                StepBattle(root, stage);
        }

        void CheckInvincibleBomb(StageState stage, string label)
        {
            bool invincible = stage.Player.Invincible > 0;
            int bombs = stage.Run.Bombs;
            StepBattle(root, stage, Key.X);
            Check(label, invincible && stage.Player.SpellInvincible &&
                stage.Run.Bombs == bombs - 1 && stage.Player.Bombs == stage.Run.Bombs);
        }

        bool MovedRight(StageState stage, double multiplier, bool focused = false)
        {
            double x = stage.Player.X;
            SetKey(Key.Right, true);
            if (focused)
                SetKey(Key.Shift, true);
            try
            {
                StepBattle(root, stage);
            }
            finally
            {
                SetKey(Key.Right, false);
                if (focused)
                    SetKey(Key.Shift, false);
                root.Input.EndFrame();
            }

            double speed = focused ? stage.Player.SpeedFocused : stage.Player.SpeedNormal;
            return Math.Abs(stage.Player.X - x - speed * multiplier) < 1e-6;
        }

        static void SetKey(Key key, bool pressed)
        {
            using var input = new InputEventKey { Keycode = key, Pressed = pressed };
            Input.ParseInputEvent(input);
            Input.FlushBufferedEvents();
        }

        void WithBattle(StagePlan plan, string? itemId, Action<StageState> test)
        {
            var run = RunState.Create("mage", Difficulties.DefaultKey, extra: plan.Timeline.StageNum == StageCatalogEx.Number);
            if (itemId != null)
            {
                var inventory = new ItemInventory(ItemData.Catalog);
                inventory.AddItem(itemId, 1);
                if (!inventory.Equip(itemId).Ok)
                    throw new InvalidOperationException($"自检无法装备 {itemId}");
                run.SetInventory(inventory, plan.Timeline.StageNum);
            }

            var stage = new StageState(root, run, plan);
            root.Machine.Push(stage);
            try
            {
                test(stage);
            }
            finally
            {
                root.Machine.Pop();
            }
        }
    }

    private static void WithBattleView(GameRoot root, Action<BattleView> test)
    {
        var view = new BattleView(root);
        view.Attach();
        try { test(view); }
        finally { view.Detach(); }
    }

    private static void TestBossBattleSprites(GameRoot root)
    {
        StageTimeline stage2 = StageCatalog2.Stage2();
        StageTimeline stage3 = StageCatalog3.Stage3();
        StageTimeline stage4 = StageCatalog4.Stage4();
        CheckLatestPose(stage3.MidBossSprite, "watcher");
        CheckLatestPose(stage4.MidBossSprite, "scarf");

        var view = new BattleView(root);
        view.Attach();
        try
        {
            BossEntity sadan = stage4.CreateBoss!();
            view.BindBoss(sadan, stage4.BossSprite, stage4.BossSpriteHeight);
            Texture2D? normal = view.BossArt;
            var sprite = view.Root!.GetNode<BossBody>("BossBody").GetChildren().OfType<Sprite2D>().First();
            Check("常规 Boss 本体高为战斗区的五分之一，使用关卡配置的判定蒙板",
                normal != null && view.BossArtHeight == BossEntity.AreaHeight / 5.0 &&
                Mathf.IsEqualApprox(sprite.Texture.GetHeight() * sprite.Scale.Y, (float)BossBody.NormalHeight) &&
                sadan.Mask?.Height == (int)Math.Round(stage4.BossSpriteHeight));
            sadan.Entering = false;
            sadan.HoldCombat();
            sadan.MoveTo(sadan.X, sadan.Y);
            sadan.Update(1.0 / 60.0, new BulletManager(), 288, 600);
            Stage4Spells.TheGiantOne(sadan, new BulletManager(), 1, 1.0 / 60.0, 288, 600);
            view.RefreshBoss(sadan);
            bool transformed = view.BossArt == BossSprites.Texture(BossBattleAnimation.AssetFolder + "sadan/the-giant-one.png") &&
                               view.BossArtHeight == Stage4Spells.GiantOneHeight &&
                               Mathf.IsEqualApprox(view.Root.GetNode<BossBody>("BossBody").Position.Y, (float)sadan.Y);
            sadan.Stage4Pattern = null;
            view.RefreshBoss(sadan);
            Check("Sadan 进入和离开巨人形态时切换本体与特效贴图",
                normal != null && transformed && view.BossArt == normal &&
                view.BossArtHeight == BossEntity.AreaHeight / 5.0);

            view.Detach();
            view.Attach();
            var dragon = new BossEntity("Ender Dragon", 1000, 288, 100);
            view.BindBoss(dragon, stage2.BossSprite, stage2.BossSpriteHeight);
            BossBody body = view.Root!.GetNode<BossBody>("BossBody");
            Texture2D? idleArt = LatestBossFrame("dragon", "idle-1");
            dragon.EntryTimer = 119;
            view.RefreshBoss(dragon);
            bool firstEntryFrame = body.Visible && view.BossArt == idleArt;
            dragon.EntryTimer = 118;
            view.RefreshBoss(dragon);
            bool nextEntryFrame = body.Visible && view.BossArt == idleArt;
            dragon.Entering = false;
            dragon.HoldCombat();
            dragon.TargetX = dragon.X + 12;
            view.RefreshBoss(dragon);
            Check("Boss 入场持续显示待机图，对话时也保持待机图",
                idleArt != null && firstEntryFrame && nextEntryFrame && view.BossArt == idleArt);

            dragon.MoveTo(dragon.X, dragon.Y);
            dragon.Phase = BossPhase.NonSpell;
            double standingY = dragon.Y;
            var hoverBullets = new BulletManager();
            for (int frame = 0; frame < 40; frame++)
                dragon.Update(1.0 / 60.0, hoverBullets, 288, 600);
            view.RefreshBoss(dragon);
            bool floatedDown = body.Position.Y > standingY + 1.0;
            dragon.ArmCombat(0);
            for (int frame = 0; frame < 85; frame++)
                dragon.Update(1.0 / 60.0, hoverBullets, 288, 600);
            view.RefreshBoss(dragon);
            Check("常规 Boss 从对话到战斗持续上下漂浮，判定坐标保持原位",
                floatedDown && body.Position.Y < standingY - 1.0 && dragon.Y == standingY &&
                dragon.Hitbox.Y == standingY);

        }
        finally
        {
            view.Detach();
        }

        static void CheckLatestPose(string portrait, string folder)
        {
            var animation = BossBattleSprites.Load(portrait)?.CreateAnimation();
            var expected = LatestBossFrame(folder, "idle-1");
            Check($"{folder} 已接入 Latest 立绘和待机", expected != null && animation?.IdleAt(0) == expected &&
                BossSprites.ResolvePath(portrait, GameConfig.LatestArtSet).StartsWith("sprites/bosses/Latest/redrawn-sprites/", StringComparison.Ordinal));
        }
    }

    private static Texture2D? LatestBossFrame(string folder, string frame, bool flip = false)
    {
        if (frame.StartsWith("move-", StringComparison.Ordinal))
            frame = "move-left-" + frame[5..];
        return BossSprites.Texture($"{BossBattleAnimation.AssetFolder}{folder}/frames/{frame}.png", flipH: flip);
    }

    private static void TestLatestDialogueExpressions()
    {
        const string bonzo = "Bonzo";
        DialogueScript intro = DialogueCatalog.Get("mage", "stage3_boss_pre", bonzo)!;
        DialogueScript revival = DialogueCatalog.Get("mage", "stage3_boss_mid", bonzo)!;
        DialogueScript post = DialogueCatalog.Get("mage", "stage1_boss_post", "Arachne", defeatedSpeaker: "Arachne")!;
        string portrait = BossSprites.ResolvePath(intro.Portraits[bonzo], GameConfig.LatestArtSet);
        string surprised = BossSprites.DialoguePortraitPath(portrait, intro.ExpressionAt(bonzo, 1));
        string smug = BossSprites.DialoguePortraitPath(portrait, revival.ExpressionAt(bonzo, 2));
        string original = BossSprites.ResolvePath(intro.Portraits[bonzo], "new");
        Check("Latest 对话按页切换表情，保留停顿表情和战后初始表情",
            surprised.EndsWith("/Bonzo/Surprised.png", StringComparison.Ordinal) &&
            smug.EndsWith("/Bonzo/Smug.png", StringComparison.Ordinal) &&
            PortraitCache.Get(surprised) is { } first && PortraitCache.Get(smug) is { } second &&
            first.Texture != second.Texture && first.Source == second.Source &&
            revival.ExpressionAt(bonzo, 1) == DialogueExpression.Defeated &&
            post.ExpressionAt("Arachne", 0) == DialogueExpression.Defeated &&
            BossSprites.DialoguePortraitPath(original, DialogueExpression.Angry) == original);
    }


    private static void TestStoneProtectorAnimation(BattleView view, StageTimeline stage)
    {
        const double dt = 1.0 / 60.0;
        BossEntity boss = stage.CreateMidBoss!();
        boss.Y = 120;
        boss.Entering = false;
        boss.Phase = BossPhase.NonSpell;
        boss.MoveTo(boss.X, boss.Y);
        var bullets = new BulletManager();
        view.BindBoss(boss, stage.MidBossSprite, stage.MidBossSpriteHeight);
        BossBody body = view.Root!.GetNode<BossBody>("BossBody");
        bool standing = Shows("idle-1");
        for (int i = 0; i < 11; i++)
            Tick();
        standing &= Shows("idle-2") && Grounded();

        bool nonSpellWave = false;
        bool nonSpellMoves = false;
        bool movingCast = false;
        for (int i = 0; i < 98; i++)
        {
            double oldX = boss.X;
            Tick();
            if (boss.NonSpellTimer == 27)
                nonSpellWave = IsCasting();
            if (boss.NonSpellTimer == 60)
                nonSpellMoves = Shows("move-3") || Shows("move-4");
            if (boss.NonSpellTimer == 77)
                movingCast = boss.X < oldX && IsCasting() && Grounded();
        }

        boss.StartSpell(boss.SpellCards[0]);
        view.RefreshBoss(boss);
        bool declaration = Shows("cast-1");
        bool firstSlam = false;
        bool spellRecovered = false;
        for (int i = 0; i < 120; i++)
        {
            Tick();
            if (boss.CurrentSpell?.Timer == 16)
                firstSlam = IsCasting() && Grounded();
            if (boss.CurrentSpell?.Timer == 60)
                spellRecovered = Shows("idle-1") || Shows("idle-2") || Shows("idle-3") || Shows("idle-4");
        }
        Check("End Stone Protector 站立无漂浮，非符开拱换位施法，石符重砸短暂施法后回待机",
            standing && nonSpellWave && nonSpellMoves && movingCast
            && declaration && firstSlam && spellRecovered,
            $"standing={standing} nsWave={nonSpellWave} nsMove={nonSpellMoves} moveCast={movingCast} decl={declaration} slam={firstSlam} spRec={spellRecovered}");

        void Tick()
        {
            boss.Update(dt, bullets, 288, 600);
            view.RefreshBoss(boss);
        }

        bool Grounded() => Mathf.IsEqualApprox(body.Position.Y, (float)boss.Y);
        bool IsCasting() => Shows("cast-3") || Shows("cast-4");
        bool Shows(string frame) => view.BossArt is { } art &&
            art == LatestBossFrame("protector", frame);
    }

    private static void TestEnderDragonAnimation(BattleView view, StageTimeline stage)
    {
        const double dt = 1.0 / 60.0;
        BossEntity boss = stage.CreateBoss!();
        boss.Entering = false;
        boss.Y = 120;
        boss.MoveTo(boss.X, boss.Y);
        var bullets = new BulletManager();
        view.BindBoss(boss, stage.BossSprite, stage.BossSpriteHeight);
        bool idle = Shows("idle-1");
        boss.CurrentSpellIndex = 1;
        boss.StartSpell(boss.SpellCards[1]);
        view.RefreshBoss(boss);
        bool declaration = Shows("cast-1");
        bool crystalSpecial = false;
        bool returns = false;
        for (int frame = 0; frame < 165; frame++)
        {
            Tick();
            if (boss.CurrentSpell?.Timer == 95)
                crystalSpecial = Shows("special-3") || Shows("special-4");
            if (boss.CurrentSpell?.Timer == 150)
                returns = Shows("idle-1") || Shows("idle-2") || Shows("idle-3") || Shows("idle-4");
        }
        Check("Ender Dragon 晶符牵引共鸣时展翼，结束后回到待机", idle && declaration && crystalSpecial && returns);

        boss.CurrentSpellIndex = 0;
        boss.StartSpell(boss.SpellCards[0]);
        bool left = false;
        bool right = false;
        for (int frame = 0; frame < 485; frame++)
        {
            Tick();
            if (boss.CurrentSpell?.Timer == 385)
                left = Shows("move-3") || Shows("move-4");
            if (boss.CurrentSpell?.Timer == 450)
                right = Shows("move-3", flip: true) || Shows("move-4", flip: true);
        }
        Check("Ender Dragon 燃符绕场时按实际方向切换滑行和镜像", left && right);

        void Tick()
        {
            boss.Update(dt, bullets, 288, 600);
            view.RefreshBoss(boss);
        }

        bool Shows(string frame, bool flip = false) => view.BossArt is { } art &&
            art == LatestBossFrame("dragon", frame, flip);
    }

    private static void TestWizardmanAnimation(BattleView view)
    {
        BossEncounter encounter = StageCatalogEx.Extra().BossRush[0];
        var boss = new BossEntity(encounter.Name, 6400, 288, 120)
        {
            Entering = false,
            Phase = BossPhase.NonSpell,
        };
        var bullets = new BulletManager();
        view.BindBoss(boss, encounter.Sprite, encounter.SpriteHeight);
        bool idle = Shows("idle-1");
        Tick(.18);
        idle &= Shows("idle-2");
        Tick(.18);
        idle &= Shows("idle-3");
        Tick(.18);
        Check("Wizardman 原地非符循环四帧待机", idle && Shows("idle-4"));

        Tick(.10, -2);
        bool moving = Shows("move-1");
        Tick(.10, -2);
        moving &= Shows("move-2");
        Tick(.10, -2);
        moving &= Shows("move-3");
        Tick(.14, -3);
        moving &= Shows("move-4");
        Tick(1.0 / 60.0);
        moving &= Shows("move-4");
        Tick(.10);
        moving &= Shows("move-2");
        Tick(.10);
        moving &= Shows("move-1");
        Tick(.10);
        moving &= Shows("idle-1");
        Tick(.10, 2);
        Check("Wizardman 按真实横移起飞、停下倒放，并翻转右移", moving && Shows("move-1", flip: true));

        Tick(.10);
        Tick(.10);
        boss.StartSpell(encounter.CreateBoss().SpellCards[0]);
        view.RefreshBoss(boss);
        bool casting = Shows("cast-1");
        // 保留真实宣言触发，仅暂停符卡弹幕，单独验证画面时序。
        boss.Phase = BossPhase.NonSpell;
        Tick(.10);
        casting &= Shows("cast-2");
        Tick(.10);
        casting &= Shows("cast-3");
        Tick(.14);
        casting &= Shows("cast-4");
        Tick(.45);
        casting &= Shows("cast-2");
        Tick(.10);
        casting &= Shows("cast-1");
        Tick(.10);
        Check("Wizardman 符卡宣言短暂施法并收势回待机", casting && Shows("idle-1"));

        // 真实的棋盘终盘先起手，前 70 帧没有终盘释放。
        boss.ExtraPattern = new ExtraSpells.QuadState { Phase = ExtraSpells.QuadPhase.Finale };
        ExtraSpells.QuadLink(boss, bullets, 1, 1.0 / 60.0, 288, 600);
        view.RefreshBoss(boss);
        Check("Wizardman 棋盘终盘触发专属动作", Shows("special-1"));

        bool Shows(string frame, bool flip = false) => view.BossArt is { } art &&
            art == LatestBossFrame("wizardman", frame, flip);

        void Tick(double dt, double dx = 0)
        {
            boss.X += dx;
            boss.MoveTo(boss.X, boss.Y);
            boss.Update(dt, bullets, 288, 600);
            view.RefreshBoss(boss);
        }
    }

    private static void TestBarryAnimation(BattleView view)
    {
        BossEncounter encounter = StageCatalogEx.Extra().BossRush[1];
        BossEntity boss = encounter.CreateBoss();
        boss.Entering = false;
        boss.Phase = BossPhase.NonSpell;
        boss.Y = boss.TargetY;
        var bullets = new BulletManager();
        view.BindBoss(boss, encounter.Sprite, encounter.SpriteHeight);

        ExtraSpells.BarryNonSpell(boss, bullets, 8, 288, 600);
        view.RefreshBoss(boss);
        bool idle = Shows("idle-1");
        ExtraSpells.BarryNonSpell(boss, bullets, 228, 288, 600);
        view.RefreshBoss(boss);
        bool cast = Shows("cast-1");
        boss.Update(.7, bullets, 288, 600);
        view.RefreshBoss(boss);
        boss.Update(.2, bullets, 288, 600);
        view.RefreshBoss(boss);
        bool returned = Shows("idle-1");

        ExtraSpells.Breach(boss, bullets, ExtraSpells.BreachCollapse - 18, 1.0 / 60.0, 288, 600);
        view.RefreshBoss(boss);
        Check("Barry 常规弹幕保持待机，重弹短暂施法，Breach 坍缩前切专属动作",
            idle && cast && returned && Shows("special-1"));

        boss = encounter.CreateBoss();
        boss.Entering = false;
        boss.Y = boss.TargetY;
        boss.StartSpell(boss.SpellCards[0]);
        view.BindBoss(boss, encounter.Sprite, encounter.SpriteHeight);
        bullets = new BulletManager();
        bool glide = true;
        for (int frame = 1; frame <= 355; frame++)
        {
            double oldX = boss.X;
            boss.Update(1.0 / 60.0, bullets, 288, 600);
            view.RefreshBoss(boss);
            if (frame is >= 105 and <= 154)
                glide &= boss.X > oldX && (Shows("move-3", flip: true) || Shows("move-4", flip: true));
            if (frame is >= 210 and <= 235)
                glide &= Shows("idle-1") || Shows("idle-2") || Shows("idle-3") || Shows("idle-4");
            if (frame is >= 305 and <= 354)
                glide &= boss.X < oldX && (Shows("move-3") || Shows("move-4"));
        }
        Check("Barry 在 Riftwalker 慢速往返时连续位移并稳定播放滑行帧", glide);

        bool Shows(string frame, bool flip = false) => view.BossArt is { } art &&
            art == LatestBossFrame("barry", frame, flip);
    }

    private static void TestArachneAnimation(BattleView view, StageTimeline stage)
    {
        var bullets = new BulletManager();
        BossEntity mid = stage.CreateMidBoss!();
        Settle(mid);
        view.BindBoss(mid, stage.MidBossSprite, stage.MidBossSpriteHeight);
        bool midIdle = Shows("idle-1");
        mid.SpellCards[0].Pattern(mid, bullets, 33, 1.0 / 60.0, 288, 600);
        view.RefreshBoss(mid);
        bool spool = Shows("special-1");

        BossEntity boss = stage.CreateBoss!();
        Settle(boss);
        view.BindBoss(boss, stage.BossSprite, stage.BossSpriteHeight);
        bool bossIdle = Shows("idle-1");
        boss.SpellCards[0].Pattern(boss, bullets, 135, 1.0 / 60.0, 288, 600);
        view.RefreshBoss(boss);
        bool weave = Shows("special-1");
        boss.X -= 2;
        boss.MoveTo(boss.X, boss.Y);
        boss.Update(1.0 / 60.0, bullets, 288, 600);
        view.RefreshBoss(boss);
        Check("Arachne 道中和关底共用待机与织网动作，横移优先",
            midIdle && spool && bossIdle && weave && Shows("move-1"));

        bool Shows(string frame) => view.BossArt is { } art &&
            art == LatestBossFrame("arachne", frame);

        static void Settle(BossEntity boss)
        {
            boss.Entering = false;
            boss.Phase = BossPhase.NonSpell;
            boss.Y = boss.TargetY;
        }
    }

    private static void TestKaemanAnimation(BattleView view, StageTimeline stage)
    {
        const double dt = 1.0 / 60.0;
        BossEntity boss = stage.CreateBoss!();
        boss.Entering = false;
        boss.Y = boss.TargetY;
        boss.HoldCombat();
        var bullets = new BulletManager();
        view.BindBoss(boss, stage.BossSprite, stage.BossSpriteHeight);
        bool idle = Shows("idle-1");
        for (int frame = 0; frame < 11; frame++)
            Tick();
        idle &= Shows("idle-2");

        boss.ArmCombat(0);
        boss.CurrentSpellIndex = 4;
        boss.StartSpell(boss.SpellCards[4]);
        view.RefreshBoss(boss);
        bool declaration = Shows("cast-1");
        bool shortCast = false;
        bool beam = false;
        for (int frame = 0; frame < 130; frame++)
        {
            Tick();
            if (boss.Stage6Pattern is not Stage6Spells.RayState { Active: false } ray)
                continue;
            if (ray.Frame == 65)
                shortCast = Shows("idle-1") || Shows("idle-2") || Shows("idle-3") || Shows("idle-4");
            if (ray.Frame == 98)
            {
                beam = Shows("special-3") || Shows("special-4");
                break;
            }
        }
        boss.MoveTo(boss.X + 60, boss.Y);
        Tick();
        Check("Kaeman 待机循环、短暂宣言及射线蓄力，横移优先",
            idle && declaration && shortCast && beam && Shows("move-1", flip: true));

        var body = view.Root!.GetNode<BossBody>("BossBody");
        boss.Alive = false;
        view.SpawnDeathFx(boss);
        view.HideBossBody();
        view.RefreshBoss(boss, dt);
        bool effectFirst = !body.Visible;
        for (int frame = 0; frame < 120; frame++)
            view.TickCombatFx(dt);
        view.RefreshBoss(boss, dt);
        bool first = body.Visible && Shows("idle-1");
        for (int frame = 0; frame < 10; frame++)
            view.RefreshBoss(boss, dt);
        bool next = body.Visible && Shows("idle-2");
        view.RefreshBoss(boss);
        Check("Kaeman 击破特效结束后播放战后对话待机，对话结束即收起", effectFirst && first && next && !body.Visible);

        void Tick()
        {
            boss.Update(dt, bullets, 288, 600);
            view.RefreshBoss(boss);
        }

        bool Shows(string frame, bool flip = false) => view.BossArt is { } art &&
            art == LatestBossFrame("kaeman", frame, flip);
    }

    private static void TestSadanAndBonzoAnimation(BattleView view, StageTimeline stage3, StageTimeline stage4)
    {
        const double dt = 1.0 / 60.0;
        var bullets = new BulletManager();

        BossEntity sadan = Bind(stage4);
        bool sadanIdle = Shows("sadan", "idle-1");
        sadan.StartSpell(sadan.LastSpell);
        view.RefreshBoss(sadan);
        bool declaration = Shows("sadan", "cast-1");
        bool bridge = false;
        bool bridgeIdle = false;
        for (int frame = 0; frame < 135; frame++)
        {
            Tick(sadan);
            if (sadan.CurrentSpell?.Timer == 55)
                bridge = Shows("sadan", "special-3") || Shows("sadan", "special-4");
            if (sadan.CurrentSpell?.Timer == 70)
                bridge &= IsIdle("sadan");
            if (sadan.CurrentSpell?.Timer == 120)
                bridgeIdle = IsIdle("sadan");
        }
        Check("Sadan 宣言后短暂翻书开桥，桥上微漂仍使用待机循环",
            sadanIdle && declaration && bridge && bridgeIdle,
            $"idle={sadanIdle} declaration={declaration} bridge={bridge} recovered={bridgeIdle}");

        BossEntity bonzo = Bind(stage3);
        bool bonzoIdle = Shows("bonzo", "idle-1");
        bonzo.MoveTo(bonzo.X + 54, bonzo.Y);
        Tick(bonzo);
        bool moving = Shows("bonzo", "move-1", flip: true);

        bonzo = Bind(stage3);
        bonzo.Phase = BossPhase.Reviving;
        bonzo.ReviveTimer = 31;
        bonzo.HoldCombat();
        Tick(bonzo);
        bool dialogueIdle = bonzo.ReviveTimer == 31 && IsIdle("bonzo");
        bonzo.ArmCombat(0);
        Tick(bonzo);
        bool windup = Shows("bonzo", "special-1");
        for (int frame = 0; frame < 17; frame++)
            Tick(bonzo);
        bool returns = Shows("bonzo", "special-3") || Shows("bonzo", "special-4");
        Check("Bonzo 待机、横移及复活末段谢幕动作切换正常",
            bonzoIdle && moving && dialogueIdle && windup && returns);

        BossEntity Bind(StageTimeline stage)
        {
            BossEntity boss = stage.CreateBoss!();
            boss.Entering = false;
            boss.Y = boss.TargetY;
            view.BindBoss(boss, stage.BossSprite, stage.BossSpriteHeight);
            return boss;
        }

        void Tick(BossEntity boss)
        {
            boss.Update(dt, bullets, 288, 600);
            view.RefreshBoss(boss);
        }

        bool IsIdle(string folder) => Shows(folder, "idle-1") || Shows(folder, "idle-2") ||
                                      Shows(folder, "idle-3") || Shows(folder, "idle-4");

        bool Shows(string folder, string frame, bool flip = false) => view.BossArt is { } art &&
            art == LatestBossFrame(folder, frame, flip);
    }

    private static void TestStage5MidBossAnimations(BattleView view, StageTimeline timeline)
    {
        const double dt = 1.0 / 60.0;
        CheckSequence("The Professor", "professor", 108, 154, BossBody.NormalHeight);
        CheckSequence("Thorn", "thorn", 183, 225, BossBody.NormalHeight);
        CheckSequence("Livid", "livid", 315, 355, 58);

        void CheckSequence(string name, string folder, int castingFrame, int recoveredFrame, double height)
        {
            BossEncounter encounter = Array.Find(timeline.BossRush, e => e.Name == name)!;
            BossEntity boss = encounter.CreateBoss();
            boss.Entering = false;
            boss.Y = 120;
            boss.MoveTo(boss.X, boss.Y);
            boss.HoldCombat();
            view.BindBoss(boss, encounter.Sprite, encounter.SpriteHeight);
            var bullets = new BulletManager();
            bool waiting = Shows("idle-1");
            for (int i = 0; i < 11; i++)
                Tick();
            waiting &= Shows("idle-2");

            boss.ArmCombat(0);
            boss.StartSpell(boss.SpellCards[0]);
            view.RefreshBoss(boss);
            bool declaring = Shows("cast-1");
            bool casting = false;
            bool recovered = false;
            for (int i = 0; i <= recoveredFrame; i++)
            {
                Tick();
                if (boss.CurrentSpell?.Timer == castingFrame)
                    casting = Shows("cast-3") || Shows("cast-4");
                if (boss.CurrentSpell?.Timer == recoveredFrame)
                    recovered = Shows("idle-1") || Shows("idle-2") || Shows("idle-3") || Shows("idle-4");
            }
            bool body = view.BossArtHeight == height;
            if (boss.Stage5Pattern is Stage5Spells.LividState livid)
            {
                bool cloneView = false;
                foreach (Node child in view.Root!.GetChildren())
                {
                    if (child is BossBody activeBody && !activeBody.IsQueuedForDeletion())
                        cloneView = !activeBody.Visible;
                }
                body &= cloneView && livid.Doubles.Length == 8;
            }
            Check($"{name} 待机循环、指定节拍施法并收手", waiting && declaring && casting && recovered && body);

            void Tick()
            {
                boss.Update(dt, bullets, 288, 600);
                view.RefreshBoss(boss);
            }

            bool Shows(string frame) => view.BossArt is { } art &&
                art == LatestBossFrame(folder, frame);
        }
    }

    private static void TestStage5LordsSprites(BattleView view, StageTimeline timeline)
    {
        const double dt = 1.0 / 60.0;
        var bullets = new BulletManager();
        BossEntity maxor = Bind("Maxor");
        bool maxorIdle = Shows("maxor", "idle-1");
        maxor.X += 7;
        Tick(maxor);
        bool right = Shows("maxor", "move-1", flip: true);
        maxor.X -= 7;
        Tick(maxor);
        Check("Maxor 使用 Latest 待机和双向位移", maxorIdle && right && Shows("maxor", "move-1"));

        BossEntity storm = Bind("Storm");
        storm.Stage5Pattern = new Stage5Spells.StormState { Phase = Stage5Spells.StormPhase.Charge, Step = 220 };
        view.RefreshBoss(storm);
        Check("Storm 蓄雷使用 Latest 专属动作", Shows("storm", "special-1"));

        BossEntity goldor = Bind("Goldor");
        goldor.Stage5Pattern = new Stage5Spells.TerminalState();
        goldor.X += 7;
        Tick(goldor);
        Check("Goldor 走廊追击使用 Latest 移动且保留尺寸", Shows("goldor", "move-1", flip: true) &&
            view.BossArtHeight == 64);

        BossEntity necron = Bind("Necron");
        necron.StartSpell(necron.SpellCards[0]);
        view.RefreshBoss(necron);
        bool nuclear = Shows("necron", "cast-1");
        Stage5Spells.NecronFrenzy(necron, bullets, 1, dt, 288, 600);
        view.RefreshBoss(necron);
        Check("Necron 终符转段使用 Latest 专属动作", nuclear && Shows("necron", "special-1"));

        BossEntity Bind(string name)
        {
            BossEncounter encounter = Array.Find(timeline.BossRush, e => e.Name == name)!;
            BossEntity boss = encounter.CreateBoss();
            boss.Entering = false;
            boss.Y = boss.TargetY;
            boss.MoveTo(boss.X, boss.Y);
            view.BindBoss(boss, encounter.Sprite, encounter.SpriteHeight);
            return boss;
        }

        void Tick(BossEntity boss)
        {
            boss.MoveTo(boss.X, boss.Y);
            boss.Update(dt, bullets, 288, 600);
            view.RefreshBoss(boss);
        }

        bool Shows(string folder, string pose, bool flip = false) =>
            view.BossArt is { } texture && texture == LatestBossFrame(folder, pose, flip);
    }
}
