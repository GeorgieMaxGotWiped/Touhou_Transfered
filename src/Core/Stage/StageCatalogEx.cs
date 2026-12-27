using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Stage;

public static class StageCatalogEx
{
    public const int Number = 7;
    public const string WizardmanMusic = "sounds/musics/3_2_loop.wav";

    public static StageTimeline Extra() => new()
    {
        Name = "Extra Stage",
        StageNum = Number,
        Subtitle = "裂隙 ~ The Rift",
        MusicName = "裂隙彼端 ~ Beyond the Rift",
        BossMusicName = "竞选者的狂想 ~ The Candidate's Fantasy",
        Bgm = WizardmanMusic,
        BossBgmStart = "sounds/musics/4_2.wav",
        BossBgmLoop = "sounds/musics/4_2.wav",
        MidBossTime = 0,
        BossRush =
        [
            new("Wizardman", Wizardman, "sprites/bosses/new/Wizardman.png", 105.6,
                "stage_ex_wizardman_pre", "stage_ex_wizardman_post", true, false, []),
            new("Barry", Barry, "sprites/bosses/new/barry.png", 156,
                "stage_ex_barry_pre", "stage_ex_barry_post", false, false, []),
        ],
    };

    private static BossEntity Wizardman()
    {
        var boss = Create("Wizardman", 6400, 22, -40, 118, new(215, 90, 120), 16000, ExtraSpells.WizardmanNonSpell);
        boss.AddSpellCard(new("试炼「Temporal Race」", ExtraSpells.TemporalRace, .72, bgStyle: "wizardman_bureau"));
        boss.AddSpellCard(new("试炼「Wizard Brawl」", ExtraSpells.WizardBrawl, .40, bgStyle: "wizardman_bureau"));
        boss.AddSpellCard(new("试炼「Quad Link Legacy」", ExtraSpells.QuadLink, .10, 0, "wizardman_bureau"));
        return boss;
    }

    private static BossEntity Barry()
    {
        var boss = Create("Barry", 16500, 30, -60, 120, new(120, 150, 235), 60000, ExtraSpells.BarryNonSpell);
        boss.AddSpellCard(Timed("时符「Riftwalker」", ExtraSpells.Riftwalker, .78, "riftwalker", 22));
        boss.AddSpellCard(Timed("林符「Wyld Woods」", ExtraSpells.WyldWoods, .57, "wyld_woods", 25));
        boss.AddSpellCard(Timed("沼符「Leech Supreme」", ExtraSpells.LeechSupreme, .36, "leech_supreme", 27));
        boss.AddSpellCard(new("镜符「Mirrorverse」", ExtraSpells.Mirrorverse, .15, bgStyle: "mirrorverse",
            timeSpell: true, autoBreakFrames: ExtraSpells.MirrorDuration));
        boss.AddSpellCard(new("电符「Volt Harvest」", ExtraSpells.VoltHarvest, .04, bgStyle: "volt_harvest",
            timeSpell: true, autoBreakFrames: ExtraSpells.VoltDuration));
        boss.AddSpellCard(Timed("政符「Barry's Campaign」", ExtraSpells.Campaign, .02, "campaign", 30));
        boss.AddSpellCard(Timed("晶符「Living Stillness」", ExtraSpells.LivingStillness, .01, "living_stillness", 30));
        boss.AddSpellCard(Timed("瘴符「Bacte's Pandemoglob」", ExtraSpells.Pandemoglob, .005, "bacte", 30));
        // The survival cards have spent Barry's original HP bar. Give Mania its
        // own damage phase through the same health reset used by practice.
        boss.ReviveAfterSpellIndex = boss.SpellCards.Count;
        boss.ReviveMaxHp = 7200;
        boss.ReviveDuration = 1;
        boss.ReviveSkipsNonSpell = true;
        boss.AddSpellCard(new("血符「Riftstalker's Mania」", ExtraSpells.RiftstalkersMania, 1, 0, directNext: true));
        boss.AddSpellCard(Timed("智符「Shen's Hive Mind」", ExtraSpells.ShensHiveMind, 0, "cerebral_citadel", 45));
        boss.SetLastSpell(new("裂符「Breach」", ExtraSpells.Breach, 0, bgStyle: "breach", timeSpell: true,
            autoBreakFrames: ExtraSpells.BreachDuration));
        return boss;
    }

    private static SpellCard Timed(string name, SpellPattern pattern, double hp, string style, int seconds) =>
        new(name, pattern, hp, bgStyle: style, timeSpell: true, autoBreakFrames: seconds * 60);

    private static BossEntity Create(string name, double hp, double size, double startY, double targetY,
        BulletColor color, int score, NonSpellPattern pattern)
    {
        double x = BossEntity.AreaWidth / 2;
        var boss = new BossEntity(name, hp, x, startY, size)
        {
            Score = score,
            Color = color,
            SpellByHpOnly = true,
            SpellResistance = .5,
            NonSpellLevel = 2,
            NonSpellMinDuration = 1,
            NonSpellFunc = pattern,
        };
        boss.MoveTo(x, targetY);
        return boss;
    }
}
