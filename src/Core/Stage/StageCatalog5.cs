using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Items;

namespace TouhouTransfered.Core.Stage;

public static class StageCatalog5
{
    private const double Center = BossEntity.AreaWidth / 2;

    public static StageTimeline Stage5() => new()
    {
        Name = "Stage 5",
        StageNum = 5,
        Subtitle = "凋零之厅 ~ The Wither Lords",
        MusicName = "凋零之厅 ~ Hall of the Wither Lords",
        BossMusicName = "凋零之厅 ~ Hall of the Wither Lords",
        Bgm = "sounds/musics/5_1_start.wav",
        BgmLoop = "sounds/musics/5_1_loop.wav",
        BossBgmStart = "sounds/musics/5_2_start.wav",
        BossBgmLoop = "sounds/musics/5_2_start.wav",
        MidBossTime = 0,
        BossRush =
        [
            Encounter("The Watcher", "The_Watcher", 26 * 2 * 2.4, "watcher_pre", null,
                false, true, Watcher),
            Encounter("The Professor", "The_Professor", 24 * 2 * 2.2, "watcher_post_intro", null,
                true, false, Professor, PickupKind.OverfluxOrb),
            Encounter("Thorn", "Thorn", 24 * 2 * 2.2, "professor_post", null,
                true, false, Thorn, PickupKind.OverfluxOrb),
            Encounter("Livid", "Livid", 24 * 2 * 2.2, "thorn_post", "livid_post",
                true, false, Livid, PickupKind.OverfluxOrb),
            Encounter("Maxor", "Maxor", 26 * 2 * 2.3, "maxor_pre", "maxor_post",
                false, true, Maxor),
            Encounter("Storm", "Storm", 26 * 2 * 2.3, "storm_pre", "storm_post",
                false, true, Storm, PickupKind.ReviveStone),
            Encounter("Goldor", "Goldor", 27 * 2 * 2.3, "goldor_pre", "goldor_post",
                false, true, Goldor, PickupKind.OverfluxOrb),
            Encounter("Necron", "Necron", 28 * 2 * 2.3, "necron_pre", "necron_post",
                false, true, Necron),
        ],
    };

    private static BossEncounter Encounter(string name, string art, double height, string pre,
        string? post, bool midBoss, bool openWithSpell, System.Func<BossEntity> factory,
        params PickupKind[] drops) => new(name, factory, $"sprites/bosses/new/{art}.png", height,
            $"stage5_{pre}", post == null ? null : $"stage5_{post}", midBoss, openWithSpell, drops);

    private static BossEntity Create(string name, double hp, double size, BulletColor color,
        int minNonSpell = 1, NonSpellPattern? nonSpell = null)
    {
        var boss = new BossEntity(name, hp, Center, -60, size)
        {
            Score = 10000,
            Color = color,
            SpellByHpOnly = true,
            SpellResistance = .5,
            NonSpellMinDuration = minNonSpell,
            NonSpellFunc = nonSpell,
            HpBarInset = 16,
        };
        boss.MoveTo(Center, 108);
        return boss;
    }

    private static BossEntity Watcher()
    {
        var boss = Create("The Watcher", 5200, 26, BulletColor.Red, 60);
        boss.MoveTo(Center, 112);
        boss.AddSpellCard(new("瞳界「Abyssal Iris」", Stage5Spells.WatcherAbyssalIris, 1, 0, "watcher_crimson"));
        return boss;
    }

    private static BossEntity Professor()
    {
        var boss = Create("The Professor", 5600, 24, new(150, 230, 120), 170, Stage5Spells.ProfessorNonSpell);
        boss.AddSpellCard(new("实验「Professor's Experiment」", Stage5Spells.ProfessorExperiment, .5, 0, "professor"));
        return boss;
    }

    private static BossEntity Thorn()
    {
        var boss = Create("Thorn", 6000, 24, new(200, 200, 200), 170, Stage5Spells.ThornNonSpell);
        boss.AddSpellCard(new("灵符「Spirit Zoo」", Stage5Spells.SpiritZoo, .5, 0, "thorn",
            timeSpell: false, autoBreakFrames: 4200));
        return boss;
    }

    private static BossEntity Livid()
    {
        var boss = Create("Livid", 6400, 24, new(139, 28, 28), 170, Stage5Spells.LividNonSpell);
        boss.AddSpellCard(new("影符「八重存在」", Stage5Spells.EightfoldExistence, .5, 0, "livid"));
        return boss;
    }

    private static BossEntity Maxor()
    {
        var boss = Create("Maxor", 7600, 26, BulletColor.Purple);
        boss.AddSpellCard(new("Phase1「Maxor's Frenzy」", Stage5Spells.MaxorFrenzy, 1, 0, "maxor"));
        return boss;
    }

    private static BossEntity Storm()
    {
        var boss = Create("Storm", 8200, 26, new(120, 200, 255));
        boss.AddSpellCard(new("雷符「Giga Lightning」", Stage5Spells.GigaLightning, 1, 0, "storm"));
        return boss;
    }

    private static BossEntity Goldor()
    {
        var boss = Create("Goldor", 6000, 27, new(255, 205, 90));
        boss.AddSpellCard(new("机械符「Terminal Pursuit」", Stage5Spells.TerminalPursuit, 1, .66, "stone",
            directNext: true, timeSpell: true));
        boss.AddSpellCard(new("Phase3「Infinite Rage」", Stage5Spells.InfiniteRage, 1, 0, "goldor", directNext: true));
        return boss;
    }

    private static BossEntity Necron()
    {
        var boss = Create("Necron", 10000, 28, new(255, 96, 40));
        boss.MoveSpeed = 6;
        boss.AddSpellCard(new("焚符「Nuclear Frenzy」", Stage5Spells.NuclearFrenzy, 1, .5, "necron", directNext: true));
        boss.AddSpellCard(new("核爆「Necron's Frenzy」", Stage5Spells.NecronFrenzy, .5, 0, "necron"));
        return boss;
    }
}
