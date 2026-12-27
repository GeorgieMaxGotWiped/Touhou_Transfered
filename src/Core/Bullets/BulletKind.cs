namespace TouhouTransfered.Core.Bullets;

/// <summary>
/// 子弹视觉/判定类型，对齐源版 bullet.Bullet 的 TYPE_* 常量。
///
/// 判定相关：只有 Beam / Laser 走线段判定，其余是圆形判定；
/// 视觉相关：决定用哪张图集槽位、贴图尺寸与旋转方式（见 BulletAtlasLayout）。
/// </summary>
public enum BulletKind
{
    Circle,
    Rice,
    Arrow,
    Big,
    BigOrb,
    Knife,
    Beam,
    Laser,
    Scale,
    Dot,
}

/// <summary>子弹颜色（源版是 (r, g, b) 三元组）。</summary>
public readonly struct BulletColor
{
    public readonly byte R;
    public readonly byte G;
    public readonly byte B;

    public BulletColor(byte r, byte g, byte b)
    {
        R = r;
        G = g;
        B = b;
    }

    /// <summary>源版 cfg.COLOR_RED（敌弹默认色）。(255,48,48) —— 之前写成 (255,32,48) 是手误。</summary>
    public static readonly BulletColor Red = new(255, 48, 48);

    /// <summary>源版 cfg.COLOR_WHITE。</summary>
    public static readonly BulletColor White = new(255, 255, 255);

    /// <summary>源版 cfg.COLOR_BLUE（自机弹默认色）。</summary>
    public static readonly BulletColor Blue = new(96, 168, 255);

    /// <summary>源版 cfg.COLOR_PURPLE（Boss 弹默认色）。</summary>
    public static readonly BulletColor Purple = new(192, 64, 255);
}
