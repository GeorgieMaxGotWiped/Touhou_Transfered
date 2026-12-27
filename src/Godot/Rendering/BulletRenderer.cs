using Godot;
using System.Collections.Generic;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 弹幕批渲染：每种弹幕贴图一个 MultiMesh2D，逐帧写入实例变换与颜色。
///
/// 对应源版的 gl_renderer.py（moderngl 实例化）。区别只是接口：
/// 源版直接塞顶点属性，这里走 MultiMesh.SetInstanceTransform —— 同样是
/// 「一次 draw call 画完整批」，3000 发也只是一个批次里的 3000 个实例。
///
/// 为什么不用「每颗子弹一个 Sprite2D」：Godot 每个 Node 都有 transform 通知与
/// 场景树开销，上万短命对象是反模式（这也是 D3 选核心层 + MultiMesh 的原因）。
/// </summary>
public sealed class BulletRenderer
{
    private sealed class Batch
    {
        public MultiMeshInstance2D Node = null!;
        public MultiMesh Mesh = null!;
        public int Count;
    }

    private readonly Node2D _parent;
    private readonly Dictionary<int, Batch> _batches = new();

    public BulletRenderer(Node2D parent) => _parent = parent;

    public int RenderedCount { get; private set; }
    public int BatchCount => _batches.Count;

    /// <summary>登记一种视觉（visualId → 贴图 + 容量）。同一个 visualId 只登记一次。</summary>
    public void Register(int visualId, Texture2D texture, int capacity,
                         bool additive = false, int zIndex = 2, bool smooth = false)
    {
        if (_batches.ContainsKey(visualId))
            return;

        // 四边形必须是「贴图原尺寸」而不是 1×1：Sprite2D 的 1 单位 = 1 像素，
        // 这里的缩放口径与精灵版共用（scale = 目标高 / 贴图高），
        // 用 1×1 的四边形会把弹压成 1.5 像素大的一点点。
        var quad = new QuadMesh
        {
            Size = new Vector2(texture.GetWidth(), texture.GetHeight()),
        };
        var mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform2D,
            UseColors = true,
            Mesh = quad,
            InstanceCount = capacity,
            VisibleInstanceCount = 0,
        };

        var node = new MultiMeshInstance2D
        {
            Name = $"Bullets_{visualId}",
            Multimesh = mesh,
            Texture = texture,
            TextureFilter = smooth
                ? CanvasItem.TextureFilterEnum.Linear
                : CanvasItem.TextureFilterEnum.Nearest,
            // 命中火花 / 击破演出（CombatFx，ZIndex 1）要压在弹幕之下（源版顺序：
            // 关卡 → battle_fx → 掉落 → 自机 → 弹幕）
            ZIndex = zIndex,
        };
        if (additive)
        {
            node.Material = new CanvasItemMaterial
            {
                BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
            };
        }

        _parent.AddChild(node);
        _batches[visualId] = new Batch { Node = node, Mesh = mesh };
    }

    public void Begin()
    {
        foreach (Batch batch in _batches.Values)
            batch.Count = 0;
        RenderedCount = 0;
    }

    public void Submit(int visualId, float x, float y, float angle, float scale, Color color)
    {
        if (!_batches.TryGetValue(visualId, out Batch? batch))
            return;
        if (batch.Count >= batch.Mesh.InstanceCount)
            return;

        var transform = new Transform2D(angle, new Vector2(scale, scale), 0f, new Vector2(x, y));
        batch.Mesh.SetInstanceTransform2D(batch.Count, transform);
        batch.Mesh.SetInstanceColor(batch.Count, color);
        batch.Count++;
        RenderedCount++;
    }

    public void End()
    {
        foreach (Batch batch in _batches.Values)
            batch.Mesh.VisibleInstanceCount = batch.Count;
    }
}
