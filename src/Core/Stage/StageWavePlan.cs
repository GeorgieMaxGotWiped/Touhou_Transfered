using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using TouhouTransfered.Core.Enemy;

namespace TouhouTransfered.Core.Stage;

internal sealed class StageWavePlan
{
    private sealed record Wave(int Frame, string Name, Func<EnemyEntity>[] Enemies)
    {
        public EnemyWave Spawn() => new(Enemies.Select(makeEnemy => makeEnemy()), name: Name);
    }

    private readonly List<Wave> _intro;
    private readonly List<Wave> _post;

    private StageWavePlan(List<Wave> intro, List<Wave> post)
    {
        _intro = intro;
        _post = post;
    }

    // The editor can edit the ordinary route stages and the approach to stage 6.
    public static bool Supports(int stage) => stage is 1 or 2 or 3 or 4 or 6;

    public static StageWavePlan? Read(string json, int stage, bool legacy = false)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (!legacy && !root.GetProperty("stages").TryGetProperty(stage.ToString(), out root))
            return null;
        if (!root.GetProperty("enabled").GetBoolean())
            return null;
        if (Number(root, "version", 1) != 1)
            throw new FormatException("Unsupported wave format.");

        List<Wave> intro = ReadWaves(root, "pre", stage);
        List<Wave> post = ReadWaves(root, "post", stage);
        if (stage == 6 && post.Count > 0)
            throw new FormatException("Stage 6 has no post-midboss phase.");
        return new StageWavePlan(intro, post);
    }

    public void Apply(StageTimeline timeline, int shiftFrames)
    {
        timeline.PostWavesMinFrame = 0;
        timeline.PostMidBossMinDuration = 3 * 60;
        timeline.BuildIntroWaves = manager =>
        {
            foreach (Wave entry in _intro)
                if (entry.Frame >= shiftFrames)
                    manager.AddTimedWave(entry.Frame - shiftFrames, entry.Spawn());
        };
        timeline.BuildPostWaves = (manager, defeatedAt) =>
        {
            if (_post.Count == 0)
                return [new EnemyWave([]) { Spawned = true }];

            var waves = new EnemyWave[_post.Count];
            for (int i = 0; i < waves.Length; i++)
            {
                Wave entry = _post[i];
                waves[i] = entry.Spawn();
                manager.AddTimedWave(defeatedAt + entry.Frame, waves[i]);
            }
            return waves;
        };
    }

    private static List<Wave> ReadWaves(JsonElement plan, string phase, int stage)
    {
        var waves = new List<Wave>();
        if (!plan.TryGetProperty(phase, out JsonElement events))
            return waves;
        foreach (JsonElement entry in events.EnumerateArray())
        {
            int frame = (int)Math.Round(Math.Clamp(Number(entry, "time"), 0, int.MaxValue / 120.0) * 60);
            string? label = entry.TryGetProperty("name", out JsonElement text) ? text.GetString() : null;
            string name = string.IsNullOrEmpty(label) ? "Wave" : label[..Math.Min(80, label.Length)];
            var groups = new SortedDictionary<int, List<Func<EnemyEntity>>>();
            foreach (JsonElement enemy in entry.GetProperty("enemies").EnumerateArray())
            {
                int delay = (int)Math.Round(Math.Clamp(Number(enemy, "spawn_delay"), 0, 120) * 60);
                if (!groups.TryGetValue(delay, out List<Func<EnemyEntity>>? group))
                    groups[delay] = group = [];
                group.AddRange(BuildEnemies(enemy, stage));
            }
            foreach ((int delay, List<Func<EnemyEntity>> group) in groups)
                waves.Add(new Wave(frame + delay, delay == 0 ? name : $"{name} +{delay / 60.0:F1}s", group.ToArray()));
        }
        return waves;
    }

    private static IEnumerable<Func<EnemyEntity>> BuildEnemies(JsonElement entry, int stage)
    {
        string kind = entry.GetProperty("kind").GetString() ?? "";
        string moveName = entry.TryGetProperty("move", out JsonElement movement) ? movement.GetString() ?? "descend" : "descend";
        MovePattern move = Enum.TryParse(moveName, ignoreCase: true, out MovePattern parsed) && Enum.IsDefined(parsed)
            ? parsed : MovePattern.Static;
        entry.TryGetProperty("params", out JsonElement parameters);
        double x = Number(entry, "x"), y = Number(entry, "y");
        bool hasShootDelay = Has(parameters, "shoot_delay");
        int shootDelay = (int)Math.Clamp(Number(parameters, "shoot_delay", kind == "volley" ? 18 : 0), 0, int.MaxValue - 1000);

        if (kind == "volley" && stage is 2 or 3 or 4)
        {
            int count = (int)Math.Clamp(Number(parameters, "chain_count", 1), 1, 32);
            double spacing = Math.Clamp(Number(parameters, "chain_spacing", 40), 4, 120);
            double depth = Math.Clamp(Number(parameters, "chain_depth", 46), 10, 160);
            int stagger = (int)Math.Clamp(Number(parameters, "chain_stagger", 4), 0, 30);
            double direction = x < EnemyEntity.AreaWidth / 2 ? -1 : 1;
            return Enumerable.Range(0, count)
                .Select<int, Func<EnemyEntity>>(i => () =>
                    Volley(stage, x + direction * depth * i, y + spacing * i, i, stagger, shootDelay));
        }

        x = Math.Clamp(x, -220, EnemyEntity.AreaWidth + 220);
        y = Math.Clamp(y, -220, EnemyEntity.AreaHeight + 120);
        int wraithDirection = Number(parameters, "direction", 1) >= 0 ? 1 : -1;
        double? deployY = Has(parameters, "deploy_y")
            ? Math.Clamp(Number(parameters, "deploy_y", 150), 40, EnemyEntity.AreaHeight - 80)
            : null;
        Func<EnemyEntity> factory = (stage, kind) switch
        {
            (1, "fairy") => () => new FairyEnemy(x, y, move),
            (1, "spirit") => () => new SpiritEnemy(x, y, move),
            (1, "guard") => () => new GuardEnemy(x, y),
            (2, "fairy") => () => StageCatalog2.Fairy(x, y, move),
            (2, "spirit") => () => StageCatalog2.Spirit(x, y, move),
            (2, "guard") => () => StageCatalog2.Guard(x, y),
            (3, "fairy") => () => StageCatalog3.Undead(x, y, move),
            (3, "spirit") => () => StageCatalog3.Soul(x, y, move),
            (3, "guard") => () => StageCatalog3.Skeleton(x, y),
            (3, "caster") => () => StageCatalog3.Caster(x, y, 165),
            (4, "fairy") => () => StageCatalog4.Undead(x, y, move),
            (4, "spirit") => () => StageCatalog4.Soul(x, y, move),
            (4, "caster") => () => StageCatalog4.Caster(x, y, 168),
            (4, "guard") => () => StageCatalog4.Guard(x, y, sniper: false),
            (4, "sniper") => () => StageCatalog4.Guard(x, y, sniper: true),
            (4, "wraith") => () => new CryptWraithEnemy(x, y, wraithDirection),
            (4, "skeletor") => () => new SkeletorEnemy(x, y, move),
            (6, "husk") => () => new WitherSoldier(WitherSoldier.Rank.Husk, x, y),
            (6, "guard") => () => new WitherSoldier(WitherSoldier.Rank.Guard, x, y),
            (6, "miner") => () => new WitherSoldier(WitherSoldier.Rank.Miner, x, y),
            (6, "wisp") => () => new WitherSoldier(WitherSoldier.Rank.Wisp, x, y),
            (6, "colossus") => () => new WitherSoldier(WitherSoldier.Rank.Colossus, x, y, deployY: deployY ?? 94),
            (6, "lord") => () => new WitherSoldier(WitherSoldier.Rank.Lord, x, y, x < EnemyEntity.AreaWidth / 2 ? -1 : 1),
            _ => throw new FormatException($"Unsupported stage {stage} enemy: {kind}"),
        };
        EnemyEntity Create()
        {
            EnemyEntity entity = factory();
            entity.Move = move;
            if (stage == 4 || hasShootDelay)
                entity.ShootTimer = shootDelay;
            if (stage != 4 && Has(parameters, "direction"))
            {
                entity.SinDirection = wraithDirection;
                entity.Vx = Math.Abs(entity.Vx) * wraithDirection;
            }
            if (entity is GraveCasterEnemy caster && deployY is { } target)
            {
                caster.DeployY = target;
                if (caster.Phase != DropPhase.None)
                    caster.DropTargetY = target;
            }
            return entity;
        }
        return [Create];
    }

    private static FairyVolleyEnemy Volley(int stage, double x, double y, int index, int stagger, int lead)
    {
        if (stage == 4)
            return StageCatalog4.Volley(x, y, index, stagger, lead);
        var enemy = new FairyVolleyEnemy(x, y, volleyIndex: index, volleyStagger: stagger, leadIn: lead)
        {
            SpriteSetName = stage == 2 ? "stage2/fairy" : "stage3/undead",
            SpriteHeight = stage == 2 ? 34 : 36,
            Defense = stage == 2 ? 1.5 : 2,
        };
        double hp = stage == 2 ? enemy.Hp : Math.Max(1, Math.Round(enemy.Hp * 2 / 3));
        enemy.Hp = enemy.MaxHp = Math.Max(1, Math.Round(hp * .5));
        return enemy;
    }

    private static bool Has(JsonElement entry, string key) =>
        entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(key, out _);

    private static double Number(JsonElement entry, string key, double fallback = 0)
    {
        if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty(key, out JsonElement raw))
            return fallback;
        double number;
        bool valid = raw.ValueKind == JsonValueKind.Number
            ? raw.TryGetDouble(out number)
            : double.TryParse(raw.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
        return valid && double.IsFinite(number) ? number : fallback;
    }
}
