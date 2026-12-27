using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Player;

namespace TouhouTransfered.Core.Combat;

/// <summary>Shared by StageState and standalone practice simulations. No renderer or input dependencies.</summary>
internal static class BattleRules
{
    internal static void Shoot(BulletManager manager, PlayerState player, PlayerShotEmitter shot,
                               BattleEffects fx, CharacterAbilityState abilities, bool spiritActive = false)
    {
        shot.TickCadence();
        shot.TickPending(manager, player.X, player.Y);
        if (!player.CanShoot())
            return;

        shot.Fire(manager, new PlayerShotContext
        {
            PlayerX = player.X,
            PlayerY = player.Y,
            Power = player.Power,
            Focused = player.Focused,
            SpiritActive = spiritActive,
            DamagePct = fx.DamagePct,
            TrackingDamagePct = fx.TrackingDamagePct,
            NonTrackingDamagePct = fx.NonTrackingDamagePct,
            TrackingHighSpeedDamagePct = fx.TrackingHighSpeedDamagePct,
            FixedBulletAdd = fx.FixedBulletAdd,
            TrackingBulletAdd = fx.TrackingBulletAdd,
            Terminator = fx.Terminator,
            FixedDoubleDamageChance = fx.FixedDoubleDamageChance,
            UseCharacterAbilities = true,
            ArcherFocusBonusPct = abilities.ArcherFocusBonusPct,
            TankAxeBonusMult = abilities.TankAxeBonusMult,
        });
    }

    internal static void Home(BulletManager manager, List<ICombatTarget> targets)
    {
        if (targets.Count == 0)
            return;

        foreach (BulletEntity pb in manager.PlayerBullets)
        {
            if (!pb.Homing || !pb.Alive)
                continue;

            ICombatTarget target = targets[0];
            double best = double.MaxValue;
            foreach (ICombatTarget candidate in targets)
            {
                Hitbox box = candidate.Hitbox;
                double d = (box.X - pb.X) * (box.X - pb.X) + (box.Y - pb.Y) * (box.Y - pb.Y);
                if (d < best)
                {
                    best = d;
                    target = candidate;
                }
            }

            Hitbox aim = target.Hitbox;
            double dx = aim.X - pb.X;
            double dy = aim.Y - pb.Y;
            if (Math.Sqrt(dx * dx + dy * dy) < 1.0)
                continue;

            double speed = Math.Sqrt(pb.Vx * pb.Vx + pb.Vy * pb.Vy);
            if (speed < 0.01)
                speed = PlayerShotEmitter.BulletPlayerSpeed;

            double desired = Math.Atan2(dy, dx);
            double current = Math.Atan2(pb.Vy, pb.Vx);
            double diff = (desired - current + Math.PI) % (Math.PI * 2.0);
            if (diff < 0)
                diff += Math.PI * 2.0;   // Python 的 % 结果非负
            diff -= Math.PI;

            const double maxTurn = 0.15;
            double angle = Math.Abs(diff) <= maxTurn
                ? desired
                : current + Math.CopySign(maxTurn, diff);

            pb.Vx = Math.Cos(angle) * speed;
            pb.Vy = Math.Sin(angle) * speed;
            pb.Angle = angle;
        }
    }

    internal static void AddBossTargets(List<ICombatTarget> targets, BossEntity? boss, bool midBoss = false)
    {
        if (boss is { Alive: true, Phase: not (BossPhase.Reviving or BossPhase.Escaping) }
            && !(boss.SmoothEntry && boss.Entering)
            && boss.ExtraPattern is not ExtraSpells.BacteState)
        {
            // mid_boss 阶段的 Boss 是道中 Boss，源版对它不做 combat_enabled 过滤
            if (midBoss || boss.CombatEnabled)
            {
                if (!Stage4Spells.UsesGiantTargets(boss) && boss.Stage5Pattern is not Stage5Spells.ZooState)
                    targets.Add(boss);
                else if (Stage4Spells.UsesGiantTargets(boss))
                {
                    foreach (Stage4Spells.Giant giant in Stage4Spells.ActiveGiantTargets(boss))
                        targets.Add(giant);
                }

                foreach (ICombatTarget minion in Stage4Spells.ActiveTerracottaTargets(boss))
                    targets.Add(minion);

                if (boss.Stage5Pattern is Stage5Spells.ProfessorState professor)
                {
                    foreach (var guardian in professor.Guardians)
                        if (guardian.Alive)
                            targets.Add(guardian);
                }
                else if (boss.Stage5Pattern is Stage5Spells.LividState livid)
                {
                    foreach (var actor in livid.Doubles)
                        if (actor.Fake is { Alive: true } fake)
                            targets.Add(fake);
                }
                else if (boss.Stage5Pattern is Stage5Spells.ZooState zoo)
                {
                    foreach (var beast in zoo.Beasts)
                        if (beast.Target.Alive)
                            targets.Add(beast.Target);
                    if (zoo.Bear is { Target.Alive: true } bear)
                        targets.Add(bear.Target);
                }
            }
        }
    }

    internal static bool Stage6HazardHit(BossEntity? boss, PlayerState player) => boss?.Stage6Pattern switch
    {
        Stage6Spells.SlashState slash => slash.GrabHit,
        Stage6Spells.RayState ray => ray.Hits(new((float)player.X, (float)player.Y), player.HitboxRadius),
        _ => false,
    };

    internal static bool Stage5HazardHit(BossEntity? boss, PlayerState player)
    {
        if (boss?.Stage5Pattern is Stage5Spells.TerminalState { Caught: > 0 } terminal)
        {
            terminal.Caught = 0;
            return true;
        }
        if (boss?.Stage5Pattern is Stage5Spells.NuclearState nuclear)
        {
            double dx = player.X - boss.X, dy = player.Y - boss.Y;
            double radius = nuclear.Radius + player.HitboxRadius;
            return dx * dx + dy * dy <= radius * radius;
        }
        return false;
    }
}
