using System;
using System.Collections.Generic;
using Godot;

namespace TouhouTransfered.Game.Rendering;

public enum VoxelKind : byte
{
    Air = 0,
    CoarseDirt,
    BlackTerracotta,
    BrownTerracotta,
    CeilingRock,
    OakSlab,
    BrownCarpet,
    Cobblestone,
    CobbleWall,
    CobbleStairN,
    CobbleStairS,
    CobbleStairE,
    CobbleStairW,
    MushroomCap,
    MushroomStem,
    EndStone,
    CoalOre,
    EndStoneBrick,
    EndBrickStairN,
    EndBrickStairS,
    EndBrickStairE,
    EndBrickStairW,
    ChiseledQuartz,
    CrossCobweb,
    Torch,
    Pedestal,
    Anvil,
    // Stage 2: The End & Dragon's Nest
    Obsidian,
    PurpleTerracotta,
    PurpleWool,
    PurpleGlass,
    MagentaGlass,
    StoneBrick,
    StoneBrickSlab,
    StoneBrickStairN,
    StoneBrickStairS,
    StoneBrickStairE,
    StoneBrickStairW,
    SmoothStone,
    EndPortalFrame,
    BrazierFire,
    // Stage 3: The Catacombs Floor 1 & Bonzo's Boss Room
    MossyStoneBrick,
    ChiseledStoneBrick,
    Sand,
    RedWool,
    WhiteWool,
    BlackWool,
    DarkOakPlank,
    NetherBrick,
    RedTerracotta,
    RedCarpet,
    SmoothStoneSlab,
    NetherBrickStairN,
    NetherBrickStairS,
    NetherBrickStairE,
    NetherBrickStairW,
    DarkOakPost,
    CryptSkull,
    IronBarsX,
    IronBarsZ,
    VineCross,
    // Stage 3 Catacombs overhaul
    MossyLeaves,
    DarkPrismarine,
    GreenWool,
    // Stage 4: Deep Catacombs / Scarf's Crypts & Sadan's Floor VI Terracotta Hall
    CyanWool,
    TerracottaClay,
    GoldBlock,
    Bookshelf,
    CyanCarpet,
    TerracottaHead,
    // Stage 4 real in-game F2 Scarf & F6 Sadan blocks
    AcaciaLog,
    GrayWall,
    Glowstone,
    SeaLantern,
    BlueWool,
    SprucePlank,
    BlueCarpet,
    RedRose,
    // Stage 6: F7 Wither Factory & M7 Phase 5 The Wither King's Lair
    Lava,
    OrangeWool,
    BedrockDark,
    PaleStone,
}

public readonly record struct VoxelPointLight(Vector3 Position, Color Color, float Radius, float Intensity);

/// <summary>
/// 真正的 1×1×1 离散 Minecraft 体素网格与网格化器：
///   • 隐藏面剔除（支持 PeriodicZ 循环走廊无缝跨界剔除与 AO 采样）
///   • Minecraft 原版 4 角平滑顶点环境光遮蔽（AO）+ 对角线翻转消除插值折痕
///   • 冷暖双色高度环境光 + 多点暖色火把/祭坛点光源平滑烘焙
///   • 非整格体素：半砖、地毯、L 形真楼梯、圆石墙柱、火把、交叉 X 形蛛网方块、召唤台座与三段铁砧
/// </summary>
public sealed class VoxelGrid
{
    private static readonly float[] AoCurve = [0.40f, 0.64f, 0.83f, 1.00f];
    private static Shader? _transitionMistShader;

    /// <summary>
    /// 东方原作风格过渡云雾幕布（canvas_item FBM 双层流云着色器），
    /// 挂在 3D 背景节点内的 _transitionVeil 上，始终位于玩家/弹幕/立绘/HUD 之下。
    /// </summary>
    public static ShaderMaterial CreateTransitionMistMaterial(Color accentColor)
    {
        if (_transitionMistShader == null)
        {
            _transitionMistShader = new Shader
            {
                Code = """
shader_type canvas_item;

uniform vec3 fog_low = vec3(0.08, 0.05, 0.10);
uniform vec3 fog_high = vec3(0.14, 0.08, 0.20);
uniform vec3 accent_color = vec3(0.32, 0.20, 0.42);
uniform float veil = 0.0;
uniform float time_sec = 0.0;

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

float noise2(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p) {
    float v = 0.0;
    float amp = 0.5;
    mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
    for (int i = 0; i < 4; i++) {
        v += amp * noise2(p);
        p = rot * p * 2.03 + vec2(13.7, 7.1);
        amp *= 0.5;
    }
    return v;
}

void fragment() {
    vec2 uv = UV;
    float n1 = fbm(vec2(uv.x * 3.0 + time_sec * 0.14, uv.y * 2.4 - time_sec * 0.52));
    float n2 = fbm(vec2(uv.x * 5.6 - time_sec * 0.20, uv.y * 4.2 - time_sec * 0.80));
    float cloud = clamp(n1 * 0.62 + n2 * 0.38, 0.0, 1.0);

    vec3 base_col = mix(fog_high, fog_low, clamp(uv.y, 0.0, 1.0));
    float radial = 1.0 - smoothstep(0.05, 0.85, length((uv - vec2(0.5, 0.42)) * vec2(1.05, 0.9)));
    float wisp = smoothstep(0.28, 0.82, cloud);
    vec3 col = mix(base_col, accent_color, clamp(wisp * 0.64 + radial * 0.24 * veil, 0.0, 0.88));

    float edge_weight = 0.86 + 0.20 * cloud + 0.10 * (1.0 - radial);
    float cover = mix(veil * edge_weight, 0.95 + 0.03 * cloud, pow(clamp(veil, 0.0, 1.0), 3.0));
    float alpha = smoothstep(0.0, 0.14, veil) * clamp(cover, 0.0, 0.98);
    COLOR = vec4(col, alpha);
}
""",
            };
        }

        ShaderMaterial mat = new() { Shader = _transitionMistShader };
        mat.SetShaderParameter("accent_color", new Vector3(accentColor.R, accentColor.G, accentColor.B));
        return mat;
    }

    public int Width { get; }
    public int Height { get; }
    public int Depth { get; }
    public bool PeriodicZ { get; }
    public List<VoxelPointLight> Lights { get; } = new();
    public Color AmbientWarm { get; set; } = new(1.00f, 0.94f, 0.88f);
    public Color AmbientCool { get; set; } = new(0.68f, 0.68f, 0.84f);

    private readonly VoxelKind[] _cells;

    public VoxelGrid(int width, int height, int depth, bool periodicZ = false)
    {
        Width = width;
        Height = height;
        Depth = depth;
        PeriodicZ = periodicZ;
        _cells = new VoxelKind[width * height * depth];
    }

    public VoxelKind Get(int x, int y, int z)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            return VoxelKind.Air;
        if (PeriodicZ)
        {
            z %= Depth;
            if (z < 0) z += Depth;
        }
        else if (z < 0 || z >= Depth)
        {
            return VoxelKind.Air;
        }
        return _cells[(y * Depth + z) * Width + x];
    }

    public void Set(int x, int y, int z, VoxelKind kind)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            return;
        if (PeriodicZ)
        {
            z %= Depth;
            if (z < 0) z += Depth;
        }
        else if (z < 0 || z >= Depth)
        {
            return;
        }
        _cells[(y * Depth + z) * Width + x] = kind;
    }

    public static bool IsOpaque(VoxelKind kind) => kind switch
    {
        VoxelKind.CoarseDirt or
        VoxelKind.BlackTerracotta or
        VoxelKind.BrownTerracotta or
        VoxelKind.CeilingRock or
        VoxelKind.Cobblestone or
        VoxelKind.MushroomCap or
        VoxelKind.MushroomStem or
        VoxelKind.EndStone or
        VoxelKind.CoalOre or
        VoxelKind.EndStoneBrick or
        VoxelKind.ChiseledQuartz or
        VoxelKind.Obsidian or
        VoxelKind.PurpleTerracotta or
        VoxelKind.PurpleWool or
        VoxelKind.PurpleGlass or
        VoxelKind.MagentaGlass or
        VoxelKind.StoneBrick or
        VoxelKind.SmoothStone or
        VoxelKind.MossyStoneBrick or
        VoxelKind.ChiseledStoneBrick or
        VoxelKind.Sand or
        VoxelKind.RedWool or
        VoxelKind.WhiteWool or
        VoxelKind.BlackWool or
        VoxelKind.DarkOakPlank or
        VoxelKind.NetherBrick or
        VoxelKind.RedTerracotta or
        VoxelKind.MossyLeaves or
        VoxelKind.DarkPrismarine or
        VoxelKind.GreenWool or
        VoxelKind.CyanWool or
        VoxelKind.TerracottaClay or
        VoxelKind.GoldBlock or
        VoxelKind.Bookshelf or
        VoxelKind.AcaciaLog or
        VoxelKind.GrayWall or
        VoxelKind.Glowstone or
        VoxelKind.SeaLantern or
        VoxelKind.BlueWool or
        VoxelKind.SprucePlank or
        VoxelKind.Lava or
        VoxelKind.OrangeWool or
        VoxelKind.BedrockDark or
        VoxelKind.PaleStone => true,
        _ => false,
    };

    public static bool IsSolidForAo(VoxelKind kind) => IsOpaque(kind) || kind switch
    {
        VoxelKind.OakSlab or
        VoxelKind.CobbleStairN or VoxelKind.CobbleStairS or VoxelKind.CobbleStairE or VoxelKind.CobbleStairW or
        VoxelKind.EndBrickStairN or VoxelKind.EndBrickStairS or VoxelKind.EndBrickStairE or VoxelKind.EndBrickStairW or
        VoxelKind.StoneBrickSlab or
        VoxelKind.StoneBrickStairN or VoxelKind.StoneBrickStairS or VoxelKind.StoneBrickStairE or VoxelKind.StoneBrickStairW or
        VoxelKind.EndPortalFrame or
        VoxelKind.SmoothStoneSlab or
        VoxelKind.NetherBrickStairN or VoxelKind.NetherBrickStairS or VoxelKind.NetherBrickStairE or VoxelKind.NetherBrickStairW => true,
        _ => false,
    };

    public bool IsOpaqueAt(int x, int y, int z) => IsOpaque(Get(x, y, z));
    public bool IsSolidAoAt(int x, int y, int z) => IsSolidForAo(Get(x, y, z));

    public static float UvPerBlock(VoxelKind kind) => kind switch
    {
        VoxelKind.CoarseDirt => 0.25f,
        VoxelKind.OakSlab => 0.50f,
        VoxelKind.CeilingRock => 0.50f,
        VoxelKind.EndStoneBrick or
        VoxelKind.EndBrickStairN or VoxelKind.EndBrickStairS or VoxelKind.EndBrickStairE or VoxelKind.EndBrickStairW => 0.50f,
        _ => 1.00f,
    };

    private static bool UseUnitUv(VoxelKind kind) => kind switch
    {
        VoxelKind.ChiseledQuartz or
        VoxelKind.CrossCobweb or
        VoxelKind.MushroomCap or
        VoxelKind.MushroomStem or
        VoxelKind.Cobblestone or
        VoxelKind.CobbleWall or
        VoxelKind.Pedestal or
        VoxelKind.Torch or
        VoxelKind.Obsidian or
        VoxelKind.PurpleTerracotta or
        VoxelKind.PurpleWool or
        VoxelKind.PurpleGlass or
        VoxelKind.MagentaGlass or
        VoxelKind.SmoothStone or
        VoxelKind.EndPortalFrame or
        VoxelKind.BrazierFire or
        VoxelKind.MossyStoneBrick or
        VoxelKind.ChiseledStoneBrick or
        VoxelKind.Sand or
        VoxelKind.RedWool or
        VoxelKind.WhiteWool or
        VoxelKind.BlackWool or
        VoxelKind.DarkOakPlank or
        VoxelKind.NetherBrick or
        VoxelKind.RedTerracotta or
        VoxelKind.RedCarpet or
        VoxelKind.SmoothStoneSlab or
        VoxelKind.DarkOakPost or
        VoxelKind.CryptSkull or
        VoxelKind.IronBarsX or
        VoxelKind.IronBarsZ or
        VoxelKind.VineCross or
        VoxelKind.MossyLeaves or
        VoxelKind.DarkPrismarine or
        VoxelKind.GreenWool or
        VoxelKind.CyanWool or
        VoxelKind.TerracottaClay or
        VoxelKind.GoldBlock or
        VoxelKind.Bookshelf or
        VoxelKind.CyanCarpet or
        VoxelKind.TerracottaHead or
        VoxelKind.AcaciaLog or
        VoxelKind.GrayWall or
        VoxelKind.Glowstone or
        VoxelKind.SeaLantern or
        VoxelKind.BlueWool or
        VoxelKind.SprucePlank or
        VoxelKind.BlueCarpet or
        VoxelKind.RedRose or
        VoxelKind.Lava or
        VoxelKind.OrangeWool or
        VoxelKind.BedrockDark or
        VoxelKind.PaleStone => true,
        _ => false,
    };

    /// <summary>将 [zStart, zEnd) 切片网格化并挂到 parent（局部坐标减去 originOffset，并保持 zStart 归零）。</summary>
    public void BuildSlice(
        int zStart, int zEnd, Node3D parent, Vector3 originOffset,
        IReadOnlyDictionary<VoxelKind, Material> materials,
        bool castShadow = false)
    {
        var batches = new Dictionary<Material, SurfaceBatch>();

        SurfaceBatch GetBatch(VoxelKind kind)
        {
            Material mat = materials[kind];
            if (!batches.TryGetValue(mat, out SurfaceBatch? b))
            {
                b = new SurfaceBatch(mat, isTransparent: kind is VoxelKind.CrossCobweb or VoxelKind.BrazierFire
                    or VoxelKind.IronBarsX or VoxelKind.IronBarsZ or VoxelKind.VineCross or VoxelKind.RedRose);
                batches[mat] = b;
            }
            return b;
        }

        for (int z = zStart; z < zEnd; z++)
        {
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    VoxelKind kind = Get(x, y, z);
                    if (kind == VoxelKind.Air)
                        continue;

                    Vector3 localPos = new Vector3(x, y, z - zStart) - originOffset;
                    Vector3 worldLightPos = new(x, y, z);
                    SurfaceBatch batch = GetBatch(kind);

                    switch (kind)
                    {
                        case VoxelKind.OakSlab:
                        case VoxelKind.StoneBrickSlab:
                        case VoxelKind.SmoothStoneSlab:
                            EmitSubBox(batch, x, y, z, localPos, worldLightPos,
                                       new Vector3(0, 0, 0), new Vector3(1, 0.5f, 1), kind, UvPerBlock(kind),
                                       kind == VoxelKind.SmoothStoneSlab);
                            break;
                        case VoxelKind.EndPortalFrame:
                            EmitEndPortalFrame(batch, x, y, z, localPos, worldLightPos);
                            break;
                        case VoxelKind.BrazierFire:
                            EmitBrazierFire(batch, localPos);
                            break;
                        case VoxelKind.BrownCarpet:
                        case VoxelKind.RedCarpet:
                        case VoxelKind.CyanCarpet:
                        case VoxelKind.BlueCarpet:
                            EmitSubBox(batch, x, y, z, localPos, worldLightPos,
                                       new Vector3(0, 0, 0), new Vector3(1, 0.08f, 1), kind, 1.0f, true);
                            break;
                        case VoxelKind.RedRose:
                            EmitCrossRose(batch, localPos);
                            break;
                        case VoxelKind.TerracottaHead:
                            EmitSubBox(batch, x, y, z, localPos, worldLightPos,
                                       new Vector3(0.18f, 0, 0.18f), new Vector3(0.82f, 0.72f, 0.82f), kind, 1.0f, true);
                            break;
                        case VoxelKind.DarkOakPost:
                            EmitSubBox(batch, x, y, z, localPos, worldLightPos,
                                       new Vector3(0.30f, 0, 0.30f), new Vector3(0.70f, 1.0f, 0.70f), kind, 1.0f, true);
                            break;
                        case VoxelKind.CryptSkull:
                            EmitSubBox(batch, x, y, z, localPos, worldLightPos,
                                       new Vector3(0.25f, 0, 0.25f), new Vector3(0.75f, 0.50f, 0.75f), kind, 1.0f, true);
                            break;
                        case VoxelKind.IronBarsX:
                            EmitCutoutPlane(batch, localPos, worldLightPos, alongZ: false);
                            break;
                        case VoxelKind.IronBarsZ:
                            EmitCutoutPlane(batch, localPos, worldLightPos, alongZ: true);
                            break;
                        case VoxelKind.VineCross:
                            EmitCrossVine(batch, localPos, worldLightPos);
                            break;
                        case VoxelKind.CobbleWall:
                            EmitSubBox(batch, x, y, z, localPos, worldLightPos,
                                       new Vector3(0.25f, 0, 0.25f), new Vector3(0.75f, 1.0f, 0.75f), kind, 1.0f, true);
                            break;
                        case VoxelKind.Torch:
                            EmitTorch(batch, localPos, worldLightPos);
                            break;
                        case VoxelKind.CrossCobweb:
                            EmitCrossCobweb(batch, localPos, worldLightPos);
                            break;
                        case VoxelKind.Pedestal:
                            EmitSubBox(batch, x, y, z, localPos, worldLightPos,
                                       new Vector3(0.24f, 0, 0.24f), new Vector3(0.76f, 0.28f, 0.76f), kind, 1.0f, true);
                            break;
                        case VoxelKind.Anvil:
                            EmitAnvil(batch, localPos, worldLightPos);
                            break;
                        case VoxelKind.CobbleStairN:
                        case VoxelKind.EndBrickStairN:
                        case VoxelKind.StoneBrickStairN:
                        case VoxelKind.NetherBrickStairN:
                            EmitStair(batch, x, y, z, localPos, worldLightPos, kind, dirX: 0, dirZ: -1);
                            break;
                        case VoxelKind.CobbleStairS:
                        case VoxelKind.EndBrickStairS:
                        case VoxelKind.StoneBrickStairS:
                        case VoxelKind.NetherBrickStairS:
                            EmitStair(batch, x, y, z, localPos, worldLightPos, kind, dirX: 0, dirZ: 1);
                            break;
                        case VoxelKind.CobbleStairE:
                        case VoxelKind.EndBrickStairE:
                        case VoxelKind.StoneBrickStairE:
                        case VoxelKind.NetherBrickStairE:
                            EmitStair(batch, x, y, z, localPos, worldLightPos, kind, dirX: 1, dirZ: 0);
                            break;
                        case VoxelKind.CobbleStairW:
                        case VoxelKind.EndBrickStairW:
                        case VoxelKind.StoneBrickStairW:
                        case VoxelKind.NetherBrickStairW:
                            EmitStair(batch, x, y, z, localPos, worldLightPos, kind, dirX: -1, dirZ: 0);
                            break;
                        default:
                            EmitFullBlock(batch, x, y, z, localPos, worldLightPos, kind);
                            break;
                    }
                }
            }
        }

        int idx = 0;
        foreach (SurfaceBatch batch in batches.Values)
        {
            if (!batch.HasVerts)
                continue;
            ArrayMesh mesh = batch.Commit();
            parent.AddChild(new MeshInstance3D
            {
                Name = $"VoxelBatch_{idx++}",
                Mesh = mesh,
                MaterialOverride = batch.Material,
                CastShadow = castShadow && !batch.IsTransparent
                    ? GeometryInstance3D.ShadowCastingSetting.On
                    : GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }

    private void EmitFullBlock(
        SurfaceBatch batch, int x, int y, int z, Vector3 localBase, Vector3 worldBase, VoxelKind kind)
    {
        float uvScale = UvPerBlock(kind);
        bool unitUv = UseUnitUv(kind);

        // +Y Top
        if (!IsOpaqueAt(x, y + 1, z))
            EmitBlockFace(batch, x, y, z, localBase, worldBase, Vector3I.Up,
                new Vector3(0, 1, 0), new Vector3(1, 1, 0), new Vector3(1, 1, 1), new Vector3(0, 1, 1),
                1.00f, uvScale, unitUv, kind);
        // -Y Bottom
        if (y > 0 && !IsOpaqueAt(x, y - 1, z))
            EmitBlockFace(batch, x, y, z, localBase, worldBase, Vector3I.Down,
                new Vector3(0, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, 0), new Vector3(0, 0, 0),
                0.50f, uvScale, unitUv, kind);
        // +Z Front
        if (!IsOpaqueAt(x, y, z + 1))
            EmitBlockFace(batch, x, y, z, localBase, worldBase, new Vector3I(0, 0, 1),
                new Vector3(0, 1, 1), new Vector3(1, 1, 1), new Vector3(1, 0, 1), new Vector3(0, 0, 1),
                0.82f, uvScale, unitUv, kind);
        // -Z Back
        if (!IsOpaqueAt(x, y, z - 1))
            EmitBlockFace(batch, x, y, z, localBase, worldBase, new Vector3I(0, 0, -1),
                new Vector3(1, 1, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 0), new Vector3(1, 0, 0),
                0.82f, uvScale, unitUv, kind);
        // +X Right
        if (!IsOpaqueAt(x + 1, y, z))
            EmitBlockFace(batch, x, y, z, localBase, worldBase, Vector3I.Right,
                new Vector3(1, 1, 1), new Vector3(1, 1, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 1),
                0.70f, uvScale, unitUv, kind);
        // -X Left
        if (!IsOpaqueAt(x - 1, y, z))
            EmitBlockFace(batch, x, y, z, localBase, worldBase, Vector3I.Left,
                new Vector3(0, 1, 0), new Vector3(0, 1, 1), new Vector3(0, 0, 1), new Vector3(0, 0, 0),
                0.70f, uvScale, unitUv, kind);
    }

    private void EmitBlockFace(
        SurfaceBatch batch, int bx, int by, int bz, Vector3 localBase, Vector3 worldBase,
        Vector3I normal, Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3,
        float dirShade, float uvScale, bool unitUv, VoxelKind kind)
    {
        float ao0 = VertexAo(bx, by, bz, normal, c0);
        float ao1 = VertexAo(bx, by, bz, normal, c1);
        float ao2 = VertexAo(bx, by, bz, normal, c2);
        float ao3 = VertexAo(bx, by, bz, normal, c3);

        Color l0 = BoostEmission(SampleLighting(worldBase + c0, normal, dirShade, ao0), kind);
        Color l1 = BoostEmission(SampleLighting(worldBase + c1, normal, dirShade, ao1), kind);
        Color l2 = BoostEmission(SampleLighting(worldBase + c2, normal, dirShade, ao2), kind);
        Color l3 = BoostEmission(SampleLighting(worldBase + c3, normal, dirShade, ao3), kind);

        Vector2 uv0, uv1, uv2, uv3;
        if (unitUv)
        {
            uv0 = new Vector2(0, 0);
            uv1 = new Vector2(1, 0);
            uv2 = new Vector2(1, 1);
            uv3 = new Vector2(0, 1);
        }
        else
        {
            uv0 = WorldFaceUv(worldBase + c0, normal, uvScale);
            uv1 = WorldFaceUv(worldBase + c1, normal, uvScale);
            uv2 = WorldFaceUv(worldBase + c2, normal, uvScale);
            uv3 = WorldFaceUv(worldBase + c3, normal, uvScale);
        }

        Vector3 n = new(normal.X, normal.Y, normal.Z);
        batch.AddAoQuad(
            localBase + c0, localBase + c1, localBase + c2, localBase + c3,
            n, uv0, uv1, uv2, uv3, l0, l1, l2, l3, ao0, ao1, ao2, ao3);
    }

    private float VertexAo(int bx, int by, int bz, Vector3I normal, Vector3 corner)
    {
        // Corner components are 0 or 1; convert to {-1, +1} tangent steps
        int dx = corner.X > 0.5f ? 1 : -1;
        int dy = corner.Y > 0.5f ? 1 : -1;
        int dz = corner.Z > 0.5f ? 1 : -1;

        int s1x = 0, s1y = 0, s1z = 0;
        int s2x = 0, s2y = 0, s2z = 0;
        if (normal.X != 0) { s1y = dy; s2z = dz; }
        else if (normal.Y != 0) { s1x = dx; s2z = dz; }
        else { s1x = dx; s2y = dy; }

        int nx = bx + normal.X;
        int ny = by + normal.Y;
        int nz = bz + normal.Z;
        bool side1 = IsSolidAoAt(nx + s1x, ny + s1y, nz + s1z);
        bool side2 = IsSolidAoAt(nx + s2x, ny + s2y, nz + s2z);
        bool cr = IsSolidAoAt(nx + s1x + s2x, ny + s1y + s2y, nz + s1z + s2z);

        int occ = side1 && side2 ? 0 : 3 - ((side1 ? 1 : 0) + (side2 ? 1 : 0) + (cr ? 1 : 0));
        return AoCurve[occ];
    }

    private void EmitSubBox(
        SurfaceBatch batch, int bx, int by, int bz, Vector3 localBase, Vector3 worldBase,
        Vector3 min, Vector3 max, VoxelKind kind, float uvScale, bool unitUv)
    {
        // Slight grounded contact AO on sub-blocks sitting on opaque floor
        float baseAo = by > 0 && IsSolidAoAt(bx, by - 1, bz) ? 0.86f : 1.0f;

        void Face(Vector3I norm, Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3, float shade)
        {
            Vector3 n = new(norm.X, norm.Y, norm.Z);
            float ao0 = c0.Y < 0.05f ? baseAo : 1.0f;
            float ao1 = c1.Y < 0.05f ? baseAo : 1.0f;
            float ao2 = c2.Y < 0.05f ? baseAo : 1.0f;
            float ao3 = c3.Y < 0.05f ? baseAo : 1.0f;

            // Sample top-surface AO for floor slabs/carpets next to tall walls
            if (norm == Vector3I.Up && max.Y <= 0.55f)
            {
                ao0 = VertexAo(bx, by - 1, bz, Vector3I.Up, new Vector3(c0.X > 0.5f ? 1 : 0, 1, c0.Z > 0.5f ? 1 : 0));
                ao1 = VertexAo(bx, by - 1, bz, Vector3I.Up, new Vector3(c1.X > 0.5f ? 1 : 0, 1, c1.Z > 0.5f ? 1 : 0));
                ao2 = VertexAo(bx, by - 1, bz, Vector3I.Up, new Vector3(c2.X > 0.5f ? 1 : 0, 1, c2.Z > 0.5f ? 1 : 0));
                ao3 = VertexAo(bx, by - 1, bz, Vector3I.Up, new Vector3(c3.X > 0.5f ? 1 : 0, 1, c3.Z > 0.5f ? 1 : 0));
            }

            Color l0 = SampleLighting(worldBase + c0, norm, shade, ao0);
            Color l1 = SampleLighting(worldBase + c1, norm, shade, ao1);
            Color l2 = SampleLighting(worldBase + c2, norm, shade, ao2);
            Color l3 = SampleLighting(worldBase + c3, norm, shade, ao3);

            Vector2 uv0 = unitUv ? new Vector2(0, 0) : WorldFaceUv(worldBase + c0, norm, uvScale);
            Vector2 uv1 = unitUv ? new Vector2(1, 0) : WorldFaceUv(worldBase + c1, norm, uvScale);
            Vector2 uv2 = unitUv ? new Vector2(1, 1) : WorldFaceUv(worldBase + c2, norm, uvScale);
            Vector2 uv3 = unitUv ? new Vector2(0, 1) : WorldFaceUv(worldBase + c3, norm, uvScale);

            batch.AddAoQuad(localBase + c0, localBase + c1, localBase + c2, localBase + c3,
                            n, uv0, uv1, uv2, uv3, l0, l1, l2, l3, ao0, ao1, ao2, ao3);
        }

        Face(Vector3I.Up, new(min.X, max.Y, min.Z), new(max.X, max.Y, min.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z), 1.00f);
        if (kind is not (VoxelKind.BrownCarpet or VoxelKind.RedCarpet or VoxelKind.CyanCarpet or VoxelKind.BlueCarpet))
            Face(Vector3I.Down, new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, min.Y, min.Z), new(min.X, min.Y, min.Z), 0.50f);
        Face(new(0, 0, 1), new(min.X, max.Y, max.Z), new(max.X, max.Y, max.Z), new(max.X, min.Y, max.Z), new(min.X, min.Y, max.Z), 0.82f);
        Face(new(0, 0, -1), new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z), new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), 0.82f);
        Face(Vector3I.Right, new(max.X, max.Y, max.Z), new(max.X, max.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, min.Y, max.Z), 0.70f);
        Face(Vector3I.Left, new(min.X, max.Y, min.Z), new(min.X, max.Y, max.Z), new(min.X, min.Y, max.Z), new(min.X, min.Y, min.Z), 0.70f);
    }

    private void EmitStair(
        SurfaceBatch batch, int bx, int by, int bz, Vector3 localBase, Vector3 worldBase,
        VoxelKind kind, int dirX, int dirZ)
    {
        float uv = UvPerBlock(kind);
        // Bottom half slab
        EmitSubBox(batch, bx, by, bz, localBase, worldBase, new(0, 0, 0), new(1, 0.5f, 1), kind, uv, false);
        // Raised step sits on the HIGH side in the ascending direction (dirX, dirZ)
        Vector3 min = new(dirX > 0 ? 0.5f : 0.0f, 0.5f, dirZ > 0 ? 0.5f : 0.0f);
        Vector3 max = new(dirX < 0 ? 0.5f : 1.0f, 1.0f, dirZ < 0 ? 0.5f : 1.0f);
        EmitSubBox(batch, bx, by, bz, localBase, worldBase, min, max, kind, uv, false);
    }

    private void EmitTorch(SurfaceBatch batch, Vector3 localBase, Vector3 worldBase)
    {
        // Self-lit warm glowing flame stick
        Color warm = new(1.38f, 1.08f, 0.56f);
        batch.AddFlatBox(localBase + new Vector3(0.41f, 0.0f, 0.41f),
                         localBase + new Vector3(0.59f, 0.62f, 0.59f), warm);
    }

    private void EmitAnvil(SurfaceBatch batch, Vector3 localBase, Vector3 worldBase)
    {
        Color ironBase = SampleLighting(worldBase + new Vector3(0.5f, 0.4f, 0.5f), Vector3I.Up, 1.0f, 0.96f);
        Color ironTop = new(Mathf.Min(1.25f, ironBase.R * 1.15f + 0.08f),
                            Mathf.Min(1.25f, ironBase.G * 1.15f + 0.08f),
                            Mathf.Min(1.32f, ironBase.B * 1.22f + 0.12f));
        batch.AddFlatBox(localBase + new Vector3(0.12f, 0.00f, 0.12f), localBase + new Vector3(0.88f, 0.25f, 0.88f), ironBase);
        batch.AddFlatBox(localBase + new Vector3(0.30f, 0.25f, 0.24f), localBase + new Vector3(0.70f, 0.62f, 0.76f), ironBase);
        batch.AddFlatBox(localBase + new Vector3(0.18f, 0.62f, 0.04f), localBase + new Vector3(0.82f, 1.00f, 0.96f), ironTop);
    }

    private void EmitCrossCobweb(SurfaceBatch batch, Vector3 localBase, Vector3 worldBase)
    {
        Color lit = SampleLighting(worldBase + new Vector3(0.5f, 0.5f, 0.5f), Vector3I.Up, 0.95f, 0.96f);
        // Slightly lift web brightness so crisp white strands read cleanly against deep dark terracotta
        lit = new Color(Math.Max(lit.R, 0.72f), Math.Max(lit.G, 0.74f), Math.Max(lit.B, 0.78f));

        Vector2 tl = new(0, 0), tr = new(1, 0), br = new(1, 1), bl = new(0, 1);
        batch.AddTwoSidedQuad(
            localBase + new Vector3(0.06f, 1.0f, 0.06f),
            localBase + new Vector3(0.94f, 1.0f, 0.94f),
            localBase + new Vector3(0.94f, 0.0f, 0.94f),
            localBase + new Vector3(0.06f, 0.0f, 0.06f),
            tl, tr, br, bl, lit);
        batch.AddTwoSidedQuad(
            localBase + new Vector3(0.94f, 1.0f, 0.06f),
            localBase + new Vector3(0.06f, 1.0f, 0.94f),
            localBase + new Vector3(0.06f, 0.0f, 0.94f),
            localBase + new Vector3(0.94f, 0.0f, 0.06f),
            tl, tr, br, bl, lit);
    }

    private void EmitCutoutPlane(SurfaceBatch batch, Vector3 localBase, Vector3 worldBase, bool alongZ)
    {
        Vector3I norm = alongZ ? Vector3I.Right : new Vector3I(0, 0, 1);
        Color lit = SampleLighting(worldBase + new Vector3(0.5f, 0.5f, 0.5f), norm, 0.92f, 0.96f);
        lit = new Color(Math.Max(lit.R, 0.65f), Math.Max(lit.G, 0.65f), Math.Max(lit.B, 0.68f));

        Vector2 tl = new(0, 0), tr = new(1, 0), br = new(1, 1), bl = new(0, 1);
        if (alongZ)
        {
            batch.AddTwoSidedQuad(
                localBase + new Vector3(0.5f, 1.0f, 0.0f),
                localBase + new Vector3(0.5f, 1.0f, 1.0f),
                localBase + new Vector3(0.5f, 0.0f, 1.0f),
                localBase + new Vector3(0.5f, 0.0f, 0.0f),
                tl, tr, br, bl, lit);
        }
        else
        {
            batch.AddTwoSidedQuad(
                localBase + new Vector3(0.0f, 1.0f, 0.5f),
                localBase + new Vector3(1.0f, 1.0f, 0.5f),
                localBase + new Vector3(1.0f, 0.0f, 0.5f),
                localBase + new Vector3(0.0f, 0.0f, 0.5f),
                tl, tr, br, bl, lit);
        }
    }

    private void EmitCrossVine(SurfaceBatch batch, Vector3 localBase, Vector3 worldBase)
    {
        Color lit = SampleLighting(worldBase + new Vector3(0.5f, 0.5f, 0.5f), Vector3I.Up, 0.90f, 0.95f);
        lit = new Color(Math.Max(lit.R, 0.58f), Math.Max(lit.G, 0.66f), Math.Max(lit.B, 0.52f));

        Vector2 tl = new(0, 0), tr = new(1, 0), br = new(1, 1), bl = new(0, 1);
        batch.AddTwoSidedQuad(
            localBase + new Vector3(0.08f, 1.0f, 0.08f),
            localBase + new Vector3(0.92f, 1.0f, 0.92f),
            localBase + new Vector3(0.92f, 0.0f, 0.92f),
            localBase + new Vector3(0.08f, 0.0f, 0.08f),
            tl, tr, br, bl, lit);
        batch.AddTwoSidedQuad(
            localBase + new Vector3(0.92f, 1.0f, 0.08f),
            localBase + new Vector3(0.08f, 1.0f, 0.92f),
            localBase + new Vector3(0.08f, 0.0f, 0.92f),
            localBase + new Vector3(0.92f, 0.0f, 0.08f),
            tl, tr, br, bl, lit);
    }

    private static void EmitCrossRose(SurfaceBatch batch, Vector3 localBase)
    {
        Color flower = new(1.12f, 1.02f, 1.02f);
        Vector2 tl = new(0, 0), tr = new(1, 0), br = new(1, 1), bl = new(0, 1);
        batch.AddTwoSidedQuad(
            localBase + new Vector3(0.18f, 0.78f, 0.18f),
            localBase + new Vector3(0.82f, 0.78f, 0.82f),
            localBase + new Vector3(0.82f, 0.0f, 0.82f),
            localBase + new Vector3(0.18f, 0.0f, 0.18f),
            tl, tr, br, bl, flower);
        batch.AddTwoSidedQuad(
            localBase + new Vector3(0.82f, 0.78f, 0.18f),
            localBase + new Vector3(0.18f, 0.78f, 0.82f),
            localBase + new Vector3(0.18f, 0.0f, 0.82f),
            localBase + new Vector3(0.82f, 0.0f, 0.18f),
            tl, tr, br, bl, flower);
    }

    private void EmitEndPortalFrame(SurfaceBatch batch, int bx, int by, int bz, Vector3 localBase, Vector3 worldBase)
    {
        // Authentic 0.82-tall End Portal Frame base + centered glowing emerald Eye of Ender
        EmitSubBox(batch, bx, by, bz, localBase, worldBase,
                   new Vector3(0, 0, 0), new Vector3(1, 0.82f, 1), VoxelKind.EndPortalFrame, 1.0f, true);
        Color eyeGlow = new(0.28f, 1.25f, 0.82f);
        batch.AddFlatBox(localBase + new Vector3(0.26f, 0.82f, 0.26f),
                         localBase + new Vector3(0.74f, 1.00f, 0.74f), eyeGlow);
    }

    private static void EmitBrazierFire(SurfaceBatch batch, Vector3 localBase)
    {
        Color fireCol = new(1.38f, 1.26f, 1.08f);
        Vector2 tl = new(0, 0), tr = new(1, 0), br = new(1, 1), bl = new(0, 1);
        batch.AddTwoSidedQuad(
            localBase + new Vector3(0.06f, 1.15f, 0.06f),
            localBase + new Vector3(0.94f, 1.15f, 0.94f),
            localBase + new Vector3(0.94f, 0.0f, 0.94f),
            localBase + new Vector3(0.06f, 0.0f, 0.06f),
            tl, tr, br, bl, fireCol);
        batch.AddTwoSidedQuad(
            localBase + new Vector3(0.94f, 1.15f, 0.06f),
            localBase + new Vector3(0.06f, 1.15f, 0.94f),
            localBase + new Vector3(0.06f, 0.0f, 0.94f),
            localBase + new Vector3(0.94f, 0.0f, 0.06f),
            tl, tr, br, bl, fireCol);
    }

    private static Color BoostEmission(Color c, VoxelKind kind) => kind switch
    {
        VoxelKind.PurpleGlass => new Color(Math.Max(c.R, 0.56f), Math.Max(c.G, 0.28f), Math.Max(c.B, 0.72f)),
        VoxelKind.MagentaGlass => new Color(Math.Max(c.R, 0.68f), Math.Max(c.G, 0.30f), Math.Max(c.B, 0.80f)),
        VoxelKind.Glowstone => new Color(Math.Max(c.R, 1.08f), Math.Max(c.G, 0.90f), Math.Max(c.B, 0.46f)),
        VoxelKind.SeaLantern => new Color(Math.Max(c.R, 0.80f), Math.Max(c.G, 1.00f), Math.Max(c.B, 0.96f)),
        VoxelKind.Lava => new Color(Math.Max(c.R, 1.32f), Math.Max(c.G, 0.72f), Math.Max(c.B, 0.24f)),
        _ => c,
    };

    private Color SampleLighting(Vector3 worldPos, Vector3I normal, float dirShade, float ao)
    {
        float ht = Mathf.Clamp((worldPos.Y - 1.0f) / 13.0f, 0.0f, 1.0f);
        float r = Mathf.Lerp(AmbientWarm.R, AmbientCool.R, ht);
        float g = Mathf.Lerp(AmbientWarm.G, AmbientCool.G, ht);
        float b = Mathf.Lerp(AmbientWarm.B, AmbientCool.B, ht);

        Vector3 n = new(normal.X, normal.Y, normal.Z);
        for (int i = 0; i < Lights.Count; i++)
        {
            VoxelPointLight pt = Lights[i];
            float dz = worldPos.Z - pt.Position.Z;
            if (PeriodicZ)
            {
                if (dz > Depth * 0.5f) dz -= Depth;
                else if (dz < -Depth * 0.5f) dz += Depth;
            }
            Vector3 toLight = new(pt.Position.X - worldPos.X, pt.Position.Y - worldPos.Y, -dz);
            float distSq = toLight.LengthSquared();
            float radSq = pt.Radius * pt.Radius;
            if (distSq >= radSq)
                continue;
            float dist = MathF.Sqrt(distSq);
            float fall = 1.0f - dist / pt.Radius;
            float ndl = dist > 0.001f ? Math.Max(0.28f, (toLight / dist).Dot(n) * 0.5f + 0.5f) : 1.0f;
            float w = fall * fall * pt.Intensity * ndl;
            r += pt.Color.R * w;
            g += pt.Color.G * w;
            b += pt.Color.B * w;
        }

        float m = dirShade * ao;
        return new Color(Mathf.Clamp(r * m, 0f, 1.55f),
                         Mathf.Clamp(g * m, 0f, 1.45f),
                         Mathf.Clamp(b * m, 0f, 1.40f));
    }

    private static Vector2 WorldFaceUv(Vector3 pos, Vector3I normal, float scale)
    {
        if (normal.Y != 0)
            return new Vector2(pos.X * scale, pos.Z * scale);
        if (normal.Z != 0)
            return new Vector2(pos.X * scale, -pos.Y * scale);
        return new Vector2(pos.Z * scale, -pos.Y * scale);
    }

    private sealed class SurfaceBatch
    {
        public Material Material { get; }
        public bool IsTransparent { get; }
        public bool HasVerts { get; private set; }
        private readonly SurfaceTool _st = new();

        public SurfaceBatch(Material material, bool isTransparent)
        {
            Material = material;
            IsTransparent = isTransparent;
            _st.Begin(Mesh.PrimitiveType.Triangles);
        }

        public void AddAoQuad(
            Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal,
            Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3,
            Color c0, Color c1, Color c2, Color c3,
            float ao0, float ao1, float ao2, float ao3)
        {
            // Enforce Godot CW outward front-face winding
            if ((p1 - p0).Cross(p2 - p0).Dot(normal) > 0.0f)
            {
                (p1, p3) = (p3, p1);
                (uv1, uv3) = (uv3, uv1);
                (c1, c3) = (c3, c1);
                (ao1, ao3) = (ao3, ao1);
            }

            HasVerts = true;
            // Diagonal flip to eliminate AO interpolation artifacts
            if (ao0 + ao2 < ao1 + ao3)
            {
                Emit(p1, normal, uv1, c1);
                Emit(p2, normal, uv2, c2);
                Emit(p3, normal, uv3, c3);
                Emit(p1, normal, uv1, c1);
                Emit(p3, normal, uv3, c3);
                Emit(p0, normal, uv0, c0);
            }
            else
            {
                Emit(p0, normal, uv0, c0);
                Emit(p1, normal, uv1, c1);
                Emit(p2, normal, uv2, c2);
                Emit(p0, normal, uv0, c0);
                Emit(p2, normal, uv2, c2);
                Emit(p3, normal, uv3, c3);
            }
        }

        public void AddTwoSidedQuad(
            Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
            Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3, Color color)
        {
            HasVerts = true;
            Vector3 n = (p1 - p0).Cross(p2 - p0).Normalized();
            Emit(p0, n, uv0, color);
            Emit(p1, n, uv1, color);
            Emit(p2, n, uv2, color);
            Emit(p0, n, uv0, color);
            Emit(p2, n, uv2, color);
            Emit(p3, n, uv3, color);
        }

        public void AddFlatBox(Vector3 min, Vector3 max, Color color)
        {
            Vector2 tl = new(0, 0), tr = new(1, 0), br = new(1, 1), bl = new(0, 1);
            Color cTop = Shade(color, 1.00f);
            Color cZ = Shade(color, 0.82f);
            Color cX = Shade(color, 0.70f);
            Color cBot = Shade(color, 0.50f);

            AddAoQuad(new(min.X, max.Y, min.Z), new(max.X, max.Y, min.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z), Vector3.Up, tl, tr, br, bl, cTop, cTop, cTop, cTop, 1, 1, 1, 1);
            AddAoQuad(new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, min.Y, min.Z), new(min.X, min.Y, min.Z), Vector3.Down, tl, tr, br, bl, cBot, cBot, cBot, cBot, 1, 1, 1, 1);
            AddAoQuad(new(min.X, max.Y, max.Z), new(max.X, max.Y, max.Z), new(max.X, min.Y, max.Z), new(min.X, min.Y, max.Z), Vector3.Back, tl, tr, br, bl, cZ, cZ, cZ, cZ, 1, 1, 1, 1);
            AddAoQuad(new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z), new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), Vector3.Forward, tl, tr, br, bl, cZ, cZ, cZ, cZ, 1, 1, 1, 1);
            AddAoQuad(new(max.X, max.Y, max.Z), new(max.X, max.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, min.Y, max.Z), Vector3.Right, tl, tr, br, bl, cX, cX, cX, cX, 1, 1, 1, 1);
            AddAoQuad(new(min.X, max.Y, min.Z), new(min.X, max.Y, max.Z), new(min.X, min.Y, max.Z), new(min.X, min.Y, min.Z), Vector3.Left, tl, tr, br, bl, cX, cX, cX, cX, 1, 1, 1, 1);
        }

        public ArrayMesh Commit() => _st.Commit();

        private void Emit(Vector3 pos, Vector3 normal, Vector2 uv, Color color)
        {
            _st.SetColor(color);
            _st.SetNormal(normal);
            _st.SetUV(uv);
            _st.AddVertex(pos);
        }

        private static Color Shade(Color c, float f) => new(c.R * f, c.G * f, c.B * f, c.A);
    }
}
