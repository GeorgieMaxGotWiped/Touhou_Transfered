using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 掉落物绘制：
///   · 小/大 Power：原版 MC 红石块 / SkyBlock Scorched Power Crystal 3D 头颅贴图
///   · 小/大 Coin：SkyBlock Coin Talisman / Relic of Coins 3D 头颅贴图
///   · 奖励（Overflux 宝珠 / 复活石）：素材图按「长边缩到 34」等比缩放，居中
/// </summary>
public sealed partial class PickupView : Node2D
{
    private const float CubeSize = 14f;
    private const float Border = 2f;
    private const float BonusSize = (float)Pickup.BonusSize;
    private const float EquipmentSize = (float)Pickup.EquipmentSize;

    private static readonly Color CubeFill = new(255 / 255f, 48 / 255f, 48 / 255f);
    private static readonly Color CubeBorder = new(1f, 1f, 1f);
    private static readonly Color CoinFill = new(255 / 255f, 205 / 255f, 48 / 255f);
    private static readonly Color CoinInner = new(255 / 255f, 245 / 255f, 160 / 255f);

    private Texture2D? _orb;
    private Texture2D? _stone;
    private Texture2D? _powerSmall;
    private Texture2D? _powerBig;
    private Texture2D? _coinSmall;
    private Texture2D? _coinBig;

    public PickupView()
    {
        Name = "PickupView";
        // 敌弹（0/2）之上、自机（4）之下：源版掉落物画在实体层，被自机压住
        ZIndex = 3;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    /// <summary>每帧调用一次：把当前场上所有掉落物画一遍。</summary>
    public void Sync(IReadOnlyList<Pickup> powerItems, IReadOnlyList<Pickup> bonusItems)
    {
        _power = powerItems;
        _bonus = bonusItems;
        QueueRedraw();
    }

    private IReadOnlyList<Pickup>? _power;
    private IReadOnlyList<Pickup>? _bonus;

    public override void _Draw()
    {
        if (_power != null)
        {
            foreach (Pickup item in _power)
            {
                if (item.Kind == PickupKind.Coin)
                    DrawCoin(item);
                else
                    DrawPowerCube(item);
            }
        }

        if (_bonus != null)
        {
            foreach (Pickup item in _bonus)
                DrawBonus(item);
        }
    }

    private void DrawPowerCube(Pickup item)
    {
        bool big = item.Kind == PickupKind.PowerBig;
        float size = (float)(big ? Pickup.BigPowerSize + 6.0 : Pickup.SmallPowerSize + 6.0);
        var center = new Vector2((float)item.X, (float)item.Y);
        float half = size * 0.5f;

        if (big)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(item.Age * 0.14f);
            DrawCircle(center, half + 3.5f, new Color(1f, 0.55f, 0.25f, 0.16f + 0.10f * pulse));
        }

        Texture2D? texture = big ? PowerBig() : PowerSmall();
        if (texture != null)
        {
            DrawCenteredTexture(texture, center, size);
            return;
        }

        // 贴图缺失时的兜底绘制
        float fallbackSize = (float)(big ? Pickup.BigPowerSize : Pickup.SmallPowerSize);
        float fh = fallbackSize * 0.5f;
        var box = new Rect2(center.X - fh, center.Y - fh, fallbackSize, fallbackSize);
        Color fill = big ? new Color(255 / 255f, 36 / 255f, 36 / 255f) : CubeFill;
        Color border = big ? new Color(1f, 0.90f, 0.55f) : CubeBorder;
        DrawRect(box, fill);
        DrawRect(box, border, false, Border);
    }

    private void DrawCoin(Pickup item)
    {
        bool big = item.Value >= Pickup.BigCoinValue;
        var center = new Vector2((float)item.X, (float)item.Y);
        float size = big ? 24f : 19f;
        if (big)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(item.Age * 0.14f);
            DrawCircle(center, size * 0.5f + 3.5f, new Color(1f, 0.85f, 0.3f, 0.18f + 0.10f * pulse));
        }

        Texture2D? texture = big ? CoinBig() : CoinSmall();
        if (texture != null)
        {
            DrawCenteredTexture(texture, center, size);
            return;
        }

        // 贴图缺失时的兜底绘制
        float radius = big ? 9f : CubeSize * 0.5f;
        DrawCircle(center, radius, CoinFill);
        DrawCircle(center, radius * 0.45f, CoinInner);
        DrawArc(center, radius, 0, Mathf.Tau, 16, CubeBorder, Border, true);
    }

    private void DrawBonus(Pickup item)
    {
        if (item.Kind == PickupKind.Equipment)
        {
            DrawEquipment(item);
            return;
        }

        Texture2D? texture = item.Kind == PickupKind.ReviveStone ? Stone() : Orb();
        var center = new Vector2((float)item.X, (float)item.Y);

        // 放大后的残机 / Bomb 奖励：加一层呼吸光晕，弹幕里也一眼能认出来
        Color glow = item.Kind == PickupKind.ReviveStone
            ? new Color(255 / 255f, 130 / 255f, 190 / 255f)
            : new Color(90 / 255f, 220 / 255f, 255 / 255f);
        float pulse = 0.5f + 0.5f * Mathf.Sin(item.Age * 0.12f);
        DrawCircle(center, BonusSize * 0.62f, new Color(glow.R, glow.G, glow.B, 0.16f + 0.12f * pulse));

        if (texture == null)
        {
            Color fill = item.Kind == PickupKind.ReviveStone
                ? new Color(255 / 255f, 130 / 255f, 190 / 255f)
                : new Color(90 / 255f, 220 / 255f, 255 / 255f);
            DrawCircle(center, BonusSize * 0.5f, fill);
            DrawArc(center, BonusSize * 0.5f, 0, Mathf.Tau, 24, CubeBorder, 2f, true);
            return;
        }

        DrawCenteredTexture(texture, center, BonusSize);
    }

    /// <summary>装备掉落：稀有度色底光 + 外框，中间贴物品图标。</summary>
    private void DrawEquipment(Pickup item)
    {
        var center = new Vector2((float)item.X, (float)item.Y);
        Color rarity = item.Item != null ? UI.SkyblockUi.RarityBg(item.Item.Rarity) : Colors.White;
        float pulse = 0.5f + 0.5f * Mathf.Sin(item.Age * 0.15f);
        float half = EquipmentSize * 0.5f;

        DrawCircle(center, half + 4f, new Color(rarity.R, rarity.G, rarity.B, 0.18f + 0.14f * pulse));
        var box = new Rect2(center.X - half, center.Y - half, EquipmentSize, EquipmentSize);
        DrawRect(box, new Color(16 / 255f, 22 / 255f, 38 / 255f, 0.85f));
        DrawRect(box, new Color(rarity.R, rarity.G, rarity.B, 0.95f), false, 2f);

        Texture2D? icon = item.Item != null ? UI.ItemIconCache.Get(item.Item.Id) : null;
        if (icon == null)
            return;

        DrawCenteredTexture(icon, center, EquipmentSize - 6f);
    }

    private void DrawCenteredTexture(Texture2D texture, Vector2 center, float targetSize)
    {
        float w = texture.GetWidth();
        float h = texture.GetHeight();
        float scale = targetSize / Mathf.Max(w, h);
        var size = new Vector2(w * scale, h * scale);
        DrawTextureRect(texture, new Rect2(center - size * 0.5f, size), false, Colors.White);
    }

    private Texture2D? Orb() =>
        _orb ??= AssetLibrary.LoadTexture("sprites/bullets/Overflux_Power_Orb.png");

    private Texture2D? Stone() =>
        _stone ??= AssetLibrary.LoadTexture("sprites/bullets/Revive_Stone.png");

    private Texture2D? PowerSmall() =>
        _powerSmall ??= AssetLibrary.LoadTexture("sprites/pickups/power_small.png");

    private Texture2D? PowerBig() =>
        _powerBig ??= AssetLibrary.LoadTexture("sprites/pickups/power_big.png");

    private Texture2D? CoinSmall() =>
        _coinSmall ??= AssetLibrary.LoadTexture("sprites/pickups/coin_small.png");

    private Texture2D? CoinBig() =>
        _coinBig ??= AssetLibrary.LoadTexture("sprites/pickups/coin_big.png");
}
