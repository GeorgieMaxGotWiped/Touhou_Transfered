using Godot;
using System;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Battle;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 难度选择界面，逐项对齐源版 src/ui/difficulty.py：
///   标题 y=110、副标题 y=162，四行难度从 y=280 起、行高 58；
///   只有 Easy 开放，其余行压成深灰并右侧标「未开放」；
///   选中行有呼吸高亮 + 左侧 "&gt; "；底部提示 y=620 与总结 y=654。
///
/// 难度确认后直接进入战斗（源版这里还夹着「仓库出征 / 出发前休整」两步，
/// 属于 M3 的物品与仓库系统，本移植先直连 StageState）。
/// </summary>
public partial class DifficultyState : Control, IGameState
{
    private const float TitleY = 110f;
    private const float SubtitleY = 162f;
    private const float FirstRowY = 280f;
    private const float RowStep = 58f;
    private const float RowX = 480f;
    private const float RowPadX = 60f;
    private const float HintY = 620f;
    private const float SummaryY = 654f;

    private const int LargeFont = 36;
    private const int MediumFont = 24;
    private const int SmallFont = 16;

    private readonly GameRoot _root;
    private readonly bool _extra;
    private readonly Entrance _intro = new();

    private Texture2D? _background;
    private int _selected;
    private Vector2 _lastMouse = new(-1, -1);

    public DifficultyState(GameRoot root, bool extra = false)
    {
        _root = root;
        _extra = extra;
        Name = "DifficultySelect";
    }

    public void Enter()
    {
        _root.UiLayer.AddChild(this);
        _intro.Reset();
        _selected = FirstAvailable(Difficulties.AvailableIndexes(), -1);
        _root.Audio.StopMusic();
        _background = AssetLibrary.LoadTexture("backgrounds/bg_0.png");
    }

    public void Exit() => QueueFree();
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

    // --- 交互 ---

    private void HandleInput()
    {
        InputService input = _root.Input;

        if (input.IsJustPressed(Key.Escape) || input.IsJustPressed(Key.X) ||
            input.IsJustPressed(Key.Backspace))
        {
            // 退回上一步：自机选择
            _root.Audio.PlaySfx("cancel_menu");
            _root.Machine.Switch(new CharacterSelectState(_root, _extra));
            return;
        }

        if (input.IsJustPressed(Key.Up) || input.IsJustPressed(Key.W))
            Move(-1);
        if (input.IsJustPressed(Key.Down) || input.IsJustPressed(Key.S))
            Move(1);

        if (input.IsJustPressed(Key.Enter) || input.IsJustPressed(Key.Z) ||
            input.IsJustPressed(Key.Space))
        {
            Confirm();
            return;
        }

        Vector2 mouse = input.LogicalMouse;
        bool clicked = input.MouseClicked();
        bool moved = mouse.DistanceTo(_lastMouse) > 0.01f;
        if (moved)
            _lastMouse = mouse;

        if (clicked)
        {
            for (int i = 0; i < Difficulties.All.Length; i++)
            {
                if (!RowRect(i).HasPoint(mouse))
                    continue;

                if (Difficulties.All[i].Available)
                {
                    _selected = i;
                    Confirm();
                }
                else
                {
                    _root.Audio.PlaySfx("cancel_menu");
                }

                return;
            }
        }

        if (!moved)
            return;

        for (int i = 0; i < Difficulties.All.Length; i++)
        {
            if (RowRect(i).HasPoint(mouse) && i != _selected && Difficulties.All[i].Available)
            {
                _selected = i;
                _root.Audio.PlaySfx("cursor");
                break;
            }
        }
    }

    private void Move(int direction)
    {
        int[] available = Difficulties.AvailableIndexes();
        if (available.Length == 0)
            return;

        int pos = Array.IndexOf(available, _selected);
        if (pos < 0)
            pos = 0;
        pos = (pos + direction + available.Length) % available.Length;
        _selected = available[pos];
        _root.Audio.PlaySfx("cursor");
    }

    private static int FirstAvailable(int[] available, int fallback) =>
        available.Length > 0 ? available[0] : Math.Max(0, fallback);

    private void Confirm()
    {
        if (!Difficulties.All[_selected].Available)
        {
            _root.Audio.PlaySfx("cancel_menu");
            return;
        }

        DifficultyInfo difficulty = Difficulties.All[_selected];
        _root.Audio.PlaySfx("ok");

        if (_extra)
        {
            RunState run = RunState.Create(_root.Config.PlayerCharacter, difficulty.Key, extra: true);
            _root.SwitchStage(run, 0, StageCatalogEx.Number);
            return;
        }

        // 源版：难度确认后进「仓库 · 出征准备」（loadout.py），再从仓库挑物资出发。
        // 直接建 RunState 只有调试热键走；正式出征一律经 LoadoutState。
        _root.Machine.Switch(new LoadoutState(_root).WithDifficulty(difficulty.Key));
    }

    // --- 布局与绘制 ---

    /// <summary>各难度行的可点击区域（与绘制布局一致）。</summary>
    private Rect2 RowRect(int index)
    {
        string label = Difficulties.All[index].Label;
        float width = UiDraw.Measure(label, MediumFont, (float)_root.Presenter.Rect.Scale);
        return new Rect2(RowX - width / 2f - RowPadX, FirstRowY + index * RowStep - 8,
                         width + RowPadX * 2f, RowStep);
    }

    public override void _Draw()
    {
        PresentRect rect = _root.Presenter.Rect;
        float s = (float)rect.Scale;

        if (_background != null)
            DrawTextureRect(_background,
                            UiDraw.Rect(rect, 0, 0, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight),
                            false);
        else
            UiDraw.FillRect(this, rect, 0, 0, DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight,
                            new Color(0.016f, 0.016f, 0.063f));

        (int tAlpha, float tDy) = _intro.Item(0);
        UiDraw.TextCentered(this, rect, "选择难度", DisplayOptions.LogicalWidth / 2f, TitleY - tDy,
                            LargeFont, UiDraw.Yellow, tAlpha / 255f);

        (int sAlpha, float sDy) = _intro.Item(0.5);
        string subText = _extra ? "Extra Stage · 裂隙 ~ The Rift" : "Difficulty";
        UiDraw.TextCentered(this, rect, subText, DisplayOptions.LogicalWidth / 2f, SubtitleY - sDy,
                            SmallFont, _extra ? UiDraw.Yellow : UiDraw.Gray, sAlpha / 255f);

        for (int i = 0; i < Difficulties.All.Length; i++)
        {
            DifficultyInfo info = Difficulties.All[i];
            (int alpha, float dy) = _intro.Item(1.0 + i * 0.5);
            if (alpha <= 0)
                continue;

            float a = alpha / 255f;
            Rect2 baseRect = RowRect(i);
            var draw = new Rect2(baseRect.Position.X, baseRect.Position.Y - dy, baseRect.Size.X, baseRect.Size.Y);
            bool selected = i == _selected;

            Color textColor = info.Available
                ? (selected ? UiDraw.Yellow : UiDraw.White)
                : UiDraw.DarkGray;

            // 底板 / 外框：可用 = 面板底色 + 灰边；锁定 = 面板底色 + 深灰边
            UiDraw.FillRect(this, rect, draw.Position.X, draw.Position.Y, draw.Size.X, draw.Size.Y,
                            new Color(10 / 255f, 14 / 255f, 26 / 255f, a));
            UiDraw.OutlineRect(this, rect, draw.Position.X, draw.Position.Y, draw.Size.X, draw.Size.Y,
                               info.Available ? UiDraw.Gray : UiDraw.DarkGray);

            float labelW = UiDraw.Measure(info.Label, MediumFont, s);
            float labelX = draw.Position.X + (draw.Size.X - labelW) / 2f;
            float labelY = draw.Position.Y + (draw.Size.Y - MediumFont) / 2f - 2;

            if (info.Available && selected)
            {
                UiDraw.Text(this, rect, info.Label, labelX, labelY, MediumFont, Pulse(UiDraw.Yellow), a);
                float indX = draw.Position.X + 10;
                UiDraw.Text(this, rect, "> ", indX,
                            draw.Position.Y + (draw.Size.Y - MediumFont) / 2f - 2,
                            MediumFont, UiDraw.Yellow, a);
            }
            else
            {
                UiDraw.Text(this, rect, info.Label, labelX, labelY, MediumFont, textColor, a);
            }

            if (!info.Available)
            {
                string lockText = "未开放";
                float lockW = UiDraw.Measure(lockText, SmallFont, s);
                UiDraw.Text(this, rect, lockText, draw.Position.X + draw.Size.X - lockW - 10,
                            draw.Position.Y + (draw.Size.Y - SmallFont) / 2f, SmallFont, UiDraw.DarkGray, a);
            }
        }

        (int hAlpha, float hDy) = _intro.Item(4.0);
        UiDraw.TextCentered(this, rect, "↑↓ 选择    Enter/Z 确认    Esc 返回",
                            DisplayOptions.LogicalWidth / 2f, HintY - hDy, SmallFont, UiDraw.Gray,
                            hAlpha / 255f);

        (int mAlpha, float mDy) = _intro.Item(4.4);
        string summary = _extra
            ? "Ex 面：不经仓库出征，装备物品效果不生效，通关后回主菜单"
            : "当前仅有 Easy 难度开放";
        UiDraw.TextCentered(this, rect, summary, DisplayOptions.LogicalWidth / 2f, SummaryY - mDy,
                            SmallFont, UiDraw.Green, mAlpha / 255f);
    }

    /// <summary>
    /// 呼吸高亮，对齐源版 hires.pulse_color：
    /// sin(ms·0.004)·0.3+0.7，再量化成 16 档（不量化的话每帧都是新颜色，
    /// 文字纹理缓存永远命不中）。
    /// </summary>
    private static Color Pulse(Color color, int steps = 16)
    {
        double raw = Math.Sin(Time.GetTicksMsec() * 0.004) * 0.3 + 0.7;
        int level = (int)Math.Round((raw - 0.4) / 0.6 * (steps - 1));
        double factor = 0.4 + 0.6 * level / Math.Max(1, steps - 1);
        return new Color((float)(color.R * factor), (float)(color.G * factor), (float)(color.B * factor));
    }
}
