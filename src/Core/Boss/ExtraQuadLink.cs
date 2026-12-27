using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

internal static partial class ExtraSpells
{
    internal const int QuadRows = 6, QuadColumns = 7, QuadCell = 46, QuadTop = 32;
    internal const double QuadLeft = (Width - QuadColumns * QuadCell) / 2;
    private const double QuadMiddleY = QuadTop + QuadRows * QuadCell / 2;
    internal static readonly BulletColor[] QuadColors = [new(240, 74, 78), new(92, 158, 255)];
    private static readonly BulletColor[] QuadGlow = [new(255, 176, 150), new(176, 220, 255)];
    private static readonly BulletColor QuadPale = new(238, 244, 255);
    private static readonly (int Row, int Col)[] QuadDirections = [(0, 1), (1, 0), (1, 1), (1, -1)];
    private static readonly int[] QuadMoves =
    [
        3, 2, 4, 1, 5, 2, 6, 3, 5, 4, 3, 1, 1, 2, 4, 2, 6, 2, 2, 2,
        4, 3, 3, 3, 2, 1, 1, 3, 0, 3, 2, 5, 3, 4, 6, 4, 3, 3, 3, 4,
        6, 4, 6, 4, 3, 4, 4, 1, 0, 1, 0, 2, 5, 2, 0, 2, 4, 5, 4, 5,
        5, 0, 1, 1, 2, 0, 3, 0, 6, 6, 4, 5, 2, 6, 4, 4, 4, 4, 1, 3,
    ];

    internal enum QuadPhase { Think, Drop, Settle, Link, Collapse, Finale }
    internal sealed class QuadPiece(int color, double offset)
    {
        public readonly int Color = color;
        public double Offset = offset, Speed;
    }

    internal sealed record QuadLine(int Color, double Angle, List<(int Row, int Col)> Cells);

    internal sealed class QuadState
    {
        public readonly QuadPiece?[,] Grid = new QuadPiece?[QuadRows, QuadColumns];
        public List<QuadLine> Lines = new();
        public QuadPhase Phase;
        public int Frame, Drops, Color, Links;
        public int Target = -1, LastRow;
        public bool Finished;
        public double Opacity = 0;

        public void GoTo(QuadPhase phase)
        {
            Phase = phase;
            Frame = 0;
        }
    }

    internal static (double X, double Y) QuadPosition(int row, int col) =>
        (QuadLeft + (col + .5) * QuadCell, QuadTop + (row + .5) * QuadCell);

    internal static void QuadLink(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        if (boss.ExtraPattern is not QuadState state)
            boss.ExtraPattern = state = new QuadState();
        foreach (BulletEntity bullet in manager.EnemyBullets)
            if (bullet.Alive && bullet.CancelTimer == 0 && bullet.Age > 500 && bullet.Accel <= 0)
                bullet.Accel = .06;
        QuadPhase phase = state.Phase;
        int t = state.Frame;
        if (phase != QuadPhase.Finale)
            state.Opacity = Math.Min(1, timer / 10.0);

        switch (phase)
        {
            case QuadPhase.Think when t == 0:
                state.Target = QuadColumn(state);
                if (state.Target < 0)
                    state.GoTo(QuadPhase.Finale);
                break;
            case QuadPhase.Think when t >= 14:
                int row = LandingRow(state, state.Target);
                state.Grid[row, state.Target] = new QuadPiece(state.Color, 6 - QuadPosition(row, state.Target).Y);
                state.LastRow = row;
                state.Drops++;
                state.GoTo(QuadPhase.Drop);
                break;
            case QuadPhase.Drop:
                if (QuadAdvancePieces(state))
                {
                    QuadDropVolley(manager, state);
                    state.GoTo(QuadPhase.Settle);
                }
                break;
            case QuadPhase.Collapse:
                if (QuadAdvancePieces(state))
                    state.GoTo(QuadPhase.Settle);
                break;
            case QuadPhase.Settle when t >= 1:
                state.Lines = QuadFindLines(state);
                int legal = 0;
                for (int col = 0; col < QuadColumns; col++)
                    if (LandingRow(state, col) >= 0)
                        legal++;
                if (legal == 0 || state.Drops >= 84 ||
                    (state.Lines.Count > 0 && (legal <= 1 || state.Links >= 18 ||
                    (state.Drops >= 74 && state.Lines.Count >= 2))))
                {
                    state.GoTo(QuadPhase.Finale);
                }
                else if (state.Lines.Count > 0)
                {
                    state.GoTo(QuadPhase.Link);
                    boss.CueGesture(.68, special: true);
                }
                else
                {
                    state.Color ^= 1;
                    state.Target = -1;
                    state.GoTo(QuadPhase.Think);
                }
                break;
            case QuadPhase.Link when t == 16:
                QuadLinkVolley(manager, state);
                state.Links += state.Lines.Count;
                break;
            case QuadPhase.Link when t >= 36:
                QuadCollapse(manager, state);
                state.GoTo(QuadPhase.Collapse);
                break;
            case QuadPhase.Finale:
                if (t == 0)
                    boss.CueGesture(1.4, special: true);
                if (t == 70)
                {
                    QuadFinale(manager, state);
                    Array.Clear(state.Grid);
                    state.Lines.Clear();
                }
                else if (t == 110 || t == 150)
                {
                    double spin = t * .03;
                    if (t == 110)
                    {
                        for (int i = 0; i < 20; i++)
                            Shot(manager, Center, QuadMiddleY, spin + i * Tau / 20, 1.6,
                                BulletKind.Big, 4.4, QuadColors[i % 2]);
                        Ring(manager, Center, QuadMiddleY, -spin + Tau / 28, 14, 2.3, BulletKind.Circle, 3, QuadPale);
                    }
                    else
                    {
                        for (int i = 0; i < 18; i++)
                            Shot(manager, Center, QuadMiddleY, -spin * 1.4 + i * Tau / 18, 2.7,
                                BulletKind.Rice, 2.6, QuadColors[(i + 1) % 2]);
                        Ring(manager, Center, QuadMiddleY, spin * 1.1 + Tau / 24, 12, 1.35, BulletKind.Knife, 2.7, QuadPale);
                    }
                }
                state.Opacity = Math.Clamp(1 - (t - 70) / 130.0, 0, 1);
                if (t >= 200)
                {
                    state.Finished = true;
                    boss.MoveTo(Center, 120);
                    boss.AutoBreakSpell();
                    MoveQuadBoss(boss, state, frame: 0, returning: false);
                    return;
                }
                break;
        }

        bool returning = state.Phase == QuadPhase.Finale && state.Frame > 70;
        MoveQuadBoss(boss, state, state.Frame, returning);
        if (phase == state.Phase)
            state.Frame++;
    }

    private static void MoveQuadBoss(BossEntity boss, QuadState state, int frame, bool returning)
    {
        double targetX = returning || state.Target < 0 ? Center : QuadPosition(0, state.Target).X;
        double targetY = returning ? 120 : 352 + Math.Sin(state.Drops * 1.3 + frame * .05) * 3;
        boss.MoveTo(targetX, targetY);
        boss.X = Mix(boss.X, targetX, returning ? .07 : .10);
        boss.Y = Mix(boss.Y, targetY, returning ? .07 : .10);
    }

    private static int LandingRow(QuadState state, int col)
    {
        for (int row = QuadRows - 1; row >= 0; row--)
            if (state.Grid[row, col] == null)
                return row;
        return -1;
    }

    private static int QuadColumn(QuadState state)
    {
        if (state.Drops < QuadMoves.Length && LandingRow(state, QuadMoves[state.Drops]) >= 0)
            return QuadMoves[state.Drops];

        int chosen = -1;
        double best = double.NegativeInfinity;
        for (int col = 0; col < QuadColumns; col++)
        {
            int row = LandingRow(state, col);
            if (row < 0)
                continue;
            state.Grid[row, col] = new QuadPiece(state.Color, 0);
            int connections = QuadFindLines(state).Count;
            state.Grid[row, col] = null;
            double score = connections * 100 - Math.Abs(col - 3) * 4 + Math.Sin(state.Drops * .42 + col * 1.4);
            if (score > best)
                (best, chosen) = (score, col);
        }
        return chosen;
    }

    private static bool QuadAdvancePieces(QuadState state)
    {
        bool done = true;
        foreach (QuadPiece? piece in state.Grid)
        {
            if (piece == null || piece.Offset >= 0)
                continue;
            piece.Speed = Math.Min(80, piece.Speed + 20);
            piece.Offset = Math.Min(0, piece.Offset + piece.Speed);
            done &= piece.Offset == 0;
        }
        return done;
    }

    private static int QuadColorAt(QuadState state, int row, int col) =>
        row >= 0 && row < QuadRows && col >= 0 && col < QuadColumns
            ? state.Grid[row, col]?.Color ?? -1 : -1;

    private static List<QuadLine> QuadFindLines(QuadState state)
    {
        var lines = new List<QuadLine>();
        for (int row = 0; row < QuadRows; row++)
            for (int col = 0; col < QuadColumns; col++)
            {
                int color = QuadColorAt(state, row, col);
                if (color < 0)
                    continue;
                foreach (var (dr, dc) in QuadDirections)
                {
                    if (QuadColorAt(state, row - dr, col - dc) == color)
                        continue;
                    int length = 1;
                    while (QuadColorAt(state, row + dr * length, col + dc * length) == color)
                        length++;
                    if (length < 4)
                        continue;
                    var cells = new List<(int, int)>(length);
                    for (int i = 0; i < length; i++)
                        cells.Add((row + dr * i, col + dc * i));
                    lines.Add(new QuadLine(color, Math.Atan2(dr, dc), cells));
                }
            }
        return lines;
    }

    private static void QuadCollapse(BulletManager manager, QuadState state)
    {
        foreach (var line in state.Lines)
            foreach (var (row, col) in line.Cells)
            {
                if (state.Grid[row, col] == null)
                    continue;
                state.Grid[row, col] = null;
                var (x, y) = QuadPosition(row, col);
                QuadShards(manager, x, y, line.Angle, QuadGlow[line.Color], 4, 1.9);
                QuadShards(manager, x, y, line.Angle + Math.PI, QuadGlow[line.Color], 4, 1.9);
            }
        state.Lines.Clear();
        for (int col = 0; col < QuadColumns; col++)
        {
            int target = QuadRows - 1;
            for (int row = target; row >= 0; row--)
            {
                QuadPiece? piece = state.Grid[row, col];
                if (piece == null)
                    continue;
                if (target != row)
                {
                    state.Grid[row, col] = null;
                    state.Grid[target, col] = piece;
                    piece.Offset -= (target - row) * QuadCell;
                    piece.Speed = 0;
                }
                target--;
            }
        }
    }

    private static void QuadDropVolley(BulletManager manager, QuadState state)
    {
        var (x, y) = QuadPosition(state.LastRow, state.Target);
        BulletColor color = QuadColors[state.Color];
        double gap = state.Drops * .85;
        for (int i = 0; i < 7; i++)
        {
            double angle = i * Tau / 7;
            if (Math.Abs(Math.IEEERemainder(angle - gap, Tau)) >= .34)
                Shot(manager, x, y, angle, 1.35, BulletKind.Rice, 2.6, color);
        }
        for (int i = 0; i < 4; i++)
        {
            double angle = (i + .5) * Tau / 4;
            if (Math.Abs(Math.IEEERemainder(angle - gap, Tau)) >= .272)
                Shot(manager, x, y, angle, 1.95, BulletKind.Circle, 2.9, QuadPale);
        }
        for (int i = 0; i < 3; i++)
            Shot(manager, x, y, Down + (i - 1) * .22, 2.35 + .12 * i, BulletKind.Rice, 2.5, color);
        Shot(manager, x, y, Down, 1.15, BulletKind.Big, 4.6, color);
    }

    private static void QuadLinkVolley(BulletManager manager, QuadState state)
    {
        foreach (QuadLine line in state.Lines)
        {
            if (line.Angle == 0)
                QuadHorizontal(manager, line);
            else if (line.Angle == Down)
                QuadVertical(manager, line);
            else
                QuadDiagonal(manager, line);
        }

        int extra = state.Lines.Count - 1;
        double angle = state.Links * .37 + state.Drops * .11;
        int circles = 10 + extra * 2, arrows = 6 + extra;
        StormRing(16 + extra * 3, 1.15, BulletKind.Rice, 2.7, 0);
        StormRing(circles, 1.70, BulletKind.Circle, 3, Tau / (2 * circles));
        StormRing(arrows, 2.35, BulletKind.Arrow, 2.5, Tau / (4 * arrows));
        for (int i = 0; i < 4; i++)
            Shot(manager, Center, QuadMiddleY, angle + i * Tau / 4, 2.2,
                BulletKind.Rice, 2.7, QuadColors[i % 2]).TurnRate = i % 2 == 0 ? .0025 : -.0025;

        void StormRing(int count, double speed, BulletKind kind, double radius, double offset)
        {
            for (int i = 0; i < count; i++)
                Shot(manager, Center, QuadMiddleY, angle + offset + i * Tau / count, speed, kind, radius,
                    count % 2 == 0 ? QuadColors[i % 2] : QuadPale);
        }
    }

    private static void QuadHorizontal(BulletManager manager, QuadLine line)
    {
        BulletColor color = QuadColors[line.Color];
        foreach (var (row, col) in line.Cells)
        {
            var (x, y) = QuadPosition(row, col);
            foreach (var (angle, speed) in new (double, double)[]
            {
                (Math.PI - .42, 2.35), (.42, 2.35), (Math.PI - .75, 1.95), (.75, 1.95),
                (Down - .42, 2.05), (Down - .18, 2.45), (Down, 2.75), (Down + .18, 2.45), (Down + .42, 2.05),
            })
                Shot(manager, x, y, angle, speed, BulletKind.Rice, 2.6, color);
            QuadShards(manager, x, y, 0, QuadPale, 2, 1.9);
            QuadShards(manager, x, y, Math.PI, QuadPale, 2, 1.9);
        }
        var (mx, my) = QuadPosition(line.Cells[line.Cells.Count / 2]);
        Shot(manager, mx, my, -Down, 1.1, BulletKind.Circle, 3, color);
        foreach (double speed in new[] { 1.9, 2.6, 3.2 })
            Shot(manager, mx, my, Down, speed, BulletKind.Rice, 2.6, color);
        for (int i = 1; i <= 4; i++)
        {
            Shot(manager, mx, my, Math.PI - .30, 1.15 + i * .30, BulletKind.Circle, 3, color);
            Shot(manager, mx, my, .30, 1.15 + i * .30, BulletKind.Circle, 3, color);
        }
        foreach (double offset in new[] { -.62, -.20, .20, .62 })
        {
            Shot(manager, mx, my, Math.PI - offset, 2.05, BulletKind.Rice, 2.6, color);
            Shot(manager, mx, my, offset, 2.05, BulletKind.Rice, 2.6, color);
        }
        var (x0, y0) = QuadPosition(line.Cells[0]);
        var (x1, y1) = QuadPosition(line.Cells[^1]);
        foreach (double speed in new[] { 3.1, 3.6, 4.1 })
        {
            Shot(manager, x0, y0, Math.PI - .16, speed, BulletKind.Arrow, 2.4, color);
            Shot(manager, x1, y1, .16, speed, BulletKind.Arrow, 2.4, color);
        }
    }

    private static void QuadVertical(BulletManager manager, QuadLine line)
    {
        BulletColor color = QuadColors[line.Color];
        foreach (var (row, col) in line.Cells)
        {
            var (x, y) = QuadPosition(row, col);
            for (int i = -1; i <= 1; i++)
                Shot(manager, x, y, Down + i * .16, i == 0 ? 2.5 : 2, BulletKind.Rice, 2.7, color);
            Fan(manager, x, y, Down, 2, .84, 1.75, BulletKind.Circle, 2.8, color);
            QuadShards(manager, x, y, Down, QuadPale, 3, 1.8);
        }
        var (x0, y0) = QuadPosition(line.Cells[0]);
        var (x1, y1) = QuadPosition(line.Cells[^1]);
        Shot(manager, x0, y0, Down, 1.25, BulletKind.Big, 5, color);
        Shot(manager, x1, y1, Down, 3, BulletKind.Knife, 2.6, color);
        Shot(manager, x1, y1, Down, 3.6, BulletKind.Knife, 2.6, color);
        foreach (double offset in new[] { -.55, -.28, .28, .55 })
            Shot(manager, x0, y0, Down + offset, 1.5, BulletKind.Rice, 2.6, color);
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 3; i++)
                Shot(manager, x0 + side * (14 + i * 3), y0 - 6, Down, 2.3 + i * .4, BulletKind.Rice, 2.5, color);
        var (mx, my) = QuadPosition(line.Cells[line.Cells.Count / 2]);
        Ring(manager, mx, my, .26, 8, 1.45, BulletKind.Circle, 2.9, QuadPale);
    }

    private static void QuadDiagonal(BulletManager manager, QuadLine line)
    {
        BulletColor color = QuadColors[line.Color];
        double angle = line.Angle;
        foreach (var (row, col) in line.Cells)
        {
            var (x, y) = QuadPosition(row, col);
            for (int i = -1; i <= 1; i++)
            {
                double speed = i == 0 ? 2.45 : 2.1;
                Shot(manager, x, y, angle + i * .11, speed, BulletKind.Rice, 2.7, color);
                Shot(manager, x, y, angle + Math.PI + i * .11, speed * .95, BulletKind.Rice, 2.7, color);
            }
            Fan(manager, x, y, angle, 2, .68, 1.85, BulletKind.Circle, 2.8, color);
            Fan(manager, x, y, angle + Down, 2, .22, 1.7, BulletKind.Circle, 2.8, color);
            QuadShards(manager, x, y, angle, QuadPale, 2, 1.9);
            QuadShards(manager, x, y, angle + Math.PI, QuadPale, 2, 1.9);
        }
        var (x0, y0) = QuadPosition(line.Cells[0]);
        var (x1, y1) = QuadPosition(line.Cells[^1]);
        foreach (double speed in new[] { 3.0, 3.5, 4.0 })
            Shot(manager, x0, y0, angle + Math.PI, speed, BulletKind.Arrow, 2.4, color);
        foreach (double speed in new[] { 3.0, 3.5, 4.0 })
            Shot(manager, x1, y1, angle, speed, BulletKind.Arrow, 2.4, color);
        var (mx, my) = QuadPosition(line.Cells[line.Cells.Count / 2]);
        Ring(manager, mx, my, angle * .5, 8, 1.5, BulletKind.Circle, 2.9, QuadPale);
    }

    private static (double X, double Y) QuadPosition((int Row, int Col) cell) => QuadPosition(cell.Row, cell.Col);

    private static void QuadShards(BulletManager manager, double x, double y, double angle, BulletColor color,
        int count, double speed)
    {
        for (int i = 0; i < count; i++)
        {
            BulletEntity shard = BulletEntity.CreateAngle(x, y, angle + (i - (count - 1) * .5) * .22,
                speed + .22 * i, BulletKind.Rice, 2.4, color, 420);
            shard.Harmless = true;
            manager.AddEnemyBullet(shard);
        }
    }

    private static void QuadFinale(BulletManager manager, QuadState state)
    {
        for (int row = 0; row < QuadRows; row++)
            for (int col = 0; col < QuadColumns; col++)
            {
                if (state.Grid[row, col] is not { } piece)
                    continue;
                var (x, y) = QuadPosition(row, col);
                BulletColor color = QuadColors[piece.Color];
                bool linked = false;
                foreach (QuadLine line in state.Lines)
                {
                    if (!line.Cells.Contains((row, col)))
                        continue;
                    linked = true;
                    Shot(manager, x, y, line.Angle, 2.15, BulletKind.Rice, 2.7, color);
                    Shot(manager, x, y, line.Angle, 1.35, BulletKind.Circle, 3.4, color);
                    Shot(manager, x, y, line.Angle + Math.PI, 1.9, BulletKind.Rice, 2.7, color);
                }
                if (!linked)
                {
                    double angle = Aim(Center, QuadMiddleY, x, y);
                    Shot(manager, x, y, angle, 1.5, BulletKind.Rice, 2.6, color);
                    Shot(manager, x, y, angle, 2.2, BulletKind.Circle, 3, color);
                }
                for (int i = 0; i < 4; i++)
                    Shot(manager, x, y, i * Tau / 4 + (row + col) * .23 + piece.Color * .4, 1 + .22 * i,
                        BulletKind.Rice, 2.2, QuadPale);
            }
        for (int i = 0; i < 24; i++)
            Shot(manager, Center, QuadMiddleY, i * Tau / 24, 1.9, BulletKind.Big, 4.6, QuadColors[i % 2]);
        Ring(manager, Center, QuadMiddleY, Tau / 32, 16, 2.6, BulletKind.Arrow, 2.5, QuadPale);
    }
}
