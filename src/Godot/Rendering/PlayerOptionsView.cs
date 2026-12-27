using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 自机悬浮发弹物品（东方原作子机 / Options）渲染层：
///   • 随火力与装备词条增减武器/使魔；
///   • 高速/低速（Shift）切换时平滑插值过渡阵型；
///   • 轻微错相悬浮浮动 + 开火微后坐力；
///   • 保持武器素材原色，仅在底部垫一层低透明度角色主题光晕。
/// </summary>
internal sealed partial class PlayerOptionsView : Node2D
{
    private const float LerpRate = 0.28f;
    private const float RecoilPeak = 2.4f;
    private const float RecoilDecay = 0.72f;
    private const float ArenaMargin = 10f;

    private sealed class SlotAnimState
    {
        public int Id;
        public string SpritePath = string.Empty;
        public float OffsetX;
        public float OffsetY;
        public float AimTiltDeg;
        public float BaseAngleDeg;
        public float Size;
        public bool FlipH;
        public bool GlowPulse;
        public float Alpha;
        public bool Seen;
    }

    private readonly Dictionary<int, SlotAnimState> _slots = new();
    private readonly List<int> _removeIds = new();
    private readonly List<SlotAnimState> _drawOrder = new();

    private GradientTexture2D? _haloTexture;
    private Color _accentColor = Colors.White;
    private Vector2 _playerPos;
    private float _recoil;
    private int _tick;
    private bool _initialized;

    public PlayerOptionsView()
    {
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public int ActiveSlotCount => _slots.Count;

    public void Reset(PlayerCharacterInfo character)
    {
        _slots.Clear();
        _removeIds.Clear();
        _drawOrder.Clear();
        _accentColor = new Color(
            character.ColorR / 255f,
            character.ColorG / 255f,
            character.ColorB / 255f);
        _recoil = 0f;
        _tick = 0;
        _initialized = false;
        Visible = true;
        QueueRedraw();
    }

    public void Sync(PlayerState player, int blink, in PlayerOptionInput input, bool advanceAnimation = true)
    {
        bool blinkHidden = blink > 0 && blink % 6 < 3;
        Visible = !blinkHidden && !player.Dead;
        _playerPos = new Vector2((float)player.X, (float)player.Y);

        if (!advanceAnimation)
        {
            QueueRedraw();
            return;
        }

        _tick++;
        if (player.Shooting && player.ShootCooldown == PlayerState.ShootCooldownFrames)
            _recoil = RecoilPeak;
        else
            _recoil = _recoil < 0.02f ? 0f : _recoil * RecoilDecay;

        foreach (SlotAnimState state in _slots.Values)
            state.Seen = false;

        IReadOnlyList<PlayerOptionSlot> targets = PlayerOptionLayout.Compute(input);
        for (int i = 0; i < targets.Count; i++)
        {
            PlayerOptionSlot target = targets[i];
            if (_slots.TryGetValue(target.Id, out SlotAnimState? state))
            {
                state.OffsetX = Mathf.Lerp(state.OffsetX, (float)target.OffsetX, LerpRate);
                state.OffsetY = Mathf.Lerp(state.OffsetY, (float)target.OffsetY, LerpRate);
                state.AimTiltDeg = LerpAngleDeg(state.AimTiltDeg, (float)target.AimTiltDeg, LerpRate);
                state.Alpha = MathF.Min(1f, state.Alpha + 0.16f);
            }
            else
            {
                state = new SlotAnimState
                {
                    Id = target.Id,
                    OffsetX = (float)target.OffsetX,
                    OffsetY = (float)target.OffsetY,
                    AimTiltDeg = (float)target.AimTiltDeg,
                    Alpha = _initialized ? 0.25f : 1f,
                };
                _slots[target.Id] = state;
            }

            state.SpritePath = target.SpritePath;
            state.BaseAngleDeg = (float)target.BaseAngleDeg;
            state.Size = (float)target.Size;
            state.FlipH = target.FlipH;
            state.GlowPulse = target.GlowPulse;
            state.Seen = true;
        }

        _removeIds.Clear();
        foreach (KeyValuePair<int, SlotAnimState> pair in _slots)
        {
            if (pair.Value.Seen)
                continue;

            pair.Value.Alpha -= 0.14f;
            if (pair.Value.Alpha <= 0f)
                _removeIds.Add(pair.Key);
        }
        for (int i = 0; i < _removeIds.Count; i++)
            _slots.Remove(_removeIds[i]);

        if (targets.Count > 0)
            _initialized = true;

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Visible || _slots.Count == 0)
            return;

        _drawOrder.Clear();
        foreach (SlotAnimState state in _slots.Values)
            _drawOrder.Add(state);
        _drawOrder.Sort((a, b) => a.Id.CompareTo(b.Id));

        Texture2D halo = _haloTexture ??= CreateHaloTexture();
        float maxX = DisplayOptions.BattleAreaWidth - ArenaMargin;
        float maxY = DisplayOptions.BattleAreaHeight - ArenaMargin;

        for (int i = 0; i < _drawOrder.Count; i++)
        {
            SlotAnimState slot = _drawOrder[i];
            if (slot.Alpha <= 0f)
                continue;

            Texture2D? tex = AssetLibrary.LoadTexture(slot.SpritePath);
            if (tex == null)
                continue;

            float bob = MathF.Sin(_tick * 0.085f + slot.Id * 1.15f) * 1.6f;
            float aimRad = Mathf.DegToRad(slot.AimTiltDeg);
            float recoilX = -MathF.Sin(aimRad) * _recoil;
            float recoilY = MathF.Cos(aimRad) * _recoil;

            float x = Math.Clamp(_playerPos.X + slot.OffsetX + recoilX, ArenaMargin, maxX);
            float y = Math.Clamp(_playerPos.Y + slot.OffsetY + bob + recoilY, ArenaMargin, maxY);
            var center = new Vector2(x, y);

            // 底层角色主题色柔光，保持上层武器贴图原色
            float haloBase = slot.GlowPulse
                ? 0.34f + 0.08f * MathF.Sin(_tick * 0.16f + slot.Id * 0.7f)
                : 0.22f;
            float haloSize = slot.Size * (slot.GlowPulse ? 1.55f : 1.38f);
            Color haloColor = new(_accentColor.R, _accentColor.G, _accentColor.B, haloBase * slot.Alpha);
            DrawTextureRect(halo, new Rect2(x - haloSize * 0.5f, y - haloSize * 0.5f, haloSize, haloSize), false, haloColor);

            int tw = Math.Max(1, tex.GetWidth());
            int th = Math.Max(1, tex.GetHeight());
            float w = slot.Size;
            float h = slot.Size;
            if (th > tw)
                w = slot.Size * tw / th;
            else if (tw > th)
                h = slot.Size * th / tw;

            float rotDeg = (slot.FlipH ? -slot.BaseAngleDeg : slot.BaseAngleDeg) + slot.AimTiltDeg;
            DrawSetTransform(center, Mathf.DegToRad(rotDeg), new Vector2(slot.FlipH ? -1f : 1f, 1f));
            DrawTextureRect(tex, new Rect2(-w * 0.5f, -h * 0.5f, w, h), false, new Color(1f, 1f, 1f, slot.Alpha));
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }

    private static float LerpAngleDeg(float from, float to, float t)
    {
        float diff = ((to - from + 180f) % 360f + 360f) % 360f - 180f;
        return from + diff * t;
    }

    private static GradientTexture2D CreateHaloTexture()
    {
        var gradient = new Gradient();
        gradient.SetOffset(0, 0f);
        gradient.SetColor(0, new Color(1f, 1f, 1f, 1f));
        gradient.SetOffset(1, 1f);
        gradient.SetColor(1, new Color(1f, 1f, 1f, 0f));
        gradient.AddPoint(0.45f, new Color(1f, 1f, 1f, 0.45f));
        return new GradientTexture2D
        {
            Gradient = gradient,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0f),
            Width = 32,
            Height = 32,
        };
    }
}
