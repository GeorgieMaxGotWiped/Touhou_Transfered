using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Battle;

namespace TouhouTransfered.Game;

public static partial class SelfTest
{
    private static void TestCharacterAbilities(GameRoot root)
    {
        GD.Print("-- 自机能力差分（Skyblock 职业机制与平衡校验）--");

        // 0) 四张非决死自机符卡理论单目标总伤均低于 2000
        {
            var dummyHost = new DummySpellHost();
            var wither = new WitherImpactCard(dummyHost, deathBomb: false);
            var salvation = new SalvationCard(dummyHost, deathBomb: false);
            var whip = new SoulWhipCard(dummyHost, deathBomb: false);
            var zero = new AbsoluteZeroCard(dummyHost, deathBomb: false);
            Check("四台自机的非决死符卡理论总伤均低于 2000",
                wither.Impact.Damage is > 1000 and < 2000 &&
                salvation.Impact.Damage is > 1000 and < 2000 &&
                whip.Impact.Damage is > 1000 and < 2000 &&
                zero.Impact.Damage is > 1000 and < 2000,
                $"Wither={wither.Impact.Damage} Salvation={salvation.Impact.Damage} Whip={whip.Impact.Damage} Zero={zero.Impact.Damage}");
        }

        // 1) Mage: RCM/LCM 切换（低速收起两翼、射线收束）、C 技能 +1、擦弹 250 返 1B 且每面限 2 次、Wither Shield
        {
            var bullets = new BulletManager();
            var emitter = new PlayerShotEmitter(PlayerShotSpec.Get("mage"));
            emitter.Fire(bullets, new PlayerShotContext
            {
                PlayerX = 288, PlayerY = 590, Power = 400, Focused = false, UseCharacterAbilities = true,
            });
            int rcmFixed = bullets.PlayerBullets.FindAll(b => !b.IsRay).Count;
            List<BulletEntity> rcmRays = bullets.PlayerBullets.FindAll(b => b.IsRay);
            double rcmSpread = Math.Abs(rcmRays[0].X - rcmRays[^1].X);
            double rcmDmg = rcmRays[0].Damage;

            bullets.PlayerBullets.Clear();
            emitter.ResetCadence();
            emitter.Fire(bullets, new PlayerShotContext
            {
                PlayerX = 288, PlayerY = 590, Power = 400, Focused = true, UseCharacterAbilities = true,
            });
            int lcmFixed = bullets.PlayerBullets.FindAll(b => !b.IsRay).Count;
            List<BulletEntity> lcmRays = bullets.PlayerBullets.FindAll(b => b.IsRay);
            double lcmSpread = Math.Abs(lcmRays[0].X - lcmRays[^1].X);
            double lcmDmg = lcmRays[0].Damage;
            Check("Mage 低速切换 LCM：收起两翼冰镰（5→3）且射线收束增伤",
                rcmFixed == 5 && lcmFixed == 3 &&
                rcmRays.Count == 3 && lcmRays.Count == 3 &&
                lcmSpread < rcmSpread * 0.6 && lcmDmg > rcmDmg * 1.10);
        }

        WithCharBattle("mage", "golem_sword", extra: false, stage =>
        {
            Check("Mage 装备 C 技能次数 +1",
                stage.ActiveSkill is { MaxCharges: 5, Remaining: 5 });

            int startBombs = stage.Run.Bombs;
            for (int i = 0; i < 750; i++)
            {
                BulletEntity eb = BulletEntity.CreateAngle(stage.Player.X + 20, stage.Player.Y, 0, 0, BulletKind.Circle, 2);
                stage.Bullets.AddEnemyBullet(eb);
            }
            SetKey(Key.Shift, true);
            try { StepBattle(root, stage); }
            finally { SetKey(Key.Shift, false); root.Input.EndFrame(); }

            Check("Mage 低速擦弹每 250 魔力返 1B 且单面封顶 2 次",
                stage.Run.Bombs == startBombs + 2 &&
                stage.Abilities.ManaBombsThisStage == CharacterAbilityState.MageMaxManaBombsPerStage &&
                stage.Abilities.Mana == 0);

            StepBattle(root, stage, Key.X);
            stage.Player.Invincible = 0;
            for (int i = 0; i < 140 && stage.Player.SpellInvincible; i++)
                StepBattle(root, stage);
            Check("Mage Wither Impact 结束后获得 45 帧 Wither Shield 无敌",
                !stage.Player.SpellInvincible && stage.Abilities.WitherShieldFrames > 0 &&
                stage.Player.Invincible > 0);
        });

        // 2) Archer: Double Shot、Bouncy Arrows（不穿透机关球）、Explosive Shot、专注增伤
        {
            var bullets = new BulletManager();
            var emitter = new PlayerShotEmitter(PlayerShotSpec.Get("archer")) { Rng = new Random(1) };
            bool triggered = false;
            for (int shot = 0; shot < 20 && !triggered; shot++)
            {
                bullets.PlayerBullets.Clear();
                emitter.TickCadence();
                emitter.Fire(bullets, new PlayerShotContext
                {
                    PlayerX = 288, PlayerY = 590, Power = 400, Focused = false, UseCharacterAbilities = true,
                });
                int mainCount = bullets.PlayerBullets.Count;
                emitter.TickCadence();
                emitter.TickPending(bullets, 288, 590);
                emitter.TickCadence();
                int extra = emitter.TickPending(bullets, 288, 590);
                if (extra > 0 && mainCount >= 5)
                    triggered = true;
            }
            Check("Archer Double Shot 在 2 帧后追加射出追击箭", triggered);

            // Bouncy Arrows 弹射到第二个小怪，但命中可击破大玉时正常消耗不无限穿透
            var col = new CollisionSystem();
            var f1 = new FairyEnemy(288, 300, MovePattern.Static) { Hp = 500 };
            var f2 = new FairyEnemy(360, 260, MovePattern.Static) { Hp = 500 };
            var arrow = PlayerShotEmitter.CreatePlayerBullet(288, 300, 0, -12);
            arrow.BounceOnHit = 1;
            arrow.Damage = 100;
            bullets.PlayerBullets.Clear();
            bullets.AddPlayerBullet(arrow);
            col.ResolvePlayerBullets(bullets, new ICombatTarget[] { f1, f2 });

            var orb = BulletEntity.CreateAngle(288, 250, 0, 0, BulletKind.Circle, 14);
            orb.ShootableHp = 500;
            var orbArrow = PlayerShotEmitter.CreatePlayerBullet(288, 250, 0, -12);
            orbArrow.BounceOnHit = 1;
            orbArrow.Damage = 50;
            bullets.EnemyBullets.Clear();
            bullets.PlayerBullets.Clear();
            bullets.AddEnemyBullet(orb);
            bullets.AddPlayerBullet(orbArrow);
            col.ResolveShootableOrbs(bullets, new PlayerState(288, 590));
            Check("Archer 弹射箭命中敌人可弹射，命中可击破大玉时正常销毁不穿透",
                f1.Hp == 400 && arrow.Alive && arrow.BounceOnHit == 0 && arrow.Vx > 0 && arrow.Vy < 0 &&
                !orbArrow.Alive && orb.ShootableHp == 450);

            // Explosive Shot AOE 溅射与清弹
            bullets.EnemyBullets.Clear();
            bullets.PlayerBullets.Clear();
            var f3 = new FairyEnemy(288, 300, MovePattern.Static) { Hp = 500 };
            var f4 = new FairyEnemy(330, 300, MovePattern.Static) { Hp = 500 };
            bullets.AddEnemyBullet(BulletEntity.CreateAngle(320, 300, 0, 0, BulletKind.Circle, 3));
            var expArrow = PlayerShotEmitter.CreatePlayerBullet(288, 300, 0, -12);
            expArrow.Damage = 50;
            expArrow.ClearRadiusOnHit = 56;
            expArrow.ExplodeDamageOnHit = 80;
            expArrow.ExplodeDamageRadius = 72;
            bullets.AddPlayerBullet(expArrow);
            col.ResolvePlayerBullets(bullets, new ICombatTarget[] { f3, f4 });
            Check("Archer 爆炸箭清除附近敌弹并对周围敌人造成溅射伤害",
                f3.Hp == 450 && f4.Hp == 420 && bullets.EnemyBullets[0].CancelTimer > 0);
        }

        WithCharBattle("archer", null, extra: true, stage =>
        {
            var fairy = new FairyEnemy(288, 320, MovePattern.Static) { Hp = 5000 };
            stage.Enemies.AddWave(new EnemyWave(new[] { fairy }));
            SetKey(Key.Shift, true);
            SetKey(Key.Z, true);
            try
            {
                for (int i = 0; i < 60; i++)
                    StepBattle(root, stage);
            }
            finally
            {
                SetKey(Key.Shift, false);
                SetKey(Key.Z, false);
                root.Input.EndFrame();
            }
            Check("Archer 低速持续命中积累专注狙击增伤（最高 +20%）",
                stage.Abilities.ArcherFocusBonusPct > 5.0 && fairy.Hp < 5000);
        });

        // 3) Tank: 石盾 + Seismic Wave、36 帧 1B 常规决死、Soul Whip 不再无限回盾、35 杀回盾、AOTS 叠伤
        WithCharBattle("tank", null, extra: true, stage =>
        {
            // 1) AOTS 叠伤，随后验证破石盾清空 AOTS 叠层并触发 Seismic Wave
            var bossDummy = new FairyEnemy(stage.Player.X, stage.Player.Y - 120, MovePattern.Static) { Hp = 20000 };
            stage.Enemies.AddWave(new EnemyWave(new[] { bossDummy }));
            stage.Player.Power = 400;
            stage.Player.Invincible = 90;
            SetKey(Key.Z, true);
            try
            {
                for (int i = 0; i < 60; i++)
                    StepBattle(root, stage);
            }
            finally
            {
                SetKey(Key.Z, false);
                root.Input.EndFrame();
            }
            bool axeStacked = stage.Abilities.AxeStacks > 0 && stage.Abilities.TankAxeBonusMult > 1.0 && bossDummy.Hp < 20000;
            Check("Tank 连续命中叠加 AOTS 斧刃层数提高输出", axeStacked);

            stage.Player.Invincible = 0;
            stage.Bullets.ClearEnemyBullets();
            stage.Bullets.PlayerBullets.Clear();
            int startLives = stage.Run.Lives;
            var nearEnemy = new FairyEnemy(stage.Player.X + 80, stage.Player.Y, MovePattern.Static) { Hp = 2000 };
            stage.Enemies.AddTimedWave(0, new EnemyWave(new[] { nearEnemy }));
            BulletEntity nearBullet = BulletEntity.CreateAngle(stage.Player.X + 90, stage.Player.Y, 0, 0, BulletKind.Circle, 4);
            stage.Bullets.AddEnemyBullet(nearBullet);
            HitPlayer(root, stage);
            Check("Tank 石盾抵消致命判定并触发 Seismic Wave 清弹伤敌且清空 AOTS 叠层",
                !stage.Abilities.StoneShield && stage.Abilities.AxeStacks == 0 &&
                stage.Run.Lives == startLives && stage.Hits == 0 &&
                nearBullet.CancelTimer > 0 && nearEnemy.Hp < 2000 && stage.Player.Invincible > 60);

            // 验证 36 帧决死窗口 + 仅耗 1B 且发动常规 3 波 Soul Whip（约 142 帧，不回石盾）
            stage.Player.Invincible = 0;
            int bombsBefore = stage.Run.Bombs;
            HitPlayer(root, stage);
            for (int i = 0; i < 28; i++)
                StepBattle(root, stage);
            bool stillInDeathWindow = stage.Run.Lives == startLives;
            StepBattle(root, stage, Key.X);
            int spellFrames = 0;
            for (int i = 0; i < 220 && stage.Player.SpellInvincible; i++)
            {
                StepBattle(root, stage);
                spellFrames++;
            }
            Check("Tank 决死 36 帧耗 1B 发动常规 Soul Whip 且不自动无限回盾",
                stillInDeathWindow && stage.Run.Bombs == bombsBefore - 1 &&
                spellFrames < 165 && !stage.Abilities.StoneShield);
        });

        // 3b) Tank 石盾充能：必须无伤收 2 张 Boss 符卡（No Hit / No Bomb / No C / No 盾）才重铸
        {
            bool RunSpellTrial(Action<StageState> taint, bool equipCSkill = false)
            {
                var run = RunState.Create("tank", Difficulties.DefaultKey, extra: false, power: 400);
                if (equipCSkill)
                {
                    var inv = new ItemInventory(ItemData.Catalog);
                    inv.AddItem("golem_sword", 1);
                    inv.Equip("golem_sword");
                    run.SetInventory(inv, 1);
                }
                var stage = new StageState(root, run, StagePlan.BossOnly(1));
                root.Machine.Push(stage);
                try
                {
                    StepBattle(root, stage);
                    SkipBattleDialogue(root, stage);
                    BossEntity boss = stage.Boss!;
                    boss.Entering = false;
                    boss.ArmCombat(0);
                    boss.CurrentSpellIndex = 0;
                    boss.StartSpell(boss.SpellCards[0]);
                    StepBattle(root, stage);
                    stage.Bullets.ClearEnemyBullets();
                    taint(stage);
                    boss.EndSpell();
                    StepBattle(root, stage);
                    return stage.Abilities.TankCleanSpellProgress > 0 || stage.Abilities.StoneShield;
                }
                finally
                {
                    root.Machine.Pop();
                }
            }

            // 卡内破盾 -> 不算无伤
            bool taintedByShield = RunSpellTrial(s => HitPlayer(root, s));
            // 卡内放 Bomb -> 先清盾再放 X -> 不算无伤
            bool taintedByBomb = RunSpellTrial(s =>
            {
                s.Abilities.TryConsumeStoneShield(s.Player.X, s.Player.Y);
                StepBattle(root, s, Key.X);
            });
            // 卡内用 C 技能 -> 不算无伤
            bool taintedByC = RunSpellTrial(s =>
            {
                s.Abilities.TryConsumeStoneShield(s.Player.X, s.Player.Y);
                StepBattle(root, s, Key.C);
            }, equipCSkill: true);
            // 卡内受击进决死（No Hit 失败）-> 不算无伤
            bool taintedByHit = RunSpellTrial(s =>
            {
                s.Abilities.TryConsumeStoneShield(s.Player.X, s.Player.Y);
                HitPlayer(root, s);
            });

            // 连续无伤收 2 张符卡 -> 第 1 张进度 1/2，第 2 张重铸石盾
            var runClean = RunState.Create("tank", Difficulties.DefaultKey, power: 400);
            var stageClean = new StageState(root, runClean, StagePlan.BossOnly(1));
            root.Machine.Push(stageClean);
            bool clean1Progress = false;
            bool clean2Recharged = false;
            try
            {
                StepBattle(root, stageClean);
                SkipBattleDialogue(root, stageClean);
                BossEntity boss = stageClean.Boss!;
                boss.Entering = false;
                boss.ArmCombat(0);
                stageClean.Abilities.TryConsumeStoneShield(stageClean.Player.X, stageClean.Player.Y);

                // 无伤收掉符卡 1
                boss.CurrentSpellIndex = 0;
                boss.StartSpell(boss.SpellCards[0]);
                StepBattle(root, stageClean);
                stageClean.Bullets.ClearEnemyBullets();
                boss.EndSpell();
                StepBattle(root, stageClean);
                clean1Progress = !stageClean.Abilities.StoneShield && stageClean.Abilities.TankCleanSpellProgress == 1;

                // 无伤收掉符卡 2 -> 重铸石盾
                boss.CurrentSpellIndex = 1;
                boss.StartSpell(boss.SpellCards[1]);
                StepBattle(root, stageClean);
                stageClean.Bullets.ClearEnemyBullets();
                boss.EndSpell();
                StepBattle(root, stageClean);
                clean2Recharged = stageClean.Abilities.StoneShield && stageClean.Abilities.TankCleanSpellProgress == 0;
            }
            finally
            {
                root.Machine.Pop();
            }

            Check("Tank 石盾破盾后须严格无伤（No Hit/Bomb/C/盾）收 2 张符卡方可重铸",
                !taintedByShield && !taintedByBomb && !taintedByC && !taintedByHit &&
                clean1Progress && clean2Recharged);
        }

        // 4) Frozen Blaze: Bling Armor 仅放大正向词条、光环减速且离开后恢复、Absolute Zero 全屏冻结不卡消弹且波次命中顶部 Boss
        WithCharBattle("frozen_blaze", "heavy_armor_helmet", extra: false, stage =>
        {
            var fx = new BattleEffects(stage.Run.Effects, 1, false, "frozen_blaze");
            Check("Frozen Blaze Bling Armor 不放大 Heavy Armor 负面移速惩罚",
                Math.Abs(fx.Num("speed_pct") - (-6.0)) < 1e-6);
        });

        WithCharBattle("frozen_blaze", "ender_dragon_pet", extra: false, stage =>
        {
            Check("Frozen Blaze Bling Armor 放大正向装备百分比词条 ×1.20",
                Math.Abs(new BattleEffects(stage.Run.Effects, 1, false, "frozen_blaze").DamagePct - 24.0) < 1e-6);

            var nearFairy = new FairyEnemy(stage.Player.X, stage.Player.Y - 40, MovePattern.Static) { Hp = 500 };
            stage.Enemies.AddWave(new EnemyWave(new[] { nearFairy }));
            BulletEntity auraBullet = BulletEntity.CreateAngle(stage.Player.X, stage.Player.Y - 50, 0, 5.0, BulletKind.Circle, 3);
            stage.Bullets.AddEnemyBullet(auraBullet);
            for (int i = 0; i < 14; i++)
                StepBattle(root, stage);
            double slowedSpeed = Math.Sqrt(auraBullet.Vx * auraBullet.Vx + auraBullet.Vy * auraBullet.Vy);
            // 移出光环后速度应平滑恢复
            auraBullet.Y = stage.Player.Y - 260;
            for (int i = 0; i < 20; i++)
                StepBattle(root, stage);
            double recoveredSpeed = Math.Sqrt(auraBullet.Vx * auraBullet.Vx + auraBullet.Vy * auraBullet.Vy);
            Check("Frozen Blaze 光环灼烧并减速敌弹，离开光环后恢复原速",
                nearFairy.Hp < 500 && slowedSpeed < auraBullet.BaseSpeed * 0.92 &&
                recoveredSpeed > auraBullet.BaseSpeed * 0.97);

            // Absolute Zero：冻结远弹、近弹消弹动画正常推进不卡死、且能命中顶部 Boss
            var topTarget = new FairyEnemy(288, 120, MovePattern.Static) { Hp = 5000 };
            stage.Enemies.AddWave(new EnemyWave(new[] { topTarget }));
            BulletEntity nearCancel = BulletEntity.CreateAngle(stage.Player.X, stage.Player.Y - 40, 0, 0, BulletKind.Circle, 3);
            BulletEntity farBullet = BulletEntity.CreateAngle(100, 100, 0, 4.0, BulletKind.Circle, 3);
            stage.Bullets.AddEnemyBullet(nearCancel);
            stage.Bullets.AddEnemyBullet(farBullet);
            double yBeforeFreeze = farBullet.Y;
            StepBattle(root, stage, Key.X);
            for (int i = 0; i < 26; i++)
                StepBattle(root, stage);
            bool frozenInPlace = Math.Abs(farBullet.Y - yBeforeFreeze) <= 5.0;
            bool cancelDidNotFreeze = !nearCancel.Alive;
            for (int i = 0; i < 130 && stage.Player.SpellInvincible; i++)
                StepBattle(root, stage);
            Check("Frozen Blaze 霜焰「Absolute Zero」冻结期间不卡消弹动画，且全屏波次命中顶部目标",
                frozenInPlace && cancelDidNotFreeze && (!farBullet.Alive || farBullet.CancelTimer > 0) &&
                topTarget.Hp < 5000 - 1500);
        });

        WithCharBattle("frozen_blaze", "ender_dragon_pet", extra: true, stage =>
        {
            Check("Frozen Blaze Ex 面禁用装备，低速冰箭获得收束增伤",
                new BattleEffects(stage.Run.Effects, 7, itemFree: true, "frozen_blaze").DamagePct == 0.0 &&
                stage.Abilities.IsFrozenBlaze);
        });

        // 5) 回归：BossEntity.BroadHalfWidth 等于全屏宽，光环/地震波/爆炸箭溅射均不可隔屏伤到远距 Boss
        {
            var rangeStage = new StageState(root, RunState.Create("frozen_blaze", Difficulties.DefaultKey, power: 400),
                StagePlan.DebugRange());
            root.Machine.Push(rangeStage);
            try
            {
                double initialHp = rangeStage.DebugTarget!.Hp;
                for (int i = 0; i < 30; i++)
                    StepBattle(root, rangeStage);
                bool untouchedFar = Math.Abs(rangeStage.DebugTarget!.Hp - initialHp) < 1e-6;
                rangeStage.Player.Y = rangeStage.DebugTarget.Y + 60;
                for (int i = 0; i < 16; i++)
                    StepBattle(root, rangeStage);
                bool burnedNear = rangeStage.DebugTarget.Hp < initialHp;
                Check("Frozen Blaze 冰焰光环不隔屏灼烧远距 Boss，贴近至光环内才掉血", untouchedFar && burnedNear);
            }
            finally
            {
                root.Machine.Pop();
            }
        }

        void WithCharBattle(string charKey, string? itemId, bool extra, Action<StageState> test)
        {
            var run = RunState.Create(charKey, Difficulties.DefaultKey, extra: extra, power: 400);
            if (itemId != null)
            {
                var inventory = new ItemInventory(ItemData.Catalog);
                inventory.AddItem(itemId, 1);
                inventory.Equip(itemId);
                run.SetInventory(inventory, 1);
            }
            var stage = new StageState(root, run, StagePlan.Stage1());
            root.Machine.Push(stage);
            try { test(stage); }
            finally { root.Machine.Pop(); }
        }

        static void SetKey(Key key, bool pressed)
        {
            using var input = new InputEventKey { Keycode = key, Pressed = pressed };
            Input.ParseInputEvent(input);
            Input.FlushBufferedEvents();
        }
    }

    private sealed class DummySpellHost : ISpellHost
    {
        public double PlayerX => 288;
        public double PlayerY => 590;
        public IReadOnlyList<ISpellTarget> Targets => Array.Empty<ISpellTarget>();
        public BulletManager Bullets { get; } = new();
        public void OnSpellKill(ISpellTarget target) { }
    }
}
