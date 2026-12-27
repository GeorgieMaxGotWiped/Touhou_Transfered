using System;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Enemy;

namespace TouhouTransfered.Core.Stage;

public static class StageCatalog6
{
    internal const int MarchEnd = 42 * 60;
    internal const int Fortress = 66 * 60;
    internal const int FinalDefense = 100 * 60;
    private const double W = EnemyEntity.AreaWidth;

    public static StageTimeline Stage6(int shiftFrames = 0) => new()
    {
        Name = "Stage 6",
        StageNum = 6,
        Subtitle = "最终进军 ~ Final Approach",
        MusicName = "最终进军 ~ Final Approach",
        BossMusicName = "凋零之王的王座 ~ Throne of the Wither King",
        Bgm = "sounds/musics/6_1_start.wav",
        BgmLoop = "sounds/musics/6_1_loop.wav",
        BossBgmStart = "sounds/musics/5_2_start.wav",
        BossBgmLoop = "sounds/musics/5_2_start.wav",
        MidBossTime = Math.Max(0, FinalDefense - shiftFrames) / 60.0,
        WaitForIntroClear = true,
        BuildIntroWaves = enemies => BuildWaves(enemies, shiftFrames),
        CreateBoss = CreateKaeman,
        BossSprite = "sprites/bosses/new/Wither_King.png",
        BossSpriteHeight = 136,
    };

    private static void BuildWaves(EnemyManager enemies, int shiftFrames)
    {
        void Wave(int frameOffset, string name, params EnemyEntity[] units)
        {
            int frame = frameOffset - shiftFrames;
            if (frame >= 0 || frameOffset == FinalDefense)
                enemies.AddTimedWave(Math.Max(0, frame), new EnemyWave(units, name: name));
        }

        // ---- Movement 1A (1.8s - 10.4s): 轨迹绘弹丝带瀑 → 双领主连续弯曲紫鳞翼 ----
        for (int i = 0; i < 12; i++)
        {
            Wave(108 + i * 10, $"M1A Ribbon Arc L{i + 1}",
                new WitherVanguard(-28.0, 56.0 + (i % 2) * 16.0, VanguardTrack.ArcSweep,
                    VanguardShot.RibbonCascade, initialShootDelay: 18, maxShots: 4));
            Wave(228 + i * 10, $"M1A Ribbon Arc R{i + 1}",
                new WitherVanguard(W + 28.0, 56.0 + (i % 2) * 16.0, VanguardTrack.ArcSweep,
                    VanguardShot.RibbonCascade, initialShootDelay: 18, maxShots: 4));
        }

        Wave(370, "M1A Twin Sovereign Wings",
            new WitherLordSovereign(-1, y: 116.0, anchorX: 132.0, stayFrames: 220, initialShootDelay: 16),
            new WitherLordSovereign(1, y: 116.0, anchorX: 444.0, stayFrames: 220, initialShootDelay: 38));

        // ---- Movement 1B (12.2s - 20.6s): 三魂直边金六芒星 → 双术士金拱门 + 平行绯红刀列 ----
        Wave(732, "M1B Gold Hexagram Choir",
            new WitherSoul(128.0, -34.0, WitherSoulShot.GoldHexagramChoir, anchorY: 126.0, stayFrames: 185, initialShootDelay: 14),
            new WitherSoul(W / 2.0, -34.0, WitherSoulShot.GoldHexagramChoir, anchorY: 102.0, stayFrames: 185, initialShootDelay: 34),
            new WitherSoul(448.0, -34.0, WitherSoulShot.GoldHexagramChoir, anchorY: 126.0, stayFrames: 185, initialShootDelay: 54));

        Wave(1000, "M1B Wall Echo Ribbons",
            new WitherCaster(104.0, -36.0, WitherCasterShot.WallEchoRibbon, anchorY: 120.0, stayFrames: 185, initialShootDelay: 16),
            new WitherCaster(472.0, -36.0, WitherCasterShot.WallEchoRibbon, anchorY: 120.0, stayFrames: 185, initialShootDelay: 16));

        for (int i = 0; i < 6; i++)
        {
            bool left = i % 2 == 0;
            Wave(1030 + i * 22, $"M1B Parallel Crimson Rank {i + 1}",
                new WitherVanguard(left ? -28.0 : W + 28.0, 86.0, VanguardTrack.HorizontalGlide,
                    VanguardShot.ParallelCrimsonRank, anchorY: 86.0 + (i % 3) * 16.0,
                    stayFrames: 56, initialShootDelay: 32, maxShots: 1));
        }

        // ---- Movement 1C (22.5s - 30.2s): 双色藤蔓织网巨像 + 单线星青细针引导流 ----
        Wave(1350, "M1C Star Sanctum Loom",
            new WitherColossus(W / 2.0, -64.0, ColossusMode.StarSanctum, anchorY: 112.0, stayFrames: 330, hp: 760.0));

        for (int i = 0; i < 10; i++)
        {
            bool left = i % 2 == 0;
            Wave(1460 + i * 26, $"M1C Single Stream Needle {i + 1}",
                new WitherVanguard(left ? -28.0 : W + 28.0, 56.0, VanguardTrack.ArcSweep,
                    VanguardShot.SingleStreamNeedle, initialShootDelay: 24, maxShots: 1));
        }

        // ---- Movement 1D (33.0s - 37.5s): 双金星盘重卫 + 直边方阵骨傀（42s 前留出 >= 110f 呼吸窗）----
        Wave(1980, "M1D Astrolabe Sanctum",
            new WitherGuard(160.0, -38.0, anchorY: 114.0, stayFrames: 190, initialShootDelay: 18),
            new WitherSkeletor(W / 2.0, -34.0, anchorY: 136.0, stayFrames: 185, initialShootDelay: 24),
            new WitherGuard(416.0, -38.0, anchorY: 114.0, stayFrames: 190, initialShootDelay: 38));

        // ---- Act 2 (44.3s - 59.5s): 衬托 Kaeman 巨颅直边六芒星（66s 前留出 >= 100f 呼吸窗）----
        Wave(2660, "Act2 Cyan Diamond Souls",
            new WitherSoul(136.0, -34.0, WitherSoulShot.CyanDiamondPulse, anchorY: 118.0, stayFrames: 190, initialShootDelay: 16),
            new WitherSoul(440.0, -34.0, WitherSoulShot.CyanDiamondPulse, anchorY: 118.0, stayFrames: 190, initialShootDelay: 34));

        for (int i = 0; i < 5; i++)
        {
            Wave(3040 + i * 14, $"Act2 Violet Ribbon L{i + 1}",
                new WitherVanguard(-28.0, 72.0 + (i % 2) * 18.0, VanguardTrack.ArcSweep,
                    VanguardShot.RibbonCascade, initialShootDelay: 18, maxShots: 4, violet: true));
            Wave(3124 + i * 14, $"Act2 Violet Ribbon R{i + 1}",
                new WitherVanguard(W + 28.0, 72.0 + (i % 2) * 18.0, VanguardTrack.ArcSweep,
                    VanguardShot.RibbonCascade, initialShootDelay: 18, maxShots: 4, violet: true));
        }

        Wave(3380, "Act2 Parallel Gold Wing",
            new WitherSkeletor(164.0, -34.0, anchorY: 118.0, stayFrames: 175, initialShootDelay: 18),
            new WitherCaster(W / 2.0, -36.0, WitherCasterShot.ParallelGoldWing, anchorY: 96.0, stayFrames: 175, initialShootDelay: 24),
            new WitherSkeletor(412.0, -34.0, anchorY: 118.0, stayFrames: 175, initialShootDelay: 18));

        // ---- Act 3 (66.2s - 68.7s): 3D 拉升丝带礼炮 → 零干扰游走四王独舞回廊（69s - 98.8s）----
        for (int i = 0; i < 6; i++)
        {
            Wave(3970 + i * 8, $"Act3 Fortress Herald {i + 1}",
                new WitherVanguard(-28.0, 62.0 + (i % 2) * 14.0, VanguardTrack.ArcSweep,
                    VanguardShot.RibbonCascade, initialShootDelay: 18, maxShots: 4),
                new WitherVanguard(W + 28.0, 62.0 + (i % 2) * 14.0, VanguardTrack.ArcSweep,
                    VanguardShot.RibbonCascade, initialShootDelay: 18, maxShots: 4));
        }

        // ---- Act 4 (100s): 皇家三圣最终防线（HoldFormation 死守直至全歼）----
        Wave(FinalDefense, "Final Defense",
            new WitherColossus(W / 2.0, -70.0, ColossusMode.ThroneGatekeeper,
                anchorY: 104.0, hp: 1450.0, holdFormation: true),
            new WitherLordSovereign(-1, y: 152.0, anchorX: 132.0, hp: 560.0,
                initialShootDelay: 24, shootInterval: 80, holdFormation: true),
            new WitherLordSovereign(1, y: 152.0, anchorX: 444.0, hp: 560.0,
                initialShootDelay: 60, shootInterval: 80, holdFormation: true));
    }

    private static BossEntity CreateKaeman()
    {
        const double nonSpellHp = 4800;
        const double spellHp = 4800;
        const double kaemanHp = 5 * (nonSpellHp + spellHp);
        var boss = new BossEntity("Kaeman", kaemanHp, 288, -90, 34)
        {
            TrackSubpixelTargets = true,
            Color = new(90, 50, 140),
            Score = 10000,
            SpellByHpOnly = true,
            SpellResistance = .5,
            NonSpellLevel = 2,
            NonSpellMinDuration = 240,
            NonSpellFunc = Stage6Spells.NonSpell5,
            HpBarInset = 16,
            LastSpellHp = 10400,
        };
        boss.MoveTo(288, 118);
        boss.NonSpellFuncs[0] = Stage6Spells.NonSpell1;
        boss.NonSpellFuncs[1] = Stage6Spells.NonSpell2;
        boss.NonSpellFuncs[2] = Stage6Spells.NonSpell3;
        boss.NonSpellFuncs[3] = Stage6Spells.NonSpell4;
        boss.NonSpellFuncs[4] = Stage6Spells.NonSpell5;
        boss.AddSpellCard(new("王符「Wither King's Dominion」", Stage6Spells.Dominion, .9, .8, "kaeman_dominion"));
        boss.AddSpellCard(new("冥符「Five Corrupted Relics」", Stage6Spells.Relics, .7, .6, "kaeman_relics"));
        boss.AddSpellCard(new("龙符「Withered Dragon」", Stage6Spells.WitheredDragon, .5, .4, "kaeman_withered_dragon"));
        boss.AddSpellCard(new("裂符「Dimensional Slash」", Stage6Spells.DimensionalSlash, .3, .2, "kaeman_slash"));
        boss.AddSpellCard(new("王符「Atomizing Ray」", Stage6Spells.AtomizingRay, .1, 0, "kaeman_atomize"));
        boss.SetLastSpell(new("终仪「The Wither King's Final Slumber」", Stage6Spells.FinalSlumber, 0, bgStyle: "kaeman_slumber"));
        return boss;
    }
}
