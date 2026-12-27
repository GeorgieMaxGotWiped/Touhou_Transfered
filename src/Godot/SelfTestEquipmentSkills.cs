using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game;

public static partial class SelfTest
{
    private static void TestEquipmentSkills()
    {
        var tested = new HashSet<string>();
        var (skill, player, bullets, effects, boss) = Skill("sword_of_bad_health");
        player.Lives = 1;
        bool refused = !skill.TryActivate(boss) && skill.Remaining == 1 && effects.BadHealthTimer == 0;
        player.Lives = 3;
        bool spent = skill.TryActivate(boss) && player.Lives == 2 && skill.Remaining == 0;
        Check("嗜血爆发保留最后一命，成功消耗 1 残机并持续 600 帧提高伤害",
            refused && spent && effects.LivesLostThisStage == 1 && effects.ArackTimer == 0 &&
            effects.BadHealthTimer == 600 && effects.DamagePct == 200 &&
            After(600, effects.TickTimers, () => effects.BadHealthTimer == 0 && effects.DamagePct == 0));

        (skill, player, bullets, _, _) = Skill("bonzos_staff");
        bool balloons = skill.TryActivate(null) && skill.Balloons.Count == 3 && skill.Remaining == 0 &&
            (player.X != 288 || player.Y != 500);
        var balloon = skill.Balloons[0];
        BulletEntity contact = EnemyBullet(bullets, balloon.X + 12, balloon.Y);
        BulletEntity splash = EnemyBullet(bullets, balloon.X + 62, balloon.Y);
        BulletEntity beyond = EnemyBullet(bullets, balloon.X + 100, balloon.Y);
        skill.ResolveInterceptions();
        Check("气球轰炸产生后坐力并在触弹时清除爆点附近弹幕",
            balloons && skill.Balloons.Count < 3 && contact.CancelTimer > 0 && splash.CancelTimer > 0 && beyond.CancelTimer == 0);

        (skill, player, bullets, _, _) = Skill("golem_sword");
        BulletEntity near = EnemyBullet(bullets, player.X + 38, player.Y);
        BulletEntity far = EnemyBullet(bullets, player.X + 50, player.Y);
        bool golem = skill.TryActivate(null) && near.CancelTimer > 0 && far.CancelTimer == 0;
        for (int i = 0; i < 3; i++)
            golem &= skill.TryActivate(null);
        Check("钢铁之击按擦弹圈清弹且每面限四次，新面重新计数",
            golem && skill.Remaining == 0 && !skill.TryActivate(null) && Skill("golem_sword").Skill.Remaining == 4);

        bool teleports = true;
        foreach (string id in new[] { "aspect_of_the_end", "enderman_pet", "enderman_pet_epic" })
        {
            (skill, player, _, _, _) = Skill(id);
            player.HandleInput(new PlayerInput { Right = true });
            teleports &= skill.TryActivate(null) && player.X == 438 && player.Y == 500 && skill.Remaining == 0;
        }
        Check("末影之剑和两种末影人宠物都能沿移动方向瞬移 150 像素", teleports);

        (skill, player, bullets, _, _) = Skill("tarantula_boots");
        BulletEntity behind = EnemyBullet(bullets, player.X - 10, player.Y);
        player.HandleInput(new PlayerInput { Right = true });
        refused = !skill.TryActivate(null) && skill.Remaining == 1;
        BulletEntity next = EnemyBullet(bullets, player.X + 50, player.Y + 4);
        BulletEntity later = EnemyBullet(bullets, player.X + 90, player.Y);
        Check("蛛影突袭无合格目标时保留次数，有目标时命中前方最近一发",
            refused && skill.TryActivate(null) && player.X == next.X && player.Y == next.Y &&
            next.CancelTimer > 0 && behind.CancelTimer == 0 && later.CancelTimer == 0);

        (skill, player, _, _, _) = Skill("end_stone_sword");
        bool stone = skill.TryActivate(null) && skill.MovementLocked && skill.Remaining == 2;
        for (int i = 0; i < 120; i++)
        {
            player.HandleInput(new PlayerInput { Right = true, Shoot = true });
            stone &= skill.MovementLocked;
            player.StopMovement();
            player.Step();
            stone &= player.Shooting && !player.CanBeHit() && player.X == 288;
            skill.Tick(null);
        }
        player.HandleInput(new PlayerInput { Right = true });
        player.Step();
        Check("不动金身锁移动并无敌 120 帧，期间能射击，结束后恢复",
            stone && !skill.MovementLocked && player.CanBeHit() && player.X > 288);

        (skill, player, bullets, _, _) = Skill("wither_cloak_sword");
        bool shield = skill.TryActivate(null) && skill.Shields.Count == 6;
        skill.Tick(null);
        var firstShield = skill.Shields[0];
        BulletEntity intercepted = EnemyBullet(bullets, firstShield.X, firstShield.Y);
        skill.ResolveInterceptions();
        Check("凋零护盾抵消一发即消失，剩余护盾 10 秒到期",
            shield && intercepted.CancelTimer > 0 && skill.Shields.Count == 5 &&
            After(599, () => skill.Tick(null), () => skill.Shields.Count == 5) &&
            After(1, () => skill.Tick(null), () => skill.Shields.Count == 0));

        (skill, player, bullets, _, _) = Skill("spirit_bow");
        BulletEntity existing = PlayerShotEmitter.CreatePlayerBullet(player.X, player.Y, 0, -10);
        bullets.AddPlayerBullet(existing);
        bool guided = skill.TryActivate(null) && existing.Homing && skill.SpiritActive;
        var emitter = new PlayerShotEmitter(PlayerShotSpec.Get("frozen_blaze"));
        emitter.Fire(bullets, new PlayerShotContext { PlayerX = player.X, PlayerY = player.Y, SpiritActive = skill.SpiritActive });
        Check("追踪领域转换场上和后续的普通自机弹并持续 600 帧",
            guided && bullets.PlayerBullets.Count > 1 && bullets.PlayerBullets.TrueForAll(shot => shot.Homing) &&
            After(600, () => skill.Tick(null), () => !skill.SpiritActive));

        (skill, player, bullets, _, boss) = Skill("aspect_of_the_dragons");
        BulletEntity above = EnemyBullet(bullets, player.X, player.Y + 29);
        BulletEntity below = EnemyBullet(bullets, player.X, player.Y + 30);
        Check("龙怒清除上方弹幕，造成 4800 伤害并生成龙焰效果",
            skill.TryActivate(boss) && above.CancelTimer > 0 && below.CancelTimer == 0 && boss.Hp == 5200 &&
            skill.Bursts.Count == 1 && skill.Bursts[0].Dragon);

        (skill, player, bullets, _, boss) = Skill("flower_of_truth");
        for (int i = 1; i <= 3; i++)
            EnemyBullet(bullets, player.X, player.Y - 12 - 5 * i);
        bool rose = skill.TryActivate(boss) && !skill.TryActivate(boss) && skill.Remaining == 1;
        for (int i = 0; i < 55; i++)
            skill.Tick(boss);
        Check("玫瑰追踪依次打掉三发敌弹，再造成 1200 伤害",
            rose && boss.Hp == 8800 && skill.Flower == null &&
            bullets.EnemyBullets.TrueForAll(bullet => bullet.CancelTimer > 0));

        (skill, player, bullets, _, boss) = Skill("giants_sword");
        BulletEntity across = EnemyBullet(bullets, player.X + 200, player.Y - 300);
        Check("巨人之剑清屏并按当前血量算一半伤害",
            skill.TryActivate(boss) && across.CancelTimer > 0 && boss.Hp == 5000 &&
            skill.Bursts.Count == 1 && !skill.Bursts[0].Dragon);

        (skill, player, _, _, boss) = Skill("precursor_eye");
        bool laser = skill.TryActivate(boss) && skill.LaserActive;
        boss.X = player.X + 23;
        skill.Tick(boss);
        bool outside = boss.Hp == 10000;
        boss.X = player.X + 22;
        Check("先驱激光持续 180 帧，每帧只向上命中横向 22 像素内的 Boss",
            laser && outside && After(179, () => skill.Tick(boss), () => !skill.LaserActive && boss.Hp == 6420));

        (skill, player, _, _, boss) = Skill("overflux_power_orb");
        bool overflux = !skill.TryActivate(null) && skill.Remaining == 1 && skill.TryActivate(boss);
        for (int i = 0; i < 300; i++)
            skill.Tick(boss);
        player.X += 100;
        skill.Tick(boss);
        overflux &= skill.PowerOrb is { Charge: 0 };
        player.X -= 100;
        Check("能量核心只在 Boss 战部署，离圈重置，连续充能 600 帧奖励残机",
            overflux && After(599, () => skill.Tick(boss), () => player.Lives == 3 && skill.PowerOrb is { Charge: 599 }) &&
            After(1, () => skill.Tick(boss), () => player.Lives == 4 && skill.PowerOrb == null));

        (skill, player, bullets, _, boss) = Skill("summoning_ring");
        bool summoned = skill.TryActivate(boss) && skill.Minions.Count == 2 &&
            After(26, () => skill.Tick(boss), () => bullets.PlayerBullets.Count == 2);
        foreach (BulletEntity shot in bullets.PlayerBullets)
        {
            summoned &= shot.Vy < 0 && shot.Damage == 150;
            EnemyBullet(bullets, shot.X, shot.Y);
        }
        skill.ResolveInterceptions();
        Check("唤灵生成两名随从，射弹能锁定 Boss 并抵消敌弹",
            summoned && bullets.PlayerBullets.TrueForAll(shot => !shot.Alive) &&
            bullets.EnemyBullets.TrueForAll(bullet => bullet.CancelTimer > 0));

        var forbidden = new EquipmentActiveSkill(ItemData.Catalog.CSkills["golem_sword"], player, bullets,
            BattleEffects.None(), _ => { });
        Check("16 件 C 技能装备均被自检覆盖，装备禁用时无法施放",
            tested.Count == 16 && tested.SetEquals(ItemData.Catalog.CSkills.Keys) &&
            !forbidden.TryActivate(boss) && forbidden.Definition == null);

        (EquipmentActiveSkill Skill, PlayerState Player, BulletManager Bullets, BattleEffects Effects, BossEntity Boss) Skill(string id)
        {
            tested.Add(id);
            var player = new PlayerState(288, 500);
            var bullets = new BulletManager();
            var effects = new BattleEffects(null);
            var boss = new BossEntity("Test Boss", 10000, 288, 400) { Entering = false };
            boss.ArmCombat(0);
            return (new EquipmentActiveSkill(ItemData.Catalog.CSkills[id], player, bullets, effects, _ => { }, new Random(14)),
                player, bullets, effects, boss);
        }
    }

    private static bool After(int frames, Action tick, Func<bool> condition)
    {
        for (int i = 0; i < frames; i++)
            tick();
        return condition();
    }

    private static BulletEntity EnemyBullet(BulletManager manager, double x, double y)
    {
        BulletEntity bullet = BulletEntity.CreateAngle(x, y, 0, 0, BulletKind.Circle, 3);
        manager.AddEnemyBullet(bullet);
        return bullet;
    }
}
