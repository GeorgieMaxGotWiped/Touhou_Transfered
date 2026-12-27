using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;

namespace TouhouTransfered.Core.Stage;

/// <summary>
/// 第一面「蜘蛛的巢穴 ~ Spider's Den」的关卡目录（东方原作道中逻辑）：
///
///   · 前半道中（1.2s–39.2s）：蛛巢弹链 × 点名速杀波 × 慢雨散弹 × 游丝微移狙 × 织网双拍守卫 × 对称丝弧收尾
///   · 42s 道中 Boss：Arachne（42 帧 SmoothEntry 平滑落位、无对话无缝开战、超时飞离）
///   · 后半道中（中 Boss 击破/逃跑后 +1.5s–+29.2s）：单发丝链 / 延迟丝环 / 错拍七玉双门卫 / 对称织网仪仗
///   · 关底 Boss：Arachne 三非三符
/// </summary>
public static class StageCatalog
{
    public const double AreaWidth = 576.0;
    public const int MidBossAppearFrame = 42 * 60;
    public const int PostStageDurationFrames = 32 * 60;

    /// <summary>
    /// 调试用：只保留关底 Boss 的一面（不刷道中、不出道中 Boss）。
    /// </summary>
    public static StageTimeline BossOnly(int shiftFrames = 0)
    {
        StageTimeline timeline = Stage1(shiftFrames);
        timeline.MidBossTime = 0;
        timeline.WaitForIntroClear = false;
        timeline.CreateMidBoss = null;
        timeline.BuildPostWaves = (_, _) => Array.Empty<EnemyWave>();
        return timeline;
    }

    /// <summary>
    /// 一面「蜘蛛的巢穴」。
    /// </summary>
    /// <param name="shiftFrames">
    /// 调试用时间平移（帧）：把整条时间轴往前挪，便于直接看后段波次或 Boss。
    /// 早于平移点的波次视为已经过场，不再补刷。
    /// </param>
    public static StageTimeline Stage1(int shiftFrames = 0)
    {
        var timeline = new StageTimeline
        {
            Name = "Stage 1",
            Subtitle = "蜘蛛的巢穴 ~ Spider's Den",
            StageNum = 1,
            MusicName = "巢穴深处 ~ Deep into the Den",
            BossMusicName = "蛛丝马迹！~ Spider's Fragments",
            Bgm = "sounds/musics/1_1.wav",
            BossBgmStart = "sounds/musics/1_2_start.wav",
            BossBgmLoop = "sounds/musics/1_2_loop.wav",
            MidBossTime = Math.Max(0, MidBossAppearFrame - shiftFrames) / 60.0,
            PostWavesMinFrame = 0,
            PostMidBossMinDuration = PostStageDurationFrames,
            DismissEnemiesOnBossSpawn = false,
            AnchorPostWavesAfterDialogue = true,
            SkipMidBossDialogue = true,
            BonusDrops = new[] { Items.PickupKind.OverfluxOrb },
        };

        timeline.BuildIntroWaves = enemies =>
        {
            void Wave(int frameOffset, string name, params EnemyEntity[] list)
            {
                int frame = frameOffset - shiftFrames;
                if (frame < 0)
                    return;
                enemies.AddTimedWave(frame, new EnemyWave(list, name: name));
            }

            // ---- Act 1 (1.2s - 11.5s): 蛛巢 8 连单发弹链 × 点名速杀波 × 游丝微移狙 ----
            for (int i = 0; i < 8; i++)
            {
                Wave(72 + i * 9, $"Act1 Chain L{i + 1}",
                    new DenFairy(-28.0, 56.0 + (i % 2) * 12.0, DenFairyTrack.ArcSweep,
                        DenFairyShot.SingleAimed, initialShootDelay: 24, maxShots: 1));
            }

            for (int i = 0; i < 8; i++)
            {
                Wave(210 + i * 9, $"Act1 Chain R{i + 1}",
                    new DenFairy(AreaWidth + 28.0, 56.0 + (i % 2) * 12.0, DenFairyTrack.ArcSweep,
                        DenFairyShot.SingleAimed, initialShootDelay: 24, green: true, maxShots: 1));
            }

            for (int i = 0; i < 5; i++)
            {
                double x = 104.0 + i * 92.0;
                double anchorY = 108.0 + (i % 2) * 22.0;
                Wave(372 + i * 16, $"Act1 Route Kill {i + 1}",
                    new DenFairy(x, -26.0, DenFairyTrack.DiveAndUturn, DenFairyShot.Aimed3Way,
                        anchorY: anchorY, stayFrames: 64, initialShootDelay: 42, green: i % 2 == 1));
            }

            for (int i = 0; i < 7; i++)
            {
                Wave(546 + i * 10, $"Act1 Silk Swoop L{i + 1}",
                    new SilkSwooper(-26.0, 72.0 + (i % 2) * 14.0, SilkSwooperShot.SingleNeedle,
                        dip: 92.0, initialShootDelay: 28));
            }

            // ---- Act 2 (12.2s - 22.6s): 3/4 奇偶灵 × 延迟丝环绽放 × 慢速落雨散弹 ----
            Wave(732, "Act2 Web OddEven Spirits",
                new WebWeaverSpirit(152.0, -32.0, WebSpiritShot.OddEven34,
                    anchorY: 122.0, stayFrames: 172, initialShootDelay: 20),
                new WebWeaverSpirit(424.0, -32.0, WebSpiritShot.OddEven34,
                    anchorY: 122.0, stayFrames: 172, initialShootDelay: 20));

            for (int i = 0; i < 7; i++)
            {
                Wave(810 + i * 10, $"Act2 Silk Swoop R{i + 1}",
                    new SilkSwooper(AreaWidth + 26.0, 72.0 + (i % 2) * 14.0, SilkSwooperShot.SingleNeedle,
                        dip: 92.0, initialShootDelay: 28));
            }

            Wave(972, "Act2 Center Silk Bloom",
                new WebWeaverSpirit(AreaWidth / 2.0, -32.0, WebSpiritShot.SilkBloomDelay,
                    anchorY: 112.0, stayFrames: 172, initialShootDelay: 22));

            for (int i = 0; i < 6; i++)
            {
                bool left = i % 2 == 0;
                double spawnX = left ? -28.0 : AreaWidth + 28.0;
                Wave(1014 + i * 14, $"Act2 Web Rain Sweep {i + 1}",
                    new DenFairy(spawnX, 84.0 + (i % 3) * 14.0, DenFairyTrack.SideSweep,
                        DenFairyShot.WebRain, stayFrames: 104, initialShootDelay: 24,
                        green: !left, seed: 100 + i));
            }

            for (int i = 0; i < 7; i++)
            {
                Wave(1140 + i * 10, $"Act2 Rear Chain L{i + 1}",
                    new DenFairy(-28.0, 60.0 + (i % 2) * 12.0, DenFairyTrack.ArcSweep,
                        DenFairyShot.SingleAimed, initialShootDelay: 24, green: true, maxShots: 1));
            }

            // ---- Act 3 (23.0s - 33.5s): 中型织网守卫核心 × 落雨伴舞 × 2 拍阶梯灵 ----
            Wave(1380, "Act3 Brood Spinner Core",
                new BroodGuardian(AreaWidth / 2.0, -40.0, BroodPattern.WebSpinner,
                    anchorY: 132.0, stayFrames: 320, hp: 260.0, initialShootDelay: 22));

            for (int i = 0; i < 6; i++)
            {
                bool left = i % 2 == 0;
                double offset = 88.0 + (i / 2) * 34.0;
                double x = left ? offset : AreaWidth - offset;
                Wave(1464 + i * 12, $"Act3 Flank Rain {i + 1}",
                    new DenFairy(x, -26.0, DenFairyTrack.DiveAndUturn, DenFairyShot.WebRain,
                        anchorY: 118.0, stayFrames: 74, initialShootDelay: 24,
                        green: !left, seed: 300 + i));
            }

            for (int i = 0; i < 7; i++)
            {
                Wave(1660 + i * 10, $"Act3 Flank Needle R{i + 1}",
                    new SilkSwooper(AreaWidth + 26.0, 74.0 + (i % 2) * 14.0, SilkSwooperShot.SingleNeedle,
                        dip: 92.0, initialShootDelay: 28));
            }

            Wave(1800, "Act3 Stepped Burst Spirits",
                new WebWeaverSpirit(160.0, -32.0, WebSpiritShot.Stepped2Burst,
                    anchorY: 118.0, stayFrames: 148, initialShootDelay: 22),
                new WebWeaverSpirit(416.0, -32.0, WebSpiritShot.Stepped2Burst,
                    anchorY: 118.0, stayFrames: 148, initialShootDelay: 22));

            // ---- Act 4 (34.6s - 39.2s): 对称游丝弯弧织网 × 收尾呼吸窗 ----
            for (int i = 0; i < 6; i++)
            {
                double y = 74.0 + (i % 2) * 14.0;
                Wave(2076 + i * 12, $"Act4 Gentle Web Arc {i + 1}",
                    new SilkSwooper(-26.0, y, SilkSwooperShot.GentleWebArc, dip: 92.0, initialShootDelay: 28),
                    new SilkSwooper(AreaWidth + 26.0, y, SilkSwooperShot.GentleWebArc, dip: 92.0, initialShootDelay: 28));
            }

            Wave(2190, "Act4 Rearguard Pair",
                new DenFairy(188.0, -26.0, DenFairyTrack.DiveAndUturn, DenFairyShot.Aimed3Way,
                    anchorY: 114.0, stayFrames: 66, initialShootDelay: 36),
                new DenFairy(388.0, -26.0, DenFairyTrack.DiveAndUturn, DenFairyShot.Aimed3Way,
                    anchorY: 114.0, stayFrames: 66, initialShootDelay: 36, green: true));
        };

        // 42s 出场的道中 Boss：蜘蛛女王 Arachne（42 帧平滑落位、无对话无缝开战、超时逃跑）
        timeline.CreateMidBoss = () =>
        {
            // 保留非符 1600 血，给慢速旋转丝线留下飞至下半场的时间。
            const double spoolHp = 2800;
            const double midBossHp = 1600 + spoolHp;
            var boss = new BossEntity("Arachne", midBossHp, AreaWidth / 2.0, -40.0, 22.0)
            {
                SmoothEntry = true,
                EntryTimer = 42,
                SpellByHpOnly = true,
                SpellResistance = 0.5,
                NonSpellLevel = 1,
                NonSpellTimeoutFrames = 22 * 60,
                MidBossEscapesOnTimeout = true,
                NonSpellFunc = ArachneSpells.NonSpellMidBoss,
                Color = BulletColor.Purple,
            };
            boss.MoveTo(AreaWidth / 2.0, 110.0);
            boss.AddSpellCard(new SpellCard("罠符「Luxurious Spool」", ArachneSpells.LuxuriousSpool,
                                            hpThreshold: spoolHp / midBossHp, endHpThreshold: 0.0,
                                            bgStyle: "spool", autoBreakFrames: 28 * 60));
            return boss;
        };

        // 道中 Boss 击破/逃跑后的后半道中（相对锚点帧起算，32s 后进关底；全部自然退场）
        timeline.BuildPostWaves = (enemies, anchorFrame) =>
        {
            var waves = new List<EnemyWave>();
            void Wave(int offset, string name, params EnemyEntity[] list)
            {
                var wave = new EnemyWave(list, name: name);
                waves.Add(wave);
                enemies.AddTimedWave(anchorFrame + offset, wave);
            }

            // ---- Act 5 (+1.5s - +11.0s): 左右丝链 × 延迟丝环灵 × 点名速杀波 ----
            for (int i = 0; i < 7; i++)
            {
                Wave(90 + i * 10, $"Act5 Post Chain L{i + 1}",
                    new DenFairy(-28.0, 58.0 + (i % 2) * 12.0, DenFairyTrack.ArcSweep,
                        DenFairyShot.SingleAimed, initialShootDelay: 24, maxShots: 1));
            }

            for (int i = 0; i < 7; i++)
            {
                Wave(210 + i * 10, $"Act5 Post Chain R{i + 1}",
                    new DenFairy(AreaWidth + 28.0, 58.0 + (i % 2) * 12.0, DenFairyTrack.ArcSweep,
                        DenFairyShot.SingleAimed, initialShootDelay: 24, green: true, maxShots: 1));
            }

            Wave(360, "Act5 Twin Silk Blooms",
                new WebWeaverSpirit(164.0, -32.0, WebSpiritShot.SilkBloomDelay,
                    anchorY: 122.0, stayFrames: 170, initialShootDelay: 24),
                new WebWeaverSpirit(412.0, -32.0, WebSpiritShot.SilkBloomDelay,
                    anchorY: 122.0, stayFrames: 170, initialShootDelay: 24));

            for (int i = 0; i < 4; i++)
            {
                double x = 128.0 + i * 106.0;
                Wave(468 + i * 16, $"Act5 Route Kill {i + 1}",
                    new DenFairy(x, -26.0, DenFairyTrack.DiveAndUturn, DenFairyShot.Aimed3Way,
                        anchorY: 108.0 + (i % 2) * 22.0, stayFrames: 60, initialShootDelay: 40,
                        green: i % 2 == 1));
            }

            // ---- Act 6 (+12.0s - +20.0s): 错拍七玉双门卫 × 两侧微移狙丝链 ----
            Wave(720, "Act6 Staggered Spool Wardens",
                new BroodGuardian(168.0, -40.0, BroodPattern.SpoolWarden,
                    anchorY: 132.0, stayFrames: 320, hp: 220.0, initialShootDelay: 22),
                new BroodGuardian(408.0, -40.0, BroodPattern.SpoolWarden,
                    anchorY: 132.0, stayFrames: 320, hp: 220.0, initialShootDelay: 56));

            for (int i = 0; i < 5; i++)
            {
                Wave(852 + i * 11, $"Act6 Swoop Chain L{i + 1}",
                    new SilkSwooper(-26.0, 76.0 + (i % 2) * 14.0, SilkSwooperShot.SingleNeedle,
                        dip: 90.0, initialShootDelay: 28));
            }

            for (int i = 0; i < 5; i++)
            {
                Wave(1020 + i * 11, $"Act6 Swoop Chain R{i + 1}",
                    new SilkSwooper(AreaWidth + 26.0, 76.0 + (i % 2) * 14.0, SilkSwooperShot.SingleNeedle,
                        dip: 90.0, initialShootDelay: 28));
            }

            // ---- Act 7 (+21.5s - +29.2s): 奇偶灵 × 对称丝弧仪仗 × 静默滑行收尾 ----
            Wave(1290, "Act7 Finale OddEven Spirit",
                new WebWeaverSpirit(AreaWidth / 2.0, -32.0, WebSpiritShot.OddEven34,
                    anchorY: 112.0, stayFrames: 168, initialShootDelay: 20));

            for (int i = 0; i < 6; i++)
            {
                double y = 76.0 + (i % 2) * 14.0;
                Wave(1380 + i * 12, $"Act7 Finale Web Arc {i + 1}",
                    new SilkSwooper(-26.0, y, SilkSwooperShot.GentleWebArc, dip: 92.0, initialShootDelay: 28),
                    new SilkSwooper(AreaWidth + 26.0, y, SilkSwooperShot.GentleWebArc, dip: 92.0, initialShootDelay: 28));
            }

            Wave(1512, "Act7 Finale Silk Blooms",
                new WebWeaverSpirit(180.0, -32.0, WebSpiritShot.SilkBloomDelay,
                    anchorY: 118.0, stayFrames: 148, initialShootDelay: 24),
                new WebWeaverSpirit(396.0, -32.0, WebSpiritShot.SilkBloomDelay,
                    anchorY: 118.0, stayFrames: 148, initialShootDelay: 24));

            return waves.ToArray();
        };

        // 关底 Boss：二非、三非靠最短时长过渡，前一符的结符线就是下一符的开符线。
        timeline.CreateBoss = () =>
        {
            const double queenStart = 2880; // 首圈大玉在符卡第 170 帧才分裂
            const double tornadoStart = queenStart + 2970;
            const double stringStart = tornadoStart + 2700;
            const double arachneHp = stringStart + 2250;
            var boss = new BossEntity("Arachne", arachneHp, AreaWidth / 2.0, -60.0, 22.0)
            {
                SpellByHpOnly = true,
                SpellResistance = 0.5,
                NonSpellLevel = 2,
                NonSpellMinDuration = 240,
                Color = BulletColor.Purple,
            };
            boss.MoveTo(AreaWidth / 2.0, 100.0);

            // 三张符卡的弹幕函数各自持有状态（织网的点列 / 扇形弹分组），一张符卡一个实例
            var soulString = new Stage1BossSpells.SoulString();
            var tornado = new Stage1BossSpells.TarantulaTornado();
            var darkQueen = new Stage1BossSpells.DarkQueenSoul();

            // 关底一非 / 二非 / 三非分别对应丝符 / 蛛符 / 魂符之前的专属东方风非符
            boss.NonSpellFuncs[0] = Stage1BossSpells.NonSpellArachne1;
            boss.NonSpellFuncs[1] = Stage1BossSpells.NonSpellArachne2;
            boss.NonSpellFuncs[2] = Stage1BossSpells.NonSpellArachne3;
            boss.NonSpellFunc = Stage1BossSpells.NonSpellArachne3;

            boss.AddSpellCard(new SpellCard("丝符「Soul String」", soulString.Tick,
                                            hpThreshold: stringStart / arachneHp, bgStyle: "thread"));
            boss.AddSpellCard(new SpellCard("蛛符「Tarantula's Tornado」", tornado.Tick,
                                            hpThreshold: tornadoStart / arachneHp, bgStyle: "tornado"));
            boss.AddSpellCard(new SpellCard("魂符「Dark Queen's Soul」", darkQueen.Tick,
                                            hpThreshold: queenStart / arachneHp, bgStyle: "soul"));
            return boss;
        };

        return timeline;
    }

    // ---------------- 符卡练习（源版 ui/practice.py 的 build_practice_boss） ----------------

    public static void ConfigurePractice(StageTimeline timeline, Core.Session.PracticeInfo info)
    {
        if (timeline.BossRush.Length > 0)
        {
            BossEncounter encounter = Array.Find(timeline.BossRush, boss => boss.Name == info.BossName)
                ?? timeline.BossRush[0];
            timeline.BossRush = [];
            timeline.CreateBoss = encounter.CreateBoss;
            timeline.BossSprite = encounter.Sprite;
            timeline.BossSpriteHeight = encounter.SpriteHeight;
        }
        StageCatalog.MakePractice(timeline, timeline.CreateMidBoss != null && info.MidBoss, info.CardIndex);
    }

    /// <summary>
    /// 练习用时间轴：只有一只 Boss、没有小怪波次，Boss 直接摆到指定符卡。
    /// 源版做法是「构建真实关卡 → 取出 Boss → arm_combat(0)/entering=False → 设血量为
    /// 该符卡触发线 → _start_spell(card)」，这里同一口径（见 <see cref="BuildPracticeBoss"/>）。
    /// </summary>
    public static StageTimeline Practice(bool midBoss, int cardIndex) =>
        MakePractice(Stage1(), midBoss, cardIndex);

    /// <summary>把任意一面的时间轴改造成「单 Boss 单符卡」的练习舞台（源版同口径）。</summary>
    public static StageTimeline MakePractice(StageTimeline timeline, bool midBoss, int cardIndex)
    {
        timeline.Name = "符卡练习";
        timeline.Subtitle = "Spell Practice";
        timeline.MidBossTime = 0;
        timeline.WaitForIntroClear = false;
        timeline.BuildIntroWaves = _ => { };
        timeline.BuildPostWaves = (_, _) => Array.Empty<EnemyWave>();
        timeline.PostWavesMinFrame = 0;

        Func<BossEntity>? factory = midBoss ? timeline.CreateMidBoss : timeline.CreateBoss;
        if (midBoss)
        {
            timeline.BossSprite = timeline.MidBossSprite;
            timeline.BossSpriteHeight = timeline.MidBossSpriteHeight;
        }
        timeline.CreateMidBoss = null;
        timeline.CreateBoss = () => BuildPracticeBoss(factory!, cardIndex);
        return timeline;
    }

    /// <summary>
    /// 源版 `build_practice_boss`：保留完整符卡序列（血环区间才对），但只打其中一张；
    /// 结符即击破由 <see cref="BossEntity.PracticeMode"/> 负责。
    /// </summary>
    public static BossEntity BuildPracticeBoss(Func<BossEntity> factory, int cardIndex)
    {
        BossEntity boss = factory();
        boss.PracticeMode = true;
        boss.Entering = false;
        boss.EntryTimer = 0;
        boss.ArmCombat(0);
        boss.UseRevivedHealth(cardIndex);

        if (cardIndex >= 0 && cardIndex < boss.SpellCards.Count)
        {
            SpellCard card = boss.SpellCards[cardIndex];
            if (card.HpThreshold is { } threshold)
                boss.Hp = Math.Round(threshold * boss.MaxHp);
            boss.CurrentSpellIndex = cardIndex;
            boss.StartSpell(card);
        }
        else if (boss.LastSpell != null)
        {
            boss.CurrentSpellIndex = boss.SpellCards.Count;
            boss.StartSpell(boss.LastSpell);
        }
        return boss;
    }

    /// <summary>练习选择界面用：列出该 Boss 的全部符卡名（含 Last Spell）。</summary>
    public static List<(string Name, bool Last)> PracticeCards(bool midBoss) =>
        PracticeCardsOf(Stage1(), midBoss);

    /// <summary>从任意一面的时间轴列出 Boss 的全部符卡名（含 Last Spell）。</summary>
    public static List<(string Name, bool Last)> PracticeCardsOf(StageTimeline timeline, bool midBoss)
    {
        BossEntity boss = (midBoss ? timeline.CreateMidBoss : timeline.CreateBoss)!();
        var cards = new List<(string, bool)>();
        foreach (SpellCard card in boss.SpellCards)
            cards.Add((card.Name, false));
        if (boss.LastSpell != null)
            cards.Add((boss.LastSpell.Name, true));
        return cards;
    }
}
