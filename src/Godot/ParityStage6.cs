using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Game;

public static partial class ParityRunner
{
    private static string? Stage6Mechanic(BossEntity boss) => boss.Stage6Pattern switch
    {
        Stage6Spells.DominionState dominion => $"dominion {dominion.ActiveBorderCount}",
        Stage6Spells.RelicState => "relics",
        Stage6Spells.DragonState { Dive: > 0 } dragon => $"dragon dive {dragon.Statue}",
        Stage6Spells.DragonState { Warning: > 0 } dragon => $"dragon warning {dragon.Statue}",
        Stage6Spells.DragonState => "dragon orbit",
        Stage6Spells.SlashState { Cracks.Count: > 0 } => "slash warning",
        Stage6Spells.RayState { Active: true } ray => $"ray {ray.Count}",
        Stage6Spells.RayState => "ray charge",
        Stage6Spells.SlumberState slumber => $"slumber {(slumber.Releasing ? "release" : "gather")} {slumber.Cycle}",
        _ => null,
    };

    private static int RunStage6(JsonElement meta, string[] lines)
    {
        int frames = meta.GetProperty("frames").GetInt32();
        double px = meta.GetProperty("player")[0].GetDouble();
        double py = meta.GetProperty("player")[1].GetDouble();
        int clearEvery = meta.GetProperty("enemy_clear_every").GetInt32();
        double damage = meta.GetProperty("boss_damage").GetDouble();
        int holdSpell = meta.GetProperty("hold_spell").GetInt32();
        int bulletRows = meta.TryGetProperty("bullet_rows", out JsonElement rows) ? rows.GetInt32() : 0;
        int eventEnd = lines.Length - bulletRows;
        var bulletAudit = bulletRows > 0 ? new StageBulletAudit() : null;
        if (frames <= 0 || clearEvery <= 0 || holdSpell <= 0 || eventEnd <= 1 ||
            (bulletRows != 0 && bulletRows != frames))
        {
            GD.PrintErr("[Parity] 第六面参考数据参数无效");
            return 1;
        }

        var timeline = Battle.StagePlan.ForStage(6).Timeline;
        var director = new StageDirector(timeline);
        var enemies = new EnemyManager();
        var bullets = new BulletManager { DeferScreenCancel = true };
        RandomSource? wispRandom = meta.TryGetProperty("wisp_randoms", out JsonElement wispSamples)
            && wispSamples.GetArrayLength() > 0
            ? new RandomSource(wispSamples.EnumerateArray().Select(sample => sample.GetDouble()))
            : null;
        RandomSource? combatRandom = meta.TryGetProperty("combat_randoms", out JsonElement combatSamples)
            && combatSamples.GetArrayLength() > 0
            ? new RandomSource(combatSamples.EnumerateArray().Select(sample => sample.GetDouble()))
            : null;
        var approach = new Stage6Approach(wispRandom, combatRandom);
        director.Start(enemies);

        BossEntity? boss = null;
        var events = new List<(string Kind, int Frame, string Value)>();
        var previous = new Dictionary<string, string>();
        const double dt = 1.0 / 60;
        for (int frame = 1; frame <= frames; frame++)
        {
            bullets.Update(dt, px, py);
            if (frame % clearEvery == 0)
                foreach (EnemyEntity enemy in enemies.ActiveEnemies)
                    if (enemy.Alive && enemy is not KaemanWatchSkull)
                        enemy.TakeDamage(1e9);

            if (boss is { Alive: true, CombatEnabled: true } &&
                (boss.CurrentSpell is null || boss.CurrentSpell.Timer >= holdSpell))
                boss.TakeDamage(damage);

            if (director.Phase == StagePhase.Intro)
            {
                enemies.Update(dt, bullets, px, py);
                approach.Tick(frame, enemies, bullets, px, py);
                foreach ((int start, EnemyWave wave) in enemies.TimedWaves)
                    if (start == frame && wave.Spawned)
                        events.Add(("wave", frame, $"{wave.Name} {wave.Enemies.Count}"));
            }
            else if (boss is { Alive: true })
                boss.Update(dt, bullets, px, py);

            switch (director.Tick(enemies, midBossAlive: false, bossAlive: boss is { Alive: true }))
            {
                case StageSignal.BossSpawn:
                    enemies.DismissAll();
                    boss = timeline.CreateBoss!();
                    if (combatRandom != null)
                        boss.Random = combatRandom;
                    boss.ArmCombat(36);
                    events.Add(("dialogue", frame, "boss_pre"));
                    break;
                case StageSignal.Cleared:
                    events.Add(("dialogue", frame, "boss_post"));
                    break;
            }

            string phase = director.Phase switch
            {
                StagePhase.Boss => "boss",
                StagePhase.Cleared => "cleared",
                _ => Stage6Approach.PhaseAt(frame),
            };
            Note("phase", frame, phase);
            Note("skull", frame, director.Phase == StagePhase.Intro ? approach.SkullPhase : "none");
            Note("ghost", frame, director.Phase == StagePhase.Intro
                ? approach.CurrentGhost?.Name.ToLowerInvariant() ?? "none" : "none");
            if (boss != null)
            {
                string bossPhase = boss.Phase switch
                {
                    BossPhase.Entry => "entry",
                    BossPhase.NonSpell => "non_spell",
                    BossPhase.Spell => "spell",
                    _ => "defeated",
                };
                Note("boss", frame, $"{bossPhase} {boss.CurrentSpellIndex}");
                if (boss.CurrentSpell is { Timer: 0 })
                    Note("spell_hp", frame, $"{Math.Round(boss.Hp):0}");
                if (Stage6Mechanic(boss) is { } mechanic)
                    Note("mechanic", frame, mechanic);
            }

            if (bulletAudit != null)
            {
                using JsonDocument sample = JsonDocument.Parse(lines[eventEnd + frame - 1]);
                JsonElement row = sample.RootElement;
                bulletAudit.Compare(frame, row[0].GetString() ?? phase, row[1], bullets);
            }
            if (director.Phase == StagePhase.Cleared)
                break;
        }

        var expected = new List<(string Kind, int Frame, string Value)>();
        for (int i = 1; i < eventEnd; i++)
        {
            using JsonDocument document = JsonDocument.Parse(lines[i]);
            JsonElement item = document.RootElement;
            expected.Add((item[0].GetString() ?? "", item[1].GetInt32(), item[2].GetString() ?? ""));
        }
        int errors = 0;
        for (int i = 0; i < Math.Min(expected.Count, events.Count); i++)
        {
            if (events[i] == expected[i])
                continue;
            if (errors++ < 8)
                GD.PrintErr($"[Parity] 第六面事件 {i + 1}：迁移版 {events[i]}，源版 {expected[i]}");
        }
        errors += Math.Abs(expected.Count - events.Count);
        bool eventsOk = errors == 0 && director.Phase == StagePhase.Cleared;
        bool bulletsOk = bulletAudit == null || bulletAudit.Print(6, frames);
        bool pass = eventsOk && bulletsOk;
        string audit = bulletAudit == null ? "未采集" : bulletsOk ? "一致" : "有差异";
        GD.Print($"[Parity] 判定：{(pass ? "通过" : "未通过")}（第六面 {director.Frame} 帧，" +
                 $"事件 {events.Count}/{expected.Count} 条，{errors} 处不符，通关={director.Phase == StagePhase.Cleared}，弹幕{audit}）");
        return pass ? 0 : 1;

        void Note(string kind, int frame, string value)
        {
            if (previous.GetValueOrDefault(kind) == value)
                return;
            events.Add((kind, frame, value));
            previous[kind] = value;
        }
    }
}
