using Godot;
using System.Collections.Generic;

namespace TouhouTransfered.Game;

/// <summary>
/// 输入，语义对齐源版 Game._handle_events()：
///   • 长按状态：直接查 Input.IsKeyPressed（对应 pygame.key.get_pressed()），
///     不自己维护，窗口失焦也不会卡键。
///   • 本帧按下：来自 InputEventKey（Echo=true 的重复事件忽略），每帧末尾清空。
///   • 鼠标：坐标换算回 960×720 逻辑坐标；滚轮方向 上=-1 / 下=+1，与源版一致。
/// </summary>
public sealed class InputService
{
    private readonly HashSet<Key> _justPressed = new();
    private readonly HashSet<MouseButton> _mouseJustPressed = new();
    private int _wheelAccum;

    /// <summary>窗口坐标下的鼠标位置。</summary>
    public Vector2 WindowMouse { get; private set; }

    /// <summary>960×720 逻辑坐标下的鼠标位置（源版 mouse_pos）。</summary>
    public Vector2 LogicalMouse { get; private set; }

    /// <summary>本帧滚轮方向：上=-1，下=+1，无滚动=0（源版 wheel_direction）。</summary>
    public int WheelDirection => _wheelAccum > 0 ? -1 : _wheelAccum < 0 ? 1 : 0;

    public void HandleEvent(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventKey key when key.Pressed && !key.Echo:
                _justPressed.Add(key.Keycode);
                break;
            case InputEventMouseButton mb when mb.Pressed:
                _mouseJustPressed.Add(mb.ButtonIndex);
                if (mb.ButtonIndex == MouseButton.WheelUp) _wheelAccum -= 1;
                else if (mb.ButtonIndex == MouseButton.WheelDown) _wheelAccum += 1;
                break;
        }
    }

    public void Poll(Vector2 windowMouse)
    {
        WindowMouse = windowMouse;
    }

    public void SetLogicalMouse(Vector2 logical) => LogicalMouse = logical;

    public bool IsDown(Key key) => Input.IsKeyPressed(key);

    public bool IsJustPressed(Key key) => _justPressed.Contains(key);

    /// <summary>鼠标按键是否刚按下（源版 mouse_clicked，默认左键）。</summary>
    public bool MouseClicked(MouseButton button = MouseButton.Left) => _mouseJustPressed.Contains(button);

    public bool MouseDown(MouseButton button = MouseButton.Left) => Input.IsMouseButtonPressed(button);

    /// <summary>吞掉本帧的一次性输入（黑场压黑阶段、高速子步之间）。</summary>
    public void ClearOneShot()
    {
        _justPressed.Clear();
        _mouseJustPressed.Clear();
    }

    public void EndFrame()
    {
        ClearOneShot();
        _wheelAccum = 0;
    }

    public void OnFocusLost() => ClearOneShot();
}
