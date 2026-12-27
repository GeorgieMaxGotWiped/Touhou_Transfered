using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Game;

public static partial class ParityRunner
{
    // 对应 parity_extra.py 的源版目录。新增原创符卡不扩大源版覆盖范围。
    private static readonly SpellPattern[][] SourceCards =
    [
        [ExtraSpells.TemporalRace, ExtraSpells.WizardBrawl, ExtraSpells.QuadLink],
        [ExtraSpells.Riftwalker, ExtraSpells.WyldWoods, ExtraSpells.LeechSupreme,
         ExtraSpells.Mirrorverse, ExtraSpells.VoltHarvest, ExtraSpells.Campaign],
    ];

    private static readonly HashSet<SpellPattern> Redesigned =
        [ExtraSpells.VoltHarvest, ExtraSpells.Mirrorverse];

    public static int RunExtra(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到 Ex 参考数据 {path}");
            return 1;
        }

        BossEncounter[] encounters = StageCatalogEx.Extra().BossRush;
        var missing = new HashSet<(int Boss, int Card)>();
        for (int i = 0; i < SourceCards.Length; i++)
            for (int j = 0; j < SourceCards[i].Length; j++)
                missing.Add((i, j));

        BossEntity? boss = null;
        SpellCard? card = null;
        BulletManager bullets = new();
        const double dt = 1.0 / 60;
        bool moving = false;
        bool brawl = false;
        bool redesigned = false;
        int cards = 0, skipped = 0, frames = 0, totalFrames = 0, mismatch = 0, failed = 0;
        string label = string.Empty, firstMismatch = string.Empty;
        double maxPosition = 0, maxVelocity = 0;
        int sampleBullets = 0;
        foreach (string line in File.ReadLines(path))
        {
            using JsonDocument doc = JsonDocument.Parse(line);
            JsonElement row = doc.RootElement;
            if (row.GetArrayLength() == 4)
            {
                NoteCard();
                int bossIndex = row[0].GetInt32(), index = row[1].GetInt32();
                if (!missing.Remove((bossIndex, index)))
                {
                    GD.PrintErr($"[Parity] Ex 未知或重复的源版符卡 {bossIndex}/{index}");
                    return 1;
                }
                moving = row[3].GetBoolean();
                brawl = bossIndex == 0 && index == 1;
                boss = encounters[bossIndex].CreateBoss();
                boss.Entering = false;
                boss.X = 288;
                boss.Y = 120;
                boss.ArmCombat(0);
                card = boss.SpellCards[index];
                label = $"{boss.Name} / {card.Name}";
                if (card.Pattern != SourceCards[bossIndex][index] || card.Name != row[2].GetString())
                {
                    GD.PrintErr($"[Parity] Ex 符卡名称不符 {label}");
                    return 1;
                }
                redesigned = Redesigned.Contains(card.Pattern);
                boss.Hp = Math.Round(card.HpThreshold!.Value * boss.MaxHp);
                boss.CurrentSpellIndex = index;
                boss.StartSpell(card);
                bullets = new BulletManager { DeferScreenCancel = true };
                cards++;
                frames = mismatch = 0;
                maxPosition = maxVelocity = 0;
                firstMismatch = string.Empty;
                continue;
            }
            if (boss == null || card == null || row.GetArrayLength() is not (11 or 12) ||
                row[0].GetInt32() != frames + 1)
            {
                GD.PrintErr("[Parity] Ex 逐帧数据格式无效");
                return 1;
            }

            frames++;
            if (redesigned)
                continue;
            totalFrames++;
            double px = moving ? 288 + 180 * Math.Sin(frames / 74.0) : 288;
            double py = moving ? 470 + 154 * Math.Sin(frames / 98.0) : 560;
            bullets.Update(dt, px, py);
            boss.Update(dt, bullets, px, py);
            if (brawl && frames == 321 && bullets.EnemyBullets.Find(bullet =>
                bullet.Alive && bullet.ShootableHp > 0 && bullet.CancelTimer == 0) is { } orb)
            {
                var shot = new BulletEntity(orb.X, orb.Y, 0, 0) { Damage = 100 };
                bullets.AddPlayerBullet(shot);
                new CollisionSystem().ResolveShootableOrbs(bullets, new PlayerState(px, py));
                bullets.PlayerBullets.Clear();
            }
            bullets.Compact();
            int count = 0;
            double x = 0, y = 0, vx = 0, vy = 0;
            foreach (BulletEntity bullet in bullets.EnemyBullets)
            {
                if (bullet.Harmless || bullet.CancelTimer > 0)
                    continue;
                count++;
                x += bullet.X;
                y += bullet.Y;
                vx += bullet.Vx;
                vy += bullet.Vy;
            }
            double bossError = Math.Max(Math.Abs(boss.X - row[2].GetDouble()), Math.Abs(boss.Y - row[3].GetDouble()));
            double pointError = Math.Max(Math.Abs(x - row[7].GetDouble()), Math.Abs(y - row[8].GetDouble()));
            double speedError = Math.Max(Math.Abs(vx - row[9].GetDouble()), Math.Abs(vy - row[10].GetDouble()));
            bool spellActive = ReferenceEquals(boss.CurrentSpell, card);
            int expectedTimer = row[1].GetInt32();
            int expectedCount = row[6].GetInt32();
            string sampleError = string.Empty;
            if (row.GetArrayLength() == 12)
            {
                sampleError = CompareExtraSample(bullets, row[11]);
                sampleBullets += row[11].GetArrayLength();
            }
            maxPosition = Math.Max(maxPosition, pointError);
            maxVelocity = Math.Max(maxVelocity, speedError);
            if (card.Timer == expectedTimer && spellActive == row[4].GetBoolean() &&
                boss.SpellTimerHold == row[5].GetInt32() && count == expectedCount &&
                bossError <= .005 && pointError <= .05 && speedError <= .005 && sampleError.Length == 0)
                continue;
            mismatch++;
            if (firstMismatch.Length == 0)
                firstMismatch = $"第 {frames} 帧，符卡计时 {card.Timer}/{expectedTimer}，" +
                    $"敌弹 {count}/{expectedCount}，Boss 位置误差 {bossError:F3}，" +
                    $"位置和误差 {pointError:F3}，速度和误差 {speedError:F3}{sampleError}";
        }
        NoteCard();
        if (missing.Count != 0 || totalFrames == 0 || failed != 0)
        {
            if (missing.Count != 0)
                GD.PrintErr($"[Parity] Ex 缺少源版符卡 {string.Join(",", missing)}");
            GD.PrintErr($"[Parity] 判定：未通过（Ex 共 {cards} 张，缺少 {missing.Count} 张，跳过 {skipped} 张，已对拍 {totalFrames} 帧，{failed} 张有差异或缺少数据）");
            return 1;
        }
        GD.Print($"[Parity] 判定：通过（Ex 源版 {cards - skipped} 张符卡共 {totalFrames} 帧，逐帧统计及 {sampleBullets} 发弹幕抽样一致）");
        return 0;

        void NoteCard()
        {
            if (boss == null)
                return;
            if (mismatch > 0 || frames == 0)
                failed++;
            if (redesigned)
            {
                skipped++;
                GD.Print($"[Parity] {label}：已重制，由符卡练习自检覆盖");
                return;
            }
            GD.Print($"[Parity] {label}：{frames - mismatch}/{frames} 帧通过，" +
                $"弹幕位置和最大误差 {maxPosition:F3}，速度和最大误差 {maxVelocity:F3}" +
                (mismatch > 0 ? $"；首次差异 {firstMismatch}" : string.Empty));
        }
    }

    private static string CompareExtraSample(BulletManager manager, JsonElement expected)
    {
        var cells = new Dictionary<(BulletKind Kind, bool Harmless, int X, int Y), List<BulletEntity>>();
        int count = 0;
        foreach (BulletEntity bullet in manager.EnemyBullets)
        {
            if (bullet.CancelTimer > 0)
                continue;
            var index = (bullet.Kind, bullet.Harmless, (int)Math.Floor(bullet.X), (int)Math.Floor(bullet.Y));
            if (!cells.TryGetValue(index, out List<BulletEntity>? nearby))
                cells.Add(index, nearby = new List<BulletEntity>());
            nearby.Add(bullet);
            count++;
        }
        if (count != expected.GetArrayLength())
            return $"，单发弹幕样本数量 {count}/{expected.GetArrayLength()}";

        foreach (JsonElement item in expected.EnumerateArray())
        {
            var kind = (BulletKind)item[0].GetInt32();
            double px = item[1].GetDouble(), py = item[2].GetDouble();
            double vx = item[3].GetDouble(), vy = item[4].GetDouble();
            bool safe = item[5].GetBoolean();
            int x = (int)Math.Floor(px), y = (int)Math.Floor(py);
            if (!Match())
                return $"，样本缺少 {kind} ({px:F2},{py:F2}) v=({vx:F3},{vy:F3}) harmless={safe}";

            bool Match()
            {
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (!cells.TryGetValue((kind, safe, x + dx, y + dy), out var nearby))
                            continue;
                        for (int i = 0; i < nearby.Count; i++)
                        {
                            BulletEntity bullet = nearby[i];
                            if (Math.Abs(bullet.X - px) > .005 || Math.Abs(bullet.Y - py) > .005 ||
                                Math.Abs(bullet.Vx - vx) > .0005 || Math.Abs(bullet.Vy - vy) > .0005)
                                continue;
                            nearby.RemoveAt(i);
                            return true;
                        }
                    }
                return false;
            }
        }
        return string.Empty;
    }
}
