using Godot;
using System;
using TouhouTransfered.Core.Config;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Game.Presentation;

/// <summary>
/// 呈现层：把 960×720 的逻辑画面按源版规则缩放到窗口，并保留窗口坐标系给
/// 高分辨率图层（文字 / 立绘）使用。
///
/// 结构：
///   CanvasLayer(0)  Backdrop 黑底 → Screen(TextureRect) 显示 SubViewport 的纹理
///   SubViewport     2D 按 960×720 排版，但**渲染目标是呈现分辨率**
///   CanvasLayer(5)  Fade 黑场过渡遮罩（窗口坐标，覆盖画面矩形）
///
/// 关键：视口用 Size2DOverride + Size2DOverrideStretch 把「排版坐标系」与
/// 「光栅化分辨率」拆开——子节点仍然全按 960×720 逻辑坐标摆放（本作所有绘制
/// 代码与素材尺寸都写死在这个基准上），但真正画进渲染目标时是 呈现倍数 倍，
/// 于是自机 / 敌机 / Boss 立绘 / 战斗区里的文字都是原生分辨率，不再被整幅放大。
/// 这对应源版 hires.py 的「实体层 + 高分辨率文字层」：源版也是把实体按渲染倍率
/// 原生 blit（blit_entity）、文字按「逻辑字号 × 倍率」重新光栅化。
/// 同时打开 Viewport.Oversampling，让 DrawString 按倍率取字形，而不是画小字再放大。
///
/// 之所以不用引擎自带的 stretch：见 DisplayMath 的注释（2% 容差 + 双坐标系）。
/// </summary>
public sealed class ScreenPresenter
{
    private readonly CanvasLayer _presentLayer;
    private readonly CanvasLayer _fadeLayer;
    private readonly ColorRect _backdrop;
    private readonly TextureRect _screen;
    private readonly ColorRect _fade;
    private readonly SubViewport _viewport;
    private readonly Func<StretchMode> _modeProvider;
    private readonly Func<int>? _factorProvider;

    public PresentRect Rect { get; private set; }

    public SubViewport Viewport => _viewport;

    /// <param name="modeProvider">缩放模式（源版 SCALE_MODES）。</param>
    /// <param name="factorProvider">渲染倍率（源版 RENDER_SCALES：1x/2x/3x，默认 3x）。
    /// 内部渲染目标 = 逻辑尺寸 × 倍率，再缩放到窗口 —— 与源版 hires_factor 同义。</param>
    public ScreenPresenter(Node root, Func<StretchMode> modeProvider, Func<int>? factorProvider = null)
    {
        _modeProvider = modeProvider;
        _factorProvider = factorProvider;

        _presentLayer = new CanvasLayer { Name = "PresentLayer", Layer = 0 };
        root.AddChild(_presentLayer);

        _backdrop = new ColorRect
        {
            Name = "Backdrop",
            Color = Colors.Black,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _presentLayer.AddChild(_backdrop);

        _screen = new TextureRect
        {
            Name = "Screen",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _presentLayer.AddChild(_screen);

        _viewport = new SubViewport
        {
            Name = "GameViewport",
            // Size = 渲染目标的像素尺寸（在 Recalculate 里跟着呈现矩形走），
            // Size2DOverride = 逻辑排版尺寸。两者之比就是渲染倍率。
            Size = new Vector2I(DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight),
            Size2DOverride = new Vector2I(DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight),
            Size2DOverrideStretch = true,
            Oversampling = true,
            Disable3D = true,
            TransparentBg = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            GuiDisableInput = true,
            CanvasItemDefaultTextureFilter = Godot.Viewport.DefaultCanvasItemTextureFilter.Nearest,
        };
        root.AddChild(_viewport);

        _screen.Texture = _viewport.GetTexture();

        _fadeLayer = new CanvasLayer { Name = "FadeLayer", Layer = 5 };
        root.AddChild(_fadeLayer);

        _fade = new ColorRect
        {
            Name = "Fade",
            Color = new Color(0, 0, 0, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _fadeLayer.AddChild(_fade);

        Recalculate();
    }

    /// <summary>重新计算画面矩形（窗口尺寸变化、切换分辨率/缩放模式、进出全屏时调用）。</summary>
    public PresentRect Recalculate()
    {
        Vector2I window = DisplayServer.WindowGetSize();
        Rect = DisplayMath.Compute(window.X, window.Y,
                                   DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight,
                                   _modeProvider());

        // 渲染目标 = 逻辑尺寸 × 渲染倍率（源版 hires_factor）。3x 时 4K 窗口下
        // 正好 1:1，1080p 下是超采样后缩下来；1x 就是老版本的整幅放大观感。
        int factor = Math.Clamp(_factorProvider?.Invoke() ?? 3, 1, 8);
        var target = new Vector2I(DisplayOptions.LogicalWidth * factor,
                                  DisplayOptions.LogicalHeight * factor);

        if (target != _viewport.Size)
            GD.Print($"[Present] 渲染目标 {target.X}×{target.Y}（{factor}x） → 呈现 {Rect.Width}×{Rect.Height}");
        if (_viewport.Size != target)
            _viewport.Size = target;

        // 渲染目标比呈现矩形大时是「超采样后缩小」，用线性过滤避免锯齿；
        // 相等或更小（1x 放大）时保持最近邻，得到源版那种硬像素观感。
        _screen.TextureFilter = target.X > Rect.Width + 1
            ? CanvasItem.TextureFilterEnum.Linear
            : CanvasItem.TextureFilterEnum.Nearest;

        _screen.Position = new Vector2(Rect.X, Rect.Y);
        _screen.Size = new Vector2(Rect.Width, Rect.Height);
        _screen.Texture = _viewport.GetTexture();

        _fade.Position = new Vector2(Rect.X, Rect.Y);
        _fade.Size = new Vector2(Rect.Width, Rect.Height);
        return Rect;
    }

    /// <summary>黑场过渡遮罩（0~255），画在窗口坐标上，覆盖整块画面矩形。</summary>
    public void SetFade(int alpha)
    {
        byte a = (byte)Math.Clamp(alpha, 0, 255);
        _fade.Color = new Color(0, 0, 0, a / 255f);
        _fade.Visible = a > 0;
    }

    public Vector2 ToLogical(Vector2 windowPosition)
    {
        (double x, double y) = DisplayMath.WindowToLogical(windowPosition.X, windowPosition.Y, Rect);
        return new Vector2((float)x, (float)y);
    }

    /// <summary>在 960×720 视口里挂一层 UI 根节点（各游戏界面用它摆控件）。</summary>
    public Control CreateGameUiRoot(string name)
    {
        var ui = new Control
        {
            Name = name,
            Position = Vector2.Zero,
            Size = new Vector2(DisplayOptions.LogicalWidth, DisplayOptions.LogicalHeight),
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        _viewport.AddChild(ui);
        return ui;
    }
}
