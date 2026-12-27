using System.Collections.Generic;

namespace TouhouTransfered.Core.Assets;

/// <summary>
/// 敌弹图集槽位表，逐行对齐源项目 src/entities/bullet_atlas.py 的 _build_slot_rects()。
///
/// etama.png（256×256）
///   上部 y=0~111：7 行 × 16 列 16×16 小弹，槽位 g{行}_{列}
///        第1行 激光 / 第2行 麟弹 / 第3行 环玉 / 第4行 小玉 /
///        第5行 米弹 / 第6行 苦无弹 / 第7行 针弹
///   中部 y=112~239：4 组 32×32 大弹，每组 8 个，槽位 big0~big31
///   左下角 y=240~255：2 行 × 8 列 8×8 小圆点，槽位 dot0~dot15
/// bullet2.png：第一行 8 个 32×32 星星 star0~star7；最底 4 个 64×64 玉弹 big_orb0~big_orb3
/// laser1.png：16 行 256×16 横向激光 laser0~laser15
/// </summary>
public static class BulletAtlasLayout
{
    public const string AtlasEtama = "etama";
    public const string AtlasBullet2 = "bullet2";
    public const string AtlasLaser1 = "laser1";

    public readonly record struct Slot(string Atlas, int X, int Y, int Width, int Height);

    public static readonly Dictionary<string, Slot> Slots = Build();

    /// <summary>槽位所在图集（源版 SLOT_ATLAS）。</summary>
    public static string AtlasOf(string slot) => Slots.TryGetValue(slot, out Slot s) ? s.Atlas : AtlasEtama;

    private static Dictionary<string, Slot> Build()
    {
        var rects = new Dictionary<string, Slot>(192);

        for (int row = 0; row < 7; row++)
        for (int col = 0; col < 16; col++)
            rects[$"g{row:00}_{col:00}"] = new Slot(AtlasEtama, col * 16, row * 16, 16, 16);

        for (int band = 0; band < 4; band++)
        for (int col = 0; col < 8; col++)
            rects[$"big{band * 8 + col}"] = new Slot(AtlasEtama, col * 32, 112 + band * 32, 32, 32);

        for (int i = 0; i < 16; i++)
            rects[$"dot{i}"] = new Slot(AtlasEtama, i % 8 * 8, 240 + i / 8 * 8, 8, 8);

        for (int col = 0; col < 8; col++)
            rects[$"star{col}"] = new Slot(AtlasBullet2, col * 32, 0, 32, 32);

        for (int col = 0; col < 4; col++)
            rects[$"big_orb{col}"] = new Slot(AtlasBullet2, col * 64, 192, 64, 64);

        for (int row = 0; row < 16; row++)
            rects[$"laser{row}"] = new Slot(AtlasLaser1, 0, row * 16, 256, 16);

        // 旧槽位别名（源版保留，避免破坏既有弹种配置）
        var aliases = new (string Alias, string Target)[]
        {
            ("s0", "g00_00"), ("s1", "g00_01"), ("s2", "g01_00"), ("s3", "g01_01"),
            ("s4", "g00_02"), ("s5", "g00_03"), ("s6", "g01_02"), ("s7", "g01_03"),
            ("s8", "g00_04"), ("s9", "g00_05"), ("s10", "g01_04"), ("s11", "g01_05"),
            ("s12", "g00_06"), ("s13", "g00_07"), ("s14", "g01_06"), ("s15", "g01_07"),
            ("s16", "g01_08"), ("s17", "g01_09"),
            ("c0", "g03_00"), ("c1", "g03_01"), ("c2", "g03_02"), ("c3", "g03_03"),
            ("c4", "g03_04"), ("c5", "g03_05"), ("c6", "g03_06"), ("c7", "g03_07"),
            ("c8", "g03_08"), ("c9", "g03_09"), ("c10", "g03_10"), ("c11", "g03_11"),
            ("c12", "g03_12"),
        };

        foreach ((string alias, string target) in aliases)
        {
            if (rects.TryGetValue(target, out Slot slot))
                rects[alias] = slot;
        }

        return rects;
    }
}
