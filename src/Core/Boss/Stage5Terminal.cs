using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

public static partial class Stage5Spells
{
    internal const double InnerLeft = 168, InnerTop = 172, InnerRight = 408, InnerBottom = 498;
    internal const double DoorTop = 300, DoorBottom = 396, BarrierY = 470;
    private const double Loop = 1652;
    internal static readonly int[] TerminalPositions = [70, 200, 330, 470, 620, 770, 870, 1000, 1320];
    internal enum PuzzleKind { Color, Order, Panes, Device }

    internal static PuzzleKind TerminalKind(int index) => index == 8 ? PuzzleKind.Device : (PuzzleKind)(index % 3);

    internal sealed class TerminalState
    {
        public readonly bool[] Solved = new bool[TerminalPositions.Length];
        public int SolvedCount;
        public int ActiveIndex;
        public TerminalPuzzle? Puzzle;
        public double BossDistance = Loop - 560;
        public double Warning;
        public int Cooldown, Caught, Pause, EnterTimer, SpawnClock;
        public bool CenterOpen, InCenter;
        public bool InputLocked => Puzzle != null || InCenter;
        public (double X, double Y)? Teleport = (104, 564);

        public void CancelPuzzle()
        {
            Puzzle = null;
            Cooldown = 45;
        }
    }

    internal static readonly BulletColor[] PuzzleColors =
    [
        new(226, 78, 82), new(235, 150, 70), new(238, 212, 86), new(96, 205, 110),
        new(86, 205, 215), new(88, 120, 232), new(178, 96, 224), new(232, 120, 190), new(226, 226, 226),
    ];
    private static readonly int[] DirectionX = [0, 1, 0, -1], DirectionY = [-1, 0, 1, 0];

    internal sealed class TerminalPuzzle
    {
        public readonly PuzzleKind Kind;
        public readonly int Columns, Rows;
        public readonly int[] Cells;
        public readonly bool[] Marked;
        public readonly int TargetColor;
        public int Cursor, Progress, ErrorCell = -1, ErrorTimer;
        public bool Complete;
        public int CellSize => Kind == PuzzleKind.Device ? 52 : 44;
        public int Spacing => CellSize + (Kind == PuzzleKind.Device ? 8 : 0);
        public int Width => (Columns - 1) * Spacing + CellSize + 24;
        public int Height => (Rows - 1) * Spacing + CellSize + 136;
        public int Left => (int)(Center - Width / 2.0);
        public int Top => (int)(H * .46 - Height / 2.0);

        public TerminalPuzzle(PuzzleKind kind, RandomSource rng)
        {
            Kind = kind;
            (Columns, Rows) = kind switch
            {
                PuzzleKind.Color => (5, 2),
                PuzzleKind.Order => (6, 1),
                PuzzleKind.Panes => (5, 3),
                _ => (5, 5),
            };
            Cells = new int[Columns * Rows];
            Marked = new bool[Cells.Length];
            switch (kind)
            {
                case PuzzleKind.Color:
                    TargetColor = (int)rng.Uniform(0, PuzzleColors.Length);
                    int matches = (int)rng.Uniform(3, 6);
                    Array.Fill(Cells, TargetColor, 0, matches);
                    for (int i = matches; i < Cells.Length; i++)
                        Cells[i] = (int)rng.Uniform(0, PuzzleColors.Length);
                    Shuffle(Cells, rng);
                    break;
                case PuzzleKind.Panes:
                    Array.Fill(Cells, 1);
                    int attempts = (int)rng.Uniform(6, 9);
                    for (int i = 0; i < attempts; i++)
                        Cells[(int)rng.Uniform(0, Cells.Length)] = 0;
                    break;
                default:
                    for (int i = 0; i < Cells.Length; i++)
                        Cells[i] = (int)rng.Uniform(0, 4);
                    if (kind == PuzzleKind.Device)
                    {
                        Cells[0] = 1;
                        TraceDevice();
                    }
                    break;
            }
        }

        public (int X, int Y) CellPoint(int index) =>
            (Left + 12 + index % Columns * Spacing, Top + 42 + index / Columns * Spacing);

        public void Click(double x, double y)
        {
            for (int i = 0; i < Cells.Length; i++)
            {
                var (cx, cy) = CellPoint(i);
                if (x >= cx && x < cx + CellSize && y >= cy && y < cy + CellSize)
                {
                    Activate(i);
                    return;
                }
            }
        }

        public void Move(int direction)
        {
            if (Complete)
                return;
            if (Kind == PuzzleKind.Order)
            {
                if (Cells[Progress] == direction)
                    Complete = ++Progress == Cells.Length;
                else
                    Flash(Progress);
                return;
            }
            int col = (Cursor % Columns + DirectionX[direction] + Columns) % Columns;
            int row = (Cursor / Columns + DirectionY[direction] + Rows) % Rows;
            Cursor = row * Columns + col;
        }

        public void Activate(int cell)
        {
            switch (Kind)
            {
                case PuzzleKind.Color:
                    if (Cells[cell] == TargetColor)
                    {
                        Marked[cell] = true;
                        Complete = AllTargetCellsMarked();
                    }
                    else
                        Flash(cell);
                    break;
                case PuzzleKind.Panes:
                    Cells[cell] ^= 1;
                    Complete = Array.IndexOf(Cells, 1) < 0;
                    break;
                case PuzzleKind.Device when cell > 0 && cell < Cells.Length - 1:
                    Cells[cell] = (Cells[cell] + 1) % 4;
                    TraceDevice();
                    break;
            }
        }

        private bool AllTargetCellsMarked()
        {
            for (int i = 0; i < Cells.Length; i++)
                if (Cells[i] == TargetColor && !Marked[i])
                    return false;
            return true;
        }

        private void Flash(int cell)
        {
            ErrorCell = cell;
            ErrorTimer = 10;
        }

        private void TraceDevice()
        {
            Array.Clear(Marked);
            int cell = 0;
            while (!Marked[cell])
            {
                Marked[cell] = true;
                if (cell == Cells.Length - 1)
                    break;
                int dir = Cells[cell];
                int x = cell % Columns + DirectionX[dir], y = cell / Columns + DirectionY[dir];
                if (x < 0 || x >= Columns || y < 0 || y >= Rows)
                    break;
                cell = y * Columns + x;
            }
            Complete = Marked[^1];
        }
    }

    private static double Wrap(double distance) => (distance % Loop + Loop) % Loop;

    internal static (double X, double Y) TerminalPoint(double distance) => Wrap(distance) switch
    {
        var s when s <= 368 => (104 + s, 564),
        var s when s <= 826 => (472, 564 - (s - 368)),
        var s when s <= 1194 => (472 - (s - 826), 106),
        var s => (104, 106 + (s - 1194)),
    };

    private static double ProjectTerminalDistance(double px, double py)
    {
        double x = Math.Clamp(px, 104, 472);
        double y = Math.Clamp(py, 106, 564);
        double bottom = Distance(px, py, x, 564), right = Distance(px, py, 472, y);
        double top = Distance(px, py, x, 106), left = Distance(px, py, 104, y);
        double closest = Math.Min(Math.Min(bottom, right), Math.Min(top, left));
        if (closest == bottom)
            return x - 104;
        if (closest == right)
            return 368 + 564 - y;
        return closest == top ? 826 + 472 - x : 1194 + y - 106;
    }

    internal static (double X, double Y) ConstrainToCorridor(TerminalState state, double x, double y, double prevY)
    {
        x = Math.Clamp(x, 40, W - 40);
        y = Math.Clamp(y, 40, H - 40);
        if (state.CenterOpen && y >= DoorTop && y <= DoorBottom && x <= InnerRight)
            return (x, y);
        if (x > InnerLeft && x < InnerRight && y > InnerTop && y < InnerBottom)
        {
            double left = x - InnerLeft, right = InnerRight - x, top = y - InnerTop, bottom = InnerBottom - y;
            double nearest = Math.Min(Math.Min(left, right), Math.Min(top, bottom));
            if (nearest == left) x = InnerLeft - 4;
            else if (nearest == right) x = InnerRight + 4;
            else if (nearest == top) y = InnerTop - 4;
            else y = InnerBottom + 4;
        }
        if (!state.CenterOpen && x < InnerLeft && prevY >= BarrierY && y < BarrierY)
            y = BarrierY;
        return (x, y);
    }

    public static void TerminalPursuit(BossEntity boss, BulletManager bullets, int timer, double dt, double px, double py)
    {
        var state = (TerminalState)(boss.Stage5Pattern ??= new TerminalState());
        if (state.InCenter)
        {
            if (++state.EnterTimer == 70)
                boss.EndSpell();
            return;
        }

        double gap = Wrap(ProjectTerminalDistance(px, py) - state.BossDistance);
        state.Warning = Math.Clamp(1 - gap / 240, 0, 1);
        if (state.Pause > 0)
            state.Pause--;
        else
        {
            double speed = state.Puzzle != null
                ? Math.Min(1.8, .6 + Math.Max(0, gap - 850) * .003)
                : Math.Min(3, 1.5 + Math.Max(0, gap - 900) * .0045);
            state.BossDistance = Wrap(state.BossDistance + speed);
        }

        var (gx, gy) = TerminalPoint(state.BossDistance);
        double progress = Math.Min(1, (timer - 1) / 46.0);
        Place(boss, Center + (gx - Center) * progress, 120 + (gy - 120) * progress);
        if (state.Pause == 0 && (gap < 20 || Distance(px, py, boss.X, boss.Y) < 34))
        {
            state.CancelPuzzle();
            state.Cooldown = 50;
            state.Caught = 30;
            state.Pause = 110;
            state.BossDistance = state.BossDistance switch
            {
                < 368 => 0,
                < 826 => 368,
                < 1194 => 826,
                _ => 1194,
            };
        }
        if (state.Caught > 0)
            state.Caught--;
        if (state.Cooldown > 0)
            state.Cooldown--;

        if (state.Puzzle is { } puzzle)
        {
            if (puzzle.ErrorTimer > 0)
                puzzle.ErrorTimer--;
            if (puzzle.Complete)
            {
                state.Solved[state.ActiveIndex] = true;
                state.SolvedCount++;
                state.CenterOpen |= puzzle.Kind == PuzzleKind.Device;
                state.CancelPuzzle();
            }
        }
        else if (timer >= 50 && state.Cooldown == 0)
        {
            for (int i = 0; i < TerminalPositions.Length; i++)
            {
                var (x, y) = TerminalPoint(TerminalPositions[i]);
                if (state.Solved[i] || Distance(px, py, x, y) > 36)
                    continue;
                state.ActiveIndex = i;
                state.Puzzle = new TerminalPuzzle(TerminalKind(i), boss.Random);
                state.Teleport = (x, y);
                bullets.CancelAllEnemyBullets();
                break;
            }
        }

        if (state.CenterOpen && px >= InnerLeft && px <= InnerRight && py >= InnerTop && py <= InnerBottom)
        {
            state.InCenter = true;
            state.Teleport = (Center, 335);
            bullets.CancelAllEnemyBullets();
        }
        else if (state.Puzzle == null && timer > 50)
            CorridorBullets(state, boss.Random, bullets);
    }

    private static readonly (double X, double Y, double[] Angles)[] CornerFans =
        [(40, 40, [.39, .79, 1.18]), (536, 40, [1.96, 2.36, 2.75]),
         (536, 630, [3.93, 4.32, 4.71]), (40, 630, [5.10, 5.50, 5.89]),
         (168, 172, [3.93, 4.32, 4.71]), (408, 172, [5.50, 5.89, 0]),
         (408, 498, [.39, .79, 1.18]), (168, 498, [1.96, 2.36, 2.75])];

    private static void CorridorBullets(TerminalState state, RandomSource rng, BulletManager bullets)
    {
        int step = ++state.SpawnClock;
        int solved = state.SolvedCount;
        if (step % Math.Max(34, 62 - solved * 7) == 0)
        {
            foreach (int side in SampleIndices(4, solved < 2 ? 2 : 3, rng))
            {
                double track = rng.Uniform(.14, .86);
                int lane = (int)rng.Uniform(0, 3);
                CorridorBone(bullets, side, track, lane);
                if (solved >= 3 && lane < 2)
                    CorridorBone(bullets, side, track, lane + 1);
            }
        }
        if (step % Math.Max(46, 76 - solved * 8) == 0)
        {
            foreach (int corner in SampleIndices(CornerFans.Length, solved < 2 ? 2 : 3, rng))
            {
                var (x, y, angles) = CornerFans[corner];
                foreach (double angle in angles)
                    Fire(bullets, x, y, angle, 2.6, BulletKind.Circle, 3, new(166, 172, 184), 340);
            }
        }
    }

    private static void CorridorBone(BulletManager bullets, int side, double track, int lane)
    {
        double cross = side < 2 ? 132 : 128;
        double shift = lane * cross / 3 + cross / 6;
        double x = 40 + track * (W - 80);
        double y = InnerTop + track * (InnerBottom - InnerTop);
        var (bx, by, angle) = side switch
        {
            0 => (x, 36 + shift, Down),
            1 => (x, H - 36 - shift, -Down),
            2 => (36 + shift, y, 0),
            _ => (W - 36 - shift, y, Math.PI),
        };
        Fire(bullets, bx, by, angle, 2.4, BulletKind.Knife, 2.6, new(238, 230, 206), (int)(cross / 2.4) + 14);
    }
}
