using System;

namespace TouhouTransfered.Core.Player;

/// <summary>一帧的自机输入（对应源版 keys_held 里用到的那几个键）。</summary>
public readonly struct PlayerInput
{
    public bool Left { get; init; }
    public bool Right { get; init; }
    public bool Up { get; init; }
    public bool Down { get; init; }
    public bool Focus { get; init; }
    public bool Shoot { get; init; }
    public bool Bomb { get; init; }
}

/// <summary>
/// 自机逻辑，逐行对齐源版 src/entities/player.py。
///
/// 注意这是**帧锁定**的：位移是「像素/帧」，冷却与无敌都是「帧数」，
/// dt 不参与（源版 update(dt) 里也没用 dt）。用 double 保持与 Python float 同精度，
/// 否则斜向 0.707 的累积误差会在长关卡里漂出 0.5px 容差。
/// </summary>
public sealed class PlayerState
{
    // --- 源版 settings.py 的常量 ---
    public const double DefaultSpeedNormal = 6.0;
    public const double DefaultSpeedFocused = 2.2;
    public const double DiagonalScale = 0.707;

    /// <summary>PLAYER_HITBOX_RADIUS = 2.0 * TH08_SCALE(1.5) / 2.0</summary>
    public const double DefaultHitboxRadius = 1.5;

    /// <summary>PLAYER_GRAZE_RADIUS = 24 * TH08_SCALE + 判定半径</summary>
    public const double GrazeRadius = 37.5;

    public const int ShootCooldownFrames = 4;
    public const int HitInvincibilityFrames = 120;
    public const int StartLives = 3;
    public const int StartBombs = 3;
    public const int MaxBombs = 12;

    /// <summary>源版 PLAYER_MAX_LIVES。</summary>
    public const int MaxLives = 12;
    public const int MaxPower = 400;

    public const double PlayLeft = 32.0;
    public const double PlayTop = 16.0;
    public const double PlayRight = 576.0 - 32.0;
    public const double PlayBottom = 670.0 - 16.0;

    public PlayerState(double x, double y, double speedNormal = DefaultSpeedNormal,
                       double speedFocused = DefaultSpeedFocused)
    {
        X = x;
        Y = y;
        SpeedNormal = speedNormal;
        SpeedFocused = speedFocused;
        Speed = SpeedNormal;
        Lives = StartLives;
        Bombs = StartBombs;
    }

    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; private set; }
    public double Vy { get; private set; }
    public double Speed { get; private set; }

    /// <summary>
    /// 判定半径（源版 `player.hitbox_radius`，初始 PLAYER_HITBOX_RADIUS，
    /// 关卡开始时乘 `item_effects["hitbox_scale"]`，例如 Maxor's Boots 会缩小判定）。
    /// 碰撞与擦弹内圈都读这个实例值，不再读常量。
    /// </summary>
    public double HitboxRadius { get; set; } = DefaultHitboxRadius;

    /// <summary>高速 / 低速（Shift）移动速度——各机体不同（源版 player_speed_normal/focused）。</summary>
    public double SpeedNormal { get; set; } = DefaultSpeedNormal;
    public double SpeedFocused { get; set; } = DefaultSpeedFocused;

    public bool Focused { get; private set; }
    public bool Shooting { get; private set; }
    public bool WantBomb { get; private set; }
    public bool HitboxVisible { get; private set; }

    public int Invincible { get; set; }
    public int ShootCooldown { get; set; }
    public int Power { get; set; }
    public int Lives { get; set; }
    public int Bombs { get; set; }

    /// <summary>符卡无敌（放符卡期间免疫）。</summary>
    public bool SpellInvincible { get; set; }

    /// <summary>已死亡（等待复活流程）。</summary>
    public bool Dead { get; set; }

    public int Graze { get; private set; }
    public long Score { get; private set; }

    /// <summary>源版 `can_be_hit()`：无敌 / 符卡无敌 / 已死，三者有一条就不能被打中。</summary>
    public bool CanBeHit() => Invincible <= 0 && !SpellInvincible && !Dead;

    /// <summary>源版 `reset_position()`：复活回到战斗区底部中央（x=288, y=670-80=590），
    /// 并给 120 帧无敌。注意它**不**改 X/Y 之外的状态（火力、擦弹都保留）。
    /// </summary>
    public void ResetPosition()
    {
        X = 288.0;   // BATTLE_AREA_WIDTH / 2
        Y = 590.0;   // BATTLE_AREA_HEIGHT - 80
        Invincible = HitInvincibilityFrames;
    }

    /// <summary>源版 `hit()`：能吃伤害就进入 2 秒（120 帧）无敌，返回是否真的吃到。</summary>
    public bool Hit()
    {
        if (!CanBeHit())
            return false;

        Invincible = HitInvincibilityFrames;
        return true;
    }

    /// <summary>擦弹一次：计 graze 并加 100 分（源版擦弹判定的结算部分）。</summary>
    public void AddGraze(int count)
    {
        if (count <= 0)
            return;
        Graze += count;
        Score += 100L * count;
    }

    /// <summary>源版 player.handle_input：每帧先清零，再按方向置速度。</summary>
    public void HandleInput(in PlayerInput input, double speedMultiplier = 1.0)
    {
        Vx = 0.0;
        Vy = 0.0;

        Focused = input.Focus;
        Speed = Focused ? SpeedFocused : SpeedNormal;
        if (speedMultiplier != 1.0)
            Speed = Math.Max(0.15, Speed * speedMultiplier);

        if (input.Left) Vx = -Speed;
        if (input.Right) Vx = Speed;
        if (input.Up) Vy = -Speed;
        if (input.Down) Vy = Speed;

        // 斜向移动速度修正
        if (Vx != 0.0 && Vy != 0.0)
        {
            Vx *= DiagonalScale;
            Vy *= DiagonalScale;
        }

        Shooting = input.Shoot;
        WantBomb = input.Bomb;
    }

    internal void StopMovement() => (Vx, Vy) = (0, 0);

    /// <summary>源版 player.update：一帧一步，不乘 dt。</summary>
    public void Step()
    {
        X += Vx;
        Y += Vy;

        X = Math.Max(PlayLeft, Math.Min(PlayRight, X));
        Y = Math.Max(PlayTop, Math.Min(PlayBottom, Y));

        if (Invincible > 0)
            Invincible--;

        if (ShootCooldown > 0)
            ShootCooldown--;

        HitboxVisible = Focused;
    }

    /// <summary>源版 can_shoot()：能开火就把冷却重置成 4 帧（射击本身属于 C2）。</summary>
    public bool CanShoot()
    {
        if (ShootCooldown <= 0 && Shooting)
        {
            ShootCooldown = ShootCooldownFrames;
            return true;
        }

        return false;
    }
}
