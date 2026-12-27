using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Dialogue;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;
using TouhouTransfered.Core.State;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Rendering;

namespace TouhouTransfered.Game.Battle;

/// <summary>
/// 正式战斗状态 —— 从「选人 → 难度 → 出发」进来的一局。
///
/// 这一层只做三件事：
///   1) 按本局的机体与难度装配战场（自机速度、自机弹、残机符卡）；
///   2) 每帧按源版的顺序推进：自机 → 弹幕 → 开火 → 敌人/Boss → 碰撞；
///   3) 处理一局的收尾：Miss 扣残机、Bomb 清弹、暂停、通关 / GameOver 回主菜单。
///
/// 道中编排在 StagePlan（C6 会填成完整时间轴）；画面同步在 BattleView。
/// 关卡内的道具掉落、对话、符卡演出、结算界面仍属欠账（M3 / C6）。
/// </summary>
public sealed class StageState : IGameState
{
    /// <summary>源版开局位置：战斗区中轴、判定点在下方。</summary>
    private const double StartX = 288.0;
    // 源版 Player(cfg.BATTLE_AREA_WIDTH/2, cfg.BATTLE_AREA_HEIGHT - 80) = (288, 590)
    private const double StartY = 590.0;

    private readonly GameRoot _root;
    private readonly StagePlan _plan;
    private readonly PracticeInfo? _practice;
    private PracticeAttempt? _recording;

    public RunState Run { get; }
    public PlayerState Player => _player;
    public EnemyManager Enemies => _enemies;
    public BulletManager Bullets => _manager;
    public BossEntity? Boss => _boss;
    internal TrainingTarget? DebugTarget => _boss as TrainingTarget;
    private bool IsDebugRange => _plan.Timeline.StageNum == 0;
    private BossEntity? ActiveLastSpell => _boss?.IsLastSpellActive() == true ? _boss : null;
    internal bool ShowLastSpellBombWarning => _bombBlockedFrames > 0 && ActiveLastSpell != null;

    /// <summary>符卡练习上下文；正式关卡为 null。</summary>
    public PracticeInfo? PracticeInfo => _practice;
    public bool PracticeDone => _practiceDone;
    public int PracticeDoneTimer => _practiceDoneTimer;

    /// <summary>暂停菜单「放弃」的说明行（源版 practice 时换成返回练习选择）。</summary>
    public string AbandonHint => _practice != null ? "放弃并返回符卡练习选择" : "放弃本局并返回主菜单";

    public int Kills => _kills;
    public int Hits => _hits;
    public bool Paused => _paused;
    internal bool DialogueActive => _dialogue != null;
    public bool Cleared => _cleared;
    public bool GameOver => _gameOver;

    /// <summary>暂停菜单的选中项：0 = 继续，1 = 放弃（源版 pause_choice）。</summary>
    public int PauseSelected => _pauseSelected;

    /// <summary>通关 / 结束画面出现的帧数，用来做「至少停留半秒再接受确认」。</summary>
    public int EndFrames => _endFrames;
    public string StageName => _plan.Name;
    public string StageSubtitle => _plan.Subtitle;
    internal string? StageTitle => _practice != null ? null : _plan.Timeline.StageNum switch
    {
        1 when _director?.Phase == StagePhase.Intro && _plan.Timeline.MidBossFrame == StageCatalog.MidBossAppearFrame
            => "titles/stage1.png",
        2 when _director?.Phase == StagePhase.Intro && _plan.Timeline.MidBossFrame == StageCatalog2.MidBossAppearFrame
            => "titles/stage2.png",
        3 when _director?.Phase == StagePhase.Intro && _plan.Timeline.MidBossFrame == StageCatalog3.MidBossAppearFrame
            => "titles/stage3.png",
        4 when _director?.Phase == StagePhase.Intro && _plan.Timeline.MidBossFrame == StageCatalog4.ScarfFrame
            => "titles/stage4.png",
        5 when _plan.Timeline.FirstEncounter == 0 => "titles/stage5.png",
        6 when _stage6Approach != null && _plan.Stage6TimeOffset == 0 => "titles/stage6.png",
        StageCatalogEx.Number when _plan.Timeline.FirstEncounter == 0 => "titles/stage_ex.png",
        _ => null,
    };
    internal string? StageBgmTitle => _practice != null || _director?.Phase != StagePhase.Intro ? null : _plan.Timeline.StageNum switch
    {
        1 when _plan.Timeline.MidBossFrame == StageCatalog.MidBossAppearFrame => "titles/stage1_bgm.png",
        2 when _plan.Timeline.MidBossFrame == StageCatalog2.MidBossAppearFrame => "titles/stage2_bgm.png",
        3 when _plan.Timeline.MidBossFrame == StageCatalog3.MidBossAppearFrame => "titles/stage3_bgm.png",
        4 when _plan.Timeline.MidBossFrame == StageCatalog4.ScarfFrame => "titles/stage4_bgm.png",
        _ => null,
    };
    internal string? BossBgmTitle => _practice != null ? null : _plan.Timeline.StageNum switch
    {
        1 => "titles/stage1_boss_bgm.png",
        2 => "titles/stage2_boss_bgm.png",
        3 => "titles/stage3_boss_bgm.png",
        4 => "titles/stage4_boss_bgm.png",
        _ => null,
    };
    internal int BossBgmTitleFrame { get; private set; } = -1;
    internal bool UsesDelayedStageTitle => _plan.Timeline.StageNum is 1 or 2 or 3 or 4;
    public string PhaseText => _director?.Phase switch
    {
        StagePhase.MidBoss => "道中 Boss",
        StagePhase.PostMidBoss => "道中",
        StagePhase.Boss when _bossIsMid => "道中 Boss",
        StagePhase.Boss => "关底 Boss",
        StagePhase.Cleared => "通关",
        _ => "道中",
    };

    public int RaysOnScreen => _view.RaysOnScreen;
    public int EnemyBullets => _manager.EnemyAlive;
    public int PlayerBullets => _manager.PlayerAlive;
    public int StageFrame => _director?.Frame ?? (IsDebugRange ? _tick : 0);

    private readonly BattleView _view;
    private Stage6Approach? _stage6Approach;
    private int Stage6Frame => StageFrame + _plan.Stage6TimeOffset;

    internal (string Text, float Opacity)? Stage6Banner
    {
        get
        {
            if (_stage6Approach == null)
                return null;
            int frame = Stage6Frame;
            int start;
            string text;
            if (frame >= StageCatalog6.FinalDefense)
                (start, text) = (StageCatalog6.FinalDefense, "王座前的最后防线");
            else if (frame >= StageCatalog6.Fortress)
                (start, text) = (StageCatalog6.Fortress, "凋零要塞");
            else if (frame >= StageCatalog6.MarchEnd)
                (start, text) = (StageCatalog6.MarchEnd, "Kaeman 的注视");
            else
                return null;

            int age = frame - start;
            return age >= 170 ? null : (text, Math.Clamp(Math.Min(age / 15f, (170 - age) / 30f), 0, 1));
        }
    }
    private readonly BulletManager _manager = new();
    private readonly CollisionSystem _collision = new();
    private readonly EnemyManager _enemies = new();

    private PlayerShotEmitter _shot;
    private PlayerState _player = new(StartX, StartY);
    private StageHud _hud = null!;
    private PlayerFxLayer? _playerFx;
    internal int DebugHitFrames => _playerFx?.DebugHitFrames ?? 0;

    private BossEntity? _boss;
    private StageDirector? _director;
    private UI.DialogueOverlay? _dialogue;
    private bool _dialogueIsPre;
    private bool _dialogueResumesBoss;
    private bool _revivalDialogueStarted;
    private bool _practiceRestarting;
    private int _blink;
    private int _kills;
    private int _hits;
    private int _bombBlockedFrames;
    private int? _prevBossCountdown;
    private bool _bossEscapeSfxPlayed;

    // --- S-01 掉落（源版 pickup.py）---
    private readonly List<Pickup> _powerItems = new();
    private readonly List<Pickup> _bonusItems = new();
    private Rendering.PickupView? _pickupView;
    private bool _bossDropsDone;
    /// <summary>掉落点抖动的随机源（源版 random.uniform(-14,14)，这里固定种子便于复现）。</summary>
    private readonly System.Random _dropRng = new(20261108);
    /// <summary>装备掉落落点抖动（独立随机源，不打乱掉落表的掷骰序列）。</summary>
    private readonly System.Random _equipDropRng = new(20261213);
    /// <summary>
    /// 本关的装备被动效果（源版 `self.item_effects` 的运行时形态：聚合值 + 关卡内累计）。
    /// 未携带物品 / Ex 面时是 <see cref="BattleEffects.None"/>，全部加成为中性值。
    /// </summary>
    private BattleEffects _fx = BattleEffects.None();
    internal BattleEffects BattleFx => _fx;
    internal PlayerShotEmitter Shot => _shot;
    private CharacterAbilityState _abilities = null!;
    internal CharacterAbilityState Abilities => _abilities;
    private BossEntity? _prevBoss;
    private BossPhase? _prevBossPhase;
    private int _prevBossSpellIndex;
    private SpellCard? _prevBossSpell;
    private bool _spellCardClean;
    internal bool SpellCardClean => _spellCardClean;
    private EquipmentActiveSkill? _activeSkill;
    private EquipmentSkillView? _skillView;
    internal EquipmentActiveSkill? ActiveSkill => _activeSkill;

    /// <summary>当前 Boss 是不是道中 Boss（源版 `stage.mid_boss`）：击破结算按它分档。</summary>
    private bool _bossIsMid;
    private Action? _afterRushDialogue;

    private PlayerSpellCard? _spell;
    private BombCardView? _cardView;
    private StageSpellHost? _spellHost;
    private BombFeedback? _bombFeedback;
    /// <summary>震屏随机偏移（纯演出，不进对拍口径）。</summary>
    private readonly System.Random _shakeRng = new();

    /// <summary>被弹三种「概率豁免」的掷骰源（源版用全局 random）。</summary>
    private readonly System.Random _hitRng = new();

    /// <summary>物品掉落掷骰（源版 `item_manager.roll_drops`）。</summary>
    private ItemDropTable? _drops;

    /// <summary>
    /// 掉落弹窗的一项（源版 `item_popups` 里的 dict）。Timer 每帧 +1，
    /// 超过 180 帧删除；最后 30 帧由 HUD 淡出。
    /// </summary>
    public sealed class ItemPopup
    {
        public ItemPopup(ItemDef item) => Item = item;

        public ItemDef Item { get; }
        public int Timer;
    }

    private readonly List<ItemPopup> _itemPopups = new();

    /// <summary>右侧面板底部的掉落弹窗队列（源版 `self.item_popups`）。</summary>
    public IReadOnlyList<ItemPopup> ItemPopups => _itemPopups;

    /// <summary>源版 DEATHBOMB_WINDOW_FRAMES：中弹后 24 帧内可以放决死 Bomb。</summary>
    private const int DeathWindowFrames = 24;

    private int _deathWindow;
    private int _sadanPhaseDialogueSeen;
    private int _tick;
    private bool _paused;
    private int _pauseSelected;
    private bool _cleared;
    private bool _gameOver;
    private int _endFrames;

    // --- 符卡练习（源版 practice_info / practice_done）---
    private bool _practiceDone;
    private int _practiceDoneTimer;

    /// <summary>
    /// 已登记击破的目标（源版 `_death_fx_started` 那类一次性守卫）。
    /// 击破可能从三条路径进来：自机弹、自机符卡、超时 / Last Spell 强制结束，
    /// 没有这张表就会重复起演出、重复加击破数。
    /// </summary>
    private readonly HashSet<ICombatTarget> _killed =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>每帧重建的碰撞目标列表（源版 `stage.get_active_enemies()`）。</summary>
    private readonly List<ICombatTarget> _combatTargets = new();

    /// <summary>符卡横幅上升沿（源版 `_prev_spell_banner_active`，用于播 cardget）。</summary>
    private bool _prevSpellBannerActive;

    public StageState(GameRoot root, RunState run, StagePlan? plan = null, int shiftFrames = 0,
                      PracticeInfo? practice = null)
    {
        _root = root;
        Run = run;
        _practice = practice;
        _plan = plan ?? (practice != null
            ? StagePlan.ForPractice(practice)
            : StagePlan.Stage1(shiftFrames));
        _manager.DeferScreenCancel = _plan.Timeline.StageNum is 3 or 4 or 5 or 6 or StageCatalogEx.Number;
        _view = new BattleView(root);
        _shot = new PlayerShotEmitter(PlayerShotSpec.Get(run.Character.Key));
        _hud = new StageHud(root, this);
    }

    // --- 生命周期 ---

    public void Enter()
    {
        _view.Attach();
        _view.SetupBackground(_plan.Layers, _plan.Layers2, _plan.BackgroundDarkness,
            catacombsStage: _plan.Timeline.StageNum);
        // 练习 / 直进关底 Boss 时直接显示相应的场景。
        if (_practice is { StageNum: 5 })
            _view.SetStage5Encounter(_practice.BossName, 0f);
        else if (_plan.Timeline.StageNum == 5 && _plan.Timeline.BossRush.Length > 0)
        {
            int first = Math.Clamp(_plan.Timeline.FirstEncounter, 0, _plan.Timeline.BossRush.Length - 1);
            _view.SetStage5Encounter(_plan.Timeline.BossRush[first].Name, 0f);
        }
        else if (_plan.StartOnSecondBackground)
            _view.TransitionBackground(0f);
        _view.SetPlayer(Run.Character);

        if (_practice != null)
        {
            Run.Power = RunState.FullPower;
            if (_root.PracticeLog.Enabled)
                _recording = new(_practice, Run.Character.Key, _root.Config.BossArt, Run.Power,
                    _root.Invincible, _root.AutoShoot, _root.ForceFocus);
        }
        else if (_plan.Timeline.StageNum == 4)
            // 第四面的首次进入和重试都用满火力，命令行仍可指定测试火力。
            Run.Power = _root.PowerOverride >= 0 ? _root.PowerOverride : RunState.FullPower;

        _player = new PlayerState(StartX, StartY,
                                  Run.Character.SpeedNormal, Run.Character.SpeedFocused)
        {
            Power = Run.Power,
            Lives = Run.Lives,
            Bombs = Run.Bombs,
        };

        // 源版 PlayingState.__init__：按本面聚合装备效果（Ex 面 items_disabled → 空效果），
        // 判定点乘 hitbox_scale，再走关卡开始加成（Goldor's Helmet / Storm's Leggings）。
        _abilities = new CharacterAbilityState(Run.Character.Key);
        _fx = new BattleEffects(Run.Effects, _plan.Timeline.StageNum, itemFree: Run.Extra, characterKey: Run.Character.Key);
        _fx.ResetForStage();
        _player.HitboxRadius = _fx.HitboxRadius;
        ApplyStageStartBonus();
        if (!Run.Extra && _practice == null && !IsDebugRange)
        {
            string? skillId = Run.Inventory?.GetCSkillEquippedId();
            CSkillDef? skill = skillId == null ? null : ItemData.Catalog.CSkills.GetValueOrDefault(skillId);
            int extraCharges = Run.Character.Key == "mage" ? CharacterAbilityState.MageExtraCSkillCharges : 0;
            _activeSkill = new EquipmentActiveSkill(skill, _player, _manager, _fx, RegisterKill, extraCharges: extraCharges);
            if (skill != null)
            {
                _skillView = new EquipmentSkillView(_activeSkill, _player) { Name = "EquipmentSkillView", ZIndex = 4 };
                _view.Root?.AddChild(_skillView);
            }
        }

        // 冒烟 / 截图用：把这一关实际生效的效果打成一行，省得靠肉眼猜装备有没有吃上
        GD.Print($"[Effects] 判定 {_player.HitboxRadius:0.###} | 伤害 +{_fx.DamagePct:0.##}% | " +
                 $"Bomb ×{_fx.BombDamageMult:0.##} | 掉落 ×{_fx.DropRateMult:0.##}/×{_fx.EpicDropRateMult:0.##} | " +
                 $"金币 ×{_fx.CoinValueMult:0.##} | 每 50 杀 B+{(int)_fx.Num("kill50_bombs")} 命+{(int)_fx.Num("kill50_lives")} | " +
                 $"起始 命+{_fx.StageStartBonus().Lives} B+{_fx.StageStartBonus().Bombs}");

        BulletEntity.GlobalSizeScale = 1.0;
        _enemies.Reset();
        // 时间轴已经在 StageCatalog 里按 --stage-jump 平移过，阶段机从第 0 帧起算
        if (IsDebugRange)
            _boss = new TrainingTarget(TrainingTarget.DefaultSizeIndex);
        else
        {
            _director = new StageDirector(_plan.Timeline);
            _director.Start(_enemies);
        }
        if (_plan.Timeline.StageNum == 6 && _plan.Timeline.WaitForIntroClear)
        {
            _stage6Approach = new Stage6Approach();
            if (_plan.Stage6TimeOffset >= StageCatalog6.Fortress)
            {
                _view.RampBackgroundSpeed(2.2, 0);
                _view.RaiseCatacombsCamera(70, 0);
            }
        }

        _playerFx = new PlayerFxLayer(_root, Run.Character);
        _root.UiLayer.AddChild(_playerFx);
        if (_practice == null)
            _playerFx.ShowPocLine(180);

        // Bomb 卡（符卡）的画面层：三张卡的实际效果都画在这一层
        _spellHost = new StageSpellHost(this);
        _cardView = new BombCardView(_root);
        _root.UiLayer.AddChild(_cardView);

        // 掉落物（红 Power 方块 / 奖励）：挂在战斗区里，跟着渲染倍率一起栅格化
        _pickupView = new Rendering.PickupView();
        _view.Root?.AddChild(_pickupView);

        _root.UiLayer.AddChild(_hud);
        _hud.QueueRedraw();

        if (IsDebugRange)
        {
            _root.Audio.StopMusic();
        }
        else if (_practice is { StageNum: StageCatalogEx.Number, MidBoss: true })
        {
            _root.Audio.StopMusic();
            _root.Audio.PlayMusic(StageCatalogEx.WizardmanMusic);
        }
        else if (_practice != null)
        {
            StartBossMusic();
        }
        else
        {
            _root.Audio.StopMusic();
            StageTimeline timeline = _plan.Timeline;
            if (timeline.BgmLoop is { } loop)
                _root.Audio.PlayMusicSequence(timeline.Bgm, loop);
            else
                _root.Audio.PlayMusic(timeline.Bgm);
        }

        UpdateStatus();

        if (_root.StartPaused)
        {
            _paused = true;
            _pauseSelected = 0;
            _root.Audio.PauseMusic();
        }

        // 截图 / 冒烟用：直接摆到通关或残机耗尽的结算画面
        if (_root.StartCleared)
            BeginCleared();
        else if (_root.StartGameOver)
        {
            _gameOver = true;
            _endFrames = 0;
        }
    }

    public void Exit()
    {
        SavePracticeAttempt();
        _playerFx?.QueueFree();
        _playerFx = null;
        _pickupView?.QueueFree();
        _pickupView = null;
        _powerItems.Clear();
        _bonusItems.Clear();
        _cardView?.QueueFree();
        _cardView = null;
        _spell = null;
        _spellHost = null;
        _bombFeedback = null;
        _dialogue?.QueueFree();
        _dialogue = null;
        _hud.QueueFree();
        _view.Detach();
        _activeSkill = null;
        _skillView = null;
        _manager.EnemyBullets.Clear();
        _manager.PlayerBullets.Clear();
        _enemies.Reset();
        _boss = null;
        _root.ExtraStatus = null;
        _root.Audio.StopMusic();
    }

    public void Pause() { }
    public void Resume() { }

    // --- 每帧 ---

    public void Update(double dt)
    {
        if (IsDebugRange && HandleDebugRangeInput())
            return;

        // Bomb 演出推进（源版 `_update_battle_shake` 在 update 的最顶上，
        // menu.py:1759 —— 在暂停分支之前就调了，所以暂停时震屏也会收干净，
        // 不会停在某一帧的位移上）。早先这一步排在暂停判断之后，暂停就会卡住抖动。
        TickBombFeedback();
        TickItemPopups();

        // 符卡练习：结符后停在结算画面（源版 _update_practice 的 practice_done 分支）
        if (_practiceDone)
        {
            TickPracticeEnd();
            return;
        }

        // 练习模式的 Backspace：直接返回符卡选择（源版 _update_practice）
        if (_practice != null && !_paused && _root.Input.IsJustPressed(Key.Backspace))
        {
            BackToPracticeSelect();
            return;
        }

        // 通关 / 残机耗尽：画面停在结算，等玩家按确认键（源版不再自动跳转）
        if (_cleared || _gameOver)
        {
            TickEnding(dt);
            return;
        }

        // 对话：**不冻结玩法**。源版 menu.py:1895 的注释就是
        // 「对话：不冻结玩法，弹幕与玩家的运动/攻击继续推进」，
        // 对话只是在最上面推进自己的打字机与立绘过渡。
        bool dialogueWasActive = _dialogue != null;
        if (_dialogue != null)
        {
            if (!TrySkipToSadanSpell() && !TrySkipToKaemanSpell())
            {
                _dialogue.Tick(dt);
                _dialogue.QueueRedraw();
                if (_dialogue.Finished)
                    EndDialogue();
            }
        }

        // 暂停：对话期间 ESC 用于跳过对话，不触发暂停（源版 menu.py:1921-1929）
        Stage5Spells.TerminalState? terminal = _boss?.Stage5Pattern as Stage5Spells.TerminalState;
        bool terminalWasLocked = !_paused && terminal?.InputLocked == true;
        if (terminalWasLocked && terminal?.Puzzle is { } puzzle)
            ReadTerminalInput(terminal, puzzle);
        if (HandlePause(dialogueWasActive || terminalWasLocked))
            return;

        if (_bombBlockedFrames > 0)
            _bombBlockedFrames--;
        _playerFx?.TickDebugHit();

        // 输入只记录，不移动 —— 决死窗口里源版也是「读了输入但不 update 自机」
        ReadInput(out PlayerInput input);
        if (terminalWasLocked)
            input = default;
        _player.HandleInput(input, _fx.SpeedMultiplier(input.Focus, EnemyBulletNearGraze()));

        // 截图 / 冒烟：到指定帧自动放 Bomb 或模拟中弹
        _tick++;
        if (_root.BombAtFrame > 0 && _tick == _root.BombAtFrame)
        {
            _player.SpellInvincible = false;
            TryUseBomb();
        }
        if (_root.HitAtFrame > 0 && _tick == _root.HitAtFrame)
            OnPlayerHit();
        if (_practiceRestarting)
            return;

        if (!terminalWasLocked && _deathWindow <= 0 && _activeSkill != null &&
            (_root.Input.IsJustPressed(Key.C) || _root.CSkillAtFrame == _tick))
        {
            if (_activeSkill.TryActivate(ActiveSkillBoss))
                _spellCardClean = false;
            Run.Lives = _player.Lives;
        }
        if (_activeSkill?.MovementLocked == true)
            _player.StopMovement();

        // Bomb / Spirit Bow：决死窗口内按 X 优先决死 Bomb；持有 Thorn 灵弓时按 X 发射灵箭（不消耗 Bomb）
        if (input.Bomb)
        {
            if (_deathWindow <= 0 && Stage5Spells.TryFireSpiritBow(_boss, _player.X, _player.Y))
                _root.Audio.PlaySfx("cardget", 0.55);
            else
                TryUseBomb();
        }

        // 决死 Bomb 窗口：类似子弹时间，冻结弹幕与动作，只保留 Bomb 输入和倒计时。
        // 源版 menu.py:2009-2014 —— 递减后无论是否死亡都 `return`，
        // 也就是说这 24 帧里自机 / 弹幕 / 敌机 / 掉落物全部停住。
        if (_deathWindow > 0)
        {
            TickDeathWindow();
            _playerFx?.SetBarrierFrames(_deathWindow);
            _view.UpdatePlayer(_player, _blink, syncOptions: false);   // 只刷一下位置，不推进任何逻辑
            SyncPlayerOptions(advanceAnimation: false);
            _hud.QueueRedraw();
            return;
        }

        double previousPlayerY = _player.Y;
        _player.Step();
        if (_boss?.Stage6Pattern is Stage6Spells.SlashState { Displacement: { } displacement })
        {
            _player.X = Math.Clamp(displacement.X, 0, StageCatalog.AreaWidth);
            _player.Y = Math.Clamp(displacement.Y, 0, BossEntity.AreaHeight);
        }
        if (terminal != null)
        {
            if (terminal.Teleport is { } target)
            {
                (_player.X, _player.Y) = target;
                terminal.Teleport = null;
            }
            else if (!terminal.InputLocked)
            {
                (_player.X, _player.Y) = Stage5Spells.ConstrainToCorridor(terminal, _player.X, _player.Y, previousPlayerY);
            }
        }

        // 自机符卡：源版在 Bomb 输入之后、自机 update 之前推进一帧
        TickSpell();

        // 掉落物推进与拾取（收点线全额锁定吸取 + 低速近身磁吸 + 满火消弹）
        UpdatePickups();
        _playerFx?.TickPowerFx();

        _view.AdvanceBackground(dt);
        if (BossBgmTitleFrame is >= 0 and < 260)
            BossBgmTitleFrame++;

        // 源版顺序：先推进弹，再生成新弹，再让敌人跑一帧，最后结算碰撞
        _manager.Update(dt, _player.X, _player.Y);
        BattleRules.Shoot(_manager, _player, _shot, _fx, _abilities, _activeSkill?.SpiritActive == true);

        // 源版 `_apply_graze_slow`（Scarf's Studies）与 Frozen Blaze 冰焰光环减速
        if (_spell is not AbsoluteZeroCard { FreezeActive: true })
        {
            double fbSlow = _abilities.IsFrozenBlaze ? CharacterAbilityState.FbAuraSlowPct : 0.0;
            _fx.ApplySlowAura(_manager, _player.X, _player.Y, PlayerState.GrazeRadius,
                              _player.Focused, _abilities.AuraRadius, fbSlow);
        }

        // 追踪弹自动转向（源版 menu.py:2048，紧跟子弹推进）
        BattleRules.Home(_manager, BuildCombatTargets());
        _fx.TickTimers();
        double auraBurn = _abilities.Tick(_player.Focused, _player.Power);
        if (auraBurn > 0.0)
            ApplyAuraBurn(auraBurn);
        if (_activeSkill != null)
        {
            _activeSkill.Tick(ActiveSkillBoss);
            Run.Lives = _player.Lives;
        }

        // 源版 stage.update 只在 intro / mid_boss / post_midboss 三个阶段推进小怪；
        // 关底 Boss 战与通关后都不推（早先写成「有 Boss 就不推」，会让道中 Boss 出场后
        // 挂上的后段波次永远不生成 —— 那两个问题的正确解法都是按阶段判断）。
        if (EnemiesAdvance)
        {
            _enemies.Update(dt, _manager, _player.X, _player.Y);
            TickStage6Approach();
        }

        // Boss：活着推进状态机，死了也要刷新视图（否则立绘 / 血条 / 符卡横幅
        // 会停在最后一帧，表现为「Boss 被击败后没有正常消失」）
        if (_boss != null)
        {
            if (_boss.Alive)
            {
                _boss.Update(dt, _manager, _player.X, _player.Y);
                if (_boss.ExtraPattern is ExtraSpells.StillnessState cave)
                {
                    if (cave.Flute) _root.Audio.PlaySfx("stillness_flute");
                    if (cave.Heartbeat) _root.Audio.PlaySfx("metal_heartbeat");
                }
                _boss.TickBanner();          // 源版在 draw 里推进横幅，这里显式推
                if (_plan.Timeline.StageNum == 3 && !_revivalDialogueStarted
                    && _boss.Phase == BossPhase.Reviving)
                {
                    _revivalDialogueStarted = true;
                    if (StartDialogue("stage3_boss_mid", isPre: true, resumesBoss: true))
                    {
                        _boss.HoldCombat();
                        _manager.CancelAllEnemyBullets();
                    }
                }
                CheckSadanPhaseDialogue(_boss);
                if (_boss.Phase == BossPhase.Escaping && !_bossEscapeSfxPlayed)
                {
                    _bossEscapeSfxPlayed = true;
                    _root.Audio.PlaySfx("cancel_menu", 0.45);
                }
                int? cd = _boss.CountdownSecondsLeft();
                if (cd is >= 1 and <= 5 && cd != _prevBossCountdown)
                    _root.Audio.PlaySfx("cursor", 0.35);
                _prevBossCountdown = cd;
            }

            // 符卡背景由逻辑帧推进（源版 boss.update 里的 spell_bg.update）：
            // 暂停时自然停住，结符后还能继续淡出。
            _view.TickSpellBackground(dt);
            double defeatDialogueDt = !_bossIsMid && _dialogue != null && !_dialogueIsPre &&
                                      _plan.Timeline.StageNum is 2 or 3 or 4 or 6 ? dt : 0;
            _view.RefreshBoss(_boss, defeatDialogueDt);
            if (_plan.Timeline.StageNum == 6 && _boss.SpellBgStyle is not null)
                _view.SetStage6Scene(null, 36);

            // 非伤害路径的击破（时符超时 / Last Spell 强制结束）也要起演出；道中超时逃跑则直接收起本体
            if (!_boss.Alive)
            {
                if (_boss.Escaped)
                {
                    _bossDropsDone = true;
                    _view.HideBossBody();
                }
                else
                {
                    RegisterDefeat(_boss, awardScore: false);
                }
            }
        }

        // 阶段机：源版在敌人 / Boss 更新之后推进 self.timer 与阶段
        if (_director != null)
        {
            bool bossAlive = _boss is { Alive: true };
            StageSignal signal = _director.Tick(_enemies, bossAlive, bossAlive,
                midBossDialogue: (_bossIsMid && _dialogue != null) || _afterRushDialogue != null);
            if (signal != StageSignal.None)
                HandleStageSignal(signal);
        }

        ResolveCollisions(input, terminalWasLocked || _activeSkill?.MovementLocked == true);
        if (_practiceRestarting)
            return;
        if (_recording?.Cleared == true || _practiceDone)
            SavePracticeAttempt();
        SyncBossSpellTracking();
        _skillView?.QueueRedraw();
        _view.RefreshStage6(_stage6Approach, _boss, Stage6Frame);
        UpdateSpellBannerSfx();
        _view.SyncBullets(_manager);
        _view.SyncEnemies(_enemies);
        _view.UpdatePlayer(_player, _blink, syncOptions: false);
        SyncPlayerOptions(advanceAnimation: true);
        _view.UpdatePlayerPassive(_player, _abilities);
        // 战斗特效按逻辑帧推进（源版 battle_fx.update 在关卡 update 尾部）。
        // 早先只在结算画面调过一次，正常战斗里特效年龄永远停在 0、也不再重绘，
        // 表现就是「击破演出 / 命中火花全都看不到」。
        _view.TickCombatFx(dt);

        if (_blink > 0)
            _blink--;

        _hud.QueueRedraw();
        UpdateStatus();
    }

    private void SyncPlayerOptions(bool advanceAnimation)
    {
        _view.UpdatePlayerOptions(_player, _blink, new PlayerOptionInput
        {
            CharacterKey = Run.Character.Key,
            Power = _player.Power,
            Focused = _player.Focused,
            FixedBulletAdd = _fx.FixedBulletAdd,
            TrackingBulletAdd = _fx.TrackingBulletAdd,
            Terminator = _fx.Terminator,
            UseCharacterAbilities = true,
            ExplosiveReady = _shot.ExplosiveCooldownFrames <= 0,
            AxeStacks = _abilities.AxeStacks,
        }, advanceAnimation);
    }

    private static readonly Key[] TargetSizeKeys = [Key.Q, Key.W, Key.E, Key.R, Key.T, Key.Y];
    private static readonly Key[] CharacterKeys = [Key.Key1, Key.Key2, Key.Key3, Key.Key4];
    private static readonly Key[] NumpadCharacterKeys = [Key.Kp1, Key.Kp2, Key.Kp3, Key.Kp4];

    private bool HandleDebugRangeInput()
    {
        InputService keys = _root.Input;
        if (keys.IsJustPressed(Key.Escape))
        {
            ReturnToMenu();
            return true;
        }

        for (int i = 0; i < CharacterKeys.Length; i++)
        {
            if (!keys.IsJustPressed(CharacterKeys[i]) && !keys.IsJustPressed(NumpadCharacterKeys[i]))
                continue;

            Run.SwitchCharacter(PlayerCharacters.Keys[i]);
            _player.SpeedNormal = Run.Character.SpeedNormal;
            _player.SpeedFocused = Run.Character.SpeedFocused;
            _abilities.SwitchCharacter(Run.Character.Key);
            _fx = new BattleEffects(Run.Effects, _plan.Timeline.StageNum, itemFree: Run.Extra, characterKey: Run.Character.Key);
            _shot = new PlayerShotEmitter(PlayerShotSpec.Get(Run.Character.Key));
            _manager.PlayerBullets.Clear();
            _view.SetPlayer(Run.Character);
            _view.UpdatePlayer(_player, _blink, syncOptions: false);
            SyncPlayerOptions(advanceAnimation: true);
            _view.UpdatePlayerPassive(_player, _abilities);
            _root.Audio.PlaySfx("ok");
            break;
        }

        for (int i = 0; i < TargetSizeKeys.Length; i++)
        {
            if (!keys.IsJustPressed(TargetSizeKeys[i]))
                continue;
            _boss = new TrainingTarget(i);
            _root.Audio.PlaySfx("ok");
            break;
        }

        DebugTarget?.TickRefresh();
        if (keys.IsJustPressed(Key.P))
        {
            DebugTarget?.Refill();
            _manager.CancelAllEnemyBullets();
            _root.Audio.PlaySfx("ok");
        }
        return false;
    }

    /// <summary>
    /// 追踪弹自动转向（源版 `menu.py::_update_homing_bullets`）：
    /// 目标取 `stage.get_active_enemies()` 里最近的一个，每帧最多转 0.15 弧度，
    /// 转向时保持速度恒定（否则向下追踪会减速）。没有目标就保持原航向。
    /// </summary>
    /// <summary>
    /// 符卡横幅上升沿播 cardget（源版 `_update_spellcard_sfx`：只在激活的那一帧响一次）。
    /// </summary>
    private void UpdateSpellBannerSfx()
    {
        bool active = _boss is { SpellBannerActive: true };
        if (active && !_prevSpellBannerActive)
            _root.Audio.PlaySfx("cardget");
        _prevSpellBannerActive = active;
    }

    // --- S-01 掉落（源版 pickup.py + menu.py 的 _spawn/_update 系列）---

    /// <summary>
    /// 掉落 Power / 金币：总数 ≥5 时拆成大 P（+25）与小 P（+5），总火力值保持不变；
    /// 满火力后新掉落自动改为对应价值的大/小金币。
    /// </summary>
    private void SpawnPowerDrops(double x, double y, bool boss, int? countOverride = null)
    {
        bool fullPower = _player.Power >= PlayerState.MaxPower;
        int count = countOverride ?? (boss ? 10 : 2);
        int bigCount = count >= 5 ? count / 5 : 0;
        int smallCount = count >= 5 ? count % 5 : count;

        for (int i = 0; i < bigCount; i++)
        {
            double px = x + NextDropJitter(16);
            _powerItems.Add(fullPower
                ? Pickup.Coin(px, y, value: Pickup.BigCoinValue)
                : Pickup.BigPower(px, y));
        }

        for (int i = 0; i < smallCount; i++)
        {
            double px = x + NextDropJitter(14);
            _powerItems.Add(fullPower
                ? Pickup.Coin(px, y, value: Pickup.SmallCoinValue)
                : Pickup.Power(px, y));
        }
    }

    /// <summary>扇形向上喷出大/小 P（用于 Miss 死亡点喷火抢回与 Boss 阶段击破补给）。</summary>
    private void SpawnPowerFan(double x, double y, int bigCount, int smallCount, bool allowCoinAtFullPower)
    {
        bool fullPower = allowCoinAtFullPower && _player.Power >= PlayerState.MaxPower;
        int total = bigCount + smallCount;
        if (total <= 0)
            return;

        int slot = 0;
        for (int i = 0; i < bigCount; i++, slot++)
        {
            double u = total == 1 ? 0.0 : -1.0 + 2.0 * slot / (total - 1);
            double vx = u * 2.2;
            double vy = -4.2 + Math.Abs(u) * 0.6;
            _powerItems.Add(fullPower
                ? Pickup.Coin(x, y, vx, Pickup.BigCoinValue, vy)
                : Pickup.BigPower(x, y, vx, vy));
        }

        for (int i = 0; i < smallCount; i++, slot++)
        {
            double u = total == 1 ? 0.0 : -1.0 + 2.0 * slot / (total - 1);
            double vx = u * 2.6;
            double vy = -3.9 + Math.Abs(u) * 0.5;
            _powerItems.Add(fullPower
                ? Pickup.Coin(x, y, vx, Pickup.SmallCoinValue, vy)
                : Pickup.Power(x, y, vx, value: Pickup.SmallPowerValue, vy: vy));
        }
    }

    /// <summary>源版 `_spawn_bonus_drops`：把敌人配置的奖励掉落摆到它脚下。</summary>
    private void SpawnBonusDrops(BossEntity? boss)
    {
        if (boss == null)
            return;

        foreach (PickupKind kind in _plan.Timeline.BonusDrops)
            _bonusItems.Add(Pickup.Bonus(kind, boss.X + NextDropJitter(10), boss.Y));
    }

    private double NextDropJitter(double half) => (_dropRng.NextDouble() * 2.0 - 1.0) * half;

    /// <summary>
    /// 掉落物推进与拾取（现代东方正作口径）：
    ///   · 收点线（顶部 25%）：高低速均可触发，一旦触发即锁定高速吸取直至收完，100% 满额收益（金币额外 +20%）
    ///   · 低速近身磁吸：未锁定时按 FocusMagnetRadius 自动拉近
    ///   · 满火瞬间：触发全屏消弹、场上残留 P 点转金币并自动全屏回收
    /// </summary>
    private void UpdatePickups()
    {
        DropBossPower();

        bool pocActive = !_player.Dead
                         && _player.Y <= DisplayOptions.BattleAreaHeight * 0.25;

        for (int i = _powerItems.Count - 1; i >= 0; i--)
        {
            Pickup item = _powerItems[i];
            AdvancePickup(item, pocActive);

            if (!item.Alive)
            {
                _powerItems.RemoveAt(i);
                continue;
            }

            if (!item.WithinPickup(_player.X, _player.Y))
                continue;

            _powerItems.RemoveAt(i);
            CollectPowerItem(item);
        }

        for (int i = _bonusItems.Count - 1; i >= 0; i--)
        {
            Pickup item = _bonusItems[i];
            AdvancePickup(item, pocActive);

            if (!item.Alive)
            {
                _bonusItems.RemoveAt(i);
                continue;
            }

            if (!item.WithinPickup(_player.X, _player.Y))
                continue;

            _bonusItems.RemoveAt(i);
            CollectBonus(item);
        }

        _pickupView?.Sync(_powerItems, _bonusItems);
    }

    private void AdvancePickup(Pickup item, bool pocActive)
    {
        if (pocActive && !item.AutoCollect)
            item.LatchAutoCollect(fromPoc: true);

        if (item.AutoCollect)
            item.MoveToward(_player.X, _player.Y, Pickup.PocCollectSpeed);
        else if (_player.Focused && !_player.Dead
                 && item.WithinRadius(_player.X, _player.Y, Pickup.FocusMagnetRadius))
            item.MoveToward(_player.X, _player.Y, Pickup.FocusMagnetSpeed);
        else
            item.Update(DisplayOptions.BattleAreaHeight, DisplayOptions.BattleAreaWidth);
    }

    private void CollectPowerItem(Pickup item)
    {
        if (item.Kind == PickupKind.Coin || _player.Power >= PlayerState.MaxPower)
        {
            int baseCoins = item.Kind == PickupKind.Coin
                ? item.Value
                : (item.Kind == PickupKind.PowerBig ? Pickup.BigCoinValue : Pickup.SmallCoinValue);
            double pocMult = item.CollectedByPoc ? 1.2 : 1.0;
            int coins = (int)Math.Round(baseCoins * pocMult * _fx.CoinValueMult);
            Run.Inventory?.AddCoins(coins);
            Run.Score += item.CollectedByPoc ? 1000 : 500;
            _root.Audio.PlaySfx("powerup", 0.35);
            return;
        }

        int oldPower = _player.Power;
        _player.Power = Math.Min(PlayerState.MaxPower, _player.Power + item.Value);
        Run.Power = _player.Power;
        Run.Score += item.Kind == PickupKind.PowerBig ? 500 : 100;

        if (oldPower < PlayerState.MaxPower && _player.Power >= PlayerState.MaxPower)
        {
            OnFullPowerReached();
        }
        else if (_player.Power / 100 > oldPower / 100)
        {
            _root.Audio.PlaySfx("powerup", 0.75);
            _playerFx?.ShowPowerCallout("POWER UP!", _player.X, _player.Y - 18, positive: true);
        }
        else
        {
            _root.Audio.PlaySfx("powerup", 0.35);
        }
    }

    private void OnFullPowerReached()
    {
        _root.Audio.PlaySfx("bonus", 0.75);
        _root.Audio.PlaySfx("powerup", 0.85);

        if (ActiveLastSpell == null)
        {
            int cancelCount = 0;
            foreach (BulletEntity b in _manager.EnemyBullets)
            {
                if (b.Alive && !b.Harmless && b.CancelTimer <= 0)
                    cancelCount++;
            }
            if (cancelCount > 0)
            {
                _manager.CancelAllEnemyBullets(_player.X, _player.Y, new BulletColor(255, 218, 96));
                Run.Score += cancelCount * 200L;
            }
        }

        foreach (Pickup item in _powerItems)
        {
            if (item.Kind is PickupKind.Power or PickupKind.PowerBig)
                item.ConvertToCoin(item.Kind == PickupKind.PowerBig ? Pickup.BigCoinValue : Pickup.SmallCoinValue);
            item.LatchAutoCollect(fromPoc: true);
        }

        _playerFx?.ShowPowerBanner("FULL POWER UP!", isFullPower: true);
    }

    private void DropBossPower()
    {
        if (_boss is not { Alive: false } || _bossDropsDone)
            return;

        _bossDropsDone = true;
        SpawnPowerDrops(_boss.X, _boss.Y, boss: true);
    }

    /// <summary>源版 `_collect_bonus_item`：复活石 +1 残机、宝珠 +1 符卡（都封顶 12）。</summary>
    private void CollectBonus(Pickup item)
    {
        _root.Audio.PlaySfx("bonus", 0.5);

        if (item.Kind == PickupKind.Equipment)
        {
            if (item.Item is { } def)
            {
                // 源版：先 append 弹窗，再 _gain_item
                _itemPopups.Add(new ItemPopup(def));
                GainItem(def);
            }
            return;
        }

        if (item.Kind == PickupKind.ReviveStone)
        {
            Run.Lives = Math.Min(PlayerState.MaxLives, Run.Lives + 1);
            _player.Lives = Run.Lives;
        }
        else if (item.Kind == PickupKind.OverfluxOrb)
        {
            Run.Bombs = Math.Min(PlayerState.MaxBombs, Run.Bombs + 1);
            _player.Bombs = Run.Bombs;
        }

        UpdateStatus();
    }

    /// <summary>当前阶段是否推进小怪管理器（源版 stage.update 的 phase 分支）。</summary>
    private bool EnemiesAdvance => !(_bossIsMid && _dialogue != null)
        && _director?.Phase is StagePhase.Intro or StagePhase.MidBoss or StagePhase.PostMidBoss;

    // 源版技能取 stage.boss。第五面的前置 Boss 也装在这个槽中。
    private BossEntity? ActiveSkillBoss =>
        (!_bossIsMid || _plan.Timeline.BossRush.Length > 0) && _boss is { Alive: true, CombatEnabled: true }
            ? _boss : null;

    private void ReadInput(out PlayerInput input)
    {
        InputService keys = _root.Input;
        input = new PlayerInput
        {
            Left = keys.IsDown(Key.Left) || keys.IsDown(Key.A),
            Right = keys.IsDown(Key.Right) || keys.IsDown(Key.D),
            Up = keys.IsDown(Key.Up) || keys.IsDown(Key.W),
            Down = keys.IsDown(Key.Down) || keys.IsDown(Key.S),
            Focus = _root.ForceFocus || keys.IsDown(Key.Shift),
            Shoot = _root.AutoShoot || keys.IsDown(Key.Z) || keys.IsDown(Key.Space),
            Bomb = keys.IsJustPressed(Key.X),
        };
    }

    /// <summary>
    /// 暂停菜单（对齐源版 _open_pause / update 的暂停分支）：
    /// Esc 开 / 关，↑↓（W/S）在「继续 / 放弃」间选择，Z/Enter/Space 确认。
    /// 暂停时背景音乐真的停住（源版 pygame.mixer.music.pause()）。
    /// `dialogueWasActive` 为 true 时这一帧不接受 Esc —— 对话中的 Esc 用来跳过对话。
    /// 返回 true 表示这一帧不推进战斗。
    /// </summary>
    private bool HandlePause(bool dialogueWasActive)
    {
        InputService keys = _root.Input;

        if (!_paused)
        {
            if (dialogueWasActive || !keys.IsJustPressed(Key.Escape))
                return false;

            _paused = true;
            _pauseSelected = 0;
            _root.Audio.PauseMusic();
            _root.Audio.PlaySfx("cancel_menu");
            _hud.QueueRedraw();
            return true;
        }

        if (keys.IsJustPressed(Key.Escape) || keys.IsJustPressed(Key.Q))
        {
            ResumeFromPause();
            return true;
        }

        if (keys.IsJustPressed(Key.Up) || keys.IsJustPressed(Key.W) ||
            keys.IsJustPressed(Key.Down) || keys.IsJustPressed(Key.S))
        {
            _pauseSelected = 1 - _pauseSelected;
            _root.Audio.PlaySfx("cursor");
            _hud.QueueRedraw();
            return true;
        }

        if (keys.IsJustPressed(Key.Z) || keys.IsJustPressed(Key.Enter) || keys.IsJustPressed(Key.Space))
        {
            if (_pauseSelected == 0)
                ResumeFromPause();
            else
                AbandonRun();
        }

        return true;
    }

    private void ReadTerminalInput(Stage5Spells.TerminalState terminal, Stage5Spells.TerminalPuzzle puzzle)
    {
        InputService keys = _root.Input;
        if (keys.IsJustPressed(Key.Escape))
            terminal.CancelPuzzle();
        else if (keys.MouseClicked())
            puzzle.Click(keys.LogicalMouse.X - DisplayOptions.BattleOffsetX, keys.LogicalMouse.Y - DisplayOptions.BattleOffsetY);
        else if (keys.IsJustPressed(Key.Up))
            puzzle.Move(0);
        else if (keys.IsJustPressed(Key.Right))
            puzzle.Move(1);
        else if (keys.IsJustPressed(Key.Down))
            puzzle.Move(2);
        else if (keys.IsJustPressed(Key.Left))
            puzzle.Move(3);
        else if (keys.IsJustPressed(Key.Z) || keys.IsJustPressed(Key.Enter) || keys.IsJustPressed(Key.Space))
            puzzle.Activate(puzzle.Cursor);
    }

    private void ResumeFromPause()
    {
        _paused = false;
        _pauseSelected = 0;
        _root.Audio.ResumeMusic();
        _root.Audio.PlaySfx("ok");
        _hud.QueueRedraw();
    }

    /// <summary>选择「放弃」：正式流程回主菜单；符卡练习回练习选择（源版同口径）。</summary>
    private void AbandonRun()
    {
        _paused = false;
        _root.Audio.PlaySfx("cancel_menu");
        if (_practice != null)
        {
            BackToPracticeSelect();
            return;
        }
        _root.ShowNotice("已放弃本局：本轮获得的装备与金币不会保留", 3000);
        ReturnToMenu();
    }

    /// <summary>
    /// 本帧的碰撞目标（源版 `stage1.get_active_enemies()`，stage1.py:417-425）：
    ///   • 小怪只在 intro / mid_boss / post_midboss 三个阶段参与（关底 Boss 战不推小怪）
    ///   • 道中 Boss 在 mid_boss 阶段无条件参与
    ///   • 关底 Boss 只有「活着 + 已开战」才参与
    ///
    /// 这一条是「子弹莫名消失」与「Boss 持续被弹特效」的共同根因：
    /// 早先这里无条件把 Boss 塞进目标表，于是入场 / 对话 / 开战延迟期间的自机弹
    /// 全都打在无敌的 Boss 判定上（子弹被吃掉，同时排了一堆命中特效）。
    /// </summary>
    private List<ICombatTarget> BuildCombatTargets()
    {
        _combatTargets.Clear();

        if (EnemiesAdvance)
        {
            foreach (EnemyEntity enemy in _enemies.ActiveEnemies)
            {
                if (enemy.Alive)
                    _combatTargets.Add(enemy);
            }
        }

        BattleRules.AddBossTargets(_combatTargets, _boss, _director?.Phase == StagePhase.MidBoss);
        return _combatTargets;
    }

    private void ResolveCollisions(in PlayerInput input, bool locked)
    {
        _collision.Frame++;
        _collision.ClearEvents();

        List<ICombatTarget> targets = BuildCombatTargets();

        if (_boss?.ExtraPattern is ExtraSpells.BacteState bacte)
            bacte.ResolveShots(_manager);
        if (_boss?.ExtraPattern is ExtraSpells.ManiaState mania)
            mania.ResolveIchorShots(_manager);
        _collision.ResolvePlayerBullets(_manager, targets, TargetDamageMultiplier, RegisterKill,
            (pb, _) => _abilities.OnPlayerBulletHit(_player.Focused, pb.Homing));
        _activeSkill?.ResolveInterceptions();
        bool inOrbBlast = (_plan.Timeline.StageNum == 3 || _boss?.ExtraPattern is ExtraSpells.BrawlState)
            && _collision.ResolveShootableOrbs(_manager, _player);

        // 源版 _sync_battle_fx：把这一帧的命中火花与清弹涟漪交给视觉层
        FeedCombatFx();
        if (_recording != null && _boss != null)
            _recording.Sample(_boss, _player, input, locked, _root.Speed.Speed);
        if (ExtraSpells.EnemyCollisionPaused(_boss))
            return;

        // 源版 _on_player_hit：中弹先进 24 帧的「决死 Bomb 窗口」，窗口耗尽才真正 Miss
        BulletEntity? hit = _collision.ResolvePlayerHit(_manager, _player);
        if (_player.CanBeHit() && (hit != null || inOrbBlast || BattleRules.Stage5HazardHit(_boss, _player)
                                   || BattleRules.Stage6HazardHit(_boss, _player)))
            OnPlayerHit(hit?.Kind.ToString() ?? (inOrbBlast ? "OrbBlast" : "Hazard"));
        if (_practiceRestarting)
            return;

        // 擦弹：CollisionSystem.ResolveGraze 内部已经调过 AddGraze（与源版一致），
        // 这里只负责同步到 RunState 并出声。早先又加了一次 AddGraze，擦弹数与得分翻倍。
        int grazed = _collision.ResolveGraze(_manager, _player);
        if (grazed > 0)
        {
            Run.Graze += grazed;
            Run.Score += 100L * grazed;
            // 源版口径：pygame 同一个 Sound 重播 = 每个有擦弹的帧都出声，无冷却；
            // 一帧内多次擦弹也只算一声（同一 channel 被连续重启）。
            _root.Audio.PlaySfx("graze", 0.4);

            if (_abilities.Key == "mage")
            {
                (int gainedBombs, int capOverflow) = _abilities.OnGraze(grazed);
                if (gainedBombs > 0)
                {
                    int room = PlayerState.MaxBombs - Run.Bombs;
                    int addBombs = Math.Min(room, gainedBombs);
                    int fullOverflow = gainedBombs - addBombs;
                    if (addBombs > 0)
                    {
                        Run.Bombs += addBombs;
                        _player.Bombs = Run.Bombs;
                        _root.Audio.PlaySfx("bonus", 0.5);
                    }
                    if (fullOverflow > 0)
                        Run.Score += 15000L * fullOverflow;
                }
                if (capOverflow > 0)
                    Run.Score += 15000L * capOverflow;
            }
        }
    }

    /// <summary>
    /// 登记一次击破（源版 `spawn_enemy_death` 的 `_death_fx_started` 一次性守卫）：
    /// 计数、音效、击破演出、收起 Boss 本体都只做一次，无论击破来自
    /// 自机弹、自机符卡，还是时符超时 / Last Spell 强制结束。
    /// </summary>
    private void RegisterKill(ICombatTarget target) => RegisterDefeat(target, awardScore: true);

    private void RegisterDefeat(ICombatTarget target, bool awardScore)
    {
        bool revivable = target is Stage4Spells.Soldier or Stage4Spells.Golem;
        if (!revivable && !_killed.Add(target))
            return;

        _kills++;
        if (awardScore && _practice == null)
        {
            Run.Score += target switch
            {
                EnemyEntity enemy => (long)enemy.Score,
                BossEntity boss => (long)boss.Score,
                Stage4Spells.Soldier => 200,
                Stage4Spells.Golem => 500,
                Stage4Spells.Giant => 1200,
                Stage5Spells.SpellTarget => 1800,
                _ => 0,
            };
        }
        _root.Audio.PlaySfx(target is BossEntity ? "enemy_down_boss" : "enemy_down_small", 0.5);
        _view.SpawnDeathFx(target);

        // 源版 `_death_clear_bullets`：小怪击破时炸掉周围 size×1.5 内的敌弹
        // （Boss 不走这条：击破 Boss 的那一下不清屏）。必须挂在「一次击杀」上，
        // 早先在每帧扫描里做，等于对着尸体位置反复清弹 —— 路过附近的敌弹
        // 会被无声吃掉，就是玩家看到的「敌方弹莫名消失」。
        if (target is KaemanWatchSkull skull)
        {
            _stage6Approach?.BreakSkull(skull, _manager);
        }
        else if (target is EnemyEntity enemyTarget && enemyTarget.DeathCancelMode != EnemyDeathCancelMode.LocalRadius)
        {
            if (enemyTarget.DeathCancelMode is EnemyDeathCancelMode.OwnedBullets or EnemyDeathCancelMode.OwnedAndRadius
                && enemyTarget.Id >= 0)
            {
                foreach (BulletEntity bullet in _manager.EnemyBullets)
                    if (bullet.Alive && !bullet.Harmless && bullet.OwnerId == enemyTarget.Id)
                        bullet.StartCancel(enemyTarget.X, enemyTarget.Y, accent: enemyTarget.BulletColor);
            }
            if (enemyTarget.DeathCancelMode == EnemyDeathCancelMode.OwnedAndRadius && enemyTarget.DeathCancelRadius > 0)
                _manager.BurstCancelBullets(enemyTarget.X, enemyTarget.Y, enemyTarget.DeathCancelRadius, enemyTarget.BulletColor);
        }
        else if (target is EnemyEntity { DeathClearAllOwned: true, Id: >= 0 } guard &&
                 (_plan.Timeline.StageNum == 4 && guard is GuardEnemy || guard is WitherSoldier))
        {
            foreach (BulletEntity bullet in _manager.EnemyBullets)
                if (bullet.Alive && !bullet.Harmless && bullet.OwnerId == guard.Id)
                    bullet.StartCancel(guard.X, guard.Y);
        }
        else if (target is EnemyEntity enemy)
        {
            double radius = enemy.Size * 1.5;
            if (radius > 0)
                _manager.BurstCancelBullets(enemy.X, enemy.Y, radius, enemy.BulletColor);
        }
        else if (target is Stage4Spells.Giant giant)
        {
            _manager.BurstCancelBullets(giant.X, giant.Y, giant.Size * 1.5, giant.FxColor);
        }
        else if (target is Stage4Spells.Soldier soldier)
        {
            _manager.BurstCancelBullets(soldier.X, soldier.Y, 28.0, soldier.FxColor);
        }
        else if (target is Stage4Spells.Golem golem)
        {
            _manager.BurstCancelBullets(golem.X, golem.Y, 48.0, golem.FxColor);
        }

        // 源版 `_hide_body_after_death`：击破演出接管本体，立绘当场收掉
        if (target is BossEntity)
            _view.HideBossBody();

        // 源版 `_reward_enemy_kill`：分数之外的结算（击杀计数、金币、掉落、shadow 伤害）。
        // 非伤害路径（时符超时 / Last Spell 强制结束）同样经过这里，所以奖励不会漏。
        RewardKill(target);

        // 源版 `_spawn_power_drops`：小怪 2 块、Boss 10 块（Boss 由 UpdatePickups 统一发）。
        // 同样只在这里发一次 —— 每帧扫描会让同一个尸体每帧都掉 2 块。
        if (target is EnemyEntity enemyDrop)
            SpawnPowerDrops(enemyDrop.X, enemyDrop.Y, boss: false,
                countOverride: enemyDrop.PowerDropCount >= 0 ? enemyDrop.PowerDropCount : null);
        else if (target is Stage4Spells.Giant giantDrop && _practice == null)
            SpawnPowerDrops(giantDrop.X, giantDrop.Y, boss: false);
        else if (target is Stage5Spells.SpellTarget guardian && _practice == null)
            SpawnPowerDrops(guardian.X, guardian.Y, boss: false);
    }

    /// <summary>源版 `_apply_stage_start_bonuses`：Goldor's Helmet / Storm's Leggings。</summary>
    private void ApplyStageStartBonus()
    {
        (int lives, int bombs) = _fx.StageStartBonus();
        if (lives != 0)
        {
            Run.Lives = Math.Min(PlayerState.MaxLives, Run.Lives + lives);
            _player.Lives = Run.Lives;
        }

        if (bombs != 0)
        {
            Run.Bombs = Math.Min(PlayerState.MaxBombs, Run.Bombs + bombs);
            _player.Bombs = Run.Bombs;
        }
    }

    /// <summary>源版 `_enemy_bullet_near_graze`：擦弹范围（+8px）内有没有活弹。</summary>
    private bool EnemyBulletNearGraze()
    {
        // 只有带 Tarantula Pet 的玩家才需要扫，没这个效果直接跳过（源版同样短路）
        if (_fx.Num("graze_speed_pct") <= 0)
            return false;

        double r = PlayerState.GrazeRadius + 8.0;
        double r2 = r * r;
        foreach (BulletEntity b in _manager.EnemyBullets)
        {
            if (!b.Alive || b.CancelTimer > 0 || b.Harmless)
                continue;
            double dx = b.X - _player.X;
            double dy = b.Y - _player.Y;
            if (dx * dx + dy * dy <= r2)
                return true;
        }

        return false;
    }

    /// <summary>源版 `_is_wither_target` 的角色名单。</summary>
    private static readonly string[] WitherBossNames = { "Maxor", "Storm", "Goldor", "Necron", "Kaeman" };

    /// <summary>目标身份：关底 Boss / 道中 Boss / 小怪。</summary>
    private KillKind KindOf(ICombatTarget target)
    {
        if (target is not BossEntity)
            return KillKind.Minion;
        return _bossIsMid ? KillKind.MidBoss : KillKind.Boss;
    }

    private static bool IsWither(ICombatTarget target) =>
        target is BossEntity boss && Array.IndexOf(WitherBossNames, boss.Name) >= 0;

    private double TargetDamageMultiplier(ICombatTarget target) =>
        _fx.TargetDamageMult(KindOf(target), IsWither(target));

    /// <summary>
    /// 源版 `_reward_enemy_kill` 的数值部分：击杀计数、每 50 杀奖惩、击杀金币、
    /// `shadow_damage` 累积，再按 `_enemy_drop_keys` 掷物品掉落。
    /// </summary>
    private void RewardKill(ICombatTarget target)
    {
        KillKind kind = KindOf(target);
        bool wither = IsWither(target);
        KillReward reward = _fx.OnKill(kind, wither);

        if (reward.Lives != 0)
        {
            Run.Lives = Math.Min(PlayerState.MaxLives, Run.Lives + reward.Lives);
            _player.Lives = Run.Lives;
        }

        if (reward.Bombs != 0)
        {
            Run.Bombs = Math.Min(PlayerState.MaxBombs, Run.Bombs + reward.Bombs);
            _player.Bombs = Run.Bombs;
        }

        if (reward.Coins != 0)
            Run.Inventory?.AddCoins(reward.Coins);

        RollItemDrops(target, kind);
        UpdateStatus();
    }

    /// <summary>
    /// 源版 `_enemy_drop_keys` + `item_manager.roll_drops`：按身份推掉落表 key
    /// （本面 minion / midboss / final_boss、本面 any、Boss 通用表、类型名与基类名），
    /// 逐张掷骰，同一件物品只入账一次。Ex 面不产生掉落。
    /// </summary>
    private void RollItemDrops(ICombatTarget target, KillKind kind)
    {
        if (_fx.ItemFree || Run.Inventory == null)
            return;

        _drops ??= new ItemDropTable(TouhouTransfered.Game.Assets.ItemData.Catalog);

        int stageNum = _plan.Timeline.StageNum;
        var keys = new List<string>();
        void Add(string? key)
        {
            if (!string.IsNullOrEmpty(key) && !keys.Contains(key))
                keys.Add(key!);
        }

        if (stageNum == 5 && target is BossEntity boss)
        {
            Add("stage5_boss");
            if (kind == KillKind.MidBoss)
            {
                Add("MidBoss");
                if (boss.Name == "Thorn")
                    Add("stage5_midboss_thorn");
                if (boss.Name == "Livid")
                    Add("stage5_midboss_livid");
            }
            else if (boss.Name != "The Watcher")
            {
                Add("stage5_final_boss");
            }
        }
        else
        {
            Add(kind switch
            {
                KillKind.Boss => $"stage{stageNum}_final_boss",
                KillKind.MidBoss => $"stage{stageNum}_midboss",
                _ => $"stage{stageNum}_minion",
            });
        }

        Add($"stage{stageNum}_any");
        if (kind == KillKind.MidBoss)
            Add("MidBoss");

        // 源版最后回退到「类型名 + 基类名」：FairyEnemy / GuardEnemy 这些通用表靠它命中
        for (Type? t = target.GetType(); t != null && t != typeof(object); t = t.BaseType)
            Add(t.Name);

        if (kind == KillKind.Boss || (stageNum == 5 && target is BossEntity))
            Add("Boss");

        var dropped = new HashSet<string>();
        foreach (string key in keys)
        {
            foreach (ItemDef item in _drops.RollDrops(key, _dropRng,
                                                      _fx.DropRateMult, _fx.EpicDropRateMult))
            {
                if (!dropped.Add(item.Id))
                    continue;
                // 不再直接入账：在击破点掉出实体，自机碰到才弹窗 + 入背包
                SpawnEquipmentDrop(item, target.Hitbox.X, target.Hitbox.Y);
            }
        }
    }

    /// <summary>把一件掷出的物品摆到场上（与奖励掉落同一套弹起 → 下落 → 拾取规则）。</summary>
    private void SpawnEquipmentDrop(ItemDef item, double x, double y)
    {
        double jitter = (_equipDropRng.NextDouble() * 2.0 - 1.0) * 18.0;
        double px = Math.Clamp(x + jitter, 16.0, StageCatalog.AreaWidth - 16.0);
        double py = Math.Clamp(y, 16.0, DisplayOptions.BattleAreaHeight - 40.0);
        _bonusItems.Add(Pickup.Equipment(item, px, py));
    }

    private void RollTerracottaDrops(double x, double y)
    {
        if (_practice != null || _fx.ItemFree || Run.Inventory == null)
            return;

        _drops ??= new ItemDropTable(TouhouTransfered.Game.Assets.ItemData.Catalog);
        foreach (ItemDef item in _drops.RollDrops("stage4_terracotta", _dropRng,
                     _fx.DropRateMult, _fx.EpicDropRateMult))
            SpawnEquipmentDrop(item, x, y);
    }

    /// <summary>源版 menu.update 的「掉落弹窗」段：Timer+1，满 180 帧移除。</summary>
    private void TickItemPopups()
    {
        for (int i = _itemPopups.Count - 1; i >= 0; i--)
        {
            if (++_itemPopups[i].Timer > 180)
                _itemPopups.RemoveAt(i);
        }
    }

    /// <summary>源版 `_gain_item`：SkyBlock Coin 折成金币（吃 coin_drop_pct），其余进背包。</summary>
    private void GainItem(ItemDef item)
    {
        if (Run.Inventory == null)
            return;

        if (item.Id == "skyblock_coin")
        {
            int amount = (int)(1_000_000 * _fx.CoinValueMult);
            Run.Inventory.AddCoins(amount);
            return;
        }

        // 源版不弹文字提示：右侧面板底部的掉落弹窗（ItemPopups）就是反馈
        Run.Inventory.AddItem(item.Id);
    }

    /// <summary>
    /// 把这一帧 Core 侧攒下的视觉事件交给 `CombatFx`（源版 `_sync_battle_fx`）：
    /// 命中火花 / 目标白闪来自碰撞结算，清弹涟漪来自弹幕管理器。取完即清。
    /// </summary>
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
    /// 中弹（源版 _on_player_hit 的主干）：不直接扣命，先开 24 帧决死窗口，
    /// 期间自机无敌、屏幕出现红色收缩结界；窗口内按 X 可以放决死 Bomb 保命。
    /// </summary>
    private void OnPlayerHit(string cause = "Debug")
    {
        if (_deathWindow > 0)
            return;

        // 调试无敌只标出命中位置，不消耗防护、不影响收卡，也不冻结战斗。
        if (_root.Invincible)
        {
            _playerFx?.PlayDebugHit(_player.X, _player.Y);
            return;
        }

        // 任意中弹（含装备免伤、石盾、决死、Last Spell 触弹）均破坏当前符卡的无伤收取资格
        _recording?.Hit(_player, cause);
        _spellCardClean = false;

        // 源版 `_on_player_hit` 的三道防线，顺序不能换：
        //   1. Heavy Armor —— 概率完全抵消这次被弹
        //   2. Bonzo's Mask —— 每关第一次被弹改成 3 秒无敌
        //   3. Spider Artifact —— 失机后 10 秒内再被弹，改成失 1B 放一次 Bomb
        if (_fx.TryCancelHit(_hitRng))
            return;

        if (_fx.TryFirstHitShield())
        {
            _player.Invincible = Math.Max(_player.Invincible, BattleEffects.FirstHitInvincibleFrames);
            _root.Audio.PlaySfx("graze");
            return;
        }

        if (_fx.TrySpiderArtifact() && TryUseBomb(triggeredBySpider: true))
        {
            _fx.ConsumeSpider();
            return;
        }

        if (ActiveLastSpell != null)
        {
            _hits++;
            DieOnce();
            return;
        }

        if (_abilities.TryConsumeStoneShield(_player.X, _player.Y))
        {
            if (_boss?.Stage6Pattern is Stage6Spells.SlashState slash)
                slash.CancelTentacle();
            TriggerSeismicWave();
            _player.Invincible = Math.Max(_player.Invincible, CharacterAbilityState.TankStoneShieldInvincibleFrames);
            _blink = Math.Max(_blink, CharacterAbilityState.TankStoneShieldInvincibleFrames);
            _root.Audio.PlaySfx("bomb", 0.65);
            return;
        }

        _hits++;
        int window = _abilities.Key == "tank"
            ? CharacterAbilityState.TankDeathWindowFrames
            : DeathWindowFrames;
        _deathWindow = window;
        _player.Invincible = window + 1;   // 窗口期间不会重复中弹
        _root.Audio.PlaySfx("damage");

        // 红色收缩结界的半径按「剩余窗口帧数」算（源版 _draw_death_window），
        // 所以它必须由逻辑帧驱动，不能走真实时间 —— 否则暂停 / 变速时会和窗口脱节。
        _playerFx?.PlayHit(_player.X, _player.Y, window);
    }

    /// <summary>决死窗口倒计时；耗尽即真正 Miss（源版 _player_die）。</summary>
    private void TickDeathWindow()
    {
        if (_deathWindow <= 0)
            return;

        _deathWindow--;
        if (_deathWindow > 0)
            return;

        _playerFx?.ClearBarrier();
        DieOnce();
    }

    /// <summary>
    /// 源版 _player_die：练习重试，Last Spell 强制结符，其余场合扣残机并复活。
    /// </summary>
    private void DieOnce()
    {
        // 符卡练习：Miss 即重试当前符卡，不扣残机、不触发 GameOver（源版 _player_die）
        if (_practice != null)
        {
            RestartPractice();
            return;
        }

        // 源版 Last Spell 被弹直接结束挑战，保留残机和 Bomb。
        if (ActiveLastSpell is { } boss)
        {
            boss.ForceEndLastSpell();
            _player.Hit();
            return;
        }

        double deathX = _player.X;
        double deathY = _player.Y;
        int powerBefore = _player.Power;

        Run.OnMiss();
        // 源版 `_player_die`：失去残机后开 10 秒的 Arack / Spider Artifact 窗口
        _fx.OnMiss();
        _player.Lives = Run.Lives;
        _player.Bombs = Run.Bombs;
        _player.Power = Run.Power;

        if (!Run.CanContinue)
        {
            BeginGameOver();
            return;
        }

        if (powerBefore > _player.Power)
        {
            SpawnPowerFan(deathX, deathY, bigCount: 1, smallCount: 4, allowCoinAtFullPower: false);
            if (_player.Power / 100 < powerBefore / 100)
                _playerFx?.ShowPowerCallout("POWER DOWN", deathX, deathY - 18, positive: false);
        }

        if (_boss?.Stage5Pattern is Stage5Spells.TerminalState)
            _player.Invincible = PlayerState.HitInvincibilityFrames;
        else
            _player.ResetPosition();
        if (_boss?.Stage6Pattern is Stage6Spells.SlashState slash)
            slash.CancelTentacle();
        _blink = PlayerState.HitInvincibilityFrames;
        // 源版 _player_die：clear_all() 把自机弹与敌弹一起清空（无消弹动画），
        // 再复位弹幕精灵账本
        _manager.ClearEnemyBullets();
        _manager.PlayerBullets.Clear();
        _shot.ResetCadence();
        _view.ClearAllBulletSprites();
    }

    /// <summary>
    /// Bomb = 自机符卡。逐项对齐源版 `menu.py::_use_bomb` + `player_spell.py`：
    ///   · 消耗符卡（决死 Bomb 消耗 2 张，不足 2 张时只消耗 1 张）
    ///   · 按当前自机挑卡：魔法使「Wither Impact」/ FB·Archer「Salvation」/ 重装「Soul Whip」
    ///   · 卡片演完之前全程无敌，且不能再放第二张
    ///   · 消弹由卡片自己按范围做（不是一放就清全屏）
    /// </summary>
    private bool TryUseBomb(bool triggeredBySpider = false)
    {
        if (_paused || _cleared || _gameOver || _spell != null || _player.Dead || Run.Bombs <= 0)
            return false;
        // 手动 Bomb 禁用。Spider Artifact 仍按源版的受击防护顺序自动触发。
        if (!triggeredBySpider && ActiveLastSpell != null)
        {
            _bombBlockedFrames = 50;
            return false;
        }

        // Spider Artifact 以 1 张的固定消耗发动决死版。Tank 手动决死仅耗 1 张，但释放常规版（防止卖血骗双倍大招）；其余最多消耗 2 张。
        bool deathBomb = triggeredBySpider || _deathWindow > 0;
        bool tankCheapDeath = !triggeredBySpider && deathBomb && _abilities.Key == "tank";
        int cost = !triggeredBySpider && deathBomb && !tankCheapDeath
            ? Math.Min(2, Run.Bombs)
            : 1;
        Run.Bombs -= cost;

        // Hyperion：决死 Bomb 消耗 2 张时返还 1 张
        if (cost == 2 && _fx.DeathBombRefund)
            Run.Bombs = Math.Min(PlayerState.MaxBombs, Run.Bombs + 1);

        _player.Bombs = Run.Bombs;
        _player.SpellInvincible = true;

        if (_deathWindow > 0)
        {
            _deathWindow = 0;
            _playerFx?.ClearBarrier();
        }

        _spell = CreateSpellCard(deathBomb && !tankCheapDeath);
        if (_recording != null)
            _recording.UsedBomb = true;
        _spellCardClean = false;
        // 反馈要读卡片的「性能」（Impact），所以等卡片建好再起（源版 _start_battle_shake）
        _bombFeedback = new BombFeedback(_spell.Impact);
        _cardView?.Bind(_spell, Run.Character);
        _root.Audio.PlaySfx("bomb");
        return true;
    }

    /// <summary>
    /// Bomb 屏幕反馈推进（源版 `menu.py::_update_battle_shake`）：每帧取五条包络，
    /// 震屏直接写进战斗区根节点的位移（背景 / 敌机 / 弹幕 / 自机作为一个整体抖，
    /// 边框 / HUD 不动）；其余四层遮罩推给 PlayerFxLayer，染色推给 BattleView。
    /// </summary>
    private void TickBombFeedback()
    {
        BombFeedback? fb = _bombFeedback;
        if (fb == null)
        {
            _view.SetShake(0, 0);
            _cardView?.SetShake(0, 0);
            return;
        }

        double env = fb.Envelope();
        double dark = fb.Charge();
        double burst = fb.Burst();
        double tint = fb.Tint();
        double veil = fb.Veil();
        fb.Timer++;

        double amp = fb.Amp * env;
        int sx = 0, sy = 0;
        if (amp > 0.05)
        {
            sx = (int)Math.Round((_shakeRng.NextDouble() * 2.0 - 1.0) * amp);
            sy = (int)Math.Round((_shakeRng.NextDouble() * 2.0 - 1.0) * amp);
        }

        _view.SetShake(sx, sy);
        _cardView?.SetShake(sx, sy);
        (byte tr, byte tg, byte tb) =
            BombFeedback.TintColor(Run.Character.ColorR, Run.Character.ColorG,
                                   Run.Character.ColorB);
        _playerFx?.SyncBomb(
            fb.Peak * env / 255.0,
            fb.DarkenPeakValue * dark / 255.0,
            fb.BurstPeakValue * burst / 255.0,
            fb.VeilPeakValue * veil / 255.0,
            fb.TintPeakValue * tint / 255.0,
            (tr, tg, tb));
        _view.SetBombTint(new Color(tr / 255f, tg / 255f, tb / 255f),
                          (float)(fb.TintPeakValue * tint / 255.0));

        if (fb.Done)
        {
            _bombFeedback = null;
            _view.SetBombTint(new Color(0f, 0f, 0f), 0f);
        }
    }

    /// <summary>按机体挑 Bomb 卡。</summary>
    private PlayerSpellCard CreateSpellCard(bool deathBomb)
    {
        ISpellHost host = _spellHost!;
        // 源版 `bomb_mult = 1 + bomb_damage_pct/100`，所有卡一起缩放
        double mult = _fx.BombDamageMult;
        return Run.Character.Key switch
        {
            "tank" => new SoulWhipCard(host, deathBomb, mult),
            "archer" => new SalvationCard(host, deathBomb, mult),
            "frozen_blaze" => new AbsoluteZeroCard(host, deathBomb, mult),
            _ => new WitherImpactCard(host, deathBomb, mult),
        };
    }

    /// <summary>
    /// 推进自机符卡一帧。源版在 Bomb 输入之后、自机 update 之前调 `player_spell.update`，
    /// 所以卡片这一帧打出的伤害 / 消掉的弹都算在当帧。
    /// </summary>
    private void TickSpell()
    {
        if (_spell == null)
            return;

        _spellHost!.Refresh();
        _spell.Update();
        if (!_spell.Done)
            return;

        if (_spell is WitherImpactCard wither)
        {
            _abilities.GrantWitherShield();
            _player.Invincible = Math.Max(_player.Invincible, wither.ShieldFramesOnEnd);
        }

        _spell = null;
        _player.SpellInvincible = false;
        _cardView?.Clear();
    }

    private void SyncBossSpellTracking()
    {
        bool taintedNow = _spell != null || _activeSkill?.HasActiveEffect == true;
        bool inSpellNow = _boss is { Alive: true, Phase: BossPhase.Spell };

        bool sameBossAlive = _practice == null
                             && _boss is { Alive: true }
                             && _boss.Phase != BossPhase.Escaping
                             && ReferenceEquals(_boss, _prevBoss);

        if (_prevBossPhase == BossPhase.Spell)
        {
            if (taintedNow)
                _spellCardClean = false;

            bool spellEnded = !inSpellNow
                              || !ReferenceEquals(_boss, _prevBoss)
                              || _boss!.CurrentSpellIndex != _prevBossSpellIndex
                              || !ReferenceEquals(_boss.CurrentSpell, _prevBossSpell);
            if (spellEnded)
            {
                if (_spellCardClean && _abilities.OnCleanSpellCapture())
                    _root.Audio.PlaySfx("bonus", 0.55);

                if (sameBossAlive)
                    SpawnPowerFan(_boss!.X, _boss.Y, bigCount: 1, smallCount: 4, allowCoinAtFullPower: true);

                _spellCardClean = inSpellNow && !taintedNow;
            }
        }
        else if (inSpellNow)
        {
            if (_prevBossPhase == BossPhase.NonSpell && sameBossAlive)
                SpawnPowerFan(_boss!.X, _boss.Y, bigCount: 1, smallCount: 4, allowCoinAtFullPower: true);

            _spellCardClean = !taintedNow;
        }
        else
        {
            _spellCardClean = false;
        }

        _prevBoss = _boss;
        _prevBossPhase = _boss?.Phase;
        _prevBossSpellIndex = _boss?.CurrentSpellIndex ?? 0;
        _prevBossSpell = _boss?.CurrentSpell;
    }

    private void ApplyAuraBurn(double baseDamage)
    {
        if (_player.Dead)
            return;
        double globalMult = 1.0 + _fx.DamagePct / 100.0;
        double radius = _abilities.AuraRadius;
        List<ICombatTarget> targets = BuildCombatTargets();
        for (int i = 0; i < targets.Count; i++)
        {
            ICombatTarget target = targets[i];
            if (!target.Alive)
                continue;
            if (!target.Hitbox.HitCircle(_player.X, _player.Y, radius))
                continue;

            double dmg = baseDamage * globalMult * TargetDamageMultiplier(target);
            if (target.TakeDamage(dmg, DamageSource.Main))
                RegisterKill(target);
        }
    }

    private void TriggerSeismicWave()
    {
        _manager.BurstCancelBullets(_player.X, _player.Y,
            CharacterAbilityState.TankSeismicCancelRadius, new BulletColor(235, 200, 120));

        double globalMult = 1.0 + _fx.DamagePct / 100.0;
        double radius = CharacterAbilityState.TankSeismicDamageRadius;
        List<ICombatTarget> targets = BuildCombatTargets();
        for (int i = 0; i < targets.Count; i++)
        {
            ICombatTarget target = targets[i];
            if (!target.Alive)
                continue;
            if (!target.Hitbox.HitCircle(_player.X, _player.Y, radius))
                continue;

            double dmg = CharacterAbilityState.TankSeismicDamage * globalMult * TargetDamageMultiplier(target);
            if (target.TakeDamage(dmg, DamageSource.Main))
                RegisterKill(target);
        }
    }

    /// <summary>符卡打死了一个目标（源版 `on_enemy_killed`）。</summary>
    private void OnSpellKill(ISpellTarget target)
    {
        if (target is not ICombatTarget combat)
            return;

        // 同一目标只登记一次（子弹与符卡可能同帧都打到它）
        if (_killed.Contains(combat))
            return;

        RegisterKill(combat);
    }

    /// <summary>
    /// Bomb 卡看到的世界：自机位置、当前一帧的场上目标（小怪 + Boss）、弹幕管理器。
    /// 目标列表每帧重建一次（源版每次都是现取 `get_active_enemies()`）。
    /// </summary>
    private sealed class StageSpellHost : ISpellHost
    {
        private readonly StageState _state;
        private readonly List<ISpellTarget> _targets = new();

        public StageSpellHost(StageState state) => _state = state;

        public double PlayerX => _state._player.X;
        public double PlayerY => _state._player.Y;
        public IReadOnlyList<ISpellTarget> Targets => _targets;
        public BulletManager Bullets => _state._manager;

        public void OnSpellKill(ISpellTarget target) => _state.OnSpellKill(target);

        public void Refresh()
        {
            // 目标表与碰撞同口径（源版 `_attackable_enemies` 也是现取 get_active_enemies）
            _targets.Clear();
            foreach (ICombatTarget target in _state.BuildCombatTargets())
            {
                if (target is ISpellTarget spellTarget)
                    _targets.Add(spellTarget);
            }
        }
    }

    /// <summary>调试：--boss-spell N 把 Boss 血量压到第 N 张符卡的触发线下。</summary>
    private void ApplyBossSpellStart(BossEntity boss)
    {
        // N = 1..普通符卡数；N = 普通符卡数 + 1 表示直接看 Last Spell
        if (_root.BossSpellStart == boss.SpellCards.Count + 1 && boss.LastSpell != null)
        {
            boss.Entering = false;
            boss.CurrentSpellIndex = boss.SpellCards.Count;
            boss.UseRevivedHealth(boss.CurrentSpellIndex);
            boss.StartSpell(boss.LastSpell);
            return;
        }

        if (_root.BossSpellStart <= 0 || _root.BossSpellStart > boss.SpellCards.Count)
            return;
        int index = _root.BossSpellStart - 1;
        boss.UseRevivedHealth(index);
        double threshold = boss.SpellCards[index].HpThreshold ?? 1.0;
        boss.CurrentSpellIndex = index;
        boss.Hp = boss.MaxHp * threshold;
        if (boss.SpellCards[index].Pattern != Stage4Spells.PrecursorsReturn)
            boss.Hp *= 0.95;
        boss.NonSpellMinDuration = 0;
    }

    /// <summary>
    /// 阶段机给出的信号：出 Boss / 道中击破 / 通关。
    /// 源版对应 stage1.py 的 _begin_mid_boss、mid_boss 分支里的 ramp 回落、
    /// 以及 cleared 的收尾。
    /// </summary>
    private void HandleStageSignal(StageSignal signal)
    {
        StageTimeline timeline = _plan.Timeline;
        GD.Print($"[Stage] {signal} @ 第 {_director?.Frame ?? 0} 帧（{_director?.Phase}）");

        if (timeline.BossRush.Length > 0)
        {
            HandleBossRushSignal(signal, timeline, _director!.EncounterIndex);
            return;
        }

        switch (signal)
        {
            case StageSignal.MidBossSpawn:
                if (timeline.DismissEnemiesOnBossSpawn)
                    _enemies.DismissAll();
                else
                    _enemies.RetreatActiveAndCancelPending();
                _boss = timeline.CreateMidBoss?.Invoke();
                _bossIsMid = true;
                _prevBossCountdown = null;
                _bossEscapeSfxPlayed = false;
                if (_boss == null)
                    return;

                // 调试：--boss-spell N 对道中 Boss 同样生效（直接看石符等专属符卡）
                ApplyBossSpellStart(_boss);

                // 调试：--boss-hp 对道中 Boss 同样生效（截「击破后残留」这类状态用）
                if (_root.BossHpOverride > 0)
                {
                    _boss.MaxHp = _root.BossHpOverride;
                    _boss.Hp = _root.BossHpOverride;
                }

                _view.BindBoss(_boss, timeline.MidBossSprite, timeline.MidBossSpriteHeight);
                _bossDropsDone = false;
                // 源版 BOSS_BG_SPEED_MULT = 2.0，2s 平滑过渡
                _view.RampBackgroundSpeed(2.0, 2.0);
                if (timeline.StageNum is 1 or 2 or 3 or 4)
                    _view.SetStage1MidBossMood(true);
                _root.Audio.PlaySfx("enemy_down_boss", 0.4);
                if (!timeline.SkipMidBossDialogue && timeline.StageNum >= 2
                    && StartDialogue($"stage{timeline.StageNum}_mid_pre", isPre: true))
                    _boss.HoldCombat();
                break;

            case StageSignal.MidBossDefeated:
                // 道中 Boss 倒下或超时撤退：背景速度回落，后段波次由阶段机挂上
                _view.RampBackgroundSpeed(1.0, 2.0);
                if (timeline.StageNum is 1 or 2 or 3 or 4)
                    _view.SetStage1MidBossMood(false);
                if (_boss != null)
                {
                    _boss.SpellBannerActive = false;
                    _view.RefreshBoss(_boss);
                }
                if (_boss?.Escaped == true)
                    break;
                // 奖励掉落（源版 bonus_drops，一面配置为 Overflux Power Orb）
                SpawnBonusDrops(_boss);
                bool hasMidPost = !timeline.SkipMidBossDialogue && timeline.StageNum >= 2
                    && StartDialogue($"stage{timeline.StageNum}_mid_post", isPre: false);
                if (timeline.StageNum == 4 && !hasMidPost)
                    _view.TransitionBackground(4.5f);
                break;

            case StageSignal.BossSpawn:
                if (timeline.DismissEnemiesOnBossSpawn)
                    _enemies.DismissAll();
                else
                    _enemies.RetreatActiveAndCancelPending();
                if (timeline.StageNum == 6)
                {
                    _stage6Approach = null;
                    _view.SetStage6Scene(null, 24);
                    if (_practice != null)
                        BeginStage6BossVisuals();
                }
                _boss = timeline.CreateBoss?.Invoke();
                _bossIsMid = false;
                _prevBossCountdown = null;
                _bossEscapeSfxPlayed = false;
                if (_boss == null)
                    return;

                if (timeline.StageNum == 4)
                {
                    _sadanPhaseDialogueSeen = Math.Max(0, _root.BossSpellStart - 1);
                    _boss.TerracottaDefeated = RollTerracottaDrops;
                }

                // 符卡练习：工厂里已经把 Boss 摆到指定符卡（arm_combat(0) + 血量压到
                // 该符卡触发线 + _start_spell），这里只绑视图、换 Boss 曲，不进对话。
                if (_practice != null)
                {
                    _view.BindBoss(_boss, timeline.BossSprite, timeline.BossSpriteHeight);
                    _bossDropsDone = true;      // 练习不产出掉落
                    _view.RampBackgroundSpeed(3.5, 2.0);
                    if (!_practice.MidBoss && timeline.StageNum != 6)
                        _view.RaiseCatacombsCamera();
                    break;
                }

                // 调试：--boss-hp 把血量压小，便于快速翻到后面几张符卡
                if (_root.BossHpOverride > 0)
                {
                    _boss.MaxHp = _root.BossHpOverride;
                    _boss.Hp = _root.BossHpOverride;
                }

                // 源版 _start_dialogue：Boss 先入场（不攻击、不显血条），对白结束后才开战
                _boss.HoldCombat();
                _view.BindBoss(_boss, timeline.BossSprite, timeline.BossSpriteHeight);
                _bossDropsDone = false;
                _view.RampBackgroundSpeed(3.5, 2.0);   // FINAL_BOSS_BG_SPEED_MULT

                // Boss 曲不在出场时换：源版 menu.py:1904-1918 是「对话结束后」才停道中曲、
                // 播一遍 Boss 开场曲。出场就切会让战前对话配着 Boss 曲。
                if (!StartDialogue($"stage{timeline.StageNum}_boss_pre", isPre: true))
                {
                    if (timeline.StageNum is 1 or 2 or 3 or 4 or 6)
                        _view.TransitionBackground(4.5f);
                    StartBossMusic();
                    _boss.ArmCombat(36);
                    ApplyBossSpellStart(_boss);
                    if (timeline.StageNum == 6)
                        BeginStage6BossVisuals();
                    else
                        _view.RaiseCatacombsCamera();
                }
                break;

            case StageSignal.Cleared:
                // 符卡练习：结符即击破，停在「符卡击破！」结算（源版 practice_done）
                if (_practice != null)
                {
                    BeginPracticeDone();
                    break;
                }
                // 源版 _start_defeat_dialogue：Boss 留在场上说完再结算
                if (_boss != null)
                {
                    // 符卡宣言横幅不要在战后对话里残留：清掉标志并立刻刷新 HUD
                    _boss.SpellBannerActive = false;
                    _view.RefreshBoss(_boss);
                }
                if (timeline.StageNum == 4)
                    _view.RampBackgroundSpeed(1.0, 2.0);
                if (!StartDialogue($"stage{timeline.StageNum}_boss_post", isPre: false))
                {
                    _view.RampBackgroundSpeed(1.0, 2.0);
                    BeginCleared();
                }
                break;
        }
    }

    private void HandleBossRushSignal(StageSignal signal, StageTimeline timeline, int encounterIndex)
    {
        if (_boss is { Alive: false } defeated)
        {
            DropBossPower();
            BossEncounter previous = timeline.BossRush[signal == StageSignal.Cleared
                ? encounterIndex : encounterIndex - 1];
            foreach (PickupKind kind in previous.BonusDrops)
                _bonusItems.Add(Pickup.Bonus(kind, defeated.X + NextDropJitter(10), defeated.Y));
            defeated.SpellBannerActive = false;
            _view.RefreshBoss(defeated);

            if (signal == StageSignal.Cleared)
            {
                _view.RampBackgroundSpeed(1, 2);
                PlayRushDialogue(previous.PostDialogue, isPre: false, BeginCleared);
                return;
            }

            PlayRushDialogue(previous.PostDialogue, isPre: true,
                () => SpawnRushBoss(timeline.BossRush[encounterIndex]));
            return;
        }

        SpawnRushBoss(timeline.BossRush[encounterIndex]);
    }

    private void SpawnRushBoss(BossEncounter encounter)
    {
        BossEntity boss = encounter.CreateBoss();
        _boss = boss;
        _bossIsMid = encounter.MidBoss;
        _bossDropsDone = false;
        if (_root.BossHpOverride > 0)
            boss.Hp = boss.MaxHp = _root.BossHpOverride;

        boss.HoldCombat();
        _view.BindBoss(boss, encounter.Sprite, encounter.SpriteHeight);
        _view.RampBackgroundSpeed(3.5, 2);
        if (_plan.Timeline.StageNum == 5)
            _view.SetStage5Encounter(encounter.Name, 3.6f);
        GD.Print($"[{_plan.Name}] {encounter.Name}");
        PlayRushDialogue(encounter.PreDialogue, isPre: true, () =>
        {
            if (encounter.Name is "Maxor" or "Barry")
                StartBossMusic();

            if (_root.BossSpellStart == boss.SpellCards.Count + 1 && boss.LastSpell != null)
            {
                boss.ArmCombat(0);
                ApplyBossSpellStart(boss);
                return;
            }

            int selected = _root.BossSpellStart - 1;
            if (selected < 0 || selected >= boss.SpellCards.Count)
                selected = encounter.OpenWithSpell ? 0 : -1;
            if (selected >= 0)
            {
                SpellCard card = boss.SpellCards[selected];
                boss.UseRevivedHealth(selected);
                boss.Hp = boss.MaxHp * (card.HpThreshold ?? 1);
                boss.Entering = false;
                boss.EntryTimer = 0;
                boss.ArmCombat(0);
                boss.CurrentSpellIndex = selected;
                boss.StartSpell(card);
            }
            else
            {
                boss.ArmCombat(36);
            }
        });
    }

    private void PlayRushDialogue(string? eventName, bool isPre, Action next)
    {
        if (eventName != null && StartDialogue(eventName, isPre))
            _afterRushDialogue = next;
        else
            next();
    }

    /// <summary>关底 Boss 曲：先播开场曲一遍，播完接循环曲（源版 STAGE1_BOSS_MUSIC_START / LOOP）。</summary>
    private void StartBossMusic()
    {
        StageTimeline timeline = _plan.Timeline;
        _root.Audio.StopMusic();
        _root.Audio.PlayMusicSequence(timeline.BossBgmStart, timeline.BossBgmLoop);
        if (BossBgmTitle != null)
            BossBgmTitleFrame = 0;
    }

    /// <summary>
    /// 弹出对话层。台词按「自机 × 事件」取（源版 route_dialogue_lines）；
    /// 没有配置就返回 false，由调用方直接进入下一步。
    /// </summary>
    private bool StartDialogue(string eventName, bool isPre, bool resumesBoss = false)
    {
        string? defeatedSpeaker = _boss is { Alive: false } defeated ? defeated.Name : null;
        DialogueScript? script = DialogueCatalog.Get(Run.Character.Key, eventName, _boss?.Name,
                                                    _root.Config.BossArt, defeatedSpeaker);
        if (script == null || script.IsEmpty)
            return false;

        // 一面 2.8s 连续飞行切入 Arachne's Sanctuary；二面 2.8s 穿过 Dragon's Gate 飞入 Dragon's Nest
        if (_plan.Timeline.StageNum is 1 or 2 or 3 or 4 or 6 && isPre && !_bossIsMid && !resumesBoss)
            _view.TransitionBackground(4.5f);

        _dialogueIsPre = isPre;
        _dialogueResumesBoss = resumesBoss;
        _dialogue = new UI.DialogueOverlay(_root, script, _root.DialoguePageStart,
                                           _root.AutoDialogue && (isPre || _root.AutoDialogueAll));
        _root.UiLayer.AddChild(_dialogue);
        GD.Print($"[Dialogue] {eventName}  {script.Lines.Count} 条（{(isPre ? "战前" : "战后")}）");
        return true;
    }

    private void EndDialogue()
    {
        _dialogue?.QueueFree();
        _dialogue = null;
        GD.Print($"[Dialogue] 结束（{(_dialogueIsPre ? "战前" : "战后")}）");

        if (_afterRushDialogue is { } next)
        {
            _afterRushDialogue = null;
            next();
            return;
        }

        if (_dialogueResumesBoss)
        {
            _dialogueResumesBoss = false;
            _boss?.ArmCombat(0);
            return;
        }

        if (_bossIsMid)
        {
            if (_dialogueIsPre)
                _boss?.ArmCombat(36);
            else if (_plan.Timeline.StageNum == 4)
                _view.TransitionBackground(4.5f);
            return;
        }

        if (_dialogueIsPre)
        {
            // 源版 menu.py:1904-1919：对话结束 → 停道中曲 → 播一遍 Boss 战开场曲
            // → stage.on_dialogue_end() 里 ArmCombat(36)
            StartBossMusic();
            if (_boss is { } boss)
            {
                boss.ArmCombat(36);
                ApplyBossSpellStart(boss);
            }
            if (_plan.Timeline.StageNum == 6)
                BeginStage6BossVisuals();
            else
                _view.RaiseCatacombsCamera();
            return;
        }

        _view.RampBackgroundSpeed(1.0, 2.0);
        BeginCleared();
    }

    private void CheckSadanPhaseDialogue(BossEntity boss)
    {
        if (_plan.Timeline.StageNum != 4 || _practice != null || _bossIsMid || _dialogue != null ||
            boss.Phase != BossPhase.NonSpell || boss.CurrentSpellIndex is not (1 or 2) ||
            boss.CurrentSpellIndex <= _sadanPhaseDialogueSeen)
            return;

        _sadanPhaseDialogueSeen = boss.CurrentSpellIndex;
        if (StartDialogue($"stage4_boss_phase{boss.CurrentSpellIndex}", isPre: true, resumesBoss: true))
        {
            boss.HoldCombat();
            _manager.CancelAllEnemyBullets();
        }
    }

    private void TickStage6Approach()
    {
        if (_stage6Approach is not { } approach)
            return;
        int frame = Stage6Frame + 1;
        _view.SetBackgroundDarkness(Stage6Approach.DarknessAt(frame));
        if (frame == StageCatalog6.Fortress)
        {
            _view.RampBackgroundSpeed(2.2, 2);
            _view.RaiseCatacombsCamera(70, 2);
        }
        approach.Tick(frame, _enemies, _manager, _player.X, _player.Y);
        if (approach.Skull is { Alive: true } skull)
            EnemySprites.ApplyHitbox(skull);
        string? scene = approach.CurrentGhost?.Name switch
        {
            "Necron" => "backgrounds/stage6/NecronP.png",
            { } name => $"backgrounds/stage5/{name.ToLowerInvariant()}/bg.png",
            _ => null,
        };
        _view.SetStage6Scene(scene, scene == null ? 36 : 20);
    }

    private void BeginStage6BossVisuals()
    {
        _view.SetBackgroundDarkness(40);
        _view.RaiseCatacombsCamera(122, 2.4);
    }

    private bool TrySkipToKaemanSpell()
    {
        if (_plan.Timeline.StageNum != 6 || !_dialogueIsPre || _boss is not { } boss)
            return false;
        for (int index = 0; index <= boss.SpellCards.Count; index++)
        {
            if (!_root.Input.IsJustPressed((Key)((int)Key.Key1 + index)) &&
                !_root.Input.IsJustPressed((Key)((int)Key.Kp1 + index)))
                continue;
            SpellCard? card = index == boss.SpellCards.Count ? boss.LastSpell : boss.SpellCards[index];
            if (card == null)
                return false;

            EndDialogue();
            boss.ArmCombat(0);
            boss.Entering = false;
            boss.EntryTimer = 0;
            boss.CurrentSpellIndex = index;
            boss.Hp = boss.MaxHp * card.HpThreshold.GetValueOrDefault();
            boss.StartSpell(card);
            return true;
        }
        return false;
    }

    private bool TrySkipToSadanSpell()
    {
        if (_plan.Timeline.StageNum != 4 || _bossIsMid || !_dialogueIsPre || _dialogueResumesBoss ||
            _boss is not { LastSpell: { } last } boss)
            return false;

        bool giants = _root.Input.IsJustPressed(Key.G);
        if (!giants && !_root.Input.IsJustPressed(Key.H))
            return false;

        EndDialogue();
        boss.ArmCombat(0);
        boss.Entering = false;
        boss.EntryTimer = 0;
        boss.CurrentSpellIndex = _sadanPhaseDialogueSeen = giants ? 1 : boss.SpellCards.Count;
        SpellCard card = giants ? boss.SpellCards[1] : last;
        if (giants)
            boss.Hp = boss.MaxHp * card.HpThreshold.GetValueOrDefault();
        boss.StartSpell(card);
        return true;
    }

    private void BeginGameOver()
    {
        _gameOver = true;
        _endFrames = 0;
        _root.Audio.PlaySfx("cancel_menu");
    }

    internal void SavePracticeAttempt()
    {
        if (_recording == null) return;
        var attempt = _recording;
        _recording = null;
        _root.PracticeLog.Save(attempt);
        if (_root.PracticeLog.Error is { } error)
        {
            GD.PushWarning($"[Practice] {error}");
            _root.ShowNotice("记录保存失败，请检查 practice-records 目录", 4000);
        }
    }

    /// <summary>符卡练习：结符即击破（源版 practice_done 分支）。</summary>
    private void BeginPracticeDone()
    {
        if (_practiceDone)
            return;
        _practiceDone = true;
        _practiceDoneTimer = 0;
        _manager.ClearEnemyBullets();
        _manager.PlayerBullets.Clear();
        _shot.ResetCadence();
        _view.ClearAllBulletSprites();
        _view.HideBossBody();
        _view.ClearBossHud();
        _root.Audio.PlaySfx("ok");
        _hud.QueueRedraw();
    }

    /// <summary>练习结算画面：R/Z/Space 重试当前符卡、N 下一张、Esc/Backspace 返回选择。</summary>
    private void TickPracticeEnd()
    {
        _practiceDoneTimer++;
        InputService keys = _root.Input;
        if (keys.IsJustPressed(Key.R) || keys.IsJustPressed(Key.Z) || keys.IsJustPressed(Key.Space))
        {
            RestartPractice();
            return;
        }
        if (keys.IsJustPressed(Key.N))
        {
            NextPracticeCard();
            return;
        }
        if (keys.IsJustPressed(Key.Escape) || keys.IsJustPressed(Key.Backspace))
            BackToPracticeSelect();
    }

    private void RestartPractice()
    {
        if (_practice != null)
        {
            _practiceRestarting = true;
            _root.StartPractice(_practice);
        }
    }

    private void NextPracticeCard()
    {
        if (_practice == null)
            return;
        List<PracticeEntry> entries = PracticeCatalog.Entries;
        int entryIdx = Math.Clamp(_practice.EntryIndex, 0, entries.Count - 1);
        PracticeEntry entry = entries[entryIdx];
        if (entry.Cards.Count == 0)
            return;
        _root.StartPractice(PracticeCatalog.MakeInfo(entry, _practice.CardIndex + 1, entryIdx));
    }

    private void BackToPracticeSelect()
    {
        _root.Audio.StopMusic();
        _root.Machine.Switch(new UI.PracticeSelectState(_root));
    }

    private void BeginCleared()
    {
        if (_cleared || _gameOver)
            return;

        _cleared = true;
        _endFrames = 0;

        // 通关时场上还没捡的装备掉落一并收下（关底 Boss 倒下后若没有战后对话，
        // 玩家根本来不及去捡）
        for (int i = _bonusItems.Count - 1; i >= 0; i--)
        {
            if (_bonusItems[i].Kind != PickupKind.Equipment)
                continue;
            Pickup leftover = _bonusItems[i];
            _bonusItems.RemoveAt(i);
            CollectBonus(leftover);
        }

        // 源版通关分支（关卡结束、进休整之前）的两条结算：
        //   · Necromancer Lord Leggings —— 本关未失残机 → +残机 / +Bomb
        //   · Tarantula Helmet —— 本关失残机 &gt;1 → +1 Bomb
        (int endLives, int endBombs) = _fx.StageEndBonus();
        if (endLives != 0)
        {
            Run.Lives = Math.Min(PlayerState.MaxLives, Run.Lives + endLives);
            _player.Lives = Run.Lives;
        }

        if (endBombs != 0)
        {
            Run.Bombs = Math.Min(PlayerState.MaxBombs, Run.Bombs + endBombs);
            _player.Bombs = Run.Bombs;
        }

        _root.Audio.PlaySfx("ok");
        // 收掉 Boss 立绘 / 血条 / 横幅，但**保留**符卡背景让它把 36 帧淡出播完
        // （源版 cleared 阶段仍会推进 boss.spell_bg，画面上不会「啪」地切掉）
        _view.HideBossBody();
        _view.ClearBossHud();
        // 通关：把残留敌弹收掉，浮层上不再重复写一行「Stage Clear」
        // 源版 _player_die：clear_all() 把自机弹与敌弹一起清空（无消弹动画），
        // 再复位弹幕精灵账本
        _manager.ClearEnemyBullets();
        _manager.PlayerBullets.Clear();
        _shot.ResetCadence();
        _view.ClearAllBulletSprites();
    }

    /// <summary>
    /// 结算画面：背景继续滚、自机停在原地，等玩家按键。
    ///   残机耗尽 → R 重开本局 / Esc 回主菜单（源版 game_over 分支）
    ///   通关     → 半秒后 Enter/Z/Space/Esc 继续（结算界面属 M3，先回主菜单）
    /// </summary>
    private void TickEnding(double dt)
    {
        _endFrames++;
        _view.AdvanceBackground(dt);
        if (BossBgmTitleFrame is >= 0 and < 260)
            BossBgmTitleFrame++;
        // 击破演出与符卡背景淡出要继续播完（源版 cleared 阶段仍在推进 boss.spell_bg）
        _view.TickCombatFx(dt);
        _view.TickSpellBackground(dt);
        _view.UpdatePlayer(_player, _blink, syncOptions: false);
        SyncPlayerOptions(advanceAnimation: !_gameOver);
        _hud.QueueRedraw();

        InputService keys = _root.Input;

        if (_gameOver)
        {
            if (keys.IsJustPressed(Key.R))
                RetryStage();
            else if (keys.IsJustPressed(Key.Escape))
                ReturnToMenu();

            return;
        }

        if (_endFrames < 30)
            return;

        if (keys.IsJustPressed(Key.Enter) || keys.IsJustPressed(Key.Z) ||
            keys.IsJustPressed(Key.Space) || keys.IsJustPressed(Key.Escape))
        {
            // 源版 menu.py:2131：通关 → 有 Boss 奖励池先走三选一，再进休整界面；
            // 没带背包的战斗（Ex 面 / 直进调试）仍回主菜单。
            if (Run.Inventory != null && !Run.Extra)
            {
                _root.Audio.StopMusic();
                int stageNum = _plan.Timeline.StageNum;
                List<string>? pool = TouhouTransfered.Game.Assets.ItemData.Catalog.BossRewardPools.GetValueOrDefault(stageNum);
                if (pool is { Count: > 0 })
                    _root.Machine.Switch(new UI.BossRewardState(_root, Run, stageNum, pool));
                else
                    _root.Machine.Switch(new UI.IntermissionState(_root, Run, stageNum, preStart: false));
            }
            else
            {
                ReturnToMenu();
            }
        }
    }

    /// <summary>
    /// 重开本局（源版 _restart）：同一面从头再打，数值回到出征状态。
    /// 因为开局火力还是占位值（M3 道具接入后改回 0），这里同样走 RunState.Create。
    /// </summary>
    private void RetryStage()
    {
        RunState run = RunState.Create(Run.Character.Key, Run.Difficulty.Key, Run.Extra,
                                       _root.PowerOverride >= 0 ? _root.PowerOverride : null);
        _root.SwitchStage(run, shiftFrames: 0, stageNum: _plan.Timeline.StageNum);
    }

    private void ReturnToMenu()
    {
        _root.Audio.ResumeMusic();   // 暂停状态下放弃本局时，别把「暂停」带出去
        _root.Audio.StopMusic();
        _root.Machine.Switch(new UI.MainMenuState(_root));
    }

    private void UpdateStatus()
    {
        _root.ExtraStatus = new[]
        {
            $"关卡 {_plan.Name} · {Run.Difficulty.Label} · {Run.Character.Label}",
            $"残机 {Run.Lives}   符卡 {Run.Bombs}   火力 {_player.Power}   擦弹 {Run.Graze}",
            $"场上 敌机 {_enemies.GetActiveEnemies().Count}   敌弹 {_manager.EnemyAlive}   " +
            $"自机弹 {_manager.PlayerAlive}   射线 {_view.RaysOnScreen}   击破 {_kills}",
        };
    }
}
