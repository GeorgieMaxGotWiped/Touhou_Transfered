using Godot;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 主菜单，逐项对齐源版 src/ui/menu.py 的 MenuState：
///   选项起点 (560, 380)，行距 44，font_medium(24)，选中黄色 + 左侧 "&gt; " + 呼吸光，
///   每项 2,3 偏移的黑色投影，底部版本号，进场逐项落位淡入（0.05 延迟 / 0.055 步进 / 0.22 时长 / 12px）。
/// </summary>
public partial class MainMenuState : Control, IGameState
{
    private const float StartX = 560f;
    private const float StartY = 380f;
    private const float LineHeight = 44f;
    private const int OptionFont = 24;
    private const int SmallFont = 16;

    private static readonly string[] Options =
    {
        "Start Game", "Extra Stage", "Practice", "Settings", "Storage", "Quit",
    };
    private static readonly Key[] InvincibilityCode = [Key.B, Key.U, Key.G];

    private readonly GameRoot _root;
    private readonly Entrance _intro = new();
    private Texture2D? _background;

    private int _selected;
    private int _invincibilityCodeIndex;
    private Vector2 _lastMouse = new(-1, -1);

    public MainMenuState(GameRoot root) => _root = root;

    public void Enter()
    {
        _root.UiLayer.AddChild(this);
        _intro.Reset();
        _selected = 0;
        _root.Audio.StopMusic();   // 源版主菜单不播 BGM
        _background = AssetLibrary.LoadTexture("backgrounds/bg_0.png");
        if (_background == null)
            GD.PushWarning("[Menu] bg_0.png 缺失，用纯色兜底");
    }

    public void Exit() => QueueFree();

    public void Pause() => _invincibilityCodeIndex = 0;
    public void Resume() { }

    public void Update(double dt)
    {
        _intro.Update(dt);

        // 隐藏调试热键优先于正常输入（源版 menu.py 里就写在 update() 最前面）
        if (HandleDebugHotkeys())
            return;

        HandleInput();
        QueueRedraw();
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    internal void HandleInvincibilityKey(Key key)
    {
        if (_root.Invincible)
            return;

        if (key == InvincibilityCode[_invincibilityCodeIndex])
            _invincibilityCodeIndex++;
        else
            _invincibilityCodeIndex = key == Key.B ? 1 : 0;

        InputService keys = _root.Input;
        if (_invincibilityCodeIndex == InvincibilityCode.Length ||
            (keys.IsDown(Key.B) && keys.IsDown(Key.U) && keys.IsDown(Key.G)))
        {
            _invincibilityCodeIndex = 0;
            _root.Invincible = true;
            _root.Audio.PlaySfx("ok");
            ShowNotice("无敌调试模式已开启");
        }
    }

    /// <summary>
    /// 源版主菜单的测试热键：D+B 进测试战斗区，D+数字进道中，
    /// S+K+B/C/4/5/6 进整面，数字+M 进关底。
    /// </summary>
    private bool HandleDebugHotkeys()
    {
        InputService keys = _root.Input;
        if (!keys.IsDown(Key.D) && !keys.IsDown(Key.S) && !keys.IsDown(Key.E) &&
            !keys.IsDown(Key.M))
            return false;

        // D + B：测试战斗区（源版 _debug_start_range）
        if (keys.IsDown(Key.D) && keys.IsDown(Key.B))
        {
            _root.Audio.PlaySfx("ok");
            _root.StartDebugRange();
            return true;
        }

        // E + X + 1/2：Ex 面 Wizardman / Barry 战前对话
        if (keys.IsDown(Key.E) && keys.IsDown(Key.X)
            && (keys.IsDown(Key.Key1) || keys.IsDown(Key.Kp1)
                || keys.IsDown(Key.Key2) || keys.IsDown(Key.Kp2)))
        {
            _root.Audio.PlaySfx("ok");
            RunState run = RunState.Create(_root.Config.PlayerCharacter, Difficulties.DefaultKey, extra: true);
            if (keys.IsDown(Key.Key1) || keys.IsDown(Key.Kp1))
                _root.SwitchStage(run, 0, StageCatalogEx.Number);
            else
                _root.PushBossStage(run, StageCatalogEx.Number);
            return true;
        }

        // D + 1~4：直接进该面道中 Boss（满火力 400）
        if (keys.IsDown(Key.D))
        {
            for (int n = 1; n <= 4; n++)
            {
                if (!keys.IsDown(NumberKey(n)) && !keys.IsDown(IsKp(n)))
                    continue;

                if (Battle.StagePlan.Available(n))
                {
                    _root.Audio.PlaySfx("ok");
                    RunState run = RunState.Create(_root.Config.PlayerCharacter,
                                                   Core.Session.Difficulties.DefaultKey);
                    run.Power = 400;
                    int shift = Battle.StagePlan.ForStage(n).Timeline.MidBossFrame - DisplayOptions.Fps;
                    _root.SwitchStage(run, shift, n);
                }
                else
                {
                    _root.ShowNotice($"第 {n} 面还没接入（多面扩展留待后续）");
                }

                return true;
            }
        }

        // S + K + B/C/4/5/6：直接进第二~六面。
        if (keys.IsDown(Key.S) && keys.IsDown(Key.K))
        {
            int stageNo = keys.IsDown(Key.B) ? 2
                : keys.IsDown(Key.C) ? 3
                : keys.IsDown(Key.Key4) || keys.IsDown(Key.Kp4) ? 4
                : keys.IsDown(Key.Key5) || keys.IsDown(Key.Kp5) ? 5
                : keys.IsDown(Key.Key6) || keys.IsDown(Key.Kp6) ? 6
                : 0;
            if (stageNo > 0)
            {
                if (Battle.StagePlan.Available(stageNo))
                {
                    _root.Audio.PlaySfx("ok");
                    RunState run = RunState.Create(_root.Config.PlayerCharacter,
                                                   Core.Session.Difficulties.DefaultKey);
                    run.Power = stageNo >= 4 ? RunState.FullPower : 300;
                    _root.SwitchStage(run, null, stageNo);
                }
                else
                {
                    _root.ShowNotice($"第 {stageNo} 面还没接入（多面扩展留待后续）");
                }
                return true;
            }
        }

        // N + M：直接进该面关底 Boss 战前对话（满火力 400）
        for (int n = 2; n <= 6; n++)
        {
            if (!keys.IsDown(NumberKey(n)) && !keys.IsDown(IsKp(n)))
                continue;
            if (!keys.IsDown(Key.M))
                continue;

            if (Battle.StagePlan.Available(n))
            {
                _root.Audio.PlaySfx("ok");
                RunState run = RunState.Create(_root.Config.PlayerCharacter,
                                               Core.Session.Difficulties.DefaultKey);
                run.Power = 400;
                _root.PushBossStage(run, n);
            }
            else
            {
                _root.ShowNotice($"第 {n} 面还没接入（多面扩展留待后续）");
            }
            return true;
        }

        return false;
    }

    private static Key NumberKey(int n) => n switch
    {
        1 => Key.Key1,
        2 => Key.Key2,
        3 => Key.Key3,
        4 => Key.Key4,
        5 => Key.Key5,
        _ => Key.Key6,
    };

    private static Key IsKp(int n) => n switch
    {
        1 => Key.Kp1,
        2 => Key.Kp2,
        3 => Key.Kp3,
        4 => Key.Kp4,
        5 => Key.Kp5,
        _ => Key.Kp6,
    };

    private void HandleInput()
    {
        InputService input = _root.Input;

        if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
            Move(-1);
        if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
            Move(1);

        if (input.IsJustPressed(Key.Enter) || input.IsJustPressed(Key.Z) || input.IsJustPressed(Key.Space))
            Activate();

        // 鼠标：悬停换选中，点击直接确认
        Vector2 mouse = input.LogicalMouse;
        bool clicked = input.MouseClicked();
        bool moved = mouse.DistanceTo(_lastMouse) > 0.01f;
        if (moved)
            _lastMouse = mouse;

        for (int i = 0; i < Options.Length; i++)
        {
            if (!ItemRect(i).HasPoint(mouse))
                continue;

            if (clicked)
            {
                _selected = i;
                Activate();
                return;
            }

            if (moved && _selected != i)
            {
                _selected = i;
                _root.Audio.PlaySfx("cursor");
            }
        }
    }

    private void Move(int delta)
    {
        _selected = (_selected + delta + Options.Length) % Options.Length;
        _root.Audio.PlaySfx("cursor");
    }

    private Rect2 ItemRect(int index)
    {
        float width = UiDraw.Measure(Options[index], OptionFont, (float)_root.Presenter.Rect.Scale);
        return new Rect2(StartX - 30, StartY + index * LineHeight - 4, width + 46, 44);
    }

    private void Activate()
    {
        switch (Options[_selected])
        {
            case "Start Game":
                _root.Audio.PlaySfx("ok");
                _root.Machine.Switch(new CharacterSelectState(_root));
                break;
            case "Extra Stage":
                _root.Audio.PlaySfx("ok");
                _root.Machine.Switch(new CharacterSelectState(_root, extra: true));
                break;
            case "Settings":
                _root.Audio.PlaySfx("ok");
                _root.Machine.Push(new SettingsState(_root));
                break;
            case "Practice":
                _root.Audio.PlaySfx("ok");
                _root.Machine.Switch(new PracticeSelectState(_root));
                break;
            case "Storage":
                _root.Audio.PlaySfx("ok");
                // 仓库：复用休整界面的存物 / 工坊两页（源版 StorageState 继承 IntermissionState）
                _root.Machine.Switch(new IntermissionState(_root));
                break;
            case "Quit":
                _root.Audio.PlaySfx("cancel_menu");
                _root.GetTree().Quit();
                break;
        }
    }

    private void ShowNotice(string text, int milliseconds = 3000) =>
        _root.ShowNotice(text, milliseconds);

    public override void _Draw()
    {
        PresentRect rect = _root.Presenter.Rect;
        if (_background != null)
            DrawTextureRect(_background, UiDraw.Rect(rect, 0, 0, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight), false);
        else
            UiDraw.FillRect(this, rect, 0, 0, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight, new Color(0.016f, 0.016f, 0.063f));

        double now = Time.GetTicksMsec() / 1000.0;

        for (int i = 0; i < Options.Length; i++)
        {
            (int alpha, float dy) = _intro.Item(i);
            if (alpha <= 0)
                continue;

            float a = alpha / 255f;
            float y = StartY + i * LineHeight - dy;
            Color color = i == _selected ? UiDraw.Yellow : UiDraw.White;

            // 选中项：左侧指示符 + 呼吸光（源版用 hires.pulse_color 做亮度脉动）
            if (i == _selected)
            {
                UiDraw.Text(this, rect, "> ", StartX - 22, y, OptionFont, UiDraw.Yellow, a);
                float pulse = 0.5f + 0.5f * Mathf.Sin((float)now * 4.0f);
                var glow = new Color(1f, 1f, 0.35f + 0.35f * pulse, 0.35f * a);
                UiDraw.Text(this, rect, Options[i], StartX, y, OptionFont, glow, 1f);
            }

            UiDraw.Text(this, rect, Options[i], StartX, y, OptionFont, color, a, shadow: true);
        }

        (int vAlpha, float vDy) = _intro.Item(Options.Length + 0.4);
        if (vAlpha > 0)
        {
            UiDraw.Text(this, rect, "v1.5.0 - Codex CLI Project", 10,
                        DisplayOptions.LogicalHeight - 18 - vDy, SmallFont, UiDraw.DarkGray, vAlpha / 255f);
        }
    }
}
