using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;

namespace TouhouTransfered.Core.Stage;

/// <summary>
/// 第二面「末地最底层 ~ Dragon's Nest」的时间轴（东方原作道中编排）：
///
///   · 前半道中（0–44s）：单发整队弹链 + 点名速杀波 + 慢速落雨散弹 × 高速狙双轴 + 对称固定弯弧网
///   · 44s 道中 Boss：End Stone Protector（SmoothEntry 42 帧快速落位、无对话无缝开战、超时飞离）
///   · 后半道中（中 Boss 击破/逃跑后 +1.5s–+34s）：晶壁折射 / 错拍双门卫 / 终末固定鳞幕仪仗
///   · 关底 Ender Dragon：三张东方风专属非符、三张符卡 + Last Spell
/// </summary>
public static class StageCatalog2
{
    // 各段由后往前累加。晶符留出第二组水晶反向共鸣的时间，非符和其余符卡血量不变。
    private const double WingsStartHp = 3120;
    private const double CrystalEndHp = WingsStartHp + 672;
    private const double CrystalStartHp = CrystalEndHp + 3456;
    private const double FireEndHp = CrystalStartHp + 1152;
    private const double FireStartHp = FireEndHp + 2688;
    public const double DragonMaxHp = FireStartHp + 3360;
    public const int MidBossAppearFrame = 44 * 60;
    public const int PostStageDurationFrames = 34 * 60;

    /// <summary>二面「末地最底层」。</summary>
    /// <param name="shiftFrames">调试用时间平移（帧），与一面同口径。</param>
    public static StageTimeline Stage2(int shiftFrames = 0)
    {
        var timeline = new StageTimeline
        {
            Name = "Stage 2",
            Subtitle = "末地最底层 ~ Dragon's Nest",
            StageNum = 2,
            MusicName = "末影之底 ~ Depths of the End",
            BossMusicName = "龙之怒嚎 ~ Dragon's Wrath",
            Bgm = "sounds/musics/2_1.wav",
            BossBgmStart = "sounds/musics/2_2_start.wav",
            BossBgmLoop = "sounds/musics/2_2_loop.wav",
            MidBossTime = Math.Max(0, MidBossAppearFrame - shiftFrames) / 60.0,
            PostWavesMinFrame = 0,
            PostMidBossMinDuration = PostStageDurationFrames,
            DismissEnemiesOnBossSpawn = false,
            AnchorPostWavesAfterDialogue = true,
            SkipMidBossDialogue = true,
            MidBossSprite = "sprites/bosses/new/End_Stone_Protector.png",
            BossSprite = "sprites/bosses/new/Ender_Dragon.png",
            // 源版 size(26) * 2 * sprite_scale（道中 2.6 / 关底 2.4）
            MidBossSpriteHeight = 26.0 * 2.0 * 2.6,
            BossSpriteHeight = 26.0 * 2.0 * 2.4,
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

            // ---- Act 1 (1.8s - 10.3s): 12 连单发整队弹链 + 点名速杀波 ----
            for (int i = 0; i < 12; i++)
            {
                Wave(108 + i * 8, $"Act1 Chain L{i + 1}",
                    new EndMothFairy(-28.0, 54.0 + (i % 2) * 14.0, MothTrack.ArcSweep,
                        MothShot.SingleAimed, initialShootDelay: 24, maxShots: 1));
            }

            for (int i = 0; i < 12; i++)
            {
                Wave(252 + i * 8, $"Act1 Chain R{i + 1}",
                    new EndMothFairy(AreaWidth + 28.0, 54.0 + (i % 2) * 14.0, MothTrack.ArcSweep,
                        MothShot.SingleAimed, initialShootDelay: 24, cyan: true, maxShots: 1));
            }

            // 点名速杀波：从左向右依次落位，蓄力 36 帧再射 3-way 狙
            for (int i = 0; i < 6; i++)
            {
                double x = 96.0 + i * 76.0;
                double anchorY = 108.0 + (i % 2) * 26.0;
                Wave(420 + i * 14, $"Act1 Route Kill {i + 1}",
                    new EndMothFairy(x, -26.0, MothTrack.DiveAndUturn, MothShot.Aimed3Way,
                        anchorY: anchorY, stayFrames: 64, initialShootDelay: 36, cyan: i % 2 == 1));
            }

            // ---- Act 2 (11.8s - 21.1s): 奇偶箭扇 + 12 连掠翼单发链 + 慢速落雨散弹 ----
            Wave(708, "Act2 Void Snipers",
                new VoidSniperSpirit(148.0, -34.0, SpiritShot.OddEvenSwitch, anchorY: 124.0, stayFrames: 168, initialShootDelay: 18),
                new VoidSniperSpirit(428.0, -34.0, SpiritShot.OddEvenSwitch, anchorY: 124.0, stayFrames: 168, initialShootDelay: 18));

            for (int i = 0; i < 12; i++)
            {
                Wave(804 + i * 9, $"Act2 Swoop Chain L{i + 1}",
                    new EndWingSwooper(-26.0, 74.0 + (i % 2) * 14.0, SwooperShot.SingleChainAimed,
                        dip: 100.0, initialShootDelay: 24));
            }

            Wave(960, "Act2 Center Chevron",
                new VoidSniperSpirit(AreaWidth / 2.0, -34.0, SpiritShot.ChevronBurst,
                    anchorY: 108.0, stayFrames: 168, initialShootDelay: 18));

            for (int i = 0; i < 3; i++)
            {
                double offset = 110.0 + i * 44.0;
                Wave(960 + i * 20, $"Act2 Rain Scatter {i + 1}",
                    new EndMothFairy(offset, -26.0, MothTrack.DiveAndUturn, MothShot.RainScatter,
                        anchorY: 128.0, stayFrames: 60, initialShootDelay: 16, seed: 200 + i * 2),
                    new EndMothFairy(AreaWidth - offset, -26.0, MothTrack.DiveAndUturn, MothShot.RainScatter,
                        anchorY: 128.0, stayFrames: 60, initialShootDelay: 16, cyan: true, seed: 201 + i * 2));
            }

            for (int i = 0; i < 12; i++)
            {
                Wave(1062 + i * 9, $"Act2 Swoop Chain R{i + 1}",
                    new EndWingSwooper(AreaWidth + 26.0, 74.0 + (i % 2) * 14.0, SwooperShot.SingleChainAimed,
                        dip: 100.0, initialShootDelay: 24));
            }

            // ---- Act 3 (23.2s - 30.7s): 3 连阶梯鳞弹守卫 × 单侧高速弹链双轴 ----
            Wave(1392, "Act3 Obsidian Anchor",
                new ObsidianAnchorGuard(AreaWidth / 2.0, -42.0, AnchorPattern.ObsidianSpinner,
                    anchorY: 126.0, stayFrames: 340, hp: 380.0, initialShootDelay: 18));

            for (int i = 0; i < 6; i++)
            {
                Wave(1464 + i * 10, $"Act3 Side Chain L{i + 1}",
                    new EndMothFairy(-28.0, 88.0 + (i % 2) * 26.0, MothTrack.SideRibbon,
                        MothShot.SingleAimed, stayFrames: 78, initialShootDelay: 28, maxShots: 1));
            }

            for (int i = 0; i < 6; i++)
            {
                Wave(1662 + i * 10, $"Act3 Side Chain R{i + 1}",
                    new EndMothFairy(AreaWidth + 28.0, 88.0 + (i % 2) * 26.0, MothTrack.SideRibbon,
                        MothShot.SingleAimed, stayFrames: 78, initialShootDelay: 28, cyan: true, maxShots: 1));
            }

            // ---- Act 4 (33.6s - 40.9s): 3 拍差速爆发 + 对称固定弯弧网 + 慢雨收尾 ----
            Wave(2016, "Act4 Burst Snipers",
                new VoidSniperSpirit(168.0, -34.0, SpiritShot.AimedBurst3Step, anchorY: 118.0, stayFrames: 170, initialShootDelay: 36),
                new VoidSniperSpirit(408.0, -34.0, SpiritShot.AimedBurst3Step, anchorY: 118.0, stayFrames: 170, initialShootDelay: 36));

            for (int i = 0; i < 10; i++)
            {
                double y = 76.0 + (i % 2) * 14.0;
                Wave(2124 + i * 10, $"Act4 Fixed Curtain {i + 1}",
                    new EndWingSwooper(-26.0, y, SwooperShot.FixedArcCurtain, dip: 98.0, initialShootDelay: 24),
                    new EndWingSwooper(AreaWidth + 26.0, y, SwooperShot.FixedArcCurtain, dip: 98.0, initialShootDelay: 24));
            }

            for (int i = 0; i < 3; i++)
            {
                double offset = 112.0 + i * 44.0;
                Wave(2304 + i * 16, $"Act4 Rain Rearguard {i + 1}",
                    new EndMothFairy(offset, -26.0, MothTrack.DiveAndUturn, MothShot.RainScatter,
                        anchorY: 116.0, stayFrames: 56, initialShootDelay: 14, seed: 400 + i * 2),
                    new EndMothFairy(AreaWidth - offset, -26.0, MothTrack.DiveAndUturn, MothShot.RainScatter,
                        anchorY: 116.0, stayFrames: 56, initialShootDelay: 14, cyan: true, seed: 401 + i * 2));
            }
        };

        // 44s 出场的道中 Boss：End Stone Protector（42 帧快速平滑入场、无对话无缝开战、超时逃跑）
        timeline.CreateMidBoss = () =>
        {
            // 震地会把下落中的碎石再次掀起，石符需覆盖回落到自机高度的时间。
            const double wraithHp = 3600;
            const double protectorHp = 4200 + wraithHp;
            var boss = new BossEntity("End Stone Protector", protectorHp,
                                      AreaWidth / 2.0, -40.0, 26.0)
            {
                SmoothEntry = true,
                EntryTimer = 42,
                SpellByHpOnly = true,
                SpellResistance = 0.5,
                NonSpellMinDuration = 180,
                NonSpellTimeoutFrames = 24 * 60,
                MidBossEscapesOnTimeout = true,
                NonSpellFunc = Stage2Spells.NonSpellStoneProtector,
                HpBarInset = 16,
                Color = new BulletColor(255, 160, 48),
            };
            boss.MoveTo(AreaWidth / 2.0, 110.0);
            boss.AddSpellCard(new SpellCard("石符「Immobile Protector's Wraith」",
                Stage2Spells.SpellImmobileProtectorWraith,
                hpThreshold: wraithHp / protectorHp, endHpThreshold: 0.0, bgStyle: "stone", autoBreakFrames: 30 * 60));
            return boss;
        };

        // 后半道中（相对中 Boss 击破/逃跑后的第 0 帧起算，34s 后进龙巢关底）
        timeline.BuildPostWaves = (enemies, anchorFrame) =>
        {
            var waves = new List<EnemyWave>();
            void Wave(int offset, string name, params EnemyEntity[] list)
            {
                var wave = new EnemyWave(list, name: name);
                waves.Add(wave);
                enemies.AddTimedWave(anchorFrame + offset, wave);
            }

            // ---- Act 5 (+1.5s - +10.9s): 晶壁折射 + 慢雨/狙混合链 + 点名速杀 ----
            Wave(90, "Act5 Crystal Wall Pair",
                new EndCrystalWisp(124.0, 128.0, stayFrames: 148, initialShootDelay: 16),
                new EndCrystalWisp(452.0, 128.0, stayFrames: 148, initialShootDelay: 16));

            for (int i = 0; i < 12; i++)
            {
                bool left = i % 2 == 0;
                double spawnX = left ? -28.0 : AreaWidth + 28.0;
                MothShot shot = left ? MothShot.RainScatter : MothShot.SingleAimed;
                Wave(198 + i * 10, $"Act5 Side Mix {i + 1}",
                    new EndMothFairy(spawnX, 86.0 + (i % 3) * 20.0, MothTrack.SideRibbon,
                        shot, stayFrames: 78, initialShootDelay: 24, cyan: !left, maxShots: 1, seed: 500 + i));
            }

            Wave(432, "Act5 Crystal Triangle",
                new EndCrystalWisp(120.0, 124.0, stayFrames: 148, initialShootDelay: 16),
                new EndCrystalWisp(AreaWidth / 2.0, 96.0, stayFrames: 148, initialShootDelay: 20),
                new EndCrystalWisp(456.0, 124.0, stayFrames: 148, initialShootDelay: 16));

            for (int i = 0; i < 4; i++)
            {
                double x = 128.0 + i * 106.0;
                Wave(480 + i * 16, $"Act5 Route Kill {i + 1}",
                    new EndMothFairy(x, -26.0, MothTrack.DiveAndUturn, MothShot.Aimed3Way,
                        anchorY: 132.0, stayFrames: 58, initialShootDelay: 34, cyan: i % 2 == 1));
            }

            // ---- Act 6 (+12.2s - +21.1s): 错拍 8 玉双门卫 + 奇偶弓灵 × 单侧弹链 ----
            Wave(732, "Act6 Staggered Ring Wardens",
                new ObsidianAnchorGuard(156.0, -42.0, AnchorPattern.EndRingWarden,
                    anchorY: 132.0, stayFrames: 340, hp: 380.0, initialShootDelay: 20),
                new ObsidianAnchorGuard(420.0, -42.0, AnchorPattern.EndRingWarden,
                    anchorY: 132.0, stayFrames: 340, hp: 380.0, initialShootDelay: 48));

            Wave(840, "Act6 Flank Sniper L",
                new VoidSniperSpirit(96.0, -34.0, SpiritShot.OddEvenSwitch, anchorY: 104.0, stayFrames: 168, initialShootDelay: 18));

            for (int i = 0; i < 4; i++)
            {
                Wave(870 + i * 10, $"Act6 Side Chain L{i + 1}",
                    new EndMothFairy(-28.0, 96.0 + (i % 2) * 24.0, MothTrack.SideRibbon,
                        MothShot.SingleAimed, stayFrames: 78, initialShootDelay: 26, maxShots: 1));
            }

            Wave(1020, "Act6 Flank Sniper R",
                new VoidSniperSpirit(480.0, -34.0, SpiritShot.OddEvenSwitch, anchorY: 104.0, stayFrames: 168, initialShootDelay: 18));

            for (int i = 0; i < 4; i++)
            {
                Wave(1050 + i * 10, $"Act6 Side Chain R{i + 1}",
                    new EndMothFairy(AreaWidth + 28.0, 96.0 + (i % 2) * 24.0, MothTrack.SideRibbon,
                        MothShot.SingleAimed, stayFrames: 78, initialShootDelay: 26, cyan: true, maxShots: 1));
            }

            // ---- Act 7 (+23.6s - +30.4s): 终末阶梯守卫 + 对称固定弯弧终幕仪仗 ----
            Wave(1416, "Act7 Final Vanguard",
                new ObsidianAnchorGuard(AreaWidth / 2.0, -42.0, AnchorPattern.ObsidianSpinner,
                    anchorY: 118.0, stayFrames: 320, hp: 320.0, initialShootDelay: 18),
                new EndCrystalWisp(110.0, 146.0, stayFrames: 148, initialShootDelay: 18),
                new EndCrystalWisp(466.0, 146.0, stayFrames: 148, initialShootDelay: 18));

            for (int i = 0; i < 10; i++)
            {
                double y = 76.0 + (i % 2) * 14.0;
                Wave(1530 + i * 10, $"Act7 Finale Curtain {i + 1}",
                    new EndWingSwooper(-26.0, y, SwooperShot.FixedArcCurtain, dip: 100.0, initialShootDelay: 24),
                    new EndWingSwooper(AreaWidth + 26.0, y, SwooperShot.FixedArcCurtain, dip: 100.0, initialShootDelay: 24));
            }

            return waves.ToArray();
        };

        timeline.CreateBoss = () =>
        {
            var boss = new BossEntity("Ender Dragon", DragonMaxHp,
                                      AreaWidth / 2.0, -60.0, 26.0)
            {
                TrackSubpixelTargets = true,
                SpellByHpOnly = true,
                SpellResistance = 0.5,
                NonSpellLevel = 2,
                NonSpellMinDuration = 240,
                Color = new BulletColor(176, 108, 240),
                BulletSizeScale = 2.0,
                BulletDensity = 2.0,
            };
            // 源版 Boss.__init__：Bullet.size_scale_global = bullet_size_scale
            BulletEntity.GlobalSizeScale = boss.BulletSizeScale;

            // 每张通常符之前各一种东方风专属非符（key = 下一张符卡索引）
            boss.NonSpellFuncs[0] = Stage2Spells.NonSpellEnderDragon1;
            boss.NonSpellFuncs[1] = Stage2Spells.NonSpellEnderDragon2;
            boss.NonSpellFuncs[2] = Stage2Spells.NonSpellEnderDragon3;

            boss.AddSpellCard(new SpellCard("燃符「Fireball Barrage」",
                Stage2Spells.SpellFireballBarrage,
                hpThreshold: FireStartHp / DragonMaxHp,
                endHpThreshold: FireEndHp / DragonMaxHp, bgStyle: "fire"));
            boss.AddSpellCard(new SpellCard("晶符「End Crystal Resonance」",
                Stage2Spells.SpellEndCrystalResonance,
                hpThreshold: CrystalStartHp / DragonMaxHp,
                endHpThreshold: CrystalEndHp / DragonMaxHp,
                bgStyle: "crystal"));
            boss.AddSpellCard(new SpellCard("龙符「One with the Dragons」",
                Stage2Spells.SpellOneWithTheDragons,
                hpThreshold: WingsStartHp / DragonMaxHp, bgStyle: "dragon"));
            boss.SetLastSpell(new SpellCard("超符「Superiority」",
                Stage2Spells.SpellSuperiority, hpThreshold: 0, bgStyle: "superiority"));

            boss.MoveTo(AreaWidth / 2.0, 100.0);
            return boss;
        };

        return timeline;
    }

    private const double AreaWidth = EnemyEntity.AreaWidth;

    /// <summary>二面的符卡练习舞台（与一面同一套改造逻辑）。</summary>
    public static StageTimeline Practice(bool midBoss, int cardIndex) =>
        StageCatalog.MakePractice(Stage2(), midBoss, cardIndex);

    /// <summary>练习选择界面用：二面 Boss 的符卡名（含 Last Spell）。</summary>
    public static List<(string Name, bool Last)> PracticeCards(bool midBoss) =>
        StageCatalog.PracticeCardsOf(Stage2(), midBoss);

    /// <summary>二面妖精：第 2 面贴图，防御 ×1.5（供 StageWavePlan 兼容使用）。</summary>
    internal static FairyEnemy Fairy(double x, double y, MovePattern move = MovePattern.Descend)
    {
        var fairy = new FairyEnemy(x, y, move)
        {
            SpriteSetName = "stage2/fairy",
            SpriteHeight = 34.0,
            Defense = 1.5,
        };
        return fairy;
    }

    /// <summary>二面骷髅射手：第 2 面贴图、下降推进 + 水平小幅横移（供 StageWavePlan 兼容使用）。</summary>
    internal static SpiritEnemy Spirit(double x, double y, MovePattern move = MovePattern.Strafe)
    {
        var spirit = new SpiritEnemy(x, y, move)
        {
            SpriteSetName = "stage2/spirit",
            SpriteHeight = 96.0,
            Defense = 1.5,
            MoveSpeed = 1.1,
            MoveAmplitude = 2.5,
        };
        return spirit;
    }

    /// <summary>二面守卫：第 2 面贴图、二阶守卫、防御 ×2.5（供 StageWavePlan 兼容使用）。</summary>
    internal static GuardEnemy Guard(double x, double y)
    {
        return new GuardEnemy(x, y, guardTier: 2)
        {
            SpriteSetName = "stage2/guardian",
            SpriteHeight = 110.0,
            Defense = 2.5,
        };
    }
}
