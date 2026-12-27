using Godot;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Bench;

/// <summary>
/// 试玩场景里的靶子：贴图妖精 + 贴合贴图的椭圆判定 + 血条。
///
/// 判定盒数值直接取自源版 `get_hitbox()` 对 stage1/fairy.png 的实测结果
/// （半宽 20 / 半高 14.5），和 C3 对拍用的那组数字一致——试玩看到的效果
/// 和源版是同一套判定，不是另调的手感。
/// </summary>
public sealed partial class DemoTarget : Node2D, ICombatTarget
{
    public const double DefaultRx = 20.0;
    public const double DefaultRy = 14.5;
    public const double DefaultHp = 320.0;

    private readonly Sprite2D? _sprite;
    private readonly double _halfWidth;

    public DemoTarget(string spritePath, float height, double x, double y, double hp = DefaultHp)
    {
        X = x;
        Y = y;
        Hp = hp;
        MaxHp = hp;
        ZIndex = 1;

        Texture2D? texture = AssetLibrary.LoadTexture(spritePath);
        if (texture != null)
        {
            float scale = height / texture.GetHeight();
            _halfWidth = texture.GetWidth() * scale / 2.0;
            _sprite = new Sprite2D
            {
                Texture = texture,
                Centered = true,
                Scale = new Vector2(scale, scale),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            };
            AddChild(_sprite);
        }

        Position = new Vector2((float)X, (float)Y);
    }

    public double X { get; private set; }
    public double Y { get; private set; }
    public double Hp { get; private set; }
    public double MaxHp { get; }

    public bool Alive => Hp > 0.0;

    public Hitbox Hitbox => new(X, Y, DefaultRx, DefaultRy);

    public bool CollidesWithBullet(double bx, double by, double br)
        => Hitbox.HitCircle(bx, by, br);

    public bool TakeDamage(double amount, DamageSource source)
    {
        if (Hp <= 0.0)
            return false;

        Hp -= amount;
        _flash = 3;
        if (Hp <= 0.0)
        {
            Hp = 0.0;
            return true;
        }

        return false;
    }

    private int _flash;

    /// <summary>每帧刷新：受击闪白、血条、死亡后隐藏。</summary>
    public void Refresh()
    {
        if (_sprite != null)
        {
            if (_flash > 0)
            {
                _flash--;
                _sprite.Modulate = new Color(2.2f, 2.2f, 2.2f);
            }
            else
            {
                _sprite.Modulate = Colors.White;
            }

            _sprite.Visible = Alive;
        }

        Position = new Vector2((float)X, (float)Y);
        QueueRedraw();
    }

    public void Respawn(double x, double y)
    {
        X = x;
        Y = y;
        Hp = MaxHp;
        _flash = 0;
        Visible = true;
        Refresh();
    }

    public override void _Draw()
    {
        if (!Alive || Hp >= MaxHp)
            return;

        double ratio = Hp / MaxHp;
        float barWidth = (float)(_halfWidth * 2.0);
        const float barHeight = 3f;
        float y = (float)-DefaultRy - 10f;

        DrawRect(new Rect2(-barWidth / 2f, y, barWidth, barHeight), new Color(0.16f, 0.16f, 0.18f));
        DrawRect(new Rect2(-barWidth / 2f, y, barWidth * (float)ratio, barHeight), new Color(1f, 0.25f, 0.3f));
    }
}
