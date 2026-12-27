using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Collision;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Core.Player;

namespace TouhouTransfered.Core.Combat;

/// <summary>一面之内的 C 技能使用次数、持续状态和场上实体。</summary>
internal sealed partial class EquipmentActiveSkill
{
    private const int Fps = 60;
    private const int LongEffect = 10 * Fps;
    private const int StoneDuration = 2 * Fps;
    private const int LaserDuration = 3 * Fps;
    internal const double ShieldSize = 7, BalloonRadius = 13, OrbRadius = 26, RoseRadius = 9, MinionRadius = 8;
    internal const int OrbChargeFrames = LongEffect;

    private readonly PlayerState _player;
    private readonly BulletManager _bullets;
    private readonly BattleEffects _effects;
    private readonly Action<BossEntity> _onBossKill;
    private readonly Random _random;
    private int _messageFrames;
    private int _stoneFrames;
    private int _spiritFrames;
    private int _laserFrames;

    private readonly List<Shield> _shields = new();
    private readonly List<Balloon> _balloons = new();
    private readonly List<Minion> _minions = new();
    private readonly List<Burst> _bursts = new();
    public IReadOnlyList<Shield> Shields => _shields;
    public IReadOnlyList<Balloon> Balloons => _balloons;
    public IReadOnlyList<Minion> Minions => _minions;
    public IReadOnlyList<Burst> Bursts => _bursts;
    public Rose? Flower { get; private set; }
    public Orb? PowerOrb { get; private set; }

    public EquipmentActiveSkill(CSkillDef? definition, PlayerState player, BulletManager bullets,
        BattleEffects effects, Action<BossEntity> onBossKill, Random? random = null, int extraCharges = 0)
    {
        Definition = effects.ItemFree ? null : definition;
        _player = player;
        _bullets = bullets;
        _effects = effects;
        _onBossKill = onBossKill;
        _random = random ?? new Random();
        MaxCharges = Definition == null ? 0 : Definition.PerStage + Math.Max(0, extraCharges);
        Remaining = MaxCharges;
    }

    public CSkillDef? Definition { get; }
    public int MaxCharges { get; }
    public int Remaining { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public bool MovementLocked => _stoneFrames > 0;
    public bool SpiritActive => _spiritFrames > 0;
    public bool LaserActive => _laserFrames > 0;
    public double LaserReach => LaserMotion.Reach(LaserDuration - _laserFrames, LaserDuration, 12);
    public bool HasActiveEffect =>
        _stoneFrames > 0 || _spiritFrames > 0 || _laserFrames > 0
        || _shields.Count > 0 || _balloons.Count > 0 || _minions.Count > 0
        || _bursts.Count > 0 || Flower != null || PowerOrb != null
        || _effects.BadHealthTimer > 0;

    public bool TryActivate(BossEntity? boss)
    {
        if (Definition is not { } skill)
            return Reject("未装备 C 技能物品");
        if (Remaining <= 0)
            return Reject($"C 技能「{skill.Name}」本面已用完（{MaxCharges} 次）");
        if (!Cast(skill.Id, boss))
            return false;
        Remaining--;
        SetMessage($"C 技能「{skill.Name}」已释放（本面剩余 {Remaining} 次）");
        return true;
    }

    private bool Cast(string id, BossEntity? boss)
    {
        switch (id)
        {
            case "sword_of_bad_health":
                if (_player.Lives <= 1)
                    return Reject("残机不足，无法使用嗜血爆发");
                _player.Lives--;
                _effects.RecordLifeLoss();
                _effects.BadHealthTimer = LongEffect;
                return true;
            case "bonzos_staff":
                SpawnBalloons();
                return true;
            case "golem_sword":
                CancelAround(_player.X, _player.Y, PlayerState.GrazeRadius);
                return true;
            case "aspect_of_the_end":
            case "enderman_pet":
            case "enderman_pet_epic":
                var (dx, dy) = MoveDirection();
                PlacePlayer(_player.X + dx * 150, _player.Y + dy * 150);
                return true;
            case "tarantula_boots":
                return SpiderDash();
            case "end_stone_sword":
                _stoneFrames = StoneDuration;
                _player.Invincible = Math.Max(_player.Invincible, StoneDuration + 1);
                return true;
            case "wither_cloak_sword":
                if (_shields.Count > 0)
                    return Reject("凋零护盾已在场");
                for (int i = 0; i < 6; i++)
                    _shields.Add(new Shield(_player.X, _player.Y, i * Math.Tau / 6 + Between(-.2, .2)));
                return true;
            case "spirit_bow":
                _spiritFrames = LongEffect;
                foreach (BulletEntity shot in _bullets.PlayerBullets)
                    shot.Homing = true;
                return true;
            case "aspect_of_the_dragons":
                foreach (BulletEntity bullet in _bullets.EnemyBullets)
                    if (CanCancel(bullet) && bullet.Y < _player.Y + 30)
                        bullet.StartCancel();
                _bursts.Add(new Burst(_player.X, _player.Y, dragon: true));
                DamageBoss(boss, 4800);
                return true;
            case "flower_of_truth":
                if (Flower != null)
                    return Reject("玫瑰已在场");
                Flower = new Rose(_player.X, _player.Y - 12);
                return true;
            case "giants_sword":
                _bullets.CancelAllEnemyBullets();
                _bursts.Add(new Burst(boss?.X ?? BossEntity.AreaWidth / 2,
                    boss?.Y ?? BossEntity.AreaHeight * .35, dragon: false));
                if (boss != null)
                    DamageBoss(boss, boss.Hp * .5);
                return true;
            case "precursor_eye":
                _laserFrames = LaserDuration;
                return true;
            case "overflux_power_orb":
                if (boss == null)
                    return Reject("能量核心只能在 Boss 战中使用");
                if (PowerOrb != null)
                    return Reject("能量核心已在场");
                PowerOrb = new Orb(_player.X, _player.Y);
                return true;
            case "summoning_ring":
                _minions.Add(new Minion(_player.X - 22, _player.Y + 8, _random.Next(11), MinionColors[_random.Next(3)]));
                _minions.Add(new Minion(_player.X + 22, _player.Y + 8, _random.Next(11), MinionColors[_random.Next(3)]));
                return true;
            default:
                return false;
        }
    }

    public void Tick(BossEntity? boss)
    {
        if (_stoneFrames > 0)
            _stoneFrames--;
        if (_spiritFrames > 0)
            _spiritFrames--;
        if (_laserFrames > 0)
        {
            _laserFrames--;
            if (boss != null && Math.Abs(boss.X - _player.X) <= 22 && boss.Y < _player.Y)
                DamageBoss(boss, 20);
        }
        if (_messageFrames > 0 && --_messageFrames == 0)
            Message = string.Empty;

        foreach (Shield shield in _shields)
            shield.Step(_player);
        _shields.RemoveAll(static shield => shield.Frames < 0);
        foreach (Balloon balloon in _balloons)
            balloon.Step();
        _balloons.RemoveAll(static balloon => balloon.Frames <= 0);
        TickRose(boss);
        TickOrb();
        foreach (Minion minion in _minions)
            minion.Step(_bullets, boss);
        _minions.RemoveAll(static minion => minion.Frames <= 0);
        foreach (Burst burst in _bursts)
            burst.Step(_random);
        _bursts.RemoveAll(static burst => burst.Age > burst.Duration);
    }

    /// <summary>在友方伤害结算之后、自机被弹判定之前拦截敌弹。</summary>
    public void ResolveInterceptions()
    {
        if (Definition?.Id == "summoning_ring")
            ResolveSummonedShots();
        for (int i = 0; i < _shields.Count;)
        {
            Shield shield = _shields[i];
            BulletEntity? bullet = FirstBulletIn(shield.X, shield.Y, ShieldSize + 2);
            if (bullet == null)
            {
                i++;
                continue;
            }
            bullet.StartCancel();
            _shields.RemoveAt(i);
        }
        for (int i = 0; i < _balloons.Count;)
        {
            Balloon balloon = _balloons[i];
            if (FirstBulletIn(balloon.X, balloon.Y, BalloonRadius) == null)
            {
                i++;
                continue;
            }
            CancelAround(balloon.X, balloon.Y, 70);
            _balloons.RemoveAt(i);
        }
    }

    private void ResolveSummonedShots()
    {
        foreach (BulletEntity shot in _bullets.PlayerBullets)
        {
            if (!shot.Alive || shot.CancelTimer > 0 || !shot.CancelsEnemyBullets)
                continue;
            BulletEntity? enemy = FirstBulletIn(shot.X, shot.Y, Math.Max(4, shot.CollisionRadius));
            if (enemy != null)
            {
                enemy.StartCancel();
                shot.Alive = false;
            }
        }
    }

    private bool SpiderDash()
    {
        var (dx, dy) = MoveDirection();
        BulletEntity? target = null;
        double closest = double.PositiveInfinity;
        foreach (BulletEntity bullet in _bullets.EnemyBullets)
        {
            if (!CanCancel(bullet) || bullet.Harmless)
                continue;
            double x = bullet.X - _player.X, y = bullet.Y - _player.Y;
            double distance = x * x + y * y;
            if (x * dx + y * dy > 0 && distance < closest)
                (target, closest) = (bullet, distance);
        }
        if (target == null)
            return Reject("当前移动方向前方没有可清除的弹幕");
        target.StartCancel();
        PlacePlayer(target.X, target.Y);
        return true;
    }

    private (double X, double Y) MoveDirection()
    {
        double length = Math.Sqrt(_player.Vx * _player.Vx + _player.Vy * _player.Vy);
        return length > 0 ? (_player.Vx / length, _player.Vy / length) : (0, -1);
    }

    private void PlacePlayer(double x, double y)
    {
        _player.X = Math.Clamp(x, PlayerState.PlayLeft, PlayerState.PlayRight);
        _player.Y = Math.Clamp(y, PlayerState.PlayTop, PlayerState.PlayBottom);
    }

    private void SpawnBalloons()
    {
        double x = _player.X, y = _player.Y - 10;
        for (int i = 0; i < 3; i++)
        {
            double angle = Between(-Math.PI, Math.PI);
            var balloon = new Balloon(x, y, Math.Cos(angle) * 3.2, Math.Sin(angle) * 3.2, _random.Next(21));
            _balloons.Add(balloon);
            PlacePlayer(_player.X - balloon.Vx * 6, _player.Y - balloon.Vy * 6);
        }
    }

    private double Between(double low, double high) => low + (high - low) * _random.NextDouble();

    private void DamageBoss(BossEntity? boss, double amount)
    {
        if (boss is { Alive: true, CombatEnabled: true } && boss.TakeDamage(amount))
            _onBossKill(boss);
    }

    private static bool CanCancel(BulletEntity bullet) => bullet.Alive && bullet.CancelTimer <= 0;

    private BulletEntity? FirstBulletIn(double x, double y, double radius)
    {
        foreach (BulletEntity bullet in _bullets.EnemyBullets)
            if (CanCancel(bullet) && CollisionMath.CircleCircle(x, y, radius, bullet.X, bullet.Y, bullet.CollisionRadius))
                return bullet;
        return null;
    }

    private void CancelAround(double x, double y, double radius)
    {
        foreach (BulletEntity bullet in _bullets.EnemyBullets)
            if (CanCancel(bullet) && CollisionMath.CircleCircle(x, y, radius, bullet.X, bullet.Y, bullet.CollisionRadius))
                bullet.StartCancel();
    }

    private bool Reject(string message)
    {
        SetMessage(message);
        return false;
    }

    private void SetMessage(string message)
    {
        Message = message;
        _messageFrames = 80;
    }
}
