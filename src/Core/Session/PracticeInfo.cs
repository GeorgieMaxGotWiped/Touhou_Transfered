using System.Collections.Generic;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Core.Session;

/// <summary>一次符卡练习的上下文（源版 `practice_info` 字典）。</summary>
public sealed class PracticeInfo
{
    public bool MidBoss;
    public int CardIndex;
    /// <summary>所属条目在 <see cref="PracticeCatalog.Entries"/> 中的下标（下一张用）。</summary>
    public int EntryIndex;
    /// <summary>面号（决定用哪一面时间轴搭练习舞台）。</summary>
    public int StageNum = 1;
    public string StageLabel = "第一面";
    public string BossName = string.Empty;
    public string CardName = string.Empty;
    public bool Last;

    public string EntryLabel => $"{StageLabel} · {BossName}";
    public string CardLabel => Last ? CardName + "（Last Spell）" : CardName;
}

/// <summary>练习选择列表的一条 Boss（源版 `_PRACTICE_ENTRIES` 的一项）。</summary>
public sealed class PracticeEntry
{
    public int StageNum;
    public string StageLabel = string.Empty;
    public string Group = string.Empty;
    public string BossName = string.Empty;
    public bool MidBoss;
    public List<(string Name, bool Last)> Cards = new();
}

/// <summary>
/// 符卡练习条目表，对齐源版 `practice.build_practice_entries`。
///
/// 每面按道中、关底列出可练习的 Boss 和符卡。
/// </summary>
public static class PracticeCatalog
{
    private static List<PracticeEntry>? _entries;

    public static List<PracticeEntry> Entries => _entries ??= Build();

    private static List<PracticeEntry> Build()
    {
        var entries = new List<PracticeEntry>();

        entries.Add(new PracticeEntry
        {
            StageNum = 1,
            StageLabel = "第1面",
            Group = "第一面",
            BossName = "Arachne（道中）",
            MidBoss = true,
            Cards = StageCatalog.PracticeCards(midBoss: true),
        });
        entries.Add(new PracticeEntry
        {
            StageNum = 1,
            StageLabel = "第1面",
            Group = "第一面",
            BossName = "Arachne",
            MidBoss = false,
            Cards = StageCatalog.PracticeCards(midBoss: false),
        });
        entries.Add(new PracticeEntry
        {
            StageNum = 2,
            StageLabel = "第2面",
            Group = "第二面",
            BossName = "End Stone Protector（道中）",
            MidBoss = true,
            Cards = StageCatalog2.PracticeCards(midBoss: true),
        });
        entries.Add(new PracticeEntry
        {
            StageNum = 2,
            StageLabel = "第2面",
            Group = "第二面",
            BossName = "Ender Dragon",
            MidBoss = false,
            Cards = StageCatalog2.PracticeCards(midBoss: false),
        });
        StageTimeline stage3 = StageCatalog3.Stage3();
        entries.Add(new PracticeEntry
        {
            StageNum = 3,
            StageLabel = "第3面",
            Group = "第三面",
            BossName = "The Watcher（道中）",
            MidBoss = true,
            Cards = StageCatalog.PracticeCardsOf(stage3, midBoss: true),
        });
        entries.Add(new PracticeEntry
        {
            StageNum = 3,
            StageLabel = "第3面",
            Group = "第三面",
            BossName = "Bonzo",
            Cards = StageCatalog.PracticeCardsOf(stage3, midBoss: false),
        });
        StageTimeline stage4 = StageCatalog4.Stage4();
        entries.Add(new PracticeEntry
        {
            StageNum = 4,
            StageLabel = "第4面",
            Group = "第四面",
            BossName = "Scarf（道中）",
            MidBoss = true,
            Cards = StageCatalog.PracticeCardsOf(stage4, midBoss: true),
        });
        entries.Add(new PracticeEntry
        {
            StageNum = 4,
            StageLabel = "第4面",
            Group = "第四面",
            BossName = "Sadan",
            Cards = StageCatalog.PracticeCardsOf(stage4, midBoss: false),
        });
        foreach (BossEncounter encounter in StageCatalog5.Stage5().BossRush)
        {
            var entry = new PracticeEntry
            {
                StageNum = 5,
                StageLabel = "第5面",
                Group = "第五面",
                BossName = encounter.Name,
                MidBoss = encounter.MidBoss,
            };
            foreach (var card in encounter.CreateBoss().SpellCards)
                entry.Cards.Add((card.Name, false));
            entries.Add(entry);
        }
        entries.Add(new PracticeEntry
        {
            StageNum = 6,
            StageLabel = "第6面",
            Group = "第六面",
            BossName = "Kaeman",
            Cards = StageCatalog.PracticeCardsOf(StageCatalog6.Stage6(), midBoss: false),
        });
        foreach (BossEncounter encounter in StageCatalogEx.Extra().BossRush)
        {
            var boss = encounter.CreateBoss();
            var entry = new PracticeEntry
            {
                StageNum = StageCatalogEx.Number,
                StageLabel = "Ex 面",
                Group = "Ex 面",
                BossName = encounter.Name,
                MidBoss = encounter.MidBoss,
            };
            foreach (var card in boss.SpellCards)
                entry.Cards.Add((card.Name, false));
            if (boss.LastSpell is { } last)
                entry.Cards.Add((last.Name, true));
            entries.Add(entry);
        }
        return entries;
    }

    /// <summary>由条目与符卡下标生成练习上下文。</summary>
    public static PracticeInfo MakeInfo(PracticeEntry entry, int cardIndex, int entryIndex = 0)
    {
        int idx = entry.Cards.Count == 0 ? 0 : ((cardIndex % entry.Cards.Count) + entry.Cards.Count) % entry.Cards.Count;
        (string name, bool last) = entry.Cards[idx];
        return new PracticeInfo
        {
            MidBoss = entry.MidBoss,
            CardIndex = idx,
            EntryIndex = entryIndex,
            StageNum = entry.StageNum,
            StageLabel = entry.StageLabel,
            BossName = entry.BossName,
            CardName = name,
            Last = last,
        };
    }
}
