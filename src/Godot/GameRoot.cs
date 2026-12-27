using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TouhouTransfered.Core.Config;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.State;
using TouhouTransfered.Core.Time;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Audio;
using TouhouTransfered.Game.Debug;
using TouhouTransfered.Game.Presentation;

namespace TouhouTransfered.Game;

/// <summary>
/// 工程根节点：装配引擎服务，驱动主循环。
///
/// 对应源版 src/engine/game.py 的 Game 类，但逻辑与 Godot 的边界很清楚：
///   • 状态机 / 流速累加 / 配置读写都在 Core（纯 C#，可单测、可对拍）；
///   • 本类只做「取窗口尺寸 → 交给呈现层 → 每帧推进一次 → 画调试层」。
/// </summary>
public partial class GameRoot : Node
{
    public static GameRoot Instance { get; private set; } = null!;

    public GameConfig Config { get; private set; } = new();
    public string ConfigPath { get; private set; } = string.Empty;
    public string ConfigError { get; private set; } = string.Empty;
    public SpeedAccumulator Speed { get; } = new();
    public StateMachine Machine { get; } = new();
    public InputService Input { get; } = new();
    internal PracticeRecorder PracticeLog { get; set; } = null!;

    /// <summary>音频（音乐 + 音效），音量跟随 config.json。</summary>
    public AudioService Audio { get; } = new();
    public ScreenPresenter Presenter { get; private set; } = null!;

    /// <summary>界面层（窗口坐标系，黑场遮罩之下）。预留给需要原生分辨率的浮层。</summary>
    public CanvasLayer UiLayer { get; private set; } = null!;

    /// <summary>界面绘制根（960×720 逻辑画布，界面节点挂这里）。</summary>
    public Control UiRoot { get; private set; } = null!;

    public string NoticeText { get; private set; } = string.Empty;

    /// <summary>当前这一局（选人 / 难度 / 残机符卡火力），未开局时为 null。</summary>
    public RunState? Run { get; private set; }

    /// <summary>附加调试信息（基准模式用，调试浮层会把它画在面板下面）。</summary>
    public string[]? ExtraStatus { get; set; }

    public string? CapturePath => _capturePath;

    private ulong _noticeUntilMs;

    private DebugOverlay? _overlay;
    private UI.FpsOverlay? _fps;
    private UI.NoticeOverlay? _notice;
    private bool _hideFps;
    private Control? _uiRoot;
    private string? _capturePath;
    private int _benchBullets;
    private int _benchFrames = 240;
    private bool _demoFloor;
    private double _demoFloorScroll;
    private bool _demoLayer;
    private double _demoLayerTime;
    private bool _demoBattle;
    public bool SpawnDemoBullets { get; private set; }

    /// <summary>试玩场景自动按住 Z：截图验证弹幕用。</summary>
    public bool AutoShoot { get; private set; }

    /// <summary>试玩场景切到 Boss 战（Arachne + 一张符卡）。</summary>
    public bool BossDemo { get; private set; }

    /// <summary>开发用：自机不吃伤害，由 --invincible 或主菜单 BUG 热键开启。</summary>
    public bool Invincible { get; internal set; }
    private string _uiStart = "menu";

    /// <summary>命令行指定的难度（--difficulty EASY），只给截图 / 冒烟用。</summary>
    private string _difficultyStart = Difficulties.DefaultKey;

    /// <summary>--stage-jump 秒：把一面时间轴往前挪，便于直接看 20s / 47s 之后的内容。</summary>
    private int _stageShiftFrames;

    /// <summary>--stage-boss：只跑关底 Boss（调试三张符卡用）。</summary>
    private bool _stageBossOnly;

    /// <summary>--boss-hp N：调试用，把关底 Boss 的血量改小，便于快速翻到后几张符卡。</summary>
    public double BossHpOverride { get; private set; }

    /// <summary>--power N：调试用，覆盖出征火力（源版调试段塞 400/300 的同款手段）。</summary>
    public int PowerOverride { get; private set; } = -1;

    /// <summary>
    /// --items id1,id2：调试用，出征时直接装备这几件物品。
    /// 正式流程走 LoadoutState 选携带物，这条只用于「带装备跑一遍」的验证与截图。
    /// </summary>
    public string[] EquipItems { get; private set; } = System.Array.Empty<string>();

    /// <summary>--page N：--ui intermission 的初始页签（截图验证用）。</summary>
    public int PageStart { get; private set; } = -1;

    /// <summary>--stage-num N：--ui stage 直接进第 N 面。</summary>
    public int StageNumStart { get; private set; } = 1;

    /// <summary>--focus：调试用，自机强制低速（截图验证判定点缩放）。</summary>
    public bool ForceFocus { get; private set; }

    /// <summary>--boss-spell N：调试用，直接从第 N 张符卡开始（1 起）。</summary>
    public int BossSpellStart { get; private set; }

    /// <summary>--dialogue-page N：调试用，对话从第 N 条开始（0 起）。</summary>
    public int DialoguePageStart { get; private set; }

    /// <summary>--auto-dialogue：调试用，对话自动逐条推进（截图 / 长流程验证）。</summary>
    public bool AutoDialogue { get; private set; }

    /// <summary>--auto-dialogue-all：连战后对话也自动推进（跑到 Stage Clear 用）。</summary>
    public bool AutoDialogueAll { get; private set; }

    /// <summary>--lives N：调试用，改出征残机（截图残机图标行 / 复现 GameOver）。</summary>
    public int LivesOverride { get; private set; }

    /// <summary>--stage-pause：进战斗即暂停（截图暂停菜单）。</summary>
    public bool StartPaused { get; private set; }

    /// <summary>--bomb-at N / --hit-at N：第 N 帧自动放 Bomb / 模拟中弹（演出截图用）。</summary>
    public int BombAtFrame { get; private set; }
    public int HitAtFrame { get; private set; }
    public int CSkillAtFrame { get; private set; }

    /// <summary>--stage-clear / --stage-over：进战斗直接摆到结算画面（截图用）。</summary>
    public bool StartCleared { get; private set; }
    public bool StartGameOver { get; private set; }
    private int _frameCount;
    private const int CaptureDelayFrames = 45;

    /// <summary>--capture-delay N：把截图帧从默认 45 推迟到第 N 帧（验证长流程用）。</summary>
    private int _captureDelay = CaptureDelayFrames;

    public override void _Ready()
    {
        Instance = this;
        AssetLibrary.Initialize();

        string[] args = OS.GetCmdlineArgs();
        string? configArg = ReadArgValue(args, "--config");
#if GAME_CHECKS
        bool selfTest = args.Contains("--selftest") || args.Contains("--selftest-filter");
        bool report = args.Contains("--report");
        // 未显式指定文件的检查只用 GameConfig 的内存默认值。
        bool checking = selfTest || report || args.Any(a => a.StartsWith("--parity-", StringComparison.Ordinal)
            || a.StartsWith("--warehouse-", StringComparison.Ordinal));
        if (!checking || !string.IsNullOrEmpty(configArg))
#endif
        {
            ConfigPath = string.IsNullOrEmpty(configArg) ? ConfigPaths.ConfigFile : configArg;
            Config = ConfigStore.Load(ConfigPath, out string error);
            ConfigError = error;
            if (error.Length > 0)
                GD.PushWarning($"[Config] 读取失败，用默认值：{error}");
        }

        ApplyOverrides(args);
        _capturePath = ReadArgValue(args, "--capture");
        if (int.TryParse(ReadArgValue(args, "--capture-delay"), out int delay) && delay > 0)
            _captureDelay = delay;
        if (int.TryParse(ReadArgValue(args, "--bench-bullets") ?? string.Empty, out int benchCount))
            _benchBullets = benchCount;
        if (int.TryParse(ReadArgValue(args, "--bench-frames") ?? string.Empty, out int benchFrames))
            _benchFrames = benchFrames;
        _uiStart = ReadArgValue(args, "--ui") ?? "menu";
        PracticeLog = new(System.IO.Path.Combine(ConfigPaths.ConfigDirectory, "practice-records"))
        {
            Enabled = args.Contains("--record-practice")
        };
        string? characterArg = ReadArgValue(args, "--character");
        if (characterArg != null)
            Config.PlayerCharacter = PlayerCharacters.Normalize(characterArg);
        _difficultyStart = ReadArgValue(args, "--difficulty") ?? Difficulties.DefaultKey;
        string? stageJump = ReadArgValue(args, "--stage-jump");
        if (stageJump != null && double.TryParse(stageJump, NumberStyles.Float,
                                                 CultureInfo.InvariantCulture, out double jumpSeconds))
            _stageShiftFrames = (int)Math.Round(jumpSeconds * DisplayOptions.Fps);
        _stageBossOnly = args.Contains("--stage-boss");
        if (int.TryParse(ReadArgValue(args, "--stage-num") ?? string.Empty, out int stageNumArg) &&
            stageNumArg >= 1)
            StageNumStart = stageNumArg;
        string? bossHp = ReadArgValue(args, "--boss-hp");
        if (bossHp != null && double.TryParse(bossHp, NumberStyles.Float,
                                              CultureInfo.InvariantCulture, out double hp))
            BossHpOverride = hp;
        string? itemsArg = ReadArgValue(args, "--items");
        if (!string.IsNullOrWhiteSpace(itemsArg))
        {
            EquipItems = itemsArg.Split(',', System.StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < EquipItems.Length; i++)
                EquipItems[i] = EquipItems[i].Trim();
        }

        ForceFocus = args.Contains("--focus");

        // --ui intermission 配套：启动时直接翻到第 N 页（0=装备 1=背包 2=商店 3=锻造）
        if (int.TryParse(ReadArgValue(args, "--page") ?? string.Empty, out int pageStart) &&
            pageStart is >= 0 and <= 3)
            PageStart = pageStart;

        if (int.TryParse(ReadArgValue(args, "--power") ?? string.Empty, out int power))
            PowerOverride = Math.Clamp(power, 0, 400);
        if (int.TryParse(ReadArgValue(args, "--boss-spell") ?? string.Empty, out int spellNo))
            BossSpellStart = Math.Max(1, spellNo);
        if (int.TryParse(ReadArgValue(args, "--dialogue-page") ?? string.Empty, out int page))
            DialoguePageStart = Math.Max(0, page);
        AutoDialogue = args.Contains("--auto-dialogue");
        AutoDialogueAll = args.Contains("--auto-dialogue-all");
        if (int.TryParse(ReadArgValue(args, "--lives") ?? string.Empty, out int lives))
            LivesOverride = lives;
        StartPaused = args.Contains("--stage-pause");
        if (int.TryParse(ReadArgValue(args, "--bomb-at") ?? string.Empty, out int bombAt))
            BombAtFrame = bombAt;
        if (int.TryParse(ReadArgValue(args, "--hit-at") ?? string.Empty, out int hitAt))
            HitAtFrame = hitAt;
        if (int.TryParse(ReadArgValue(args, "--c-skill-at") ?? string.Empty, out int cSkillAt))
            CSkillAtFrame = cSkillAt;
        StartCleared = args.Contains("--stage-clear");
        StartGameOver = args.Contains("--stage-over");
        _demoBattle = args.Contains("--demo-battle");
        SpawnDemoBullets = args.Contains("--demo-bullets");
        AutoShoot = args.Contains("--autoshoot");
        BossDemo = args.Contains("--demo-boss");
        Invincible = args.Contains("--invincible");
        string? layerArg = ReadArgValue(args, "--demo-layer");
        if (layerArg != null)
        {
            _demoLayer = true;
            _ = double.TryParse(layerArg, System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out _demoLayerTime);
        }
        string? floorArg = ReadArgValue(args, "--demo-floor");
        if (floorArg != null)
        {
            _demoFloor = true;
            _ = double.TryParse(floorArg, System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out _demoFloorScroll);
        }

        Speed.SetSpeed(Config.GameSpeed);

        Audio.Initialize(this);
        Audio.ApplyVolumes(Config.MusicVolume, Config.SfxVolume);

#if GAME_CHECKS
        if (RunCommandLineCheck(args))
            return;
#endif
        // 与源版一致：60fps 上限，逻辑按帧步进（不是物理帧）
        Engine.MaxFps = DisplayOptions.Fps;
        GetWindow().Title = DisplayOptions.GameTitle;

        // 关掉引擎自带的拉伸，画面缩放完全由 Presenter 按源版规则计算
        GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
        GetWindow().ContentScaleFactor = 1.0f;

        ApplyDisplayMode();

        Presenter = new ScreenPresenter(this, () => Config.Mode,
                                        () => DisplayOptions.RenderScales[Config.RenderScaleIndex]);
        Presenter.Recalculate();

        // 窗口尺寸变化要重算呈现矩形（视口的渲染分辨率也跟着换）。根窗口的
        // WM 尺寸通知实测传不到普通 Node，这里直接挂 Window 的 size_changed。
        GetWindow().SizeChanged += OnWindowSizeChanged;

        _uiRoot = Presenter.CreateGameUiRoot("M0Root");
        UiRoot = _uiRoot;

        // 界面层：在呈现层之上、黑场遮罩之下（过渡时界面也会被压黑）
        UiLayer = new CanvasLayer { Name = "UiLayer", Layer = 1 };
        AddChild(UiLayer);

#if GAME_CHECKS
        if (selfTest || report)
        {
            string? filter = ReadArgValue(args, "--selftest-filter");
            if (args.Contains("--selftest-filter") && (filter == null || filter.StartsWith("--")))
                filter = "";
            QuitAfterCleanup(SelfTest.Run(this, report, filter));
            return;
        }
#endif
        bool demoMode = _benchBullets > 0 || _demoFloor || _demoLayer || _demoBattle;
        if (args.Contains("--demo-pattern"))
            _uiRoot.AddChild(new TestPattern { Name = "TestPattern" });

        var debugLayer = new CanvasLayer { Name = "DebugLayer", Layer = 10 };
        AddChild(debugLayer);
        _overlay = new DebugOverlay { Name = "DebugOverlay" };
        debugLayer.AddChild(_overlay);
        _overlay.Bind(this);
        _overlay.Visible = demoMode;   // 正常游玩不显示调试面板，F3 可切
        if (args.Contains("--hide-debug"))
            _overlay.Visible = false;
        ResizeOverlay();

        // 帧率常显（源版 _draw_fps 在所有界面之上）：单独一层，压过调试浮层
        var fpsLayer = new CanvasLayer { Name = "FpsLayer", Layer = 20 };
        AddChild(fpsLayer);
        _fps = new UI.FpsOverlay();
        fpsLayer.AddChild(_fps);
        _fps.Bind(this);
        if (args.Contains("--hide-fps"))
            _hideFps = true;

        // 全局提示条：在关卡战斗之外显示 NoticeText。
        var noticeLayer = new CanvasLayer { Name = "NoticeLayer", Layer = 15 };
        AddChild(noticeLayer);
        _notice = new UI.NoticeOverlay();
        noticeLayer.AddChild(_notice);
        _notice.Bind(this);

        // 初始界面：和源版一样，主循环开始前的状态压栈立即生效（不走黑场）
        if (_benchBullets > 0)
            Machine.Push(new Bench.BulletBench(this, _benchBullets, _benchFrames));
        else if (_demoFloor)
            Machine.Push(new Bench.FloorDemoState(this, _demoFloorScroll));
        else if (_demoBattle)
            Machine.Push(new Bench.BattleDemoState(this));
        else if (_demoLayer)
            Machine.Push(new Bench.LayerDemoState(this, _demoLayerTime));
        else if (_uiStart == "settings")
            Machine.Push(new UI.SettingsState(this));
        else if (_uiStart == "chara")
            Machine.Push(new UI.CharacterSelectState(this));
        else if (_uiStart == "difficulty")
            Machine.Push(new UI.DifficultyState(this));
        else if (_uiStart == "loadout")
            Machine.Push(new UI.LoadoutState(this));
        else if (_uiStart == "intermission")
        {
            // 调试入口：直进出发前休整（配 --items 装一批物品看四页效果）
            RunState run = RunState.Create(Config.PlayerCharacter, _difficultyStart,
                                           power: PowerOverride >= 0 ? PowerOverride : null);
            ApplyEquipOverride(run);
            Machine.Push(new UI.IntermissionState(this, run, 0, preStart: true));
        }
        else if (_uiStart == "reward")
        {
            // 调试入口：直进 Boss 三选一奖励（池子取第 1 面）
            RunState run = RunState.Create(Config.PlayerCharacter, _difficultyStart,
                                           power: PowerOverride >= 0 ? PowerOverride : null);
            ApplyEquipOverride(run);
            List<string>? pool = Assets.ItemData.Catalog.BossRewardPools.GetValueOrDefault(1);
            Machine.Push(new UI.BossRewardState(this, run, 1,
                pool ?? new List<string>()));
        }
        else if (_uiStart == "practice")
            Machine.Push(new UI.PracticeSelectState(this));
        else if (_uiStart == "storage")
            Machine.Push(new UI.IntermissionState(this));
        else if (_uiStart == "debug-range")
            StartDebugRange();
        else if (_uiStart is "stage" or "loading")
        {
            RunState run = RunState.Create(Config.PlayerCharacter, _difficultyStart,
                                           extra: StageNumStart == Core.Stage.StageCatalogEx.Number,
                                           power: PowerOverride >= 0 ? PowerOverride : null);
            ApplyEquipOverride(run);
            SwitchStage(run, null, StageNumStart, showLoading: _uiStart == "loading");
        }
        else
            Machine.Push(new UI.MainMenuState(this));
        Machine.LoopStarted = true;

        // 截图 / 冒烟：启动时挂一条提示（验证全局提示条）
        string? bootNotice = ReadArgValue(args, "--notice");
        if (!string.IsNullOrEmpty(bootNotice))
            ShowNotice(bootNotice, 600000);

        GD.Print($"[Boot] Godot {Engine.GetVersionInfo()["string"]}");
        GD.Print($"[Boot] 窗口 {DisplayServer.WindowGetSize()}  画面 {Presenter.Rect.Width}×{Presenter.Rect.Height} " +
                 $"({Presenter.Rect.Scale:0.00}x, {Config.ScaleMode})");
        GD.Print($"[Boot] 配置 {ConfigPath}{(ConfigError.Length > 0 ? " (读取异常)" : "")}");
    }

    /// <summary>
    /// --items 的实现：建一个只装了这几件物品的背包并装备上，再交给 RunState 聚合效果。
    /// 只是调试入口 —— 正式出征的携带物由 LoadoutState 扣仓库后写进同一个字段。
    /// </summary>
    /// <summary>
    /// 开一局符卡练习（源版 practice_info 那条路）：满火力、无掉落、结符即击破。
    /// 每次重试 / 下一张都走这里重建，保证残机与符卡状态复位。
    /// </summary>
    public void StartPractice(Core.Session.PracticeInfo info)
    {
        RunState run = RunState.Create(Config.PlayerCharacter, Difficulties.DefaultKey,
                                       extra: info.StageNum == Core.Stage.StageCatalogEx.Number,
                                       power: RunState.FullPower);
        Run = run;
        Machine.Switch(new UI.StageLoadingState(this, run, info.StageNum,
            () => Battle.StagePlan.ForPractice(info), info));
    }

    private void ApplyEquipOverride(RunState run)
    {
        if (EquipItems.Length == 0)
            return;

        var inventory = new Core.Items.ItemInventory(Assets.ItemData.Catalog);
        foreach (string id in EquipItems)
        {
            if (!Assets.ItemData.Catalog.Items.ContainsKey(id))
            {
                GD.PrintErr($"[Boot] --items 未知物品：{id}");
                continue;
            }

            inventory.AddItem(id, 1);
            (bool ok, string? err) = inventory.Equip(id);
            if (!ok)
                GD.PrintErr($"[Boot] --items 装备失败 {id}: {err}");
        }

        run.SetInventory(inventory, 1);
    }

    public override void _Process(double delta)
    {
        if (Presenter == null)
            return;

        Input.Poll(GetViewport().GetMousePosition());
        Input.SetLogicalMouse(Presenter.ToLogical(Input.WindowMouse));

        Machine.Tick(delta, Speed, Input.ClearOneShot);
        Presenter.SetFade(Machine.Transition?.Alpha() ?? 0);
        Input.EndFrame();

        if (NoticeText.Length > 0 && Time.GetTicksMsec() > _noticeUntilMs)
            NoticeText = string.Empty;

        _overlay?.QueueRedraw();
        if (_fps != null)
        {
            _fps.Visible = !_hideFps;
            if (!_hideFps)
                _fps.QueueRedraw();
        }

        _notice?.QueueRedraw();


        if (_capturePath != null && _benchBullets == 0 && ++_frameCount == _captureDelay)
        {
            SaveCapture(_capturePath);
            GetTree().Quit(0);
        }
    }

    public void SaveCapture(string path)
    {
        Image image = GetViewport().GetTexture().GetImage();
        string dir = path.GetBaseDir();
        if (!string.IsNullOrEmpty(dir))
            DirAccess.MakeDirRecursiveAbsolute(dir);
        Error err = image.SavePng(path);
        GD.Print($"[Capture] {path}  {image.GetWidth()}×{image.GetHeight()}  err={err}");
    }

    /// <summary>命令行覆盖显示设置（只影响本次运行，不写回配置）。</summary>
    private void ApplyOverrides(string[] args)
    {
        string? resolution = ReadArgValue(args, "--res-index");
        if (resolution != null && int.TryParse(resolution, out int index))
            Config.ResolutionIndex = Math.Clamp(index, 0, DisplayOptions.Resolutions.Length - 1);

        string? renderScale = ReadArgValue(args, "--render-scale");
        if (renderScale != null && int.TryParse(renderScale, out int factor))
            Config.RenderScaleIndex = Math.Clamp(factor, 0, DisplayOptions.RenderScales.Length - 1);

        string? scale = ReadArgValue(args, "--scale-mode");
        if (scale != null && Array.IndexOf(GameConfig.ScaleModes, scale) >= 0)
            Config.ScaleMode = scale;

        string? fullscreen = ReadArgValue(args, "--fullscreen-window");
        if (fullscreen != null)
            Config.Fullscreen = fullscreen is "1" or "true";
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        Input.HandleEvent(@event);

        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
            return;

        if (Machine.Current is UI.MainMenuState menu && Machine.Transition is not { Direction: > 0 })
            menu.HandleInvincibilityKey(key.Keycode);

        switch (key.Keycode)
        {
            case Key.F11:
                ToggleFullscreen();
                GetViewport().SetInputAsHandled();
                break;
            case Key.F8:
                ChangeSpeed(-GameConfig.GameSpeedStep);
                GetViewport().SetInputAsHandled();
                break;
            case Key.F9:
                ChangeSpeed(GameConfig.GameSpeedStep);
                GetViewport().SetInputAsHandled();
                break;
            case Key.F10:
                ResetSpeed();
                GetViewport().SetInputAsHandled();
                break;
            case Key.F12:
                {
                    // 截图快捷键（源版没有，工具走命令行）：存到 previews/ 下，带时间戳
                    string name = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    string path = System.IO.Path.Combine(ConfigPaths.ConfigDirectory, "previews", $"shot-{name}.png");
                    SaveCapture(path);
                    ShowNotice($"截图已保存 previews/shot-{name}.png", 2500);
                    GetViewport().SetInputAsHandled();
                    break;
                }
            case Key.F3:
                if (_overlay != null)
                    _overlay.Visible = !_overlay.Visible;
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    public override void _Notification(int what)
    {
        switch (what)
        {
            case (int)NotificationWMCloseRequest:
                if (Machine.Current is Battle.StageState stage)
                    stage.SavePracticeAttempt();
                break;
            case (int)NotificationWMWindowFocusOut:
                Input.OnFocusLost();
                break;
            case (int)NotificationWMSizeChanged:
                OnWindowSizeChanged();
                break;
        }
    }

    /// <summary>窗口尺寸变化：重算呈现矩形（视口渲染分辨率 = 画面矩形）。</summary>
    private void OnWindowSizeChanged()
    {
        Presenter?.Recalculate();
        ResizeOverlay();
    }

    // --- 显示 ---

    /// <summary>窗口模式下的窗口尺寸：取设置的分辨率并限制在桌面范围内（源版 _window_size）。</summary>
    public Vector2I DesiredWindowSize()
    {
        (int wantW, int wantH) = DisplayOptions.Resolutions[Config.ResolutionIndex];
        Vector2I desktop = DisplayServer.ScreenGetSize();
        if (desktop.X > 0 && desktop.Y > 0)
        {
            wantW = Math.Min(wantW, desktop.X);
            wantH = Math.Min(wantH, desktop.Y);
        }

        return new Vector2I(Math.Max(DisplayOptions.LogicalWidth, wantW),
                            Math.Max(DisplayOptions.LogicalHeight, wantH));
    }

    private void ApplyDisplayMode()
    {
        if (Config.Fullscreen)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            return;
        }

        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        ApplyWindowSize();
    }

    private void ApplyWindowSize()
    {
        Vector2I size = DesiredWindowSize();
        DisplayServer.WindowSetSize(size);

        Vector2I desktop = DisplayServer.ScreenGetSize();
        Vector2I origin = DisplayServer.ScreenGetPosition();
        DisplayServer.WindowSetPosition(origin + new Vector2I((desktop.X - size.X) / 2,
                                                             (desktop.Y - size.Y) / 2));
    }

    /// <summary>把 Config 里的分辨率 / 全屏设置应用到窗口（设置界面与 F11 共用）。</summary>
    public void ApplyDisplaySettings()
    {
        SaveConfig();
        ApplyDisplayMode();
        CallDeferred(nameof(RefreshPresentation));
    }

    public void ToggleFullscreen()
    {
        Config.Fullscreen = !Config.Fullscreen;
        ApplyDisplaySettings();
        ShowNotice(Config.Fullscreen ? "全屏" : "窗口");
    }

    public void SetResolution(int index)
    {
        index = Math.Clamp(index, 0, DisplayOptions.Resolutions.Length - 1);
        if (index == Config.ResolutionIndex)
            return;

        Config.ResolutionIndex = index;
        SaveConfig();
        if (!Config.Fullscreen)
            ApplyWindowSize();
        CallDeferred(nameof(RefreshPresentation));
    }

    public void SetScaleMode(string mode)
    {
        if (Array.IndexOf(GameConfig.ScaleModes, mode) < 0 || mode == Config.ScaleMode)
            return;

        Config.ScaleMode = mode;
        SaveConfig();
        Presenter.Recalculate();
    }

    public void RefreshPresentation()
    {
        Presenter.Recalculate();
        ResizeOverlay();
    }

    // --- 流速 ---

    public void ChangeSpeed(double delta)
    {
        Speed.AdjustSpeed(delta);
        Config.GameSpeed = Speed.Speed;
        SaveConfig();
        ShowNotice($"游戏速度 {FormatSpeed(Speed.Speed)}");
    }

    public void ResetSpeed()
    {
        Speed.ResetSpeed();
        Config.GameSpeed = Speed.Speed;
        SaveConfig();
        ShowNotice($"游戏速度 {FormatSpeed(Speed.Speed)}");
    }

    public static string FormatSpeed(double speed) =>
        speed.ToString("0.##", CultureInfo.InvariantCulture) + "x";

    public void ShowNotice(string text, int milliseconds = 1500)
    {
        NoticeText = text;
        _noticeUntilMs = Time.GetTicksMsec() + (ulong)milliseconds;
    }

    // --- 状态 ---

    public void PushPanelState() => Machine.Push(new PanelState(this));

    internal void StartDebugRange()
    {
        RunState run = RunState.Create(Config.PlayerCharacter, Difficulties.DefaultKey, power: RunState.FullPower);
        run.Lives = Core.Player.PlayerState.MaxLives;
        run.Bombs = Core.Player.PlayerState.MaxBombs;
        Run = run;
        Machine.Switch(new Battle.StageState(this, run, Battle.StagePlan.DebugRange()));
    }

    /// <summary>关卡入场。命令行 --ui stage 跳过加载界面以保留截图脚本的帧口径。</summary>
    public void SwitchStage(RunState run, int? shiftFrames = null, int stageNum = 1, bool showLoading = true)
    {
        if (LivesOverride != 0)
            run.Lives = LivesOverride;
        Run = run;
        Battle.StagePlan MakePlan() => _stageBossOnly
            ? Battle.StagePlan.BossOnly(stageNum)
            : Battle.StagePlan.ForStage(stageNum, shiftFrames ?? _stageShiftFrames);
        Machine.Switch(showLoading
            ? new UI.StageLoadingState(this, run, stageNum, MakePlan)
            : new Battle.StageState(this, run, MakePlan()));
    }

    /// <summary>
    /// 调试：直接进某一面的关底 Boss（源版 N + M 热键：满火力、先播战前对话）。
    /// 只保留关底 Boss，没有小怪与道中。
    /// </summary>
    public void PushBossStage(RunState run, int stageNum)
    {
        if (LivesOverride != 0)
            run.Lives = LivesOverride;
        Run = run;
        Machine.Switch(new UI.StageLoadingState(this, run, stageNum, () => Battle.StagePlan.BossOnly(stageNum)));
    }

#if GAME_CHECKS
    private bool RunCommandLineCheck(string[] args)
    {
        foreach (var (flag, replay) in new (string, Func<string, int>)[]
        {
            ("--parity-player", ParityRunner.RunPlayer),
            ("--parity-bullets", ParityRunner.RunBullets),
            ("--parity-behaviors", ParityRunner.RunBehaviors),
            ("--parity-player-shots", ParityRunner.RunPlayerShots),
            ("--parity-battle-fx", ParityRunner.RunBattleEffects),
            ("--parity-items", ParityRunner.RunItems),
            ("--parity-collision", ParityRunner.RunCollision),
            ("--parity-enemies", ParityRunner.RunEnemies),
            ("--parity-boss", ParityRunner.RunBoss),
            ("--parity-extra", ParityRunner.RunExtra),
            ("--parity-stage", ParityRunner.RunStage),
        })
        {
            if (args.Contains(flag))
                return Finish("parity", () => replay(Required(flag)));
        }

        if (args.Contains("--warehouse-batch"))
            return Finish("warehouse", () => WarehouseBatch(Required("--warehouse-batch")));
        if (args.Contains("--warehouse-in") || args.Contains("--warehouse-out"))
            return Finish("warehouse", () => RoundTrip(Required("--warehouse-in"), Required("--warehouse-out")) ? 0 : 1);
        if (args.Contains("--save-config"))
            return Finish("config", () =>
            {
                ConfigStore.Save(Required("--save-config"), Config);
                return 0;
            });
        return false;

        string Required(string flag) => ReadArgValue(args, flag) is { Length: > 0 } path && !path.StartsWith("--")
            ? path : throw new ArgumentException($"缺少 {flag} 的文件路径");

        bool Finish(string kind, Func<int> check)
        {
            int code;
            try { code = check(); }
            catch (Exception ex)
            {
                GD.PrintErr($"[FAIL] {kind} {ex}");
                code = 1;
            }
            GD.Print($"CHECK_RESULT {kind} {(code == 0 ? "PASS" : "FAIL")}");
            GetTree().Quit(code);
            return true;
        }
    }

    private static int WarehouseBatch(string directory)
    {
        const string suffix = ".fixture.json";
        string[] fixtures = System.IO.Directory.GetFiles(directory, "*" + suffix);
        if (fixtures.Length == 0)
            throw new ArgumentException($"没有存档样本 {directory}");
        bool ok = true;
        foreach (string fixture in fixtures)
        {
            string prefix = fixture[..^suffix.Length];
            ok &= RoundTrip(fixture, prefix + ".cs.json");
            ok &= RoundTrip(prefix + ".py.json", prefix + ".cs2.json");
        }
        return ok ? 0 : 1;
    }

    private static bool RoundTrip(string source, string target)
    {
        if (!System.IO.File.Exists(source))
            throw new System.IO.FileNotFoundException("存档不存在", source);
        var inventory = Core.Items.Warehouse.Load(Assets.ItemData.Catalog, source);
        bool ok = Core.Items.Warehouse.Save(inventory, target);
        GD.Print($"[Warehouse] {source} -> {target} ok={ok} stacks={inventory.IterStacks().Count()} coins={inventory.Coins}");
        return ok;
    }

    private async void QuitAfterCleanup(int code)
    {
        SetProcess(false);
        SceneTree tree = GetTree();
        // _Ready 可能早于首帧。跨过一个完整帧末，让 QueueFree 和延迟调用先处理完。
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        tree.Quit(code);
    }
#endif

    public void SaveConfig()
    {
#if GAME_CHECKS
        if (ConfigPath.Length == 0)
            return;
#endif
        try
        {
            ConfigStore.Save(ConfigPath, Config);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Config] 保存失败：{ex.Message}");
        }
    }

    private void ResizeOverlay()
    {
        if (_overlay == null)
            return;

        Vector2I window = DisplayServer.WindowGetSize();
        _overlay.Position = Vector2.Zero;
        _overlay.Size = new Vector2(window.X, window.Y);
        _overlay.QueueRedraw();
    }

    private static string? ReadArgValue(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name)
                return args[i + 1];
        }

        return null;
    }
}
