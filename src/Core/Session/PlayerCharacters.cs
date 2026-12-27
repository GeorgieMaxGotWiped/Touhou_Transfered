using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Config;

namespace TouhouTransfered.Core.Session;

/// <summary>
/// 一位可选自机的登记项，逐字段对齐源版 src/engine/settings.py：
///   PLAYER_CHARACTER_KEYS / LABELS / TITLES / INTROS / COLORS / FILES /
///   PLAYER_CHARACTER_SPEED_NORMAL / SPEED_FOCUSED / START_LIVES / START_BOMBS
///
/// 选人界面、战斗入口、HUD 都只读这一张表 —— 以后加角色只在这里登记一行，
/// 与源版「加角色只需在 settings 里登记」的口径一致。
/// </summary>
public sealed class PlayerCharacterInfo
{
    public string Key = "mage";

    /// <summary>列表里显示的名字（PLAYER_CHARACTER_LABELS）。</summary>
    public string Label = "魔法使 Mage";

    /// <summary>选中行里展开的称号（PLAYER_CHARACTER_TITLES）。</summary>
    public string Title = "Mage · 魔法使";

    /// <summary>选中行里展开的介绍，一行一句（PLAYER_CHARACTER_INTROS，字号 16）。</summary>
    public string[] Intro = Array.Empty<string>();

    /// <summary>代表色（PLAYER_CHARACTER_COLORS）。</summary>
    public byte ColorR;
    public byte ColorG;
    public byte ColorB;

    // --- 素材（PLAYER_CHARACTER_FILES）---
    /// <summary>角色目录名（磁盘大小写为准）。</summary>
    public string Dir = "Mage";
    /// <summary>立绘文件名（选人界面 / 对话用）。</summary>
    public string Portrait = "self1.png";
    /// <summary>最新版套装的立绘文件名，未登记时沿用默认立绘。</summary>
    public string? LatestPortrait;
    /// <summary>站立图。</summary>
    public string Idle = "stg1.png";
    /// <summary>移动图。</summary>
    public string Move = "stg2.png";
    /// <summary>机体专属自机弹贴图；null = 用默认自机弹（PLAYER_BULLET_SPRITE_DEFAULT）。</summary>
    public string? Bullet;
    /// <summary>自机弹贴图先转正的角度（度，逆时针为正）。</summary>
    public double BulletAngle;

    // --- 数值（settings.py 的 player_speed_* / player_start_*）---
    public double SpeedNormal = PlayerSpeedNormalDefault;
    public double SpeedFocused = PlayerSpeedFocusedDefault;
    /// <summary>附加残机（叠加在 PLAYER_START_LIVES = 3 上）。</summary>
    public int ExtraLives;
    /// <summary>开局 / 每次 Miss 后的符卡数。</summary>
    public int StartBombs = PlayerStartBombsDefault;

    // --- 源版常量 ---
    public const double PlayerSpeedNormalDefault = 6.0;
    public const double PlayerSpeedFocusedDefault = 2.2;
    public const int PlayerStartLivesDefault = 3;
    public const int PlayerStartBombsDefault = 3;

    /// <summary>默认自机弹贴图（PLAYER_BULLET_SPRITE_DEFAULT，相对 assets 的路径）。</summary>
    public const string DefaultBulletSprite = "sprites/bullets/Frozen_Scythe_Projectile.png";

    public string PortraitPath => $"sprites/self/{Dir}/{Portrait}";

    public string GetPortraitPath(string artSet) => artSet == GameConfig.LatestArtSet && LatestPortrait != null
        ? $"sprites/self/5th-pose-preview/{LatestPortrait}"
        : PortraitPath;

    public string IdlePath => $"sprites/self/{Dir}/{Idle}";
    public string MovePath => $"sprites/self/{Dir}/{Move}";

    /// <summary>机体默认自机弹贴图（未登记 bullet 时用默认自机弹）。</summary>
    public string BulletPath => Bullet == null
        ? DefaultBulletSprite
        : (Bullet.Contains('/') ? Bullet : $"sprites/bullets/{Bullet}");

    /// <summary>开局残机 = 3 + 机体附加。</summary>
    public int StartLives => PlayerStartLivesDefault + ExtraLives;

    /// <summary>名片 / 徽记里用的一个字母：显示名里第一个西文字符（源版 _initial）。</summary>
    public string Initial()
    {
        foreach (char c in Label)
        {
            if (c < 128 && char.IsLetter(c))
                return char.ToUpperInvariant(c).ToString();
        }

        return Label.Length > 0 ? Label[..1] : "?";
    }
}

/// <summary>自机登记表（源版 PLAYER_CHARACTER_* 系列）。</summary>
public static class PlayerCharacters
{
    /// <summary>登记顺序 = 选人界面的排列顺序（PLAYER_CHARACTER_KEYS）。</summary>
    public static readonly string[] Keys = { "mage", "archer", "tank", "frozen_blaze" };

    public const string DefaultKey = "mage";

    private static readonly Dictionary<string, PlayerCharacterInfo> Table = Build();

    public static IReadOnlyList<string> Selectable => Keys;

    public static PlayerCharacterInfo Get(string? key) =>
        Table.TryGetValue(Normalize(key), out PlayerCharacterInfo? info) ? info : Table[DefaultKey];

    /// <summary>源版 normalize_player_character：未知键回落到默认自机。</summary>
    public static string Normalize(string? key)
    {
        string k = (key ?? DefaultKey).Trim().ToLowerInvariant();
        return Table.ContainsKey(k) ? k : DefaultKey;
    }

    private static Dictionary<string, PlayerCharacterInfo> Build()
    {
        var table = new Dictionary<string, PlayerCharacterInfo>();

        void Add(PlayerCharacterInfo info) => table[info.Key] = info;

        Add(new PlayerCharacterInfo
        {
            Key = "mage",
            Label = "魔法使 Mage",
            Title = "Mage · 魔法使",
            Intro = new[]
            {
                "以寒霜镰刀与魔导之力贯穿弹幕的魔法使。",
                "指尖凝霜成刃，Hyperion 一出鞘，",
                "整条地下城走廊都会安静下来。",
            },
            ColorR = 80, ColorG = 200, ColorB = 255,
            Dir = "Mage", Portrait = "self1.png", Idle = "stg1.png", Move = "stg2.png",
            LatestPortrait = "Mage-v4.png",
            StartBombs = 4,
        });

        Add(new PlayerCharacterInfo
        {
            Key = "archer",
            Label = "弓手 Archer",
            Title = "Archer · 弓手",
            Intro = new[]
            {
                "眼里只有一条弹道的弓手。",
                "拉满弓弦的那一瞬，敌机的位置、",
                "弹幕的缝隙、风的走向，全在计算之内。",
            },
            ColorR = 192, ColorG = 96, ColorB = 255,
            Dir = "Archer", Portrait = "Archer.png", Idle = "stg1.png", Move = "stg2.png",
            LatestPortrait = "Archer-v3.png",
            Bullet = "Iron_Arrow.png", BulletAngle = 45,
            SpeedNormal = 8.0, SpeedFocused = 2.0,
        });

        Add(new PlayerCharacterInfo
        {
            Key = "tank",
            Label = "重装 Tank",
            Title = "Tank · 重装",
            Intro = new[]
            {
                "把像素方块当铠甲披在身上的重装。",
                "慢，但不会被推走：",
                "她站在哪里，哪里就是安全线。",
            },
            ColorR = 208, ColorG = 208, ColorB = 216,
            Dir = "Tank", Portrait = "Tank.png", Idle = "stg1.png", Move = "stg2.png",
            LatestPortrait = "Tank-v3.png",
            Bullet = "Axe.png", BulletAngle = 42,
            SpeedNormal = 4.5, SpeedFocused = 1.8,
            ExtraLives = 1,
        });

        Add(new PlayerCharacterInfo
        {
            Key = "frozen_blaze",
            Label = "冰焰 Frozen Blaze",
            Title = "Frozen Blaze · 冰焰",
            Intro = new[]
            {
                "把地下城走廊冻成一条冰面的自机。",
                "冰箭离弦即结霜，弹幕再密，",
                "也挡不住其中那条笔直的白线。",
            },
            ColorR = 144, ColorG = 184, ColorB = 255,
            Dir = "FB", Portrait = "FB.png", Idle = "stg1.png", Move = "stg2.png",
            LatestPortrait = "FB-v3.png",
            Bullet = "Icy_Arrow.png", BulletAngle = 45,
        });

        return table;
    }
}
