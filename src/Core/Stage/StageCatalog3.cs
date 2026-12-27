using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Items;

namespace TouhouTransfered.Core.Stage;

public static class StageCatalog3
{
    private const double Width = EnemyEntity.AreaWidth;
    public const int MidBossAppearFrame = 46 * 60;
    public const int PostStageDurationFrames = 36 * 60;

    public static StageTimeline Stage3(int shiftFrames = 0) => new()
    {
        Name = "Stage 3",
        Subtitle = "地下墓穴 ~ The Catacombs Floor 1",
        StageNum = 3,
        MusicName = "墓穴回响 ~ Echoes of the Catacombs",
        BossMusicName = "小丑嘉年华 ~ Bonzo's Carnival",
        Bgm = "sounds/musics/3_1_start.wav",
        BgmLoop = "sounds/musics/3_1_loop.wav",
        BossBgmStart = "sounds/musics/3_2_start.wav",
        BossBgmLoop = "sounds/musics/3_2_loop.wav",
        MidBossTime = Math.Max(0, MidBossAppearFrame - shiftFrames) / 60.0,
        PostWavesMinFrame = 0,
        PostMidBossMinDuration = PostStageDurationFrames,
        DismissEnemiesOnBossSpawn = false,
        AnchorPostWavesAfterDialogue = true,
        SkipMidBossDialogue = true,
        MidBossSprite = "sprites/bosses/new/The_Watcher.png",
        BossSprite = "sprites/bosses/new/Bonzo.png",
        MidBossSpriteHeight = 26 * 2 * 2.4,
        BossSpriteHeight = 24 * 2 * 2.6,
        BonusDrops = new[] { PickupKind.OverfluxOrb, PickupKind.ReviveStone },
        BuildIntroWaves = enemies => BuildIntro(enemies, shiftFrames),
        BuildPostWaves = BuildPost,
        CreateMidBoss = Watcher,
        CreateBoss = Bonzo,
    };

    private static void BuildIntro(EnemyManager enemies, int shiftFrames)
    {
        void Wave(int frameOffset, string name, params EnemyEntity[] group)
        {
            int frame = frameOffset - shiftFrames;
            if (frame >= 0)
                enemies.AddTimedWave(frame, new EnemyWave(group, name: name));
        }

        // ---- Act 1 (1.6s - 10.1s): 14 连高速双珠狙链 + 8 只点名速杀波 ----
        for (int i = 0; i < 14; i++)
        {
            Wave(96 + i * 7, $"Act1 Undead Chain L{i + 1}",
                new CatacombUndead(-28.0, 54.0 + (i % 2) * 14.0, UndeadTrack.ArcSweep,
                    UndeadShot.ChainAimedPair, initialShootDelay: 22, maxShots: 1));
        }

        for (int i = 0; i < 14; i++)
        {
            Wave(228 + i * 7, $"Act1 Undead Chain R{i + 1}",
                new CatacombUndead(Width + 28.0, 54.0 + (i % 2) * 14.0, UndeadTrack.ArcSweep,
                    UndeadShot.ChainAimedPair, initialShootDelay: 22, cyan: true, maxShots: 1));
        }

        for (int i = 0; i < 8; i++)
        {
            double x = 76.0 + i * 60.0;
            double anchorY = 104.0 + (i % 2) * 26.0;
            Wave(402 + i * 12, $"Act1 Route Kill {i + 1}",
                new CatacombUndead(x, -26.0, UndeadTrack.DiveAndUturn, UndeadShot.Aimed5Way,
                    anchorY: anchorY, stayFrames: 62, initialShootDelay: 32, cyan: i % 2 == 1));
        }

        // ---- Act 2 (11.8s - 21.1s): 唤魂四连环 × 14 连飞刃链 + 锁角箭环与墓雨 ----
        Wave(708, "Act2 Twin Casters",
            new CatacombCaster(144.0, -36.0, CasterShot.RitualVolley, anchorY: 128.0, stayFrames: 170, initialShootDelay: 18),
            new CatacombCaster(432.0, -36.0, CasterShot.RitualVolley, anchorY: 128.0, stayFrames: 170, initialShootDelay: 18));

        for (int i = 0; i < 14; i++)
        {
            Wave(804 + i * 8, $"Act2 Knife Chain L{i + 1}",
                new CatacombLancer(-26.0, 72.0 + (i % 2) * 14.0, LancerShot.SingleKnifeChain,
                    dip: 104.0, initialShootDelay: 22));
        }

        Wave(960, "Act2 Snap Ring Soul",
            new TombSoulSpirit(Width / 2.0, -34.0, TombSpiritShot.RingSnapDelay,
                anchorY: 106.0, stayFrames: 170, initialShootDelay: 18));

        for (int i = 0; i < 3; i++)
        {
            double offset = 108.0 + i * 44.0;
            Wave(960 + i * 18, $"Act2 Grave Rain {i + 1}",
                new CatacombUndead(offset, -26.0, UndeadTrack.DiveAndUturn, UndeadShot.GraveRain,
                    anchorY: 128.0, stayFrames: 58, initialShootDelay: 14, seed: 300 + i * 2),
                new CatacombUndead(Width - offset, -26.0, UndeadTrack.DiveAndUturn, UndeadShot.GraveRain,
                    anchorY: 128.0, stayFrames: 58, initialShootDelay: 14, cyan: true, seed: 301 + i * 2));
        }

        for (int i = 0; i < 14; i++)
        {
            Wave(1068 + i * 8, $"Act2 Knife Chain R{i + 1}",
                new CatacombLancer(Width + 26.0, 72.0 + (i % 2) * 14.0, LancerShot.SingleKnifeChain,
                    dip: 104.0, initialShootDelay: 22));
        }

        // ---- Act 3 (23.2s - 31.6s): 4 连骸骨鳞旋守卫 × 奇偶飞刀游魂 × 单侧高速双珠链 ----
        Wave(1392, "Act3 Skeleton Warden",
            new CryptSkeletonWarden(Width / 2.0, -42.0, SkeletonPattern.BoneSpiralBurst,
                anchorY: 124.0, stayFrames: 340, hp: 540.0, initialShootDelay: 18));

        Wave(1446, "Act3 Flank Knife Soul L",
            new TombSoulSpirit(108.0, -34.0, TombSpiritShot.OddEvenKnife56, anchorY: 104.0, stayFrames: 168, initialShootDelay: 18));

        for (int i = 0; i < 6; i++)
        {
            Wave(1464 + i * 9, $"Act3 Side Chain L{i + 1}",
                new CatacombUndead(-28.0, 88.0 + (i % 2) * 24.0, UndeadTrack.SideRibbon,
                    UndeadShot.ChainAimedPair, stayFrames: 78, initialShootDelay: 24, maxShots: 1));
        }

        Wave(1656, "Act3 Flank Knife Soul R",
            new TombSoulSpirit(468.0, -34.0, TombSpiritShot.OddEvenKnife56, anchorY: 104.0, stayFrames: 168, initialShootDelay: 18));

        for (int i = 0; i < 6; i++)
        {
            Wave(1674 + i * 9, $"Act3 Side Chain R{i + 1}",
                new CatacombUndead(Width + 28.0, 88.0 + (i % 2) * 24.0, UndeadTrack.SideRibbon,
                    UndeadShot.ChainAimedPair, stayFrames: 78, initialShootDelay: 24, cyan: true, maxShots: 1));
        }

        // ---- Act 4 (34.2s - 42.0s): 4 拍箭扇爆发 + 24 连双侧固定弯弧鳞幕 + 墓雨收尾 ----
        Wave(2052, "Act4 Burst Trio",
            new TombSoulSpirit(156.0, -34.0, TombSpiritShot.SteppedBurst4, anchorY: 118.0, stayFrames: 170, initialShootDelay: 32),
            new CatacombCaster(Width / 2.0, -36.0, CasterShot.RitualVolley, anchorY: 96.0, stayFrames: 168, initialShootDelay: 22),
            new TombSoulSpirit(420.0, -34.0, TombSpiritShot.SteppedBurst4, anchorY: 118.0, stayFrames: 170, initialShootDelay: 32));

        for (int i = 0; i < 12; i++)
        {
            double y = 74.0 + (i % 2) * 14.0;
            Wave(2148 + i * 8, $"Act4 Fixed Arc Curtain {i + 1}",
                new CatacombLancer(-26.0, y, LancerShot.TwinArcCurtain, dip: 98.0, initialShootDelay: 22),
                new CatacombLancer(Width + 26.0, y, LancerShot.TwinArcCurtain, dip: 98.0, initialShootDelay: 22));
        }

        for (int i = 0; i < 4; i++)
        {
            double offset = 96.0 + i * 38.0;
            Wave(2364 + i * 14, $"Act4 Rain Rearguard {i + 1}",
                new CatacombUndead(offset, -26.0, UndeadTrack.DiveAndUturn, UndeadShot.GraveRain,
                    anchorY: 116.0, stayFrames: 56, initialShootDelay: 14, seed: 350 + i * 2),
                new CatacombUndead(Width - offset, -26.0, UndeadTrack.DiveAndUturn, UndeadShot.GraveRain,
                    anchorY: 116.0, stayFrames: 56, initialShootDelay: 14, cyan: true, seed: 351 + i * 2));
        }
    }

    private static EnemyWave[] BuildPost(EnemyManager enemies, int anchorFrame)
    {
        var waves = new List<EnemyWave>();
        void Wave(int offset, string name, params EnemyEntity[] group)
        {
            var wave = new EnemyWave(group, name: name);
            waves.Add(wave);
            enemies.AddTimedWave(anchorFrame + offset, wave);
        }

        // ---- Act 5 (+1.5s - +11.1s): 4 弹壁面反弹 × 混编链 + 点名速杀 ----
        Wave(90, "Act5 Wall Echo Pair",
            new CatacombCaster(120.0, -36.0, CasterShot.WallEchoRitual, anchorY: 128.0, stayFrames: 156, initialShootDelay: 16),
            new CatacombCaster(456.0, -36.0, CasterShot.WallEchoRitual, anchorY: 128.0, stayFrames: 156, initialShootDelay: 16));

        for (int i = 0; i < 14; i++)
        {
            bool left = i % 2 == 0;
            double spawnX = left ? -28.0 : Width + 28.0;
            UndeadShot shot = left ? UndeadShot.GraveRain : UndeadShot.ChainAimedPair;
            Wave(198 + i * 9, $"Act5 Side Mix {i + 1}",
                new CatacombUndead(spawnX, 86.0 + (i % 3) * 20.0, UndeadTrack.SideRibbon,
                    shot, stayFrames: 78, initialShootDelay: 22, cyan: !left, maxShots: 1, seed: 380 + i));
        }

        Wave(432, "Act5 Ritual V",
            new CatacombCaster(118.0, -36.0, CasterShot.WallEchoRitual, anchorY: 124.0, stayFrames: 156, initialShootDelay: 16),
            new CatacombCaster(Width / 2.0, -36.0, CasterShot.RitualVolley, anchorY: 96.0, stayFrames: 156, initialShootDelay: 18),
            new CatacombCaster(458.0, -36.0, CasterShot.WallEchoRitual, anchorY: 124.0, stayFrames: 156, initialShootDelay: 16));

        for (int i = 0; i < 6; i++)
        {
            double x = 96.0 + i * 76.0;
            Wave(492 + i * 12, $"Act5 Route Kill {i + 1}",
                new CatacombUndead(x, -26.0, UndeadTrack.DiveAndUturn, UndeadShot.Aimed5Way,
                    anchorY: 132.0, stayFrames: 54, initialShootDelay: 30, cyan: i % 2 == 1));
        }

        // ---- Act 6 (+12.8s - +21.0s): 错拍双骸骨玉环门卫 × 锁角游魂 × 单侧双珠链 ----
        Wave(768, "Act6 Staggered Halo Wardens",
            new CryptSkeletonWarden(156.0, -42.0, SkeletonPattern.CatacombHaloWarden,
                anchorY: 132.0, stayFrames: 340, hp: 500.0, initialShootDelay: 20),
            new CryptSkeletonWarden(420.0, -42.0, SkeletonPattern.CatacombHaloWarden,
                anchorY: 132.0, stayFrames: 340, hp: 500.0, initialShootDelay: 49));

        Wave(840, "Act6 Flank Snap Soul L",
            new TombSoulSpirit(96.0, -34.0, TombSpiritShot.RingSnapDelay, anchorY: 104.0, stayFrames: 168, initialShootDelay: 18));

        for (int i = 0; i < 5; i++)
        {
            Wave(870 + i * 9, $"Act6 Side Chain L{i + 1}",
                new CatacombUndead(-28.0, 96.0 + (i % 2) * 24.0, UndeadTrack.SideRibbon,
                    UndeadShot.ChainAimedPair, stayFrames: 78, initialShootDelay: 24, maxShots: 1));
        }

        Wave(1020, "Act6 Flank Snap Soul R",
            new TombSoulSpirit(480.0, -34.0, TombSpiritShot.RingSnapDelay, anchorY: 104.0, stayFrames: 168, initialShootDelay: 18));

        for (int i = 0; i < 5; i++)
        {
            Wave(1050 + i * 9, $"Act6 Side Chain R{i + 1}",
                new CatacombUndead(Width + 28.0, 96.0 + (i % 2) * 24.0, UndeadTrack.SideRibbon,
                    UndeadShot.ChainAimedPair, stayFrames: 78, initialShootDelay: 24, cyan: true, maxShots: 1));
        }

        // ---- Act 7 (+24.2s - +31.7s): 终末骸骨旋爆 + 24 连双侧固定弧幕 + 4.3s 滑行收点窗 ----
        Wave(1452, "Act7 Final Vanguard",
            new CryptSkeletonWarden(Width / 2.0, -42.0, SkeletonPattern.BoneSpiralBurst,
                anchorY: 118.0, stayFrames: 320, hp: 460.0, initialShootDelay: 18),
            new CatacombCaster(110.0, -36.0, CasterShot.WallEchoRitual, anchorY: 146.0, stayFrames: 156, initialShootDelay: 18),
            new CatacombCaster(466.0, -36.0, CasterShot.WallEchoRitual, anchorY: 146.0, stayFrames: 156, initialShootDelay: 18));

        for (int i = 0; i < 12; i++)
        {
            double y = 74.0 + (i % 2) * 14.0;
            Wave(1560 + i * 8, $"Act7 Finale Curtain {i + 1}",
                new CatacombLancer(-26.0, y, LancerShot.TwinArcCurtain, dip: 100.0, initialShootDelay: 22),
                new CatacombLancer(Width + 26.0, y, LancerShot.TwinArcCurtain, dip: 100.0, initialShootDelay: 22));
        }

        for (int i = 0; i < 3; i++)
        {
            double offset = 112.0 + i * 44.0;
            Wave(1764 + i * 14, $"Act7 Rearguard {i + 1}",
                new CatacombUndead(offset, -26.0, UndeadTrack.DiveAndUturn, UndeadShot.Aimed5Way,
                    anchorY: 122.0, stayFrames: 50, initialShootDelay: 24),
                new CatacombUndead(Width - offset, -26.0, UndeadTrack.DiveAndUturn, UndeadShot.Aimed5Way,
                    anchorY: 122.0, stayFrames: 50, initialShootDelay: 24, cyan: true));
        }

        return waves.ToArray();
    }

    private static BossEntity Watcher()
    {
        var boss = new BossEntity("The Watcher", 5600, Width / 2, -40, 26)
        {
            SmoothEntry = true,
            EntryTimer = 42,
            SpellByHpOnly = true,
            SpellResistance = 0.5,
            NonSpellMinDuration = 180,
            NonSpellTimeoutFrames = 26 * 60,
            MidBossEscapesOnTimeout = true,
            NonSpellFunc = Stage3Spells.WatcherGaze,
            HpBarInset = 16,
        };
        boss.MoveTo(Width / 2, 115);
        boss.AddSpellCard(new SpellCard("展符「Undead Exhibition」",
            Stage3Spells.UndeadExhibition, hpThreshold: 0.5, endHpThreshold: 0.0,
            bgStyle: "watcher", autoBreakFrames: 32 * 60));
        return boss;
    }

    private static BossEntity Bonzo()
    {
        // 保持三段非符各 3600 血。缩短骸符第二轮的交叠与戏符重复的折叠轮次。
        const double nonSpellHp = 3600;
        const double illusionStart = 5300;
        const double skullEnd = illusionStart + nonSpellHp;
        const double skullStart = skullEnd + 2500;
        const double revivalEnd = skullStart + nonSpellHp;
        const double revivalStart = revivalEnd + 3400;
        const double bonzoHp = revivalStart + nonSpellHp;
        const double revivedHp = 10000;
        const double balloonHp = 3200;
        var boss = new BossEntity("Bonzo", bonzoHp, Width / 2, -60, 24)
        {
            TrackSubpixelTargets = true,
            SpellByHpOnly = true,
            SpellResistance = 0.5,
            NonSpellLevel = 2,
            NonSpellMinDuration = 240,
            Color = new(255, 160, 48),
            LastSpellHp = 4000,
            ReviveAfterSpellIndex = 3,
            ReviveHp = revivedHp,
            ReviveMaxHp = revivedHp,
            ReviveSkipsNonSpell = true,
        };
        boss.MoveTo(Width / 2, 110);
        boss.NonSpellFuncs[0] = Stage3Spells.BonzoNonSpell1;
        boss.NonSpellFuncs[1] = Stage3Spells.BonzoNonSpell2;
        boss.NonSpellFuncs[2] = Stage3Spells.BonzoNonSpell3;
        boss.AddSpellCard(new SpellCard("死符「Undead Revival」", Stage3Spells.UndeadRevival,
            hpThreshold: revivalStart / bonzoHp, endHpThreshold: revivalEnd / bonzoHp, bgStyle: "undead"));
        boss.AddSpellCard(new SpellCard("骸符「Skull Dreadlord」", Stage3Spells.SkullDreadlord,
            hpThreshold: skullStart / bonzoHp, endHpThreshold: skullEnd / bonzoHp, bgStyle: "undead"));
        boss.AddSpellCard(new SpellCard("戏符「Grand Illusion」", Stage3Spells.GrandIllusion,
            hpThreshold: illusionStart / bonzoHp, endHpThreshold: 0, bgStyle: "bonzo"));
        // 复活时跳过非符，练习也必须从满血开符。首波气球第 128 帧发射，109 帧后分裂。
        boss.AddSpellCard(new SpellCard("气符「Balloon Barrage」", Stage3Spells.BalloonBarrage,
            hpThreshold: 1, endHpThreshold: (revivedHp - balloonHp) / revivedHp, bgStyle: "bonzo"));
        boss.SetLastSpell(new SpellCard("秘仪「Showtime」", Stage3Spells.Showtime,
            hpThreshold: 0, bgStyle: "bonzo"));
        return boss;
    }

    internal static EnemyEntity Undead(double x, double y, MovePattern move = MovePattern.Descend) => new FairyEnemy(x, y, move)
    {
        SpriteSetName = "stage3/undead",
        SpriteHeight = 36,
        Defense = 2,
    };

    internal static EnemyEntity Soul(double x, double y, MovePattern move = MovePattern.Strafe) => new SpiritEnemy(x, y, move)
    {
        SpriteSetName = "stage3/soul",
        SpriteHeight = 80,
        Defense = 2,
        MoveSpeed = 1.1,
        MoveAmplitude = 2.5,
    };

    internal static EnemyEntity Skeleton(double x, double y) => new GuardEnemy(x, y, guardTier: 3)
    {
        SpriteSetName = "stage3/skeleton",
        SpriteHeight = 96,
        Defense = 3,
    };

    internal static EnemyEntity Caster(double x, double y, double deployY) => new GraveCasterEnemy(x, y, deployY)
    {
        SpriteHeight = 88,
        Defense = 2,
    };
}
