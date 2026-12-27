using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Battle;
using TouhouTransfered.Game.Rendering;

namespace TouhouTransfered.Game.UI;

internal sealed partial class StageLoadingState : Control, IGameState
{
    private readonly GameRoot _root;
    private readonly RunState _run;
    private readonly int _stageNum;
    private readonly Func<StagePlan> _makePlan;
    private readonly PracticeInfo? _practice;
    private readonly List<(string Message, Action Load)> _steps = new();
    private Texture2D? _background;
    private StageState? _battle;
    private int _step;
    private double _elapsed;
    private double _finishedAt;
    private ulong _lastFrame = ulong.MaxValue;
    private bool _prepared;
    private bool _failed;
    private string _subtitle = "";
    private string _message = "正在准备…";

    public StageLoadingState(GameRoot root, RunState run, int stageNum, Func<StagePlan> makePlan,
        PracticeInfo? practice = null)
    {
        _root = root;
        _run = run;
        _stageNum = stageNum;
        _makePlan = makePlan;
        _practice = practice;
        Name = "StageLoading";
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Enter()
    {
        _background = AssetLibrary.LoadTexture("backgrounds/bg_0.png");
        _root.UiLayer.AddChild(this);
    }

    public void Exit() => QueueFree();
    public void Pause() { }
    public void Resume() { }

    public override void _Ready() => SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

    public void Update(double dt)
    {
        ulong frame = Engine.GetProcessFrames();
        if (_lastFrame == frame)
            return;
        _lastFrame = frame;
        _elapsed += dt;

        if (_failed)
        {
            if (_root.Input.IsJustPressed(Key.R))
                _root.Machine.Switch(new StageLoadingState(_root, _run, _stageNum, _makePlan, _practice));
            else if (_root.Input.IsJustPressed(Key.Escape))
                _root.Machine.Switch(FailureDestination());
            return;
        }
        if (_battle != null)
        {
            bool confirm = _root.Input.IsJustPressed(Key.Enter) || _root.Input.IsJustPressed(Key.Z) ||
                           _root.Input.IsJustPressed(Key.Space) || _root.Input.MouseClicked();
            if (_elapsed >= _finishedAt || confirm)
                _root.Machine.Switch(_battle);
            return;
        }

        try
        {
            if (!_prepared)
            {
                _message = "构建关卡数据…";
                PrepareSteps(_makePlan());
                _prepared = true;
            }
            else if (_step < _steps.Count)
            {
                (string message, Action load) = _steps[_step++];
                _message = message;
                load();
                if (_battle != null)
                {
                    _message = "载入完成";
                    _finishedAt = Math.Max(.55, _elapsed + .14);
                }
            }
        }
        catch (Exception ex)
        {
            GD.PushError($"[Loading] 第 {_stageNum} 面载入失败：{ex}");
            _message = "载入失败，详情见控制台";
            _failed = true;
        }
        QueueRedraw();
    }

    private IGameState FailureDestination()
    {
        if (_practice != null)
            return new PracticeSelectState(_root);
        if (_run.Inventory != null)
            return new IntermissionState(_root, _run, _stageNum - 1, preStart: _stageNum == 1);
        return new MainMenuState(_root);
    }

    private void PrepareSteps(StagePlan plan)
    {
        _subtitle = _practice?.CardName ?? plan.Subtitle;
        PlayerCharacterInfo player = _run.Character;
        var textures = new HashSet<string>(StringComparer.Ordinal);
        void Texture(string path, string message)
        {
            if (textures.Add(path))
                _steps.Add((message, () => AssetLibrary.LoadTexture(path)));
        }

        Texture(player.BulletPath, "载入自机弹幕贴图…");
        _steps.Add(("载入自机贴图…", () => BattleView.WarmPlayerArt(player.IdlePath)));
        _steps.Add(("载入自机贴图…", () => BattleView.WarmPlayerArt(player.MovePath)));
        if (plan.Layers2 is { } alternate)
            foreach (var layer in alternate)
                Texture(layer.Path, "载入关卡背景…");
        if (_stageNum is 4 or 5 or 6 or StageCatalogEx.Number)
        {
            string folder = _stageNum == StageCatalogEx.Number ? "stage_ex" : $"stage{_stageNum}";
            foreach (string part in new[] { "floor", "wall" })
            {
                string tile = $"_generated/tiles/{folder}_{part}.png";
                Texture(_stageNum != StageCatalogEx.Number && AssetLibrary.Exists(tile)
                    ? tile : $"backgrounds/{folder}/{part}.png", "载入关卡背景…");
            }
        }
        else
        {
            foreach (var layer in plan.Layers)
                Texture(layer.Path, "载入关卡背景…");
        }

        var bosses = new HashSet<(string Path, double Height)>();
        var battleSprites = new HashSet<string>(StringComparer.Ordinal);
        void Boss(string path, double height)
        {
            string art = BossSprites.ResolvePath(path, _root.Config.BossArt);
            if (!bosses.Add((art, height)))
                return;
            _steps.Add(("载入 Boss 立绘…", () => BossSprites.Texture(art)));
            _steps.Add(("准备 Boss 本体贴图…", () => BossSprites.Texture(art, trim: true)));
            string mask = BossSprites.ResolveMaskPath(path, _root.Config.BossArt);
            _steps.Add(("准备 Boss 判定…", () => BossSprites.Mask(mask, height)));
            if (BossBattleSprites.Supports(path) && battleSprites.Add(path))
                _steps.Add(("载入 Boss 战斗动作图…", () => BossBattleSprites.Load(path)));
        }

        StageTimeline timeline = plan.Timeline;
        if (timeline.CreateMidBoss != null)
            Boss(timeline.MidBossSprite, timeline.MidBossSpriteHeight);
        if (timeline.CreateBoss != null)
            Boss(timeline.BossSprite, timeline.BossSpriteHeight);
        foreach (BossEncounter encounter in timeline.BossRush)
            Boss(encounter.Sprite, encounter.SpriteHeight);

        if (_practice is { StageNum: StageCatalogEx.Number, MidBoss: true })
        {
            _steps.Add(("载入关卡音乐…", () => _root.Audio.PreloadMusic(StageCatalogEx.WizardmanMusic)));
        }
        else if (_practice != null)
        {
            _steps.Add(("载入 Boss 音乐…", () => _root.Audio.PreloadMusicSequence(timeline.BossBgmStart, timeline.BossBgmLoop)));
        }
        else
        {
            if (timeline.BgmLoop is { } bgmLoop)
                _steps.Add(("载入关卡音乐…", () => _root.Audio.PreloadMusicSequence(timeline.Bgm, bgmLoop)));
            else if (!string.IsNullOrEmpty(timeline.Bgm))
                _steps.Add(("载入关卡音乐…", () => _root.Audio.PreloadMusic(timeline.Bgm)));

            if ((timeline.CreateBoss != null || timeline.BossRush.Length > 0) &&
                !string.IsNullOrEmpty(timeline.BossBgmStart))
                _steps.Add(("载入 Boss 音乐…", () => _root.Audio.PreloadMusicSequence(timeline.BossBgmStart, timeline.BossBgmLoop)));
        }

        _steps.Add(("准备战斗界面…", () => _battle = new StageState(_root, _run, plan, practice: _practice)));
    }

    public override void _Draw()
    {
        PresentRect rect = _root.Presenter.Rect;
        Rect2 screen = UiDraw.Rect(rect, 0, 0, 960, 720);
        if (_background != null)
            DrawTextureRect(_background, screen, false, new Color(.38f, .43f, .57f));
        else
            DrawRect(screen, new Color(.024f, .024f, .07f));

        const float center = 480;
        const float x = 210, y = 257, width = 540, height = 206;
        UiDraw.FillRect(this, rect, x, y, width, height, new Color(.035f, .048f, .085f, .96f));
        UiDraw.OutlineRect(this, rect, x, y, width, height, new Color(.39f, .51f, .71f), 1);
        string title = _stageNum == StageCatalogEx.Number ? "Extra Stage" : $"第 {_stageNum} 面";
        UiDraw.TextCentered(this, rect, title, center, y + 20, 32, UiDraw.Yellow);
        UiDraw.TextCentered(this, rect, _subtitle, center, y + 65, 17, new Color(.68f, .76f, .88f));
        UiDraw.TextCentered(this, rect, _message, center, y + 103, 16, _failed ? new Color(1, .42f, .37f) : UiDraw.White);

        float progress = _prepared ? (_step + 1f) / (_steps.Count + 1f) : .04f;
        UiDraw.FillRect(this, rect, x + 46, y + 132, width - 92, 22, new Color(.08f, .12f, .21f));
        UiDraw.FillRect(this, rect, x + 47, y + 133, (width - 94) * progress, 20, new Color(.16f, .39f, .66f));
        UiDraw.OutlineRect(this, rect, x + 46, y + 132, width - 92, 22, new Color(.4f, .55f, .77f), 1);
        UiDraw.TextCentered(this, rect, $"{(int)(progress * 100)}%", center, y + 134, 15, UiDraw.White);
        string hint = _failed ? "R 重试    Esc 返回" : _battle != null ? "Enter 立即开始" : "正在载入";
        UiDraw.TextCentered(this, rect, hint, center, y + 168, 16, new Color(.68f, .76f, .88f));
    }
}
