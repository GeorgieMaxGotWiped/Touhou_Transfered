using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Battle;
using TouhouTransfered.Game.Rendering;

namespace TouhouTransfered.Game.Bench;

/// <summary>
/// 自机试玩场景：一面四层滚动背景 + 自机 + 自机弹 + 靶子。
///
/// C3 之后这里跑的是**完整的碰撞结算**（和正式关卡同一个 CollisionSystem）：
/// 自机弹打靶子会掉血、击破、爆炸箭清弹；敌弹打中自机会掉无敌帧；
/// 低速贴身会有擦弹计数。
///
/// 画面同步与正式关卡共用 BattleView（C6 之后抽取），这里只剩「造靶子」与计数。
/// </summary>
public sealed class BattleDemoState : IGameState
{
    private readonly GameRoot _root;
    private readonly BattleView _view;

    private PlayerState _player = new(288, 560);

    // 敌弹、自机弹共用一个管理器：碰撞结算要求两类弹在同一份名单里
    private readonly BulletManager _manager = new();
    private readonly PlayerShotEmitter _shotEmitter = new(PlayerShotSpec.Get("mage"));
    private readonly CollisionSystem _collision = new();

    private readonly Core.Enemy.EnemyManager _enemies = new();
    private Core.Boss.BossEntity? _boss;
    private int _waveRound;

    private int _grazeTotal;
    private int _hitsTaken;
    private int _kills;
    private int _blink;

    public BattleDemoState(GameRoot root)
    {
        _root = root;
        _view = new BattleView(root);
    }

    public void Enter()
    {
        _view.Attach();
        _view.SetupBackground(Battle.StagePlan.Stage1Layers(), catacombsStage: 1);
        _view.SetPlayer(PlayerCharacters.Get("mage"));

        _player = new PlayerState(288, 560) { Power = 400 };

        if (_root.BossDemo)
            BuildBoss();
        else
            BuildStageWaves();
        if (_root.SpawnDemoBullets)
            SpawnDemoBullets();

        _view.UpdatePlayer(_player, 0);
        UpdateStatus();
    }

    public void Exit()
    {
        _view.Detach();
        _enemies.Reset();
        _boss = null;
        _manager.EnemyBullets.Clear();
        _manager.PlayerBullets.Clear();
    }

    public void Pause() { }
    public void Resume() { }

    public void Update(double dt)
    {
        InputService input = _root.Input;
        _player.HandleInput(new PlayerInput
        {
            Left = input.IsDown(Key.Left) || input.IsDown(Key.A),
            Right = input.IsDown(Key.Right) || input.IsDown(Key.D),
            Up = input.IsDown(Key.Up) || input.IsDown(Key.W),
            Down = input.IsDown(Key.Down) || input.IsDown(Key.S),
            Focus = input.IsDown(Key.Shift),
            Shoot = _root.AutoShoot || input.IsDown(Key.Z) || input.IsDown(Key.Space),
        });
        _player.Step();

        _view.AdvanceBackground(dt);

        // 源版顺序：先推进弹，再生成新弹，最后结算碰撞
        _manager.Update(dt, _player.X, _player.Y);
        UpdateShooting();
        // 源版顺序：子弹先推进，再让敌人跑一帧（它们这帧发的弹下一帧才动）
        if (_boss != null)
        {
            _boss.Update(dt, _manager, _player.X, _player.Y);
            _boss.TickBanner();          // 源版在 draw 里推进横幅，这里显式推
            _view.RefreshBoss(_boss);
        }
        else
        {
            _enemies.Update(dt, _manager, _player.X, _player.Y);
        }

        ResolveCollisions();
        FeedCombatFx();
        _view.SyncBullets(_manager);
        _view.SyncEnemies(_enemies);
        _view.UpdatePlayer(_player, _blink);
        // CombatFx 不再自走 _Process（与正式关卡同一套被动驱动），演示场景也要喂帧
        _view.TickCombatFx(dt);

        // 一轮打空 → 从头再来（真关卡的时间轴在 StagePlan，不在这里）
        if (_boss == null && _enemies.IsCleared() && _enemies.StageTime > 60)
            BuildStageWaves();

        if (_blink > 0)
            _blink--;

        UpdateStatus();
    }

    /// <summary>试玩：Z/Space 开火（四机体弹幕差分已在 C2 对拍过，这里用魔法使演示）。</summary>
    private void UpdateShooting()
    {
        _shotEmitter.TickCadence();
        if (_player.CanShoot())
        {
            _shotEmitter.Fire(_manager, new PlayerShotContext
            {
                PlayerX = _player.X,
                PlayerY = _player.Y,
                Power = _player.Power,
                Focused = _player.Focused,
            });
        }
    }

    private void ResolveCollisions()
    {
        _collision.Frame++;
        _collision.ClearEvents();

        List<ICombatTarget> targets = _enemies.GetCombatTargets();
        if (_boss is { Alive: true })
            targets.Add(_boss);

        _collision.ResolvePlayerBullets(_manager, targets, null, target =>
        {
            if (target is Core.Enemy.EnemyEntity || target is Core.Boss.BossEntity)
            {
                _kills++;
                _view.SpawnDeathFx(target);
            }
        });
        BulletEntity? hit = _collision.ResolvePlayerHit(_manager, _player);
        if (hit != null && _player.Hit())
        {
            _hitsTaken++;
            _blink = 60;
        }

        _grazeTotal += _collision.ResolveGraze(_manager, _player);
    }

    /// <summary>与 StageState.FeedCombatFx 相同：清弹涟漪 + 命中火花，取完即清。</summary>
    private void FeedCombatFx()
    {
        CombatFx? fx = _view.CombatFx;
        if (fx == null)
            return;

        List<ClearFxEvent> clears = _manager.ClearFx;
        for (int i = 0; i < clears.Count; i++)
            fx.AddClear(clears[i]);
        clears.Clear();

        List<HitFxEvent> hits = _collision.HitFx;
        for (int i = 0; i < hits.Count; i++)
            fx.AddHit(hits[i]);
    }

    /// <summary>
    /// 演示用道中波次：妖精列 → 左右夹击 → 守卫 → 灵体。
    /// 打空一轮就从头再来，方便长时间试玩。真正的关卡时间轴见 StagePlan。
    /// </summary>
    private void BuildStageWaves()
    {
        _enemies.Reset();
        _waveRound++;

        _enemies.AddTimedWave(1, new Core.Enemy.EnemyWave(new Core.Enemy.EnemyEntity[]
        {
            new Core.Enemy.FairyEnemy(150.0, -20.0),
            new Core.Enemy.FairyEnemy(288.0, -46.0),
            new Core.Enemy.FairyEnemy(426.0, -20.0),
        }));

        _enemies.AddTimedWave(300, new Core.Enemy.EnemyWave(new Core.Enemy.EnemyEntity[]
        {
            new Core.Enemy.FairyVolleyEnemy(-30.0, 90.0, 0, side: "left"),
            new Core.Enemy.FairyVolleyEnemy(-30.0, 120.0, 1, side: "left"),
            new Core.Enemy.FairyVolleyEnemy(606.0, 90.0, 2, side: "right"),
            new Core.Enemy.FairyVolleyEnemy(606.0, 120.0, 3, side: "right"),
        }));

        _enemies.AddTimedWave(620, new Core.Enemy.EnemyWave(new Core.Enemy.EnemyEntity[]
        {
            new Core.Enemy.GuardEnemy(288.0, -30.0, 1),
        }));

        _enemies.AddTimedWave(900, new Core.Enemy.EnemyWave(new Core.Enemy.EnemyEntity[]
        {
            new Core.Enemy.SpiritEnemy(180.0, -20.0),
            new Core.Enemy.SpiritEnemy(400.0, -20.0),
        }));
    }

    /// <summary>一面道中 Boss：Arachne + 罠符「Luxurious Spool」（源版 stage1 的原配置）。</summary>
    private void BuildBoss()
    {
        _enemies.Reset();

        var boss = new Core.Boss.BossEntity("Arachne", 2400.0, Core.Boss.BossEntity.AreaWidth / 2.0,
                                            -40.0, 22.0)
        {
            SpellByHpOnly = true,
            SpellResistance = 0.5,
            NonSpellLevel = 1,
            Color = new Core.Bullets.BulletColor(192, 64, 255),
        };
        boss.MoveTo(Core.Boss.BossEntity.AreaWidth / 2.0, 110.0);
        boss.AddSpellCard(new Core.Boss.SpellCard("罠符「Luxurious Spool」",
                                                 Core.Boss.ArachneSpells.LuxuriousSpool,
                                                 hpThreshold: 1.0 / 3.0));
        _boss = boss;

        // size * 2 * sprite_scale
        _view.BindBoss(boss, "sprites/bosses/new/Arachne.png", 22.0 * 2.0 * 2.2);
    }

    /// <summary>演示用弹幕环：36 颗，覆盖螺旋、加速、追踪三种运动。</summary>
    private void SpawnDemoBullets()
    {
        string[] slots = { "g01_00", "g01_02", "g03_00", "g03_04" };

        for (int i = 0; i < 36; i++)
        {
            double angle = i * Math.PI * 2.0 / 36.0;
            var entity = new BulletEntity(
                200 + Math.Cos(angle) * 40, 260 + Math.Sin(angle) * 40,
                Math.Cos(angle) * 1.2, Math.Sin(angle) * 1.2)
            {
                TurnRate = 0.012,
                Accel = 0.02,
                Lifetime = 100000,
            };

            _view.SetSlot(entity, slots[i % slots.Length]);
            _manager.AddEnemyBullet(entity);
        }
    }

    private void UpdateStatus()
    {
        string invincible = _player.CanBeHit() ? string.Empty : $"   无敌 {_player.Invincible}";
        _root.ExtraStatus = new[]
        {
            "自机试玩：方向键/WASD 移动，Shift 低速（显示判定点），Z/Space 开火",
            $"位置 ({_player.X:0.0}, {_player.Y:0.0})   判定 {PlayerState.DefaultHitboxRadius}   " +
            $"擦弹 {_grazeTotal}   被弹 {_hitsTaken}   击破 {_kills}{invincible}",
            _boss != null
                ? $"Boss：{_boss.Phase}  血量 {_boss.Hp:0}/{_boss.MaxHp:0}   " +
                  $"符卡 {_boss.CurrentSpellIndex}/{_boss.SpellCards.Count}   " +
                  $"敌弹 {_manager.EnemyAlive}   击破 {_kills}"
                : $"场上：敌机 {_enemies.GetActiveEnemies().Count}   敌弹 {_manager.EnemyAlive}   " +
                  $"自机弹 {_manager.PlayerAlive}   射线 {_view.RaysOnScreen}   第 {_waveRound} 轮",
        };
    }
}
