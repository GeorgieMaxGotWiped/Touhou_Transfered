using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

internal sealed partial class Stage4SpellView : Node2D
{
    private sealed partial class Stage4SpellOverlay(Stage4SpellView owner) : Node2D
    {
        public override void _Draw() => owner.DrawOverlay(this);
    }

    private readonly Dictionary<string, Texture2D?> _texCache = new();
    private BossEntity? _boss;
    private Stage4SpellOverlay? _overlay;

    private Texture2D? CachedTexture(string path)
    {
        if (!_texCache.TryGetValue(path, out Texture2D? tex))
        {
            tex = AssetLibrary.LoadTexture(path);
            _texCache[path] = tex;
        }
        return tex;
    }

    public void Refresh(BossEntity boss)
    {
        _boss = boss;
        bool visible = boss.Stage4Pattern != null;
        if (_overlay == null)
        {
            _overlay = new Stage4SpellOverlay(this)
            {
                Name = "Stage4SpellOverlay",
                ZAsRelative = false,
                ZIndex = 1,
            };
            AddChild(_overlay);
        }
        if (visible || Visible)
            QueueRedraw();
        Visible = visible;
        _overlay.Visible = visible;
        if (visible)
            _overlay.QueueRedraw();
    }

    public override void _Draw()
    {
        if (_boss?.Stage4Pattern is not { } state)
            return;

        int frame = _boss.CurrentSpell?.Timer ?? 0;
        if (state.Squad is { } squad)
            DrawSquad(squad, frame);
        if (state.Army is { } army)
            DrawArmy(army, state.Golems, frame);
        if (state.Giants is { } giants)
            DrawGiantsBase(giants, frame);
    }

    private void DrawOverlay(CanvasItem canvas)
    {
        if (_boss?.Stage4Pattern?.Giants is not { } giants)
            return;

        int frame = _boss.CurrentSpell?.Timer ?? 0;
        DrawGiantsOverlay(canvas, _boss, giants, frame);
    }

    private void DrawSquad(Stage4Spells.Squad squad, int frame)
    {
        if (squad.Tether is { } tether)
        {
            Vector2 p0 = Point(tether.X0, tether.Y0);
            Vector2 p1 = Point(tether.X1, tether.Y1);
            Color tc = Color.Color8(tether.Color.R, tether.Color.G, tether.Color.B);
            float prog = (float)tether.Progress;
            float alpha = 0.45f + 0.45f * prog;
            DrawLine(p0, p1, new Color(tc, alpha), 3f, true);
            DrawLine(p0, p1, new Color(Colors.White, alpha * 0.7f), 1.2f, true);
            float ringRadius = 42f - 18f * prog;
            DrawArc(p1, ringRadius, 0, Mathf.Tau, 40, new Color(tc, alpha), 2f, true);
            DrawCircle(p0, 4f, Colors.White, antialiased: true);

            if (tether.ShowNodes)
            {
                float nodeRadius = Mathf.Lerp(14f, 6f, prog);
                float nodePulse = 0.5f + 0.5f * Mathf.Sin(frame * 0.22f);
                foreach (float u in new[] { 0.15f, 0.325f, 0.50f, 0.675f, 0.85f })
                {
                    Vector2 node = p0.Lerp(p1, u);
                    DrawArc(node, nodeRadius + nodePulse * 2f, 0, Mathf.Tau, 24,
                        new Color(tc, 0.55f + 0.35f * prog), 1.8f, true);
                    DrawCircle(node, 2.5f, Colors.White, antialiased: true);
                }
            }
        }

        for (int i = 0; i < squad.Members.Length; i++)
        {
            Stage4Spells.Member member = squad.Members[i];
            Vector2 pos = Point(member.X, member.Y);
            Color color = Color.Color8(member.Color.R, member.Color.G, member.Color.B);
            float auraAlpha = member.Active ? .025f : .014f;
            for (int j = 5; j >= 1; j--)
                DrawCircle(pos, (float)member.Height * (.24f + j * .05f), new Color(color, auraAlpha * (6 - j)));

            if (member.Active)
            {
                float pulse = .5f + .5f * Mathf.Sin(frame * .133f + i * .9f);
                float radius = (float)member.Height * .58f + pulse * 7;
                DrawArc(pos, radius, 0, Mathf.Tau, 56, color, 2, true);
                DrawArc(pos, radius - 6, 0, Mathf.Tau, 56, Colors.White, 1, true);
                DrawCircle(pos, 3, Colors.White, antialiased: true);
            }

            Texture2D? texture = member.Label == "Mage"
                ? AssetLibrary.LoadGif("backgrounds/stage4/Undead_Mage")?.FrameAt(frame * (1000.0 / 60))
                : null;
            Color spriteTint = member.Active ? Colors.White : new Color(0.76f, 0.76f, 0.84f, 0.74f);
            DrawArt(texture ?? AssetLibrary.LoadTexture(member.Sprite), pos, (float)member.Height, spriteTint);
            if (member.Active)
                DrawLabel(member.Label, pos + Vector2.Down * ((float)member.Height * .52f + 12), Colors.White);
        }
    }

    private void DrawArmy(Stage4Spells.Soldier[] army, Stage4Spells.Golem[]? golems, int frame)
    {
        Texture2D? golemTex = AssetLibrary.LoadTexture("sprites/enemies/stage4/Sleeping_Golem.png");
        Texture2D? soldierTex = AssetLibrary.LoadTexture("sprites/enemies/stage4/terracotta.png");
        Texture2D? soulTex = AssetLibrary.LoadTexture("sprites/enemies/stage4/soul.png");
        Color necromanticAccent = Color.Color8(196, 132, 255);
        Color goldAccent = Color.Color8(248, 212, 64);

        if (golems != null)
        {
            foreach (Stage4Spells.Golem g in golems)
            {
                Vector2 gpos = Point(g.X, g.Y);
                if (g.Phase == Stage4Spells.GolemPhase.Down)
                {
                    float progress = Mathf.Clamp((float)g.Timer / Stage4Spells.Golem.DownDuration, 0f, 1f);
                    DrawRevivalPedestal(gpos, golemTex, 68f, soulTex, 30f, progress, reviving: false, frame, goldAccent);
                    continue;
                }
                if (g.Phase == Stage4Spells.GolemPhase.Reviving)
                {
                    float progress = Mathf.Clamp((float)g.Timer / Stage4Spells.Golem.ReviveDuration, 0f, 1f);
                    DrawRevivalPedestal(gpos, golemTex, 68f, soulTex, 30f, progress, reviving: true, frame, goldAccent);
                    continue;
                }

                if (g.SlamPulseAge >= 0)
                {
                    float t = g.SlamPulseAge / 32f;
                    float rad = Mathf.Lerp(18f, 180f, t);
                    DrawArc(gpos, rad, 0, Mathf.Tau, 48, new Color(goldAccent, 1f - t), 2.5f, true);
                }
                if (g.Phase == Stage4Spells.GolemPhase.Waking)
                {
                    float pulse = .5f + .5f * Mathf.Sin(frame * .3f);
                    DrawArc(gpos, 36f + pulse * 6f, 0, Mathf.Tau, 36, goldAccent, 2f, true);
                }
                Color tint = g.Phase == Stage4Spells.GolemPhase.Sleeping
                    ? new Color(0.84f, 0.84f, 0.90f, 0.88f)
                    : Colors.White;
                DrawArt(golemTex, gpos, 68, tint);
                if (g.Hp < g.MaxHp && g.Hp > 0)
                    DrawMiniHpBar(gpos, 26f, -40f, g.Hp, g.MaxHp);
            }
        }

        foreach (Stage4Spells.Soldier soldier in army)
        {
            Vector2 pos = Point(soldier.X, soldier.Y);
            if (soldier.Phase == Stage4Spells.SoldierPhase.Down)
            {
                float progress = Mathf.Clamp((float)soldier.Timer / Stage4Spells.Soldier.DownDuration, 0f, 1f);
                DrawRevivalPedestal(pos, soldierTex, 38f, soulTex, 20f, progress, reviving: false, frame, necromanticAccent);
                continue;
            }
            if (soldier.Phase == Stage4Spells.SoldierPhase.Reviving)
            {
                float progress = Mathf.Clamp((float)soldier.Timer / Stage4Spells.Soldier.ReviveDuration, 0f, 1f);
                DrawRevivalPedestal(pos, soldierTex, 38f, soulTex, 20f, progress, reviving: true, frame, necromanticAccent);
                continue;
            }

            DrawArt(soldierTex, pos, 38, Colors.White);
            if (soldier.Attacking)
            {
                float pulse = .5f + .5f * Mathf.Sin(frame * .2f + pos.X * .03f);
                DrawArc(pos, 14 + pulse * 3, 0, Mathf.Tau, 30, Color.Color8(255, 190, 120), 1, true);
            }
            if (soldier.Hp < soldier.MaxHp && soldier.Hp > 0)
                DrawMiniHpBar(pos, 14f, -25f, soldier.Hp, soldier.MaxHp);
        }
    }

    private void DrawRevivalPedestal(Vector2 pos, Texture2D? bodyTex, float bodyHeight,
        Texture2D? soulTex, float soulHeight, float progress, bool reviving, int frame, Color accent)
    {
        float ringRadius = bodyHeight * 0.36f;
        if (!reviving)
        {
            DrawArt(bodyTex, pos, bodyHeight * 0.80f, new Color(0.45f, 0.38f, 0.36f, 0.28f));
            DrawArc(pos, ringRadius, 0, Mathf.Tau, 36, new Color(accent, 0.22f), 1.5f, true);

            if (progress > 0.01f)
            {
                float endAngle = -Mathf.Pi * 0.5f + Mathf.Tau * progress;
                DrawArc(pos, ringRadius, -Mathf.Pi * 0.5f, endAngle, 36, new Color(accent, 0.88f), 2.4f, true);
                Vector2 tip = pos + Vector2.FromAngle(endAngle) * ringRadius;
                DrawCircle(tip, 2.5f, Colors.White, antialiased: true);
            }

            float bob = Mathf.Sin(frame * 0.11f + pos.X * 0.05f) * 2.5f;
            float soulAlpha = 0.50f + 0.42f * progress;
            DrawArt(soulTex, pos + new Vector2(0f, bob - 2f), soulHeight, new Color(1f, 0.96f, 1f, soulAlpha));
        }
        else
        {
            float scale = Mathf.Lerp(0.80f, 1.0f, progress);
            float bodyAlpha = Mathf.Lerp(0.28f, 1.0f, progress);
            DrawArt(bodyTex, pos, bodyHeight * scale, new Color(1f, 1f, 1f, bodyAlpha));

            float outerRadius = ringRadius * Mathf.Lerp(1.65f, 0.95f, progress);
            float spin = frame * 0.08f;
            DrawArc(pos, outerRadius, spin, spin + Mathf.Tau, 36, new Color(accent, 0.90f), 2.2f, true);
            DrawArc(pos, outerRadius * 0.72f, -spin, -spin + Mathf.Pi * 1.4f, 28,
                new Color(Colors.White, 0.75f * (1f - progress * 0.4f)), 1.4f, true);
        }
    }

    private void DrawMiniHpBar(Vector2 pos, float halfWidth, float offsetY, double hp, double maxHp)
    {
        float w = halfWidth * 2f;
        float h = 3f;
        float x = pos.X - halfWidth;
        float y = pos.Y + offsetY;
        DrawRect(new Rect2(x, y, w, h), new Color(48f / 255f, 48f / 255f, 48f / 255f));
        float ratio = (float)Math.Clamp(hp / maxHp, 0.0, 1.0);
        DrawRect(new Rect2(x, y, w * ratio, h), new Color(1f, 48f / 255f, 48f / 255f));
    }

    private void DrawGiantsBase(Stage4Spells.Giants state, int frame)
    {
        if (state.Roster.Length != 0)
        {
            Vector2 pitPos = Point(Stage4Spells.Giants.PitX, Stage4Spells.Giants.PitY);
            Color pitViolet = Color.Color8(186, 108, 255);
            float pulseBoost = state.PitPulseAge >= 0 ? 1f - state.PitPulseAge / 16f : 0f;

            DrawCircle(pitPos, 54f, Color.Color8(14, 8, 28, 224), antialiased: false);
            DrawCircle(pitPos, 46f, new Color(pitViolet, 0.14f + 0.18f * pulseBoost), antialiased: false);
            DrawArc(pitPos, 56f, 0, Mathf.Tau, 32, new Color(pitViolet, 0.62f + 0.28f * pulseBoost), 2.2f, false);
            DrawArc(pitPos, 44f, 0, Mathf.Tau, 28, new Color(pitViolet, 0.36f + 0.25f * pulseBoost), 1.4f, false);
            DrawArc(pitPos, 28f, 0, Mathf.Tau, 24, new Color(Colors.White, 0.24f + 0.35f * pulseBoost), 1.2f, false);

            float pitSpin = frame * 0.035f;
            DrawArc(pitPos, 38f, pitSpin, pitSpin + Mathf.Pi * 1.35f, 24, new Color(Colors.White, 0.38f), 1.4f, false);
            DrawArc(pitPos, 38f, pitSpin + Mathf.Pi * 1.50f, pitSpin + Mathf.Pi * 1.85f, 16, new Color(pitViolet, 0.55f), 1.4f, false);

            for (int i = 0; i < 6; i++)
            {
                float angle = pitSpin * 0.6f + i * Mathf.Tau / 6f;
                Vector2 dir = Vector2.FromAngle(angle);
                DrawLine(pitPos + dir * 42f, pitPos + dir * 56f, new Color(pitViolet, 0.55f), 1.5f, false);
            }

            if (pulseBoost > 0.01f)
                DrawArc(pitPos, Mathf.Lerp(26f, 68f, 1f - pulseBoost), 0, Mathf.Tau, 28,
                    new Color(Colors.White, 0.65f * pulseBoost), 2f, false);

            foreach (Stage4Spells.Giant giant in state.Roster)
            {
                if (giant.Alpha <= 0)
                    continue;
                Vector2 pos = Point(giant.X, giant.Y);
                Color color = Color.Color8(giant.FxColor.R, giant.FxColor.G, giant.FxColor.B);
                if (giant.Alive && state.Phase == Stage4Spells.GiantPhase.Attack)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(frame * 0.16f + (float)giant.PhaseOffset);
                    DrawArc(pos, giant.Height * 0.36f + pulse * 4f, 0, Mathf.Tau, 28, new Color(color, 0.45f), 1.8f, false);
                }

                DrawArt(CachedTexture(giant.Sprite), pos, giant.Height, new Color(1, 1, 1, (float)giant.Alpha));
                if (giant.Alive && state.Phase is Stage4Spells.GiantPhase.Entering or Stage4Spells.GiantPhase.Attack)
                {
                    float labelY = pos.Y + giant.Height * .52f + 12;
                    float width = 94f;
                    Rect2 bar = new(pos.X - width * .5f, labelY + 4, width, 5);
                    DrawRect(bar, Color.Color8(24, 26, 36));
                    DrawRect(new Rect2(bar.Position, new Vector2(width * (float)(giant.Hp / 1500), 5)), color);
                    DrawRect(bar, Colors.White, false, 1);
                    DrawLabel(giant.Label, new Vector2(pos.X, labelY), Colors.White);
                }
            }
        }
    }

    private void DrawGiantsOverlay(CanvasItem canvas, BossEntity boss, Stage4Spells.Giants state, int frame)
    {
        foreach (Stage4Spells.Wave wave in state.Waves)
        {
            float t = (float)wave.Age / wave.Life;
            float radius = Mathf.Lerp((float)wave.Start, (float)wave.End, t);
            Color color = Color.Color8(wave.Color.R, wave.Color.G, wave.Color.B);
            color.A = 1 - t;
            Vector2 center = Point(wave.X, wave.Y);
            if (radius > 1f)
                canvas.DrawArc(center, radius, 0, Mathf.Tau, 32, color, wave.Width, false);
            if (radius > 7f)
                canvas.DrawArc(center, radius - 6, 0, Mathf.Tau, 28, color, 1, false);
        }

        if (state.Roster.Length != 0)
        {
            Vector2 sadanHand = Point(boss.X, boss.Y + 24.0);
            Vector2 pitPos = Point(Stage4Spells.Giants.PitX, Stage4Spells.Giants.PitY);
            float pitPulse = state.PitPulseAge >= 0 ? 1f - state.PitPulseAge / 16f : 0f;
            Color channelViolet = Color.Color8(190, 114, 255);
            canvas.DrawLine(sadanHand, pitPos, new Color(channelViolet, 0.22f + 0.36f * pitPulse), 3.6f, false);
            canvas.DrawLine(sadanHand, pitPos, new Color(Colors.White, 0.28f + 0.45f * pitPulse), 1.2f, false);

            if (state.LassoActive && state.Roster[0].Alive)
            {
                Vector2 bigfootPos = Point(state.Roster[0].X + 18.0, state.Roster[0].Y + 14.0);
                Vector2 lassoPos = Point(state.LassoX, state.LassoY);
                Color amber = Color.Color8(236, 166, 92);
                float swirl = frame * 0.065f;

                canvas.DrawLine(bigfootPos, lassoPos, new Color(amber, 0.42f), 4.0f, false);
                canvas.DrawLine(bigfootPos, lassoPos, new Color(Colors.White, 0.65f), 1.4f, false);

                canvas.DrawCircle(lassoPos, (float)Stage4Spells.Giants.LassoRadius, new Color(amber, 0.12f), antialiased: false);
                canvas.DrawArc(lassoPos, (float)Stage4Spells.Giants.LassoRadius, swirl, swirl + Mathf.Pi * 1.55f, 28,
                    new Color(amber, 0.78f), 2.4f, false);
                canvas.DrawArc(lassoPos, (float)Stage4Spells.Giants.LassoRadius - 14f, -swirl * 1.3f, -swirl * 1.3f + Mathf.Pi * 1.3f, 24,
                    new Color(Colors.White, 0.55f), 1.4f, false);

                foreach (Stage4Spells.HookFlash flash in state.LassoFlashes)
                {
                    float t = flash.Age / 16f;
                    float alpha = 1f - t;
                    Vector2 fpos = Point(flash.X, flash.Y);
                    canvas.DrawLine(lassoPos, fpos, new Color(amber, 0.60f * alpha), 1.8f, false);
                    canvas.DrawArc(fpos, Mathf.Lerp(8f, 24f, t), 0, Mathf.Tau, 20, new Color(amber, 0.85f * alpha), 2.0f, false);
                }
            }

            if (state.DiamondTelegraphAge >= 0 && state.Roster[1].Alive)
            {
                float t = Mathf.Clamp(state.DiamondTelegraphAge / 18f, 0f, 1f);
                Vector2 diamondSrc = Point(state.Roster[1].X, state.Roster[1].Y + 22.0);
                Vector2 center = Point(state.DiamondShieldX, state.DiamondShieldY);
                Color cyan = Color.Color8(92, 208, 255);
                Color glow = cyan.Lerp(Colors.White, t * 0.65f);

                canvas.DrawLine(diamondSrc, center, new Color(cyan, 0.35f + 0.35f * t), 3.4f, false);
                canvas.DrawLine(diamondSrc, center, new Color(Colors.White, 0.55f + 0.35f * t), 1.2f, false);

                Vector2 top = center + new Vector2(0f, -40f);
                Vector2 right = center + new Vector2(52f, 0f);
                Vector2 bottom = center + new Vector2(0f, 40f);
                Vector2 left = center + new Vector2(-52f, 0f);
                float wireWidth = 1.6f + 1.4f * t;
                float wireAlpha = 0.50f + 0.45f * t;
                canvas.DrawLine(top, right, new Color(glow, wireAlpha), wireWidth, false);
                canvas.DrawLine(right, bottom, new Color(glow, wireAlpha), wireWidth, false);
                canvas.DrawLine(bottom, left, new Color(glow, wireAlpha), wireWidth, false);
                canvas.DrawLine(left, top, new Color(glow, wireAlpha), wireWidth, false);
                canvas.DrawArc(center, 12f + 8f * (1f - t), 0, Mathf.Tau, 20, new Color(Colors.White, 0.55f), 1.2f, false);
            }

            if (state.EyeActive && state.Roster[2].Alive)
            {
                Vector2 lasrEye = Point(state.Roster[2].X, state.Roster[2].Y - 22.0);
                Vector2 eyePos = Point(state.EyeX, state.EyeY);
                Color crimson = Color.Color8(255, 76, 88);

                canvas.DrawLine(lasrEye, eyePos, new Color(crimson, 0.38f), 4.2f, false);
                canvas.DrawLine(lasrEye, eyePos, new Color(Colors.White, 0.72f), 1.4f, false);

                float rad = (float)Stage4Spells.Giants.EyeRadius;
                canvas.DrawCircle(eyePos, rad, new Color(crimson, 0.11f), antialiased: false);
                canvas.DrawArc(eyePos, rad, 0, Mathf.Tau, 28, new Color(crimson, 0.82f), 2.2f, false);
                float spin = frame * 0.08f;
                canvas.DrawArc(eyePos, rad * 0.62f, spin, spin + Mathf.Pi * 1.4f, 24, new Color(Colors.White, 0.50f), 1.4f, false);
                canvas.DrawCircle(eyePos, 4f, Colors.White, antialiased: false);

                for (int i = 0; i < 4; i++)
                {
                    Vector2 dir = Vector2.FromAngle(i * Mathf.Pi * 0.5f);
                    canvas.DrawLine(eyePos + dir * (rad - 10f), eyePos + dir * (rad + 6f), new Color(crimson, 0.90f), 2.0f, false);
                }

                foreach (Stage4Spells.EyeLock eyeLock in state.EyeLocks)
                {
                    if (!eyeLock.Orb.Alive || eyeLock.Orb.CancelTimer > 0)
                        continue;
                    float lt = Mathf.Clamp((float)eyeLock.Age / eyeLock.Duration, 0f, 1f);
                    Vector2 orbPos = Point(eyeLock.Orb.X, eyeLock.Orb.Y);
                    float lockRad = Mathf.Lerp(26f, 10f, lt);
                    canvas.DrawArc(orbPos, lockRad, 0, Mathf.Tau, 20, new Color(crimson, 0.92f), 2.0f, false);
                    Vector2 aimDir = Vector2.FromAngle((float)eyeLock.AimAngle);
                    canvas.DrawLine(orbPos, orbPos + aimDir * 38f, new Color(Colors.White, 0.82f), 1.8f, false);
                }
            }

            if (state.JollyTelegraphAge >= 0 && state.Roster[3].Alive)
            {
                float t = Mathf.Clamp(state.JollyTelegraphAge / 20f, 0f, 1f);
                Vector2 jollyPos = Point(state.Roster[3].X - 16.0, state.Roster[3].Y + 14.0);
                Color pink = Color.Color8(255, 134, 194);

                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 launch = Point(Stage4Spells.Giants.PitX + side * 38.0, Stage4Spells.Giants.PitY + 10.0);
                    canvas.DrawLine(jollyPos, launch, new Color(pink, 0.32f + 0.45f * t), 3.2f, false);
                    canvas.DrawLine(jollyPos, launch, new Color(Colors.White, 0.40f + 0.45f * t), 1.2f, false);

                    float ringRad = Mathf.Lerp(30f, 10f, t);
                    canvas.DrawArc(launch, ringRad, 0, Mathf.Tau, 22, new Color(pink, 0.55f + 0.40f * t), 2.2f, false);
                    Vector2 dir = Vector2.FromAngle((float)(Math.PI * 0.5 + side * 0.72));
                    canvas.DrawLine(launch, launch + dir * 42f, new Color(pink, 0.75f), 1.8f, false);
                }
            }
        }
        else if (state.SlamWarnProgress > 0.001)
        {
            float p = (float)state.SlamWarnProgress;
            Color cyan = Color.Color8(84, 214, 255);
            Color lineColor = new(cyan.R, cyan.G, cyan.B, 0.34f + 0.56f * p);
            float halfGap = Mathf.Lerp(64f, 48f, p);
            float width = 1.2f + 1.1f * p;
            float x = (float)state.SlamX;
            canvas.DrawDashedLine(new Vector2(x - halfGap, 0f), new Vector2(x - halfGap, DisplayOptions.BattleAreaHeight), lineColor, width, 10f);
            canvas.DrawDashedLine(new Vector2(x + halfGap, 0f), new Vector2(x + halfGap, DisplayOptions.BattleAreaHeight), lineColor, width, 10f);
        }
    }

    private void DrawLabel(string label, Vector2 center, Color color)
    {
        const int size = 11;
        Font font = FontService.Ui;
        float width = font.GetStringSize(label, fontSize: size).X;
        DrawString(font, center - Vector2.Right * (width * .5f), label, fontSize: size, modulate: color);
    }

    private void DrawArt(Texture2D? art, Vector2 center, float height, Color color) =>
        DrawArt(this, art, center, height, color);

    private static void DrawArt(CanvasItem canvas, Texture2D? art, Vector2 center, float height, Color color)
    {
        if (art == null)
            return;
        Vector2 size = art.GetSize() * (height / art.GetHeight());
        canvas.DrawTextureRect(art, new Rect2(center - size * .5f, size), false, color);
    }

    private static Vector2 Point(double x, double y) => new((float)x, (float)y);
}

internal sealed partial class BridgeDarkness : Node2D
{
    private int _top = DisplayOptions.BattleAreaHeight;

    public void SetFront(double? front)
    {
        int top = front == null ? DisplayOptions.BattleAreaHeight : (int)Math.Clamp(Math.Round(front.Value), 0, DisplayOptions.BattleAreaHeight);
        if (top != _top)
        {
            _top = top;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        int span = DisplayOptions.BattleAreaHeight - _top;
        int band = Math.Max(1, (span + 179) / 180);
        for (int y = 0; y < span; y += band)
        {
            float alpha = Math.Min(1, .18f + y / (float)span * 1.35f);
            DrawRect(new Rect2(0, _top + y, DisplayOptions.BattleAreaWidth, Math.Min(band, span - y)),
                new Color(0, 0, 3f / 255, alpha));
        }
    }
}
