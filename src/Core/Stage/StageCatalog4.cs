using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Items;

namespace TouhouTransfered.Core.Stage;

/// <summary>
/// 第四面「地下墓穴深处 ~ The Catacombs」的时间轴（东方原作道中编排）：
///
///   · 前半道中（1.4s–48.8s）：亡奴双发狙链 × 苦无微移高速切 × 壁面回响弹幕 × 变身骨傀 × 14 臂骸骨领主
///   · 52s 道中 Boss：Scarf（SmoothEntry 42 帧快速落位、无对话无缝开战、超时飞离）
///   · 后半道中（中 Boss 击破/逃跑后 +1.5s–+38s）：三祭司回响 / 错拍 12 玉双门卫 / 骨傀重甲反击 / 终幕高密仪仗
///   · 关底 Sadan：36000 血、兵符 / 巨符 / 王符 / 终符神代
/// </summary>
public static class StageCatalog4
{
    private const double W = EnemyEntity.AreaWidth;
    private const double SadanHp = 36000;
    public const int ScarfFrame = 52 * 60;
    public const int PostStageDurationFrames = 42 * 60;

    public static StageTimeline Stage4(int shiftFrames = 0) => new()
    {
        Name = "Stage 4",
        Subtitle = "地下墓穴深处 ~ The Catacombs",
        StageNum = 4,
        MusicName = "墓穴深处 ~ The Catacombs",
        BossMusicName = "死灵王的狂宴 ~ Necromancer's Feast",
        Bgm = "sounds/musics/4_1_start.wav",
        BgmLoop = "sounds/musics/4_1_loop.wav",
        BossBgmStart = "sounds/musics/4_2.wav",
        BossBgmLoop = "sounds/musics/4_2.wav",
        MidBossTime = Math.Max(0, ScarfFrame - shiftFrames) / 60.0,
        PostWavesMinFrame = 0,
        PostMidBossMinDuration = PostStageDurationFrames,
        DismissEnemiesOnBossSpawn = false,
        AnchorPostWavesAfterDialogue = true,
        SkipMidBossDialogue = true,
        MidBossSprite = "sprites/bosses/new/Scarf.png",
        BossSprite = "sprites/bosses/new/Sadan.png",
        MidBossSpriteHeight = 24 * 2 * 2.4,
        BossSpriteHeight = 26 * 2 * 1.82,
        BonusDrops = new[] { PickupKind.OverfluxOrb, PickupKind.ReviveStone },
        BuildIntroWaves = enemies => BuildIntro(enemies, shiftFrames),
        BuildPostWaves = BuildPost,
        CreateMidBoss = Scarf,
        CreateBoss = Sadan,
    };

    private static void BuildIntro(EnemyManager enemies, int shiftFrames)
    {
        void Wave(int frameOffset, string name, params EnemyEntity[] group)
        {
            int frame = frameOffset - shiftFrames;
            if (frame >= 0)
                enemies.AddTimedWave(frame, new EnemyWave(group, name: name));
        }

        // ---- Act 1 (1.4s - 10.8s): 16 连双发高速狙链 × 8 只 5-way 点名速杀波 ----
        for (int i = 0; i < 16; i++)
        {
            Wave(84 + i * 7, $"Act1 Thrall Chain L{i + 1}",
                new CryptThrall(-28.0, 52.0 + (i % 2) * 14.0, ThrallTrack.ArcSweep,
                    ThrallShot.TwinAimedVolley, initialShootDelay: 20, maxShots: 1));
        }

        for (int i = 0; i < 16; i++)
        {
            Wave(222 + i * 7, $"Act1 Thrall Chain R{i + 1}",
                new CryptThrall(W + 28.0, 52.0 + (i % 2) * 14.0, ThrallTrack.ArcSweep,
                    ThrallShot.TwinAimedVolley, initialShootDelay: 20, crimson: true, maxShots: 1));
        }

        for (int i = 0; i < 8; i++)
        {
            double x = 76.0 + i * 60.0;
            double anchorY = 104.0 + (i % 2) * 24.0;
            Wave(384 + i * 11, $"Act1 Route Kill {i + 1}",
                new CryptThrall(x, -26.0, ThrallTrack.DiveAndUturn, ThrallShot.Aimed5WayTight,
                    anchorY: anchorY, stayFrames: 56, initialShootDelay: 28, crimson: i % 2 == 1));
        }

        // ---- Act 2 (11.6s - 21.8s): 5 弹壁面反弹 × 16 连苦无微移狙 × 变身骨傀 × 深渊落雨 ----
        Wave(696, "Act2 Wall Echo Casters",
            new AbyssalCaster(132.0, -36.0, AbyssCasterShot.WallEcho5, anchorY: 128.0, stayFrames: 172, initialShootDelay: 16),
            new AbyssalCaster(444.0, -36.0, AbyssCasterShot.WallEcho5, anchorY: 128.0, stayFrames: 172, initialShootDelay: 16));

        for (int i = 0; i < 16; i++)
        {
            Wave(780 + i * 7, $"Act2 Reaper Knife L{i + 1}",
                new CryptReaper(-26.0, 72.0 + (i % 2) * 14.0, ReaperShot.SingleSniperKnife,
                    dip: 104.0, initialShootDelay: 20));
        }

        Wave(912, "Act2 Twin Crypt Skeletors",
            new CryptSkeletor(188.0, -34.0, anchorY: 114.0, stayFrames: 160, initialShootDelay: 18),
            new CryptSkeletor(388.0, -34.0, anchorY: 114.0, stayFrames: 160, initialShootDelay: 18));

        for (int i = 0; i < 4; i++)
        {
            double offset = 92.0 + i * 42.0;
            Wave(948 + i * 16, $"Act2 Abyss Rain {i + 1}",
                new CryptThrall(offset, -26.0, ThrallTrack.DiveAndUturn, ThrallShot.AbyssRain,
                    anchorY: 128.0, stayFrames: 56, initialShootDelay: 14, seed: 400 + i * 2),
                new CryptThrall(W - offset, -26.0, ThrallTrack.DiveAndUturn, ThrallShot.AbyssRain,
                    anchorY: 128.0, stayFrames: 56, initialShootDelay: 14, crimson: true, seed: 401 + i * 2));
        }

        for (int i = 0; i < 16; i++)
        {
            Wave(1044 + i * 7, $"Act2 Reaper Knife R{i + 1}",
                new CryptReaper(W + 26.0, 72.0 + (i % 2) * 14.0, ReaperShot.SingleSniperKnife,
                    dip: 104.0, initialShootDelay: 20));
        }

        // ---- Act 3 (22.5s - 33.5s): 5 拍 14 臂骸骨领主 × 7/8 奇偶飞刀灵 × 交火祭司 ----
        Wave(1350, "Act3 Catacomb Sovereign",
            new CatacombSovereign(W / 2.0, -42.0, SovereignPattern.BoneCataclysm,
                anchorY: 124.0, stayFrames: 340, hp: 680.0, initialShootDelay: 18));

        Wave(1410, "Act3 Flank OddEven Souls",
            new NecroSoul(104.0, -34.0, NecroSoulShot.OddEvenKnife78, anchorY: 106.0, stayFrames: 168, initialShootDelay: 16),
            new NecroSoul(472.0, -34.0, NecroSoulShot.OddEvenKnife78, anchorY: 106.0, stayFrames: 168, initialShootDelay: 16));

        for (int i = 0; i < 8; i++)
        {
            Wave(1440 + i * 8, $"Act3 Side Ribbon L{i + 1}",
                new CryptThrall(-28.0, 86.0 + (i % 2) * 24.0, ThrallTrack.SideRibbon,
                    ThrallShot.TwinAimedVolley, stayFrames: 78, initialShootDelay: 22, maxShots: 1));
        }

        for (int i = 0; i < 8; i++)
        {
            Wave(1620 + i * 8, $"Act3 Side Ribbon R{i + 1}",
                new CryptThrall(W + 28.0, 86.0 + (i % 2) * 24.0, ThrallTrack.SideRibbon,
                    ThrallShot.TwinAimedVolley, stayFrames: 78, initialShootDelay: 22, crimson: true, maxShots: 1));
        }

        Wave(1770, "Act3 Crossfire Casters",
            new AbyssalCaster(164.0, -36.0, AbyssCasterShot.CrossfireRitual, anchorY: 126.0, stayFrames: 172, initialShootDelay: 18),
            new AbyssalCaster(412.0, -36.0, AbyssCasterShot.CrossfireRitual, anchorY: 126.0, stayFrames: 172, initialShootDelay: 18));

        // ---- Act 4 (34.5s - 48.8s): 5 拍阶梯灵 × 14 对双速交叉弧网 × 锁角冲击压轴 ----
        Wave(2070, "Act4 Stepped Trio",
            new NecroSoul(148.0, -34.0, NecroSoulShot.SteppedBurst5, anchorY: 118.0, stayFrames: 168, initialShootDelay: 26),
            new CryptSkeletor(W / 2.0, -34.0, anchorY: 102.0, stayFrames: 160, initialShootDelay: 20),
            new NecroSoul(428.0, -34.0, NecroSoulShot.SteppedBurst5, anchorY: 118.0, stayFrames: 168, initialShootDelay: 26));

        for (int i = 0; i < 14; i++)
        {
            double y = 74.0 + (i % 2) * 14.0;
            Wave(2172 + i * 7, $"Act4 Twin Arc Curtain {i + 1}",
                new CryptReaper(-26.0, y, ReaperShot.TwinArcCurtain, dip: 104.0, initialShootDelay: 20),
                new CryptReaper(W + 26.0, y, ReaperShot.TwinArcCurtain, dip: 104.0, initialShootDelay: 20));
        }

        Wave(2370, "Act4 Snap Echo Formation",
            new AbyssalCaster(120.0, -36.0, AbyssCasterShot.WallEcho5, anchorY: 122.0, stayFrames: 168, initialShootDelay: 16),
            new NecroSoul(W / 2.0, -34.0, NecroSoulShot.RingSnapDelay, anchorY: 104.0, stayFrames: 168, initialShootDelay: 18),
            new AbyssalCaster(456.0, -36.0, AbyssCasterShot.WallEcho5, anchorY: 122.0, stayFrames: 168, initialShootDelay: 16));

        for (int i = 0; i < 5; i++)
        {
            double offset = 88.0 + i * 38.0;
            Wave(2520 + i * 14, $"Act4 Final Surge {i + 1}",
                new CryptThrall(offset, -26.0, ThrallTrack.DiveAndUturn, ThrallShot.Aimed5WayTight,
                    anchorY: 120.0, stayFrames: 56, initialShootDelay: 28),
                new CryptThrall(W - offset, -26.0, ThrallTrack.DiveAndUturn, ThrallShot.Aimed5WayTight,
                    anchorY: 120.0, stayFrames: 56, initialShootDelay: 28, crimson: true));
        }

        for (int i = 0; i < 6; i++)
        {
            double y = 70.0 + (i % 2) * 16.0;
            Wave(2688 + i * 9, $"Act4 Final Reaper Pinch {i + 1}",
                new CryptReaper(-26.0, y, ReaperShot.SingleSniperKnife, dip: 98.0, initialShootDelay: 20),
                new CryptReaper(W + 26.0, y, ReaperShot.SingleSniperKnife, dip: 98.0, initialShootDelay: 20));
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

        // ---- Act 5 (+1.5s - +12.8s): 三祭司折返交叉阵 × 混编侧切链 × 双骨傀变身卫 ----
        Wave(90, "Act5 Post Casters Trio",
            new AbyssalCaster(116.0, -36.0, AbyssCasterShot.WallEcho5, anchorY: 128.0, stayFrames: 172, initialShootDelay: 16),
            new AbyssalCaster(W / 2.0, -36.0, AbyssCasterShot.CrossfireRitual, anchorY: 96.0, stayFrames: 172, initialShootDelay: 18),
            new AbyssalCaster(460.0, -36.0, AbyssCasterShot.WallEcho5, anchorY: 128.0, stayFrames: 172, initialShootDelay: 16));

        for (int i = 0; i < 16; i++)
        {
            bool left = i % 2 == 0;
            double spawnX = left ? -28.0 : W + 28.0;
            ThrallShot shot = left ? ThrallShot.AbyssRain : ThrallShot.TwinAimedVolley;
            Wave(180 + i * 8, $"Act5 Side Mix {i + 1}",
                new CryptThrall(spawnX, 84.0 + (i % 3) * 20.0, ThrallTrack.SideRibbon,
                    shot, stayFrames: 76, initialShootDelay: 20, crimson: !left, maxShots: 1, seed: 480 + i));
        }

        Wave(414, "Act5 Guard Skeletors",
            new CryptSkeletor(164.0, -34.0, anchorY: 120.0, stayFrames: 160, initialShootDelay: 18),
            new CryptSkeletor(412.0, -34.0, anchorY: 120.0, stayFrames: 160, initialShootDelay: 18));

        for (int i = 0; i < 8; i++)
        {
            double x = 76.0 + i * 60.0;
            Wave(480 + i * 11, $"Act5 Route Kill {i + 1}",
                new CryptThrall(x, -26.0, ThrallTrack.DiveAndUturn, ThrallShot.Aimed5WayTight,
                    anchorY: 132.0, stayFrames: 54, initialShootDelay: 28, crimson: i % 2 == 1));
        }

        // ---- Act 6 (+13.5s - +24.5s): 错拍 12 玉双门卫 × 两侧锁角魂与双珠链 ----
        Wave(810, "Act6 Staggered Halo Wardens",
            new CatacombSovereign(156.0, -42.0, SovereignPattern.AbyssalHaloWarden,
                anchorY: 132.0, stayFrames: 340, hp: 600.0, initialShootDelay: 18),
            new CatacombSovereign(420.0, -42.0, SovereignPattern.AbyssalHaloWarden,
                anchorY: 132.0, stayFrames: 340, hp: 600.0, initialShootDelay: 46));

        Wave(870, "Act6 Flank Snap Soul L",
            new NecroSoul(96.0, -34.0, NecroSoulShot.RingSnapDelay, anchorY: 104.0, stayFrames: 168, initialShootDelay: 16));

        for (int i = 0; i < 6; i++)
        {
            Wave(900 + i * 8, $"Act6 Side Chain L{i + 1}",
                new CryptThrall(-28.0, 96.0 + (i % 2) * 24.0, ThrallTrack.SideRibbon,
                    ThrallShot.TwinAimedVolley, stayFrames: 78, initialShootDelay: 22, maxShots: 1));
        }

        Wave(1050, "Act6 Flank Snap Soul R",
            new NecroSoul(480.0, -34.0, NecroSoulShot.RingSnapDelay, anchorY: 104.0, stayFrames: 168, initialShootDelay: 16));

        for (int i = 0; i < 6; i++)
        {
            Wave(1080 + i * 8, $"Act6 Side Chain R{i + 1}",
                new CryptThrall(W + 28.0, 96.0 + (i % 2) * 24.0, ThrallTrack.SideRibbon,
                    ThrallShot.TwinAimedVolley, stayFrames: 78, initialShootDelay: 22, crimson: true, maxShots: 1));
        }

        // ---- Act 7 (+26.0s - +38.0s): 终末领主核心 × 14 对弧网仪仗 × 骨傀收尾与静默滑行窗 ----
        Wave(1560, "Act7 Final Vanguard",
            new CatacombSovereign(W / 2.0, -42.0, SovereignPattern.BoneCataclysm,
                anchorY: 118.0, stayFrames: 300, hp: 560.0, initialShootDelay: 18),
            new AbyssalCaster(108.0, -36.0, AbyssCasterShot.WallEcho5, anchorY: 144.0, stayFrames: 172, initialShootDelay: 16),
            new AbyssalCaster(468.0, -36.0, AbyssCasterShot.WallEcho5, anchorY: 144.0, stayFrames: 172, initialShootDelay: 16));

        for (int i = 0; i < 14; i++)
        {
            double y = 74.0 + (i % 2) * 14.0;
            Wave(1656 + i * 7, $"Act7 Finale Curtain {i + 1}",
                new CryptReaper(-26.0, y, ReaperShot.TwinArcCurtain, dip: 102.0, initialShootDelay: 20),
                new CryptReaper(W + 26.0, y, ReaperShot.TwinArcCurtain, dip: 102.0, initialShootDelay: 20));
        }

        Wave(1872, "Act7 Finale Elites",
            new CryptSkeletor(136.0, -34.0, anchorY: 128.0, stayFrames: 140, initialShootDelay: 16),
            new NecroSoul(224.0, -34.0, NecroSoulShot.SteppedBurst5, anchorY: 102.0, stayFrames: 156, initialShootDelay: 22),
            new NecroSoul(352.0, -34.0, NecroSoulShot.SteppedBurst5, anchorY: 102.0, stayFrames: 156, initialShootDelay: 22),
            new CryptSkeletor(440.0, -34.0, anchorY: 128.0, stayFrames: 140, initialShootDelay: 16));

        for (int i = 0; i < 4; i++)
        {
            double offset = 104.0 + i * 40.0;
            Wave(2040 + i * 12, $"Act7 Rearguard {i + 1}",
                new CryptThrall(offset, -26.0, ThrallTrack.DiveAndUturn, ThrallShot.Aimed5WayTight,
                    anchorY: 122.0, stayFrames: 50, initialShootDelay: 24),
                new CryptThrall(W - offset, -26.0, ThrallTrack.DiveAndUturn, ThrallShot.Aimed5WayTight,
                    anchorY: 122.0, stayFrames: 50, initialShootDelay: 24, crimson: true));
        }

        return waves.ToArray();
    }

    private static BossEntity Scarf()
    {
        var boss = new BossEntity("Scarf", 7200, W / 2, -40, 24)
        {
            SmoothEntry = true,
            EntryTimer = 42,
            Color = new(150, 70, 220),
            SpellByHpOnly = true,
            SpellResistance = 0.5,
            NonSpellMinDuration = 180,
            NonSpellTimeoutFrames = 28 * 60,
            MidBossEscapesOnTimeout = true,
            NonSpellFunc = Stage4Spells.ScarfNonSpell,
            HpBarInset = 16,
        };
        boss.MoveTo(W / 2, 108);
        boss.AddSpellCard(new SpellCard("队符「Necrotic Squad」", Stage4Spells.NecroticSquad,
            hpThreshold: .5, endHpThreshold: 0.0, bgStyle: "scarf", autoBreakFrames: 36 * 60));
        return boss;
    }

    private static BossEntity Sadan()
    {
        var boss = new BossEntity("Sadan", SadanHp, W / 2, -60, 26)
        {
            TrackSubpixelTargets = true,
            Color = new(190, 90, 50),
            SpellByHpOnly = true,
            SpellResistance = 0.5,
            NonSpellLevel = 2,
            NonSpellMinDuration = 240,
            NonSpellFunc = Stage4Spells.SadanNonSpell3,
            HpBarInset = 16,
        };
        boss.MoveTo(W / 2, 106);
        boss.NonSpellFuncs[0] = Stage4Spells.SadanNonSpell1;
        boss.NonSpellFuncs[1] = Stage4Spells.SadanNonSpell2;
        boss.NonSpellFuncs[2] = Stage4Spells.SadanNonSpell3;
        boss.AddSpellCard(new SpellCard("兵符「Terracotta Army」", Stage4Spells.TerracottaArmy,
            hpThreshold: 31500 / SadanHp, endHpThreshold: 26250 / SadanHp, bgStyle: "sadan"));
        boss.AddSpellCard(new SpellCard(Stage4Spells.PrecursorsName, Stage4Spells.PrecursorsReturn,
            hpThreshold: 18000 / SadanHp, endHpThreshold: 12000 / SadanHp, bgStyle: "stone"));
        boss.AddSpellCard(new SpellCard(Stage4Spells.GiantOneName, Stage4Spells.TheGiantOne,
            hpThreshold: 9000 / SadanHp, endHpThreshold: 4500 / SadanHp, bgStyle: "stone"));
        boss.SetLastSpell(new SpellCard("终符神代「Bridge Between Worlds」", Stage4Spells.BridgeBetweenWorlds,
            hpThreshold: 0, bgStyle: "sadan", timeSpell: true, autoBreakFrames: Stage4Spells.BridgeDuration));
        return boss;
    }

    internal static FairyEnemy Undead(double x, double y, MovePattern move = MovePattern.Descend) => new(x, y, move)
    {
        SpriteSetName = "stage4/undead",
        SpriteHeight = 36,
        BulletColor = new(0, 162, 23),
        Defense = 1.6,
        MoveSpeed = 1.35,
        ShootInterval = 58,
        AimedWayCount = 2,
        AimedSpread = .09,
    };

    internal static SpiritEnemy Soul(double x, double y, MovePattern move = MovePattern.Strafe) => new(x, y, move)
    {
        SpriteSetName = "stage4/soul",
        SpriteHeight = 80,
        BulletColor = new(119, 0, 155),
        Defense = 1.6,
        MoveSpeed = .9,
        MoveAmplitude = 2.8,
    };

    internal static GraveCasterEnemy Caster(double x, double y, double deployY) => new(x, y, deployY)
    {
        SpriteSetName = "stage4/caster",
        SpriteHeight = 88,
        BulletColor = new(0, 152, 161),
    };

    private static EnemyEntity[] Chain(bool left, int count, int spacing)
    {
        var group = new EnemyEntity[count];
        for (int i = 0; i < count; i++)
        {
            double depth = 32 + i * 46;
            group[i] = Volley(left ? -depth : W + depth, 72 + i * spacing, i, 4, 18);
        }
        return group;
    }

    private static EnemyEntity[] Guards(double y, int count = 3, bool sniper = false)
    {
        double spacing = W * .5 / (count - 1);
        var guards = new EnemyEntity[count];
        for (int i = 0; i < count; i++)
        {
            double x = W * .25 + i * spacing;
            GuardEnemy guard = Guard(x, y, sniper);
            guard.ShootTimer = i * 10;
            guards[i] = guard;
        }
        return guards;
    }

    internal static FairyVolleyEnemy Volley(double x, double y, int index, int stagger, int lead)
    {
        var enemy = new FairyVolleyEnemy(x, y, volleyIndex: index, volleyStagger: stagger, leadIn: lead, shootInterval: 28)
        {
            SpriteSetName = "stage4/undead",
            SpriteHeight = 36,
            BulletColor = new(0, 162, 23),
            Defense = 1.6,
        };
        enemy.Hp = enemy.MaxHp = Math.Max(1, Math.Round(enemy.Hp * .5));
        return enemy;
    }

    internal static GuardEnemy Guard(double x, double y, bool sniper)
    {
        GuardEnemy guard = sniper ? new BoneSniperEnemy(x, y) : new GuardEnemy(x, y, guardTier: 4)
        {
            Defense = 2.2,
            ShootInterval = 20,
        };
        guard.SpriteSetName = "stage4/skeleton";
        guard.SpriteHeight = 96;
        guard.BulletColor = new(152, 81, 0);
        return guard;
    }
}
