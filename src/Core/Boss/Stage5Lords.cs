using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

public static partial class Stage5Spells
{
    internal const string Skull = "backgrounds/stage3/Wither_Skull.png";
    private static readonly BulletColor LightningColor = new(140, 230, 255);

    private static BulletEntity WithArt(BulletEntity bullet, string path, int height,
        BulletColor? glowColor = null, int glowPadding = 0)
    {
        bullet.HasCustomSprite = true;
        bullet.SpritePath = path;
        bullet.SpriteSize = height;
        bullet.SpriteGlowColor = glowColor;
        bullet.SpriteGlowPadding = glowPadding;
        return bullet;
    }

    internal enum MaxorPhase { Dash, Frenzy, Reveal, Spiral }
    internal sealed class MaxorState
    {
        public MaxorPhase Phase;
        public int Step;
        public int Direction = 1;
        public int Crossings;
        public int TntClock;
        public readonly List<(double X, double Y, int Due, double Angle)> Tnts = [];
        public readonly List<Shockwave> Shockwaves = [];
        public readonly Crystal[] Crystals = [new(Center - 15, -16), new(Center + 15, -42)];
        public int Collected;
    }

    internal readonly record struct Shockwave(double X, double Y, int Start, int Duration,
        double StartRadius, double EndRadius, BulletColor Color);

    internal sealed class Crystal(double x, double y)
    {
        public double X = x;
        public double Y = y;
        public double Vy;
        public double Phase;
        public bool Collected;
    }

    public static void MaxorFrenzy(BossEntity boss, BulletManager bullets, int timer, double dt, double px, double py)
    {
        if (boss.Stage5Pattern == null)
        {
            boss.Stage5Pattern = new MaxorState();
            boss.MoveSpeed = 8;
            boss.MoveTo(46, 92);
        }
        var state = (MaxorState)boss.Stage5Pattern;
        int step = ++state.Step;
        if (state.Phase != MaxorPhase.Spiral)
        {
            boss.Invincible = true;
            boss.InvincibleTimer = 0;
        }

        switch (state.Phase)
        {
            case MaxorPhase.Dash when step < 22:
                break;
            case MaxorPhase.Dash when step == 22:
                Place(boss, 46, 92);
                break;
            case MaxorPhase.Dash:
                MaxorDash(boss, bullets, state, timer, 6.6, .021);
                DropPeriodicTnt(boss, state, timer, 26);
                if (state.Crossings >= 5)
                {
                    state.Phase = MaxorPhase.Frenzy;
                    state.Step = state.TntClock = 0;
                    state.Direction *= -1;
                    foreach (Crystal crystal in state.Crystals)
                        crystal.Phase = boss.Random.Uniform(0, Math.Tau);
                }
                break;
            case MaxorPhase.Frenzy:
                MaxorDash(boss, bullets, state, timer, 9.4, .025);
                if (step % 86 == 0)
                {
                    OrbitRing(bullets, boss.X, boss.Y, boss.Random.Uniform(0, Math.Tau), 15, BulletKind.Circle, 3.5,
                        new(255, 110, 60), 460, 14, 0, 2.5, 210, 2.1);
                    state.Shockwaves.Add(new(boss.X, boss.Y, timer, 68, 18, 220, new(255, 90, 50)));
                }
                DropPeriodicTnt(boss, state, timer, 22);
                foreach (Crystal crystal in state.Crystals)
                {
                    if (crystal.Collected)
                        continue;
                    crystal.Vy = Math.Min(2, crystal.Vy + .014);
                    crystal.Y += crystal.Vy;
                    crystal.X += Math.Sin(timer * .02 + crystal.Phase) * .4;
                    if (crystal.Y > H + 30)
                    {
                        crystal.Y = -12;
                        crystal.Vy = 0;
                        crystal.X = Center + boss.Random.Uniform(-34, 34);
                    }
                    if (Distance(crystal.X, crystal.Y, px, py) <= 20)
                    {
                        crystal.Collected = true;
                        state.Collected++;
                        state.Shockwaves.Add(new(crystal.X, crystal.Y, timer, 28, 6, 44, new(160, 240, 255)));
                    }
                }
                if (state.Collected == state.Crystals.Length)
                {
                    state.Tnts.Clear();
                    state.Phase = MaxorPhase.Reveal;
                    state.Step = 0;
                    boss.MoveTo(Center, 112);
                }
                break;
            case MaxorPhase.Reveal when step >= 42:
                boss.CueGesture(.72);
                boss.Invincible = false;
                boss.Resistance = boss.SpellResistance * 5;
                Laser(bullets, Center, 8, Down, 8, new(255, 70, 50), 230);
                state.Shockwaves.Add(new(Center, boss.Y, timer, 42, 10, 120, new(255, 60, 45)));
                state.Phase = MaxorPhase.Spiral;
                state.Step = 0;
                break;
            case MaxorPhase.Spiral:
                Place(boss, Center + Math.Sin(step * .011) * 12, 112 + Math.Sin(step * .018) * 6);
                if (step % 6 == 0)
                {
                    double spin = step / 240 % 2 == 0 ? 1 : -1;
                    for (int arm = 0; arm < 4; arm++)
                    {
                        var bullet = Fire(bullets, boss.X, boss.Y, step * .085 * spin + arm * Down,
                            2.7, BulletKind.Rice, 2.4, arm % 2 == 0 ? new(255, 214, 150) : new(255, 150, 80));
                        bullet.TurnRate = .013 * spin * (arm % 2 == 0 ? 1 : -1);
                    }
                }
                if (step % 68 == 0)
                    Fan(bullets, boss.X, boss.Y, Aim(boss.X, boss.Y, px, py), 2, .3, 3.5, BulletKind.Big, 4, new(255, 90, 60));
                break;
        }

        for (int i = 0; i < state.Tnts.Count;)
        {
            var tnt = state.Tnts[i];
            if (timer < tnt.Due)
            {
                i++;
                continue;
            }
            OrbitRing(bullets, tnt.X, tnt.Y, tnt.Angle, 12, BulletKind.Circle, 3, new(255, 150, 60),
                320, 8, 0, 2.1, 60, 1.9);
            state.Shockwaves.Add(new(tnt.X, tnt.Y, timer, 30, 10, 78, new(255, 178, 90)));
            state.Tnts.RemoveAt(i);
        }
        state.Shockwaves.RemoveAll(wave => timer >= wave.Start + wave.Duration);
    }

    private static void MaxorDash(BossEntity boss, BulletManager bullets, MaxorState state,
        int timer, double speed, double wobble)
    {
        double nextX = boss.X + state.Direction * speed;
        Place(boss, nextX, 92 + Math.Sin(timer * wobble) * 4);
        double x = Math.Clamp(nextX, 46, W - 46);
        boss.X = x;
        if (x == (state.Direction > 0 ? W - 46 : 46))
        {
            state.Direction *= -1;
            state.Crossings++;
            double angle = Math.PI * (state.Direction > 0 ? .38 : .62);
            for (int i = 0; i < 3; i++)
            {
                var bullet = WithArt(Fire(bullets, W * (i + 1) / 4, boss.Y + 4, angle + (i - 1) * .05,
                    5.6, BulletKind.Circle, 4, new(170, 215, 255), 420), Skull, 30,
                    glowColor: new(255, 245, 225), glowPadding: 6);
                bullet.BrakeDelay = 36 + i * 3;
                bullet.Brake = .1;
                bullet.BrakeFloor = 1;
            }
            state.Tnts.Add((x, boss.Y + 10, timer + 51, boss.Random.Uniform(0, Math.Tau) * .3));
        }
    }

    private static void DropPeriodicTnt(BossEntity boss, MaxorState state, int timer, int tntInterval)
    {
        if (++state.TntClock >= tntInterval)
        {
            state.TntClock = 0;
            state.Tnts.Add((boss.X, boss.Y + 10, timer + 51, boss.Random.Uniform(0, Math.Tau) * .3));
        }
    }

    internal enum StormPhase { Normal, Charge, Strike, Frenzy }
    internal sealed class StormState
    {
        public static readonly (double X, double Y)[] Pillars = [(152, 250), (424, 250), (152, 430), (424, 430)];
        public readonly bool[] Standing = [true, true, true, true];
        public readonly double[] Warnings = new double[2];
        public int WarningAge = -1;
        public int Target;
        public StormPhase Phase;
        public int Step;
        public int Round;
    }

    private static readonly int[] StormLanes = [88, 200, 310, 420, 528];
    private static readonly int[] StormFrenzyPositions = [70, 170, 290, 400, 506];
    private static readonly BulletColor[] StormStrikeColors =
        [new(120, 205, 255), new(100, 185, 255), new(155, 225, 255), new(185, 235, 255)];

    public static void GigaLightning(BossEntity boss, BulletManager bullets, int timer, double dt, double px, double py)
    {
        var state = (StormState)(boss.Stage5Pattern ??= new StormState());
        boss.MoveSpeed = 5;
        boss.Invincible = state.Phase != StormPhase.Frenzy;
        boss.InvincibleTimer = 0;
        boss.Resistance = boss.SpellResistance * (boss.Invincible ? 1 : 4);
        int step = ++state.Step;
        double aim = Aim(boss.X, boss.Y, px, py);

        switch (state.Phase)
        {
            case StormPhase.Normal:
                StormNormal(boss, bullets, state, step, aim, px);
                break;
            case StormPhase.Charge:
                var (x, y) = StormState.Pillars[state.Target];
                boss.MoveTo(x, y - 120);
                if (step == 150)
                {
                    state.Standing[state.Target] = false;
                    for (int i = 0; i < 10; i++)
                    {
                        var spark = Fire(bullets, x, y - 60, boss.Random.Uniform(0, Math.Tau),
                            boss.Random.Uniform(1.2, 3), BulletKind.Circle, 2.5, new(210, 240, 255), 20);
                        spark.Harmless = true;
                    }
                }
                if (step == 240)
                {
                    boss.CueGesture(.6);
                    StormStrike(boss, bullets, px, py);
                    state.Phase = StormPhase.Strike;
                    state.Step = 0;
                }
                break;
            case StormPhase.Strike:
                if (step == 36)
                {
                    state.Phase = StormPhase.Frenzy;
                    state.Step = 0;
                }
                break;
            case StormPhase.Frenzy:
                StormFrenzy(boss, bullets, step, aim);
                if (state.Round == 0 && boss.Hp <= boss.MaxHp * .5)
                {
                    state.Round++;
                    state.Phase = StormPhase.Normal;
                    state.Step = 0;
                    boss.Invincible = true;
                    bullets.CancelAllEnemyBullets();
                }
                break;
        }
    }

    private static void StormNormal(BossEntity boss, BulletManager bullets, StormState state, int step, double aim, double px)
    {
        if (step % 90 == 0)
            boss.MoveTo(Math.Clamp(boss.X + (boss.Random.Next() < .5 ? -150 : 150), 52, W - 52), 104);
        if (step % 22 == 0)
            Fan(bullets, boss.X, boss.Y, aim, 2, .18, 3, BulletKind.Arrow, 3, boss.Color);
        if (step % 120 == 24)
        {
            BulletColor color = new(125, 205, 255);
            for (int i = 0; i < 3; i++)
            {
                double angle = aim + (i - 1) * .58;
                int delay = 50 + i * 12;
                var orb = Fire(bullets, boss.X, boss.Y, angle, i == 1 ? 1.7 : 1.8, BulletKind.Big, 4.5, color, delay + 12);
                orb.Split = new SplitSpec
                {
                    Timer = delay, Stream = true, StreamDuration = 13, EmitInterval = 6,
                    EmitCount = 10, EmitAngleStep = Math.Tau / 20, EmitBaseAngle = angle,
                    EmitGroupCount = 1, EmitGroupSpread = 0, EmitSpeed = 2.15,
                    EmitKind = BulletKind.Arrow, EmitRadius = 3, EmitColor = color,
                    EmitChildAccel = 0, EmitChildLifetime = 360, CoreRadius = 3, CoreColor = new(200, 242, 255),
                };
            }
        }
        if (step % 48 == 0)
            Ring(bullets, boss.X, boss.Y, -step * .04, 14, 1.8, BulletKind.Circle, 3, new(90, 190, 255));
        if (step % 80 == 0)
            Ring(bullets, boss.X, boss.Y, step * .06, 3, 2.2, BulletKind.Knife, 2.5, new(160, 220, 255));

        int cycle = step % 130;
        if (cycle == 0)
        {
            int first = (int)boss.Random.Uniform(0, StormLanes.Length);
            int second = (int)boss.Random.Uniform(0, StormLanes.Length - 1);
            if (second >= first)
                second++;
            state.Warnings[0] = StormLanes[first];
            state.Warnings[1] = StormLanes[second];
        }
        if (step >= 130 && cycle == 70)
            foreach (double x in state.Warnings)
                Laser(bullets, x, 8, Down, 12, LightningColor, 110);
        state.WarningAge = step >= 130 && cycle < 70 ? cycle : -1;

        if (step >= 480)
        {
            state.Phase = StormPhase.Charge;
            state.Step = 0;
            state.WarningAge = -1;
            state.Target = state.Standing[0] && (!state.Standing[1] || px <= Center) ? 0 : 1;
        }
    }

    private static void StormStrike(BossEntity boss, BulletManager bullets, double px, double py)
    {
        double safe = 38 / Math.Cos(.32) + .5;
        double left = Math.Max(0, px - safe - 24);
        double right = Math.Max(0, W - 24 - px - safe);
        var lanes = new List<double>(22);
        for (int attempt = 0; lanes.Count < 22 && attempt < 22 * 80; attempt++)
        {
            double x = boss.Random.Uniform(24, W - 24);
            if (Math.Abs(x - px) >= safe)
                lanes.Add(x);
        }
        while (lanes.Count < 22)
        {
            double fraction = lanes.Count * .61803398875 % 1;
            bool useLeft = right == 0 || (left > 0 && lanes.Count % 2 == 0);
            lanes.Add(useLeft ? 24 + left * fraction : W - 24 - right * (1 - fraction));
        }
        foreach (double x in lanes)
            Laser(bullets, x, py, Down + boss.Random.Uniform(-.32, .32), boss.Random.Uniform(13.5, 17),
                StormStrikeColors[(int)boss.Random.Uniform(0, StormStrikeColors.Length)], 110);
    }

    private static void StormFrenzy(BossEntity boss, BulletManager bullets, int step, double aim)
    {
        if (step % 90 == 0)
            boss.MoveTo(StormFrenzyPositions[(int)boss.Random.Uniform(0, StormFrenzyPositions.Length)], 96);
        if (step % 8 == 0)
        {
            double angle = boss.Random.Uniform(0, Math.Tau);
            for (int i = 0; i < 8; i++)
                Fire(bullets, boss.X, boss.Y, angle + i * Math.Tau / 8, boss.Random.Uniform(1.4, 2.2),
                    BulletKind.Circle, 2.5, new(130, 210, 255));
        }
        if (step % 20 == 0)
            Fan(bullets, boss.X, boss.Y, aim, 2, .3, 3, BulletKind.Knife, 2.5, new(170, 225, 255));
        if (step % 52 == 0)
            Ring(bullets, boss.X, boss.Y, step * .06, 14, 1.8, BulletKind.Arrow, 3, new(90, 190, 255));
        if (step % 150 == 0)
            for (int i = 0; i < 6; i++)
                Fire(bullets, boss.X, boss.Y, boss.Random.Uniform(0, Math.Tau), 2.6, BulletKind.Big, 4, new(200, 240, 255));
    }

    private static readonly BulletColor[] Rainbow =
        [new(255, 100, 100), new(255, 210, 100), new(125, 240, 140), new(120, 200, 255), new(220, 130, 255)];

    internal sealed class RageState
    {
        public double Angle;
    }

    public static void InfiniteRage(BossEntity boss, BulletManager bullets, int timer, double dt, double px, double py)
    {
        var state = (RageState)(boss.Stage5Pattern ??= new RageState());
        state.Angle = timer * .052 % Math.Tau;
        boss.MoveTo(Center, 132);
        if (timer % 13 == 0)
        {
            for (int i = 0; i < 4; i++)
            {
                double angle = state.Angle + (i + .5) * Down;
                WithArt(Fire(bullets, boss.X + Math.Cos(angle) * 108, boss.Y + Math.Sin(angle) * 108,
                    angle + boss.Random.Uniform(-.4, .4), 4.2 + boss.Random.Uniform(-.4, .4),
                    BulletKind.Circle, 3.5, new(205, 220, 240), 420), Skull, 32,
                    glowColor: new(255, 235, 180), glowPadding: 4);
            }
        }
        if (timer % 15 == 0)
            Ring(bullets, boss.X, boss.Y, state.Angle * 1.7, 10, 1.9, BulletKind.Circle, 3, new(255, 210, 110));
        if (timer % 40 == 0)
            Ring(bullets, boss.X, boss.Y, -state.Angle * 1.7, 14, 1.5, BulletKind.Circle, 3, new(245, 235, 200));
        if (timer % 13 == 0)
            Ring(bullets, boss.X, boss.Y, timer * .11, 4, 1.8, BulletKind.Rice, 2.5, new(255, 200, 110), 300);
        if (timer % 72 == 0)
        {
            int volley = timer / 72;
            for (int i = 0; i < Rainbow.Length; i++)
            {
                var orb = Fire(bullets, boss.X, boss.Y, (volley - 1) * .22 + i * Math.Tau / Rainbow.Length, 2.6,
                    BulletKind.BigOrb, 6, Rainbow[(volley * 2 + i) % Rainbow.Length], 420);
                orb.TurnRate = .011;
                orb.Accel = .005;
            }
        }
    }
}
