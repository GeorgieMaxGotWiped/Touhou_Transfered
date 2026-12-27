using Godot;
using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Game.Rendering;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 单个敌机的显示：贴图 + 白色呼吸描边 + 血条 + 入场闪烁。
///
/// 描边对齐源版 `enemy.py::_get_outlined_layers`：把「2px 白边 + 7px 柔光（亮度
/// 90→0 随距离线性递减）」烤进一张白色图层（按贴图缓存，一架敌机只多一张精灵），
/// 再整体按 `_breath_alpha`（120 ± 35 · sin(age·0.04)）调制透明度。
/// 之前用「放大剪影」模拟光晕是错的：硬边、无衰减、细腿处糊成方块。
/// </summary>
public sealed partial class EnemyView : Node2D
{
    // 源版 _get_outlined_layers 的默认参数
    private const float OutlineWidth = 2f;
    private const float GlowRadius = 7f;

    private Sprite2D? _body;
    private Sprite2D? _outline;
    private EnemyEntity? _entity;
    private double _barWidth;
    private string? _spriteSet;

    private static readonly Dictionary<Texture2D, ImageTexture?> SilhouetteCache = new();

    /// <summary>
    /// 烤「白边 + 柔光」图层（源版 `_get_outlined_layers`）：
    /// 对每个像素求到轮廓的近似距离（2-pass chamfer），按距离回填两层 alpha ——
    /// dist ≤ 2 白边 255，dist ≤ 7 柔光 90·(1 − dist/7)。与源版「逐偏移叠 blit」
    /// 视觉等价，但复杂度从 O(N·offsets) 降到 O(N)。
    /// </summary>
    private static ImageTexture? OutlinedLayer(Texture2D? source)
    {
        if (source == null)
            return null;
        if (SilhouetteCache.TryGetValue(source, out ImageTexture? cached))
            return cached;

        using Image image = source.GetImage();
        if (image.IsCompressed())
            image.Decompress();

        ImageTexture texture = SpriteOutline.Create(image, 0, OutlineWidth, GlowRadius, 90f / 255f);
        SilhouetteCache[source] = texture;
        return texture;
    }

    public void Bind(EnemyEntity entity)
    {
        _entity = entity;
        _spriteSet = entity.SpriteSetName;
        EnemySprites.ApplyHitbox(entity);

        Texture2D? texture = EnemySprites.Texture(entity.SpriteSetName);
        if (texture != null)
        {
            _body = new Sprite2D
            {
                Texture = texture,
                Centered = true,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            };

            // 源版按目标高度等比缩放（宽 = round(w * h_target / h)）
            double height = entity.SpriteHeight > 0 ? entity.SpriteHeight : texture.GetHeight();
            float scale = (float)(height / texture.GetHeight());

            // 先加描边层（子节点按加入顺序绘制，本体最后加 = 画在最上面）。
            // 白边/柔光按贴图原分辨率烤进图层（四周多 pad=9px），与本体同缩放居中，
            // 不需要再外扩。
            ImageTexture? outline = OutlinedLayer(texture);
            if (outline != null && height > 0)
            {
                _outline = new Sprite2D
                {
                    Texture = outline,
                    Centered = true,
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                    Scale = new Vector2(scale, scale),
                };
                AddChild(_outline);
            }

            _body.Scale = new Vector2(scale, scale);
            AddChild(_body);
            _barWidth = texture.GetWidth() * scale;
        }
        else
        {
            _barWidth = entity.Size * 2.0;
        }
    }

    public void Refresh()
    {
        if (_entity == null)
            return;

        if (_spriteSet != _entity.SpriteSetName)
        {
            _body?.QueueFree();
            _outline?.QueueFree();
            _body = _outline = null;
            Bind(_entity);
        }

        Position = new Vector2((float)_entity.X, (float)_entity.Y);

        // 入场闪烁：源版 `entry_timer % 10 < 5` 时不绘制
        Visible = _entity.Visible;
        // 呼吸描边：alpha = 120 ± 35 · sin(age·0.04)（源版 _breath_alpha，0~255 口径）
        if (_outline != null)
        {
            float breath = (120f + 35f * MathF.Sin(_entity.Age * 0.04f)) / 255f;
            _outline.Modulate = new Color(1f, 1f, 1f, breath);
        }

        if (_body != null)
        {
            // 受击后短暂变亮，给命中一点反馈（源版靠弹幕爆炸特效，这里先这样）
            _body.Modulate = _entity.Hp < _entity.MaxHp && _entity.Hp > 0
                ? new Color(1f, 1f, 1f)
                : Colors.White;
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_entity == null)
            return;
        if (_entity.Hp >= _entity.MaxHp || _entity.Hp <= 0)
            return;

        // 血条：源版画在 `py - size - 6`，宽 2*size、高 3
        float w = (float)_barWidth;
        float h = 3f;
        float x = -w / 2f;
        float y = (float)(-_entity.Size - 6.0);
        DrawRect(new Rect2(x, y, w, h), new Color(48 / 255f, 48 / 255f, 48 / 255f));
        double ratio = _entity.Hp / _entity.MaxHp;
        DrawRect(new Rect2(x, y, (float)(w * ratio), h), new Color(1f, 48 / 255f, 48 / 255f));
    }
}
