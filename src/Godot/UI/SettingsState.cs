using Godot;
using System;
using System.Globalization;
using TouhouTransfered.Core.Config;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 设置界面，布局逐项对齐源版 SettingsState：
///   标题 y=72；8 行 y=165..515（步长 50）；标签 x=300，数值 x=640，
///   调节条 x=430 w=180 h=12；状态行 550 / 提示 574 / 返回 606。
/// 行 0-2 是滑条（音量、流速），行 3-7 是分段选择。
/// </summary>
public partial class SettingsState : Control, IGameState
{
    private static readonly int[] RowY = { 165, 215, 265, 315, 365, 415, 465, 515 };
    private const int RowCount = 8;
    private const int BackRow = 8;
    private const int StatusY = 550;
    private const int HintY = 574;
    private const int BackY = 606;

    private const float BarX = 430f;
    private const float BarW = 180f;
    private const float BarH = 12f;
    private const float SegW = 180f;

    private const int MediumFont = 24;
    private const int LargeFont = 36;
    private const int SmallFont = 16;

    private static readonly string[] RowLabels =
    {
        "音乐音量", "音效音量", "游戏速度", "立绘套装",
        "输出分辨率", "缩放模式", "渲染倍率", "窗口模式",
    };

    private static readonly int[] ChoiceRows = { 3, 4, 5, 6, 7 };

    private readonly GameRoot _root;
    private readonly Entrance _intro = new();
    private Texture2D? _background;

    private int _selected;
    private int _repeatTimer;
    private Vector2 _lastMouse = new(-1, -1);

    public SettingsState(GameRoot root) => _root = root;

    public void Enter()
    {
        _root.UiLayer.AddChild(this);
        _intro.Reset();
        _selected = 0;
        _repeatTimer = 0;
        _background = AssetLibrary.LoadTexture("backgrounds/bg_0.png");
        // 源版进设置会放一面 BGM，方便边调音量边听
        _root.Audio.PlayMusic("sounds/musics/1_1.wav");
    }

    public void Exit()
    {
        _root.Audio.StopMusic();
        QueueFree();
    }
    public void Pause() { }
    public void Resume() { }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Update(double dt)
    {
        _intro.Update(dt);
        HandleInput();
        QueueRedraw();
    }

    // --- 输入 ---

    private void HandleInput()
    {
        InputService input = _root.Input;

        if (input.IsJustPressed(Key.Escape) || input.IsJustPressed(Key.X))
        {
            _root.Audio.PlaySfx("cancel_menu");
            _root.Machine.Pop();
            return;
        }

        if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
        {
            _selected = (_selected - 1 + RowCount + 1) % (RowCount + 1);
            _repeatTimer = 0;
            _root.Audio.PlaySfx("cursor");
        }

        if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
        {
            _selected = (_selected + 1) % (RowCount + 1);
            _repeatTimer = 0;
            _root.Audio.PlaySfx("cursor");
        }

        bool left = input.IsDown(Key.Left) || input.IsDown(Key.A);
        bool right = input.IsDown(Key.Right) || input.IsDown(Key.D);

        if (_selected is >= 0 and <= 2)
        {
            // 滑条行：按住连续调节，间隔 5 帧（源版同一口径）
            if (left || right)
            {
                _repeatTimer -= 1;
                if (_repeatTimer <= 0)
                {
                    ChangeSlider(left ? -1 : 1);
                    _repeatTimer = 5;
                }
            }
            else
            {
                _repeatTimer = 0;
            }
        }
        else if (_selected < BackRow)
        {
            // 分段行：只在按下的那一帧切一次
            if (input.IsJustPressed(Key.Left) || input.IsJustPressed(Key.A))
                CycleChoice(-1);
            else if (input.IsJustPressed(Key.Right) || input.IsJustPressed(Key.D))
                CycleChoice(1);
        }
        else if (_selected == BackRow &&
                 (input.IsJustPressed(Key.Enter) || input.IsJustPressed(Key.Z) || input.IsJustPressed(Key.Space)))
        {
            _root.Audio.PlaySfx("ok");
            _root.Machine.Pop();
            return;
        }

        HandleMouse(input);
    }

    private void HandleMouse(InputService input)
    {
        Vector2 mouse = input.LogicalMouse;
        bool clicked = input.MouseClicked();
        bool moved = mouse.DistanceTo(_lastMouse) > 0.01f;
        if (moved)
            _lastMouse = mouse;

        if (clicked)
        {
            for (int row = 0; row < RowCount; row++)
            {
                if (!RowRect(row).HasPoint(mouse))
                    continue;

                _selected = row;
                _repeatTimer = 0;

                if (IsChoiceRow(row))
                {
                    ClickSegment(row, mouse);
                    return;
                }

                if (BarRect(row).HasPoint(mouse))
                    SetSliderFromBar(row, mouse.X);
                return;
            }

            if (BackRect().HasPoint(mouse))
                _root.Machine.Pop();
            return;
        }

        if (!moved)
            return;

        for (int row = 0; row < RowCount; row++)
        {
            if (RowRect(row).HasPoint(mouse) && _selected != row)
            {
                _selected = row;
                _repeatTimer = 0;
                return;
            }
        }

        if (BackRect().HasPoint(mouse) && _selected != BackRow)
            _selected = BackRow;
    }

    private static bool IsChoiceRow(int row) => Array.IndexOf(ChoiceRows, row) >= 0;

    private Rect2 RowRect(int row) => new Rect2(280, RowY[row] - 6, 460, 40);

    private static Rect2 BarRect(int row) => new(BarX, RowY[row] + 8, BarW, BarH);

    private Rect2 BackRect()
    {
        float width = UiDraw.Measure("返回", MediumFont, (float)_root.Presenter.Rect.Scale);
        return new Rect2(DisplayOptions.LogicalWidth / 2f - width / 2f - 28, BackY, width + 56, 40);
    }

    // --- 取值 ---

    private static string[] ChoiceLabels(int row) => row switch
    {
        3 => new[] { "新版", "另一版", "最新版" },
        4 => DisplayOptions.ResolutionLabels,
        5 => new[] { "整数倍", "填充" },
        6 => DisplayOptions.RenderScaleLabels,
        _ => new[] { "窗口", "全屏" },
    };

    private object ChoiceValue(int row, int index) => row switch
    {
        3 => GameConfig.BossArtSets[index],
        4 => index,
        5 => GameConfig.ScaleModes[index],
        6 => index,
        _ => index == 1,
    };

    private int CurrentChoiceIndex(int row)
    {
        string[] labels = ChoiceLabels(row);
        return row switch
        {
            3 => Math.Max(0, Array.IndexOf(GameConfig.BossArtSets, _root.Config.BossArt)),
            4 => _root.Config.ResolutionIndex,
            5 => Math.Max(0, Array.IndexOf(GameConfig.ScaleModes, _root.Config.ScaleMode)),
            6 => _root.Config.RenderScaleIndex,
            _ => _root.Config.Fullscreen ? 1 : 0,
        } % labels.Length;
    }

    private void CycleChoice(int delta)
    {
        int row = _selected;
        int count = ChoiceLabels(row).Length;
        int index = (CurrentChoiceIndex(row) + delta + count) % count;
        ApplyChoice(row, index);
    }

    private void ClickSegment(int row, Vector2 mouse)
    {
        string[] labels = ChoiceLabels(row);
        float segW = SegW / labels.Length;
        for (int i = 0; i < labels.Length; i++)
        {
            var rect = new Rect2(BarX + i * segW, RowY[row] - 4, segW, 30);
            if (rect.HasPoint(mouse))
            {
                ApplyChoice(row, i);
                return;
            }
        }

        CycleChoice(1);
    }

    private void ApplyChoice(int row, int index)
    {
        GameConfig config = _root.Config;
        switch (row)
        {
            case 3:
                config.BossArt = GameConfig.BossArtSets[index];
                _root.SaveConfig();
                _root.Audio.PlaySfx("ok");
                break;
            case 4:
                config.ResolutionIndex = index;
                _root.ApplyDisplaySettings();
                _root.Audio.PlaySfx("cursor");
                break;
            case 5:
                config.ScaleMode = GameConfig.ScaleModes[index];
                _root.Presenter.Recalculate();
                _root.SaveConfig();
                _root.Audio.PlaySfx("cursor");
                break;
            case 6:
                config.RenderScaleIndex = index;
                _root.Presenter.Recalculate();   // 渲染倍率决定内部渲染目标，要重算视口
                _root.SaveConfig();
                _root.Audio.PlaySfx("cursor");
                break;
            default:
                config.Fullscreen = index == 1;
                _root.ApplyDisplaySettings();
                _root.Audio.PlaySfx("cursor");
                break;
        }
    }

    private void ChangeSlider(int delta)
    {
        GameConfig config = _root.Config;
        switch (_selected)
        {
            case 0:
                config.MusicVolume = Math.Round(Math.Clamp(config.MusicVolume + delta * 0.1, 0.0, 1.0), 2);
                _root.Audio.SetMusicVolume(config.MusicVolume);
                break;
            case 1:
                config.SfxVolume = Math.Round(Math.Clamp(config.SfxVolume + delta * 0.1, 0.0, 1.0), 2);
                _root.Audio.SetSfxVolume(config.SfxVolume);
                _root.Audio.PlaySfx("cursor");
                break;
            default:
                _root.Speed.AdjustSpeed(delta * GameConfig.GameSpeedStep);
                config.GameSpeed = _root.Speed.Speed;
                break;
        }

        _root.SaveConfig();
    }

    private void SetSliderFromBar(int row, float mouseX)
    {
        float frac = Math.Clamp((mouseX - BarX) / BarW, 0f, 1f);
        GameConfig config = _root.Config;

        if (row == 0)
        {
            config.MusicVolume = Math.Round(frac, 2);
            _root.Audio.SetMusicVolume(config.MusicVolume);
        }
        else if (row == 1)
        {
            config.SfxVolume = Math.Round(frac, 2);
            _root.Audio.SetSfxVolume(config.SfxVolume);
            _root.Audio.PlaySfx("cursor");
        }
        else
        {
            double speed = GameConfig.GameSpeedMin + frac * (GameConfig.GameSpeedMax - GameConfig.GameSpeedMin);
            speed = Math.Round(speed / GameConfig.GameSpeedStep) * GameConfig.GameSpeedStep;
            _root.Speed.SetSpeed(speed);
            config.GameSpeed = _root.Speed.Speed;
        }

        _root.SaveConfig();
    }

    private static string FormatSpeed(double speed) =>
        speed.ToString("0.##", CultureInfo.InvariantCulture) + "x";

    private string DisplayStatusText()
    {
        Vector2I window = DisplayServer.WindowGetSize();
        PresentRect shown = _root.Presenter.Rect;
        GameConfig config = _root.Config;
        return $"输出 {window.X}×{window.Y}    画面 {shown.Width}×{shown.Height}" +
               $"（{shown.Scale.ToString("0.00", CultureInfo.InvariantCulture)}×，{DisplayOptions.ScaleModeLabel(config.ScaleMode)}）" +
               $"    地面 {DisplayOptions.RenderScaleLabels[config.RenderScaleIndex]}    SDR";
    }

    // --- 绘制 ---

    public override void _Draw()
    {
        PresentRect rect = _root.Presenter.Rect;
        if (_background != null)
            DrawTextureRect(_background, UiDraw.Rect(rect, 0, 0, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight), false);
        else
            UiDraw.FillRect(this, rect, 0, 0, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight, new Color(0.016f, 0.016f, 0.063f));

        (int tAlpha, float tDy) = _intro.Item(0);
        UiDraw.TextCentered(this, rect, "设置", DisplayOptions.LogicalWidth / 2f, 72 - tDy,
                            LargeFont, UiDraw.Yellow, tAlpha / 255f);

        for (int row = 0; row < RowCount; row++)
        {
            (int alpha, float dy) = _intro.Item(1.0 + row * 0.25);
            if (alpha <= 0)
                continue;

            float a = alpha / 255f;
            float y = RowY[row] - dy;
            bool selected = _selected == row;
            Color color = selected ? UiDraw.Yellow : UiDraw.White;

            UiDraw.Text(this, rect, RowLabels[row], 300, y, MediumFont, color, a);

            if (row <= 2)
                DrawSlider(rect, row, y, selected, a);
            else
                DrawChoices(rect, row, y, selected, a);
        }

        DrawStatusBand(rect);

        (int bAlpha, float bDy) = _intro.Item(4.6);
        if (bAlpha <= 0)
            return;

        float backWidth = UiDraw.Measure("返回", MediumFont, (float)rect.Scale);
        float backX = DisplayOptions.LogicalWidth / 2f - backWidth / 2f;
        Color backColor = _selected == BackRow ? UiDraw.Yellow : UiDraw.White;
        if (_selected == BackRow)
            UiDraw.Text(this, rect, "> ", backX - 26, BackY - bDy, MediumFont, UiDraw.Yellow, bAlpha / 255f);
        UiDraw.Text(this, rect, "返回", backX, BackY - bDy, MediumFont, backColor, bAlpha / 255f);
    }

    private void DrawSlider(PresentRect rect, int row, float y, bool selected, float alpha)
    {
        GameConfig config = _root.Config;
        string value;
        double frac;

        if (row == 0)
        {
            value = $"{Math.Round(config.MusicVolume * 100)}%";
            frac = config.MusicVolume;
        }
        else if (row == 1)
        {
            value = $"{Math.Round(config.SfxVolume * 100)}%";
            frac = config.SfxVolume;
        }
        else
        {
            value = FormatSpeed(_root.Speed.Speed);
            frac = (config.GameSpeed - GameConfig.GameSpeedMin) / (GameConfig.GameSpeedMax - GameConfig.GameSpeedMin);
        }

        UiDraw.Text(this, rect, value, 640, y, MediumFont,
                    selected ? UiDraw.Yellow : UiDraw.White, alpha);

        frac = Math.Clamp(frac, 0.0, 1.0);
        float fillW = frac > 0 ? Mathf.Max(4, Mathf.Floor((float)(BarW * frac))) : 0;

        UiDraw.FillRect(this, rect, BarX, y + 8, BarW, BarH, UiDraw.DarkGray);
        if (fillW > 0)
            UiDraw.FillRect(this, rect, BarX, y + 8, fillW, BarH, selected ? UiDraw.Green : UiDraw.Gray);
        UiDraw.OutlineRect(this, rect, BarX, y + 8, BarW, BarH, selected ? UiDraw.Yellow : UiDraw.White);
    }

    private void DrawChoices(PresentRect rect, int row, float y, bool selected, float alpha)
    {
        string[] labels = ChoiceLabels(row);
        int current = CurrentChoiceIndex(row);

        if (row == 4)
        {
            (int width, int height) = DisplayOptions.Resolutions[_root.Config.ResolutionIndex];
            UiDraw.Text(this, rect, $"{width}×{height}", 640, y, MediumFont,
                        selected ? UiDraw.Yellow : UiDraw.White, alpha);
        }

        float segW = SegW / labels.Length;
        for (int i = 0; i < labels.Length; i++)
        {
            bool active = i == current;
            float x = BarX + i * segW;
            float segY = y - 4;

            UiDraw.FillRect(this, rect, x, segY, segW, 30, UiDraw.DarkGray);
            if (active)
                UiDraw.FillRect(this, rect, x, segY, segW, 30, selected ? UiDraw.Green : UiDraw.Gray);
            UiDraw.OutlineRect(this, rect, x, segY, segW, 30,
                               active ? UiDraw.Yellow : UiDraw.Gray);

            Color textColor = active ? UiDraw.Black : (selected ? UiDraw.Yellow : UiDraw.White);
            float textW = UiDraw.Measure(labels[i], SmallFont, (float)rect.Scale);
            UiDraw.Text(this, rect, labels[i], x + (segW - textW) / 2f, segY + (30 - SmallFont) / 2f - 2,
                        SmallFont, textColor, alpha);
        }
    }

    private void DrawStatusBand(PresentRect rect)
    {
        string status = DisplayStatusText();
        const string hint = "< / > 调节数值 / 切换选项  F8/F9: 游戏速度  F11: 全屏  Esc 返回";

        float s = (float)rect.Scale;
        float bandW = Math.Max(UiDraw.Measure(status, SmallFont, s), UiDraw.Measure(hint, SmallFont, s)) + 32;
        float bandH = HintY - StatusY + SmallFont + 16;

        (int alpha, float dy) = _intro.Item(4.0);
        if (alpha <= 0)
            return;

        float a = alpha / 255f;
        UiDraw.FillRect(this, rect, (DisplayOptions.LogicalWidth - bandW) / 2f, StatusY - 8 - dy,
                        bandW, bandH, new Color(0f, 0f, 0f, 0.588f * a));

        UiDraw.TextCentered(this, rect, status, DisplayOptions.LogicalWidth / 2f, StatusY - dy,
                            SmallFont, UiDraw.Gray, a);
        UiDraw.TextCentered(this, rect, hint, DisplayOptions.LogicalWidth / 2f, HintY - dy,
                            SmallFont, UiDraw.Gray, a);
    }
}
