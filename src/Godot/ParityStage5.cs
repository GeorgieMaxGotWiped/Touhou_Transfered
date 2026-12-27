using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Game;

public static partial class ParityRunner
{
    private static int RunStage5(JsonElement meta, string[] lines)
    {
        int frames = meta.GetProperty("frames").GetInt32();
        double px = meta.GetProperty("player")[0].GetDouble();
        double py = meta.GetProperty("player")[1].GetDouble();
        double damage = meta.GetProperty("boss_damage").GetDouble();
        int hold = meta.GetProperty("hold_spell").GetInt32();
        if (frames <= 0 || hold <= 0 || lines.Length != frames + 1)
            return 1;

        StageTimeline timeline = Battle.StagePlan.ForStage(5).Timeline;
        var director = new StageDirector(timeline);
        var enemies = new EnemyManager();
        var bullets = new BulletManager { DeferScreenCancel = true };
        var random = new RandomSource(RandomScript(meta));
        var audit = new StageBulletAudit();
        var spells = new HashSet<(string Boss, int Card)>();
        BossEntity? boss = null;
        int firstBossDifference = 0;
        int clearedAt = 0;
        int bossDifferences = 0;
        for (int frame = 1; frame <= frames; frame++)
        {
            const double dt = 1.0 / 60;
            bullets.Update(dt, px, py);
            if (boss is { Alive: true, CombatEnabled: true })
            {
                SpellCard? card = boss.CurrentSpell;
                if (card is { } && card.Timer >= hold)
                {
                    if (boss.Name == "Goldor" && boss.CurrentSpellIndex == 0)
                        boss.EndSpell();
                    else if (boss.Stage5Pattern is Stage5Spells.MaxorState { Phase: Stage5Spells.MaxorPhase.Frenzy } frenzy)
                    {
                        foreach (Stage5Spells.Crystal crystal in frenzy.Crystals)
                            crystal.Collected = true;
                        frenzy.Collected = frenzy.Crystals.Length;
                    }
                }
                if (card == null || card.Timer >= hold)
                    boss.TakeDamage(damage);
                boss.Update(dt, bullets, px, py);
            }
            else if (boss is { Alive: true })
            {
                boss.Update(dt, bullets, px, py);
            }

            if (director.Phase != StagePhase.Cleared)
            {
                StageSignal signal = director.Tick(enemies, false, boss is { Alive: true });
                if (signal == StageSignal.BossSpawn)
                {
                    BossEncounter encounter = timeline.BossRush[director.EncounterIndex];
                    boss = encounter.CreateBoss();
                    boss.Random = random;
                    if (encounter.OpenWithSpell)
                    {
                        boss.Entering = false;
                        boss.EntryTimer = 0;
                        boss.StartSpell(boss.SpellCards[0]);
                        boss.ArmCombat(0);
                    }
                    else
                    {
                        boss.ArmCombat(36);
                    }
                }
                else if (signal == StageSignal.Cleared)
                {
                    clearedAt = frame;
                }
            }

            if (boss?.CurrentSpell != null)
                spells.Add((boss.Name, boss.CurrentSpellIndex));
            using JsonDocument document = JsonDocument.Parse(lines[frame]);
            JsonElement row = document.RootElement;
            string sourcePhase = row[0].GetString() ?? "";
            audit.Compare(frame, sourcePhase, row[2], bullets);

            string actualPhase = boss == null ? "opening" : $"{boss.Name} {PhaseName(boss.Phase)} {boss.CurrentSpellIndex}";
            double sourceHp = row[1].ValueKind == JsonValueKind.Null ? 0 : row[1].GetDouble();
            double actualHp = boss?.Hp ?? 0;
            if (sourcePhase != actualPhase || Math.Abs(sourceHp - actualHp) > 1e-3)
            {
                bossDifferences++;
                if (firstBossDifference == 0)
                {
                    firstBossDifference = frame;
                    GD.Print($"[Parity] 第五面 Boss 首差第 {frame} 帧，{actualPhase} HP {actualHp:0.###} / " +
                             $"源版 {sourcePhase} HP {sourceHp:0.###}");
                }
            }
        }

        GD.Print($"[Parity] 第五面 Godot 覆盖 {spells.Count}/10 张符卡，通关于第 {clearedAt} 帧，" +
                 $"Boss 数据 {bossDifferences} 帧有差异");
        bool bulletPass = audit.Print(5, frames);
        bool pass = bulletPass && firstBossDifference == 0 && clearedAt == frames && spells.Count == 10;
        GD.Print($"[Parity] 判定：{(pass ? "通过" : "未通过")}（第五面 Boss、通关与弹幕）");
        return pass ? 0 : 1;
    }
}
