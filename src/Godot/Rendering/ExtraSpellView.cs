using System;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

internal partial class ExtraSpellView : Node2D
{
    private const float Width = (float)ExtraSpells.Width;
    private const float Height = (float)ExtraSpells.Height;
    private const float Center = Width / 2;
    private BossEntity? _boss;
    private Texture2D? _boardArrowTex;
    private bool _boardArrowLoaded;
    public bool Foreground { get; init; }
    public BulletAtlas? Atlas { get; set; }

    public void Refresh(BossEntity boss)
    {
        _boss = boss;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_boss is not { Alive: true } boss)
            return;

        switch (boss.ExtraPattern)
        {
            case ExtraSpells.TemporalState temporal when Foreground:
                DrawTemporal(temporal);
                break;
            case ExtraSpells.QuadState board when !Foreground:
                DrawBoard(board);
                break;
            case ExtraSpells.RiftState rift:
                if (Foreground)
                    DrawRiftFlash(rift);
                else
                    DrawRiftPlatforms(rift);
                break;
            case ExtraSpells.LeechState leech when Foreground:
                foreach (var ripple in leech.Splashes)
                    DrawLeechRipple(ripple);
                break;
            case ExtraSpells.MirrorState mirror when !Foreground:
                DrawMirrorHall(mirror);
                break;
            case ExtraSpells.VoltState volt when !Foreground:
                DrawVolt(boss, volt);
                break;
            case ExtraSpells.CampaignState campaign when Foreground:
                DrawCampaign(campaign);
                break;
            case ExtraSpells.StillnessState cave when Foreground:
                DrawLivingStillness(boss, cave);
                break;
            case ExtraSpells.ManiaState mania:
                if (Foreground) DrawManiaStatus(mania);
                else DrawMania(mania);
                break;
            case ExtraSpells.HiveMindState hive when !Foreground:
                DrawHiveMind(hive);
                break;
            case ExtraSpells.BreachState breach:
                if (Foreground) DrawBreachFlash(breach);
                else DrawBreach(boss, breach);
                break;
        }
    }

    private void DrawMania(ExtraSpells.ManiaState state)
    {
        var hub = new Vector2(Center, (float)ExtraSpells.ManiaState.HubY);
        float heat = (float)state.Heat;
        DrawCircle(hub, 65, new Color(.73f, .08f, .19f, .10f + .22f * heat), true, -1, true);
        if (state.Ichor is { } clot)
        {
            var p = new Vector2((float)clot.X, (float)clot.Y);
            var target = new Vector2((float)state.IchorTargetX, p.Y);
            var mark = Color.Color8(255, 204, 141);
            if (p.DistanceSquaredTo(target) > 4) DrawDashedLine(p, target, mark, 2, 6);
            DrawCircle(target, 16, mark, false, 2, true);
            float fraction = state.IchorRemaining / (float)ExtraSpells.ManiaState.IchorDuration;
            DrawArc(p, 28, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * fraction, 48, mark, 3, true);
        }
        if (state.WarningLeft == 0) return;
        float rise = 1f - state.WarningLeft / (float)ExtraSpells.ManiaState.WarningFrames;
        for (int side = -1; side <= 1; side += 2)
        {
            var dir = Vector2.Down.Rotated(-side * (float)state.ClawTilt);
            var start = hub + dir * 24 + new Vector2(dir.Y, -dir.X) * (12 * side);
            var end = start + dir * Height;
            DrawLine(start, end, new Color(.68f, .05f, .20f, .09f + .08f * rise), 44);
            DrawDashedLine(start, end, new Color(1, .51f, .58f, .36f + .40f * rise), 2, 10);
        }
    }

    private void DrawManiaStatus(ExtraSpells.ManiaState state)
    {
        string title = state.Phase switch
        {
            ExtraSpells.ManiaPhase.Mania => "1/3   Mania",
            ExtraSpells.ManiaPhase.Impel => "2/3   Impel",
            _ => "3/3   Crimson Mania",
        };
        DrawCallout(title, 62, Color.Color8(255, 194, 202), 16, FontService.Ui);
        string action;
        if (state.ImpelDirection != 0)
        {
            string move = state.ImpelDirection < 0 ? "向上移动" : "向下移动";
            action = $"血令 · {move}   {state.ImpelRemaining / 60.0:0.0}s";
            float length = 112;
            var bar = new Rect2(Center - length / 2, 97, length, 3);
            DrawRect(bar, new Color(.16f, .08f, .12f));
            DrawRect(new Rect2(bar.Position, new Vector2(length * (float)state.ImpelProgress, 3)), Colors.White);
        }
        else if (state.Ichor != null)
        {
            string prompt = state.IchorPushed ? "凝块已推动 · 避开爪道" : "血凝物 · 射击推入爪道";
            action = $"{prompt}   {state.IchorRemaining / 60.0:0.0}s";
        }
        else action = state.Result switch
        {
            ExtraSpells.ManiaResult.Obeyed => "血令已解",
            ExtraSpells.ManiaResult.Disobeyed => "血令逾时 · 血弹展开",
            ExtraSpells.ManiaResult.Shattered => "血爪击碎凝块 · 附近消弹",
            ExtraSpells.ManiaResult.Ruptured => "凝块破裂 · 血弹展开",
            _ => "",
        };
        if (action.Length > 0) DrawCallout(action, 84, Colors.White, 16, FontService.Ui);
    }

    private void DrawTemporal(ExtraSpells.TemporalState state)
    {
        if (state.Rewind > 0)
            DrawCallout("REWIND", 76, new Color(Color.Color8(145, 235, 255), .82f + .18f * Mathf.Sin(state.Rewind * .22f)), 25);
        else if (state.Flash > 0)
            DrawCallout("RELEASE", 76, new Color(Color.Color8(255, 205, 145), .82f + .18f * Mathf.Sin(state.Flash * .30f)), 25);
    }

    private void DrawBoard(ExtraSpells.QuadState state)
    {
        const float cell = ExtraSpells.QuadCell;
        var origin = new Vector2((float)ExtraSpells.QuadLeft, ExtraSpells.QuadTop);
        var size = new Vector2(ExtraSpells.QuadColumns * cell, ExtraSpells.QuadRows * cell);
        float alpha = (float)state.Opacity;
        var board = new Rect2(origin, size);
        float link = state.Phase == ExtraSpells.QuadPhase.Finale
            ? Mathf.Clamp(state.Frame / 70f, 0, 1) : Mathf.Clamp(state.Frame / 16f, 0, 1);
        Rect2 outer = board.Grow(9);
        DrawRect(outer, new Color(Color.Color8(26, 26, 38), alpha));
        DrawRect(board, new Color(Color.Color8(14, 15, 24), alpha));
        // MC 容器风格斜边高光与暗边
        DrawLine(outer.Position, new Vector2(outer.End.X, outer.Position.Y), new Color(Color.Color8(168, 176, 210), alpha), 2);
        DrawLine(outer.Position, new Vector2(outer.Position.X, outer.End.Y), new Color(Color.Color8(168, 176, 210), alpha), 2);
        DrawLine(new Vector2(outer.Position.X, outer.End.Y), outer.End, new Color(Color.Color8(12, 12, 18), alpha), 2);
        DrawLine(new Vector2(outer.End.X, outer.Position.Y), outer.End, new Color(Color.Color8(12, 12, 18), alpha), 2);
        bool lighting = state.Phase is ExtraSpells.QuadPhase.Link or ExtraSpells.QuadPhase.Finale;
        Color border = lighting ? Color.Color8(196, 226, 255) : Color.Color8(86, 104, 168);
        DrawRect(outer.Grow(1), new Color(border, alpha * (lighting ? .35f + .65f * link : .8f)), false, 1.5f);
        for (int row = 0; row < ExtraSpells.QuadRows; row++)
            for (int col = 0; col < ExtraSpells.QuadColumns; col++)
            {
                var (x, y) = ExtraSpells.QuadPosition(row, col);
                var point = new Vector2((float)x, (float)y);
                DrawCircle(point, cell * .43f, new Color(Color.Color8(4, 5, 13), alpha), true, -1, true);
                DrawCircle(point, cell * .43f, new Color(Color.Color8(34, 40, 70), alpha), false, 1, true);
            }
        Color grid = new(Color.Color8(26, 30, 54), alpha);
        for (int col = 1; col < ExtraSpells.QuadColumns; col++)
        {
            float x = origin.X + col * cell;
            DrawLine(new(x, origin.Y + 3), new(x, board.End.Y - 3), grid, 1);
        }
        for (int row = 1; row < ExtraSpells.QuadRows; row++)
        {
            float y = origin.Y + row * cell;
            DrawLine(new(origin.X + 3, y), new(board.End.X - 3, y), grid, 1);
        }
        if (state.Phase == ExtraSpells.QuadPhase.Finale && state.Frame >= 70)
        {
            (int Col, int Row)[] crack = [(3, 2), (1, 4), (2, 0), (4, 3), (0, 5), (5, 1)];
            for (int i = 0; i < crack.Length; i++)
                for (int step = 1; step <= 4; step++)
                {
                    var start = crack[(i + step - 1) % crack.Length];
                    var end = crack[(i + step) % crack.Length];
                    var (x0, y0) = ExtraSpells.QuadPosition(start.Row, start.Col);
                    var (x1, y1) = ExtraSpells.QuadPosition(end.Row, end.Col);
                    DrawLine(new((float)x0, (float)y0), new((float)x1, (float)y1),
                        new Color(.78f, .86f, .96f, alpha * .57f), 1, true);
                }
        }
        foreach (var line in state.Lines)
        {
            var start = line.Cells[0];
            var end = line.Cells[^1];
            var (x0, y0) = ExtraSpells.QuadPosition(start.Row, start.Col);
            var (x1, y1) = ExtraSpells.QuadPosition(end.Row, end.Col);
            Color color = Paint(ExtraSpells.QuadColors[line.Color], alpha * link);
            DrawLine(new((float)x0, (float)y0), new((float)x1, (float)y1), new Color(color, color.A * .4f), 17, true);
            DrawLine(new((float)x0, (float)y0), new((float)x1, (float)y1), color, 4, true);
        }
        for (int row = 0; row < ExtraSpells.QuadRows; row++)
            for (int col = 0; col < ExtraSpells.QuadColumns; col++)
            {
                if (state.Grid[row, col] is not { } piece)
                    continue;
                var (x, y) = ExtraSpells.QuadPosition(row, col);
                Vector2 p = new((float)x, (float)(y + piece.Offset));
                BulletColor team = ExtraSpells.QuadColors[piece.Color];
                Color color = Paint(team, alpha);
                DrawCircle(p, cell * .45f, new Color(color.Darkened(.28f), alpha), true, -1, true);
                bool lit = state.Phase == ExtraSpells.QuadPhase.Finale ||
                    state.Lines.Exists(line => line.Cells.Contains((row, col)));
                if (lit)
                {
                    Color glow = color.Lightened(.46f);
                    DrawCircle(p, 25, new Color(glow, alpha * link * .30f), false, 2, true);
                    DrawCircle(p, 22, new Color(glow, alpha * link * .60f), false, 2, true);
                }
                Texture2D? orb = Atlas?.Get(Atlas.PickColorSlot("big0", team));
                if (orb == null)
                    DrawCircle(p, 17, color, true, -1, true);
                else
                    DrawTextureRect(orb, new Rect2(p - new Vector2(17, 17), new Vector2(34, 34)), false,
                        new Color(1, 1, 1, alpha));
                DrawCircle(p, cell * .40f, color, false, 2, true);
            }
        if (state.Target >= 0 && (state.Phase == ExtraSpells.QuadPhase.Drop ||
            (state.Phase == ExtraSpells.QuadPhase.Think && state.Frame >= 4)))
        {
            float x = (float)ExtraSpells.QuadPosition(0, state.Target).X;
            float pulse = .72f + .28f * Mathf.Sin(state.Frame * .22f);
            Color marker = new(1, .84f, .47f, alpha * pulse);
            if (!_boardArrowLoaded)
            {
                _boardArrowLoaded = true;
                _boardArrowTex = AssetLibrary.Exists("gui/mc_icons/arrow_right.png")
                    ? AssetLibrary.LoadTexture("gui/mc_icons/arrow_right.png") : null;
            }
            if (_boardArrowTex != null)
            {
                DrawSetTransform(new Vector2(x, origin.Y - 12), Mathf.Pi * 0.5f);
                DrawTextureRect(_boardArrowTex, new Rect2(-10, -10, 20, 20), false, marker);
                DrawSetTransform(Vector2.Zero);
            }
            else
            {
                DrawColoredPolygon([new(x - 9, origin.Y - 13), new(x + 9, origin.Y - 13), new(x, origin.Y - 3)], marker);
            }
            foreach (float edge in new[] { x - cell / 2 + 3, x + cell / 2 - 3 })
                DrawLine(new(edge, origin.Y - 8), new(edge, board.End.Y + 4), marker, 2, true);
            int landing = state.LastRow;
            if (state.Phase == ExtraSpells.QuadPhase.Think)
            {
                landing = ExtraSpells.QuadRows - 1;
                while (landing > 0 && state.Grid[landing, state.Target] != null)
                    landing--;
            }
            DrawRect(new Rect2(x - cell / 2 + 4, origin.Y + landing * cell + 4, cell - 8, cell - 8),
                new Color(marker, marker.A * .74f), false, 2);
        }
    }

    private void DrawRiftPlatforms(ExtraSpells.RiftState state)
    {
        GifClip? firework = AssetLibrary.LoadGif("sprites/bullets/firework");
        foreach (var platform in state.Platforms)
        {
            var p = new Vector2((float)platform.X, (float)platform.Y);
            var gold = Color.Color8(255, 204, 62, platform.Collected ? (byte)150 : (byte)255);
            Texture2D? frame = firework?.FrameAt(platform.Age * (1000.0 / 60));
            if (frame != null)
                DrawTextureRect(frame, new Rect2(p - new Vector2(10, 10), new Vector2(20, 20)), false, gold);
            else
                DrawCircle(p, 5, gold, true, -1, true);
        }
    }

    private void DrawRiftFlash(ExtraSpells.RiftState state)
    {
        float seconds = state.JumpClock / 60f;
        DrawCallout($"TIME SKIP IN {seconds:0.0}s", 49,
            seconds <= 1.5f ? Color.Color8(255, 221, 145) : Color.Color8(190, 222, 255));

        if (state.Flash > 0)
        {
            float flash = FlashEnvelope(1 - state.Flash / 72f, .28f, .50f);
            DrawRect(new Rect2(0, 0, Width, Height), new Color(Color.Color8(64, 126, 255), flash * 96 / 255));
            DrawCallout("REWIND", 76, new Color(Color.Color8(145, 235, 255), .82f + .18f * Mathf.Sin(state.Flash * .22f)), 25);
        }
    }

    private void DrawMirrorHall(ExtraSpells.MirrorState state)
    {
        var cyan = Paint(ExtraSpells.MirrorCyan, 1);
        var rose = Paint(ExtraSpells.MirrorRose, 1);
        float inset = (float)ExtraSpells.MirrorInset;
        DrawMirrorPane(inset, 1, false, new Color(cyan, .55f));
        DrawMirrorPane(Width - inset, -1, false, new Color(rose, .55f));
        if (state.CrossCycle > 0 || state.NextCross is { } approaching && approaching.Launch - state.Frame <= approaching.WarningFrames)
        {
            DrawMirrorPane(inset, 1, true, Paint(ExtraSpells.MirrorGold, .42f));
            DrawMirrorPane(Height - inset, -1, true, Paint(ExtraSpells.MirrorBlue, .42f));
        }
        foreach (var sweep in state.Sweeps)
        {
            double origin = sweep.Origin(state.Frame);
            double fold = sweep.Fold(origin);
            double gap = sweep.Gap(origin);
            if (fold > 0 && fold < sweep.Breadth && Math.Abs(fold - gap) > sweep.HalfGap)
            {
                Vector2 point = MirrorVector(sweep.Point(sweep.FarEdge, fold));
                DrawCircle(point, 19, Paint(sweep.Reflected, .19f), true, -1, true);
                DrawCircle(point, 9, new Color(Colors.White, .72f), false, 1.8f, true);
            }
            for (int edge = -1; edge <= 1; edge += 2)
            {
                double y = gap + edge * sweep.HalfGap;
                Vector2 tip = MirrorVector(sweep.Point(sweep.ReflectedDistance(origin, y), y));
                Color light = Paint(sweep.IsReflected(origin, y) ? sweep.Reflected : sweep.Incoming, 1);
                DrawMirrorSlitTip(tip, sweep.Cross, edge, light);
            }
        }

        foreach (var impact in state.Impacts)
        {
            float age = (state.Frame - impact.Frame) / (float)ExtraSpells.MirrorImpactFrames;
            Vector2 at = new((float)impact.X, (float)impact.Y);
            Vector2 ray = Vector2.FromAngle((float)impact.Angle);
            DrawCircle(at, 4 + 11 * age, new Color(rose, .58f * (1 - age)), false, 1.5f, true);
            DrawLine(at + ray * (4 + 16 * age), at + ray * (22 + 16 * age),
                new Color(Colors.White, .78f * (1 - age)), 1.5f, true);
        }

        DrawMirrorWarning(state.Next, state.Frame);
        if (state.NextCross is { } cross)
            DrawMirrorWarning(cross, state.Frame);
    }

    private void DrawMirrorWarning(ExtraSpells.MirrorSweep sweep, int frame)
    {
        int until = sweep.Launch - frame;
        if (sweep.Launch >= ExtraSpells.MirrorDuration || until > sweep.WarningFrames)
            return;
        float charge = 1 - until / (float)sweep.WarningFrames;
        DrawMirrorPreview(sweep.Cross, (float)sweep.ToArena(0), sweep.Side,
            (float)sweep.Slits.Entry, (float)sweep.HalfGap, Paint(sweep.Incoming, .58f + .36f * charge));
        DrawMirrorPreview(sweep.Cross, (float)sweep.FarEdge, -sweep.Side,
            (float)sweep.Slits.Return, (float)sweep.HalfGap, Paint(sweep.Reflected, .45f + .31f * charge));
    }

    private void DrawMirrorPane(float x, int inward, bool cross, Color color)
    {
        float span = cross ? Width : Height;
        Vector2 top = MirrorAxis(cross, x, 0), bottom = MirrorAxis(cross, x, span);
        DrawLine(top, bottom, new Color(color, .12f), 11, true);
        DrawLine(top, bottom, color, 1.8f, true);
        for (int y = 24; y < span; y += 65)
            DrawPolyline([MirrorAxis(cross, x, y - 11), MirrorAxis(cross, x + inward * 8, y),
                MirrorAxis(cross, x, y + 11)], new Color(color, .30f), 1, true);
    }

    private void DrawMirrorPreview(bool cross, float x, int inward, float y, float gap, Color color)
    {
        float tip = x + inward * 28;
        DrawDashedLine(MirrorAxis(cross, x, y - gap), MirrorAxis(cross, tip, y - gap), color, 2, 5);
        DrawDashedLine(MirrorAxis(cross, x, y + gap), MirrorAxis(cross, tip, y + gap), color, 2, 5);
        DrawPolyline([MirrorAxis(cross, tip - inward * 7, y - 6), MirrorAxis(cross, tip, y),
            MirrorAxis(cross, tip - inward * 7, y + 6)], color, 2, true);
    }

    private void DrawMirrorSlitTip(Vector2 at, bool cross, int edge, Color color)
    {
        DrawPolyline([at + MirrorAxis(cross, -8, -edge * 4), at + MirrorAxis(cross, 0, -edge * 12),
            at + MirrorAxis(cross, 8, -edge * 4)], new Color(color, .75f), 1.7f, true);
    }

    private static Vector2 MirrorVector((double X, double Y) p) => new((float)p.X, (float)p.Y);

    private static Vector2 MirrorAxis(bool cross, float along, float across) =>
        cross ? new Vector2(across, along) : new Vector2(along, across);


    private void DrawVolt(BossEntity boss, ExtraSpells.VoltState state)
    {
        foreach (ExtraSpells.VoltWave wave in state.Waves)
        {
            Color polarity = Paint(ExtraSpells.VoltPolarity(wave.Side), 1);
            foreach (var track in wave.Tracks)
            {
                if (ExtraSpells.VoltConducts(track[0]))
                {
                    var terminal = new Vector2((float)track[0].X, (float)track[0].Y);
                    DrawCircle(terminal, 12, new Color(polarity, .19f), true, -1, true);
                    DrawCircle(terminal, 11, new Color(polarity, .78f), false, 1.5f, true);
                }

                for (int i = 1; i < track.Count; i++)
                {
                    BulletEntity from = track[i - 1], to = track[i];
                    if (!ExtraSpells.VoltConducts(from) || !ExtraSpells.VoltConducts(to))
                        continue;
                    var a = new Vector2((float)from.X, (float)from.Y);
                    var b = new Vector2((float)to.X, (float)to.Y);
                    DrawLine(a, b, new Color(polarity, .14f), 9, true);
                    DrawLine(a, b, new Color(polarity, .55f), 1.5f, true);
                }
            }

            int untilSpark = wave.LaunchFrame + ExtraSpells.VoltSparkAge - state.Frame;
            if (untilSpark is >= -8 and <= ExtraSpells.VoltSparkWarning)
                DrawVoltDischarge(wave, untilSpark);
        }

        int chargeAge = state.Frame - ExtraSpells.VoltSpiralStart;
        if (chargeAge is >= 0 and < ExtraSpells.VoltSpiralCharge)
        {
            float progress = chargeAge / (float)ExtraSpells.VoltSpiralCharge;
            Vector2 center = new((float)boss.X, (float)boss.Y);
            var colors = ExtraSpells.VoltSpiralColors;
            for (int arm = 0; arm < colors.Length; arm++)
            {
                float angle = (float)state.SpiralAngle + arm * Mathf.Tau / colors.Length;
                Color arc = Paint(colors[arm], .22f + .63f * progress);
                DrawArc(center, 29 + 20 * (1 - progress), angle - .45f, angle, 10, arc, 2, true);
            }
        }

        int untilLaunch = state.LaunchAt - state.Frame;
        if (untilLaunch > ExtraSpells.VoltWaveWarning)
            return;

        float charge = 1 - untilLaunch / (float)ExtraSpells.VoltWaveWarning;
        float gate = (float)state.NextGate, halfGap = (float)state.NextHalfGap;
        Color ink = Paint(ExtraSpells.VoltPolarity(state.NextSide), .32f + .62f * charge);
        for (int wing = -1; wing <= 1; wing += 2)
        {
            float x = gate + wing * halfGap;
            var contact = new Vector2(x, 26);
            Vector2 edge = new(wing < 0 ? 0 : Width, 12);
            DrawPolyline([edge, new Vector2(x + wing * 18, edge.Y), contact], ink, 2, true);
            DrawCircle(contact, 5 + charge * 4, ink, false, 1.5f, true);
        }
        Vector2 down = new(gate, 31 + charge * 8);
        DrawPolyline([down + new Vector2(-8, -6), down, down + new Vector2(8, -6)], ink, 2, true);
    }

    private void DrawVoltDischarge(ExtraSpells.VoltWave wave, int untilSpark)
    {
        for (int wing = -1; wing <= 1; wing += 2)
        {
            BulletEntity terminal = wave.Terminal(wing);
            if (!ExtraSpells.VoltConducts(terminal))
                continue;

            var origin = new Vector2((float)terminal.X, (float)terminal.Y);
            Color gold = Paint(ExtraSpells.VoltGold, 1);
            if (untilSpark <= 0)
            {
                float flash = -untilSpark / 8f;
                DrawCircle(origin, 16 + 13 * flash, new Color(gold, .65f * (1 - flash)), false, 2.5f, true);
                continue;
            }

            float charge = 1 - untilSpark / (float)ExtraSpells.VoltSparkWarning;
            Color ink = new(gold, .40f + .52f * charge);
            float heading = (float)ExtraSpells.VoltSparkHeading(wave, terminal, wing);
            Vector2 direction = Vector2.FromAngle(heading);
            DrawArc(origin, 16, heading, heading + Mathf.Tau * charge, 24, ink, 2, true);
            Vector2 tip = origin + direction * (25 + 12 * charge);
            Vector2 back = -direction * 7;
            DrawPolyline([tip + back.Rotated(.55f), tip, tip + back.Rotated(-.55f)], ink, 1.5f, true);
        }
    }

    private void DrawCampaign(ExtraSpells.CampaignState state)
    {
        for (int i = 0; i < ExtraSpells.CampaignEmitters.Length; i++)
        {
            var (x, y, tint) = ExtraSpells.CampaignEmitters[i];
            Vector2 center = new((float)x, (float)y);
            float level = (float)(i < 4 ? 1 - state.Balance : state.Balance);
            float radius = 5 + 1.5f * Mathf.Sin(state.Frame * .09f + i * .72f);
            DrawCircle(center, radius + 7, Paint(tint, .15f + level * .15f), true, -1, true);
            DrawCircle(center, radius + 3, Paint(tint, .32f + level * .34f), false, 1, true);
            DrawCircle(center, radius - 2, Paint(tint, .52f + level * .42f), true, -1, true);
        }
    }

    private void DrawLeechRipple(ExtraSpells.Ripple ripple)
    {
        var p = new Vector2((float)ripple.X, (float)ripple.Y);
        foreach (var (delay, growth, width) in new (int, float, float)[] { (0, 5.2f, 3), (9, 3.4f, 2), (19, 2.2f, 1) })
        {
            int age = ripple.Age - delay;
            if (age < 0 || age >= 46)
                continue;
            float radius = (float)(ripple.Size * (7 + age * growth));
            float alpha = (1 - age / 46f) * ripple.Alpha / 255;
            DrawCircle(p, radius, new Color(Color.Color8(214, 255, 238), alpha), false, width, true);
            DrawCircle(p, radius + 3, new Color(Color.Color8(128, 235, 196), alpha / 2), false, 1, true);
        }
    }

    private static float FlashEnvelope(float progress, float rise, float fall)
    {
        float k = progress < rise ? progress / rise : Math.Clamp((1 - progress) / (1 - fall), 0, 1);
        return k * k * (3 - 2 * k);
    }

    private void DrawCallout(string text, float y, Color color, int size = 18, Font? font = null)
    {
        font ??= ThemeDB.FallbackFont;
        float x = Center - font.GetStringSize(text, fontSize: size).X / 2;
        float baseline = y + (font.GetAscent(size) - font.GetDescent(size)) / 2;
        DrawStringOutline(font, new Vector2(x, baseline), text, fontSize: size, size: 4, modulate: new Color(.03f, .06f, .10f, color.A * .84f));
        DrawString(font, new Vector2(x, baseline), text, fontSize: size, modulate: color);
    }

    private static Color Paint(BulletColor color, float alpha) => new(color.R / 255f, color.G / 255f, color.B / 255f, alpha);
}
