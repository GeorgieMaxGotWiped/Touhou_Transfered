using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;
using TouhouTransfered.Core.Stage;
using static TouhouTransfered.Core.Boss.Stage5Spells;

namespace SpellEvaluator;

internal enum Outcome { Capture, Hit, Timeout, Limit, InvalidInput }

internal record Trial(string Profile, int Seed, int Repeat, int StartX, int StartY, Outcome Result,
    int Frame, int SpellFrame, double X, double Y, string Cause, int Turns, int FocusSwitches,
    int Samples, int Close, double? NearGap)
{
    public bool Won => Result == Outcome.Capture;
    public CombatCounts Combat { get; init; }
    public TimingCheck? Timing { get; init; }
}

internal record Snapshot(int Frame, int Timer, double X, double Y, double BossX, double BossY,
    double Hp, bool Focus, int[] Dots, int[] Lines);

internal static class Simulation
{
    const double Dt = 1.0/60;
    public static Trial Run(Card card, Profile model, string character, int seed, int repeat, int limit,
                            List<Snapshot>? tape = null, int recordFrom = 0,
                            MovementFit? fit = null, List<MotionPoint>? trace = null,
                            RecordedInput? recording = null, InputTape? commands=null, int? offset=null)
    {
        BulletEntity.ResetCancelSerial();
        var boss = card.Timeline.CreateBoss!();
        // Practice uses the boss's built-in seed even when the AI sweep starts elsewhere.
        if (recording == null) boss.Random = new RandomSource(seed);
        boss.TerracottaDefeated = null; // Practice has no drops.
        card.SetMask(boss);
        var spell = boss.CurrentSpell!;
        int stage = card.Info.StageNum;
        var bullets = new BulletManager { DeferScreenCancel = stage >= 3 };
        var collision = new CollisionSystem();
        var targets = new List<ICombatTarget>();
        var hero = PlayerCharacters.Get(character);
        var abilities = new CharacterAbilityState(character);
        var shots = new PlayerShotEmitter(PlayerShotSpec.Get(character)) { Rng = new Random(seed) };
        var fx = BattleEffects.None(stage,stage == StageCatalogEx.Number,character);
        fx.ResetForStage();
        int inputs = unchecked(seed*1000003 + repeat*48611 + 17);
        var rng = new Random(inputs);
        int sx = 288+rng.Next(-68,69), sy = 590+rng.Next(-25,26);
        if (recording != null) (sx,sy) = (288,590);
        double baseline = 555+rng.Next(-32,33);
        var p = new PlayerState(sx,sy,hero.SpeedNormal,hero.SpeedFocused)
            { Power = RunState.FullPower, HitboxRadius = fx.HitboxRadius };
        var pilot = new Pilot(model,rng.Next(),fit);
        int frame = 0, turns = 0, switches = 0, close = 0, puzzleWait = 0;
        Move last = new(0,0,true);
        int active=0, samples=0, closeSamples=0, damageable=0, drought=0, dry=0;
        var gaps = new List<double>();
        void Targets()
        {
            targets.Clear();
            BattleRules.AddBossTargets(targets,boss);
        }
        Trial End(Outcome result, string cause)
        {
            gaps.Sort();
            double? q = gaps.Count == 0 ? null : gaps[(gaps.Count-1)/10];
            return new(model.Key,seed,repeat,sx,sy,result,frame,spell.Timer,p.X,p.Y,cause,
                turns,switches,gaps.Count,close,q)
                { Combat = new(active,samples,closeSamples,damageable,dry) };
        }

        bool evadeBoard = card.BoardSurvival && model.Key!="chase";
        var boardGoal = evadeBoard ? Goal.Board(sx,sy,fit != null && model.Key is not ("local" or "center")) : default;
        double lastBossX = boss.X;
        for (frame = 1; frame <= limit; frame++)
        {
            var terminal = boss.Stage5Pattern as TerminalState;
            var zoo = boss.Stage5Pattern as ZooState;
            var playback = recording?.At(frame);
            var move = offset.HasValue ? commands!.At(frame-1,offset.Value) :
                playback?.Move ?? pilot.Decide(frame-1,p,bullets,boss,
                    evadeBoard ? boardGoal : Goal.Choose(boss,targets,p,baseline,fit != null,model.Key!="local"));
            double beforeHp = boss.Hp;
            if (terminal?.Puzzle is { } puzzle)
            {
                if (--puzzleWait <= 0)
                {
                    PuzzleInput(puzzle);
                    puzzleWait = 3+model.Interval+model.Delay/2;
                }
            }
            else puzzleWait = model.Delay+1;
            bool locked = terminal?.InputLocked == true;
            if (locked) move = default;
            if (!offset.HasValue && recording==null && zoo is { Stage: ZooStage.BowReady }
                && zoo.BowDrawTimer>=model.Delay && p.Y>boss.Y+50)
            {
                double flight = (p.Y-50-boss.Y)/22;
                double aim = boss.X+(boss.X-lastBossX)*flight;
                move=move with { FireBow=Math.Abs(p.X-aim)<24 };
            }
            lastBossX=boss.X;
            if (!offset.HasValue) commands?.Record(move,spell.Timer>0,locked);
            if (frame > 1 && (last.X != move.X || last.Y != move.Y)) turns++;
            if (frame > 1 && move.Focus != last.Focus) switches++;
            last = move;
            var input = move.Input;
            if (playback.HasValue) input = input with { Shoot=playback.Value.Shoot };
            else if (evadeBoard) input = input with { Shoot=false };
            p.HandleInput(locked ? default : input);
            // A shifted X press before the pickup would use a bomb in practice.
            // It cannot count as a clean capture or as a collision.
            if (move.FireBow && !TryFireSpiritBow(boss,p.X,p.Y) &&
                (offset.HasValue || recording is { Offset: not 0 }))
                return End(Outcome.InvalidInput,"BowUnavailable");
            double previousY = p.Y;
            p.Step();
            if (boss.Stage6Pattern is Stage6Spells.SlashState { Displacement: { } d })
                (p.X,p.Y) = (Math.Clamp(d.X,0,BulletManager.AreaWidth),Math.Clamp(d.Y,0,BulletManager.AreaHeight));
            if (terminal?.Teleport is { } target)
            {
                (p.X,p.Y) = target;
                terminal.Teleport = null;
            }
            else if (terminal != null && !terminal.InputLocked)
                (p.X,p.Y) = ConstrainToCorridor(terminal,p.X,p.Y,previousY);

            bullets.Update(Dt,p.X,p.Y);
            BattleRules.Shoot(bullets,p,shots,fx,abilities);
            if (abilities.IsFrozenBlaze)
                fx.ApplySlowAura(bullets,p.X,p.Y,PlayerState.GrazeRadius,p.Focused,abilities.AuraRadius,CharacterAbilityState.FbAuraSlowPct);
            Targets();
            BattleRules.Home(bullets,targets);
            fx.TickTimers();
            double burn = abilities.Tick(p.Focused,p.Power);
            if (burn > 0)
                foreach (var t in targets)
                    if (t.Alive && t.Hitbox.HitCircle(p.X,p.Y,abilities.AuraRadius)) t.TakeDamage(burn,DamageSource.Main);
            if (boss.Alive && (recording == null || frame > 1))
            {
                boss.Update(recording?.Step(frame,boss) ?? Dt,bullets,p.X,p.Y);
                boss.TickBanner();
                card.SetMask(boss);
            }
            Targets();
            bool vulnerable = !card.Survival && targets.Count>0 && targets[0]==boss &&
                !boss.Invincible && !boss.Entering && boss.Resistance>0 && boss.Hp>0 &&
                boss.Hp>boss.MaxHp*(boss.ExtraPattern switch {
                    ExtraSpells.ManiaState m => m.NextHpFraction,
                    ExtraSpells.BrawlState { Cycles:0 } b => b.HpFloor,
                    _ => 0
                });
            collision.ClearEvents();
            collision.Frame = frame;
            if (boss.ExtraPattern is ExtraSpells.BacteState bacte) bacte.ResolveShots(bullets);
            if (boss.ExtraPattern is ExtraSpells.ManiaState mania) mania.ResolveIchorShots(bullets);
            collision.ResolvePlayerBullets(bullets,targets,onHit: (pb,_) => abilities.OnPlayerBulletHit(p.Focused,pb.Homing));
            bool blast = (stage == 3 || boss.ExtraPattern is ExtraSpells.BrawlState)
                         && collision.ResolveShootableOrbs(bullets,p);
            bool paused = ExtraSpells.EnemyCollisionPaused(boss);
            var hit = paused ? null : collision.ResolvePlayerHit(bullets,p);
            string? cause = paused ? null : hit != null ? hit.Kind.ToString() : blast ? "OrbBlast" :
                BattleRules.Stage5HazardHit(boss,p) ? (terminal != null ? "Terminal" : "Nuclear") :
                BattleRules.Stage6HazardHit(boss,p) ? (boss.Stage6Pattern is Stage6Spells.RayState ? "Ray" : "Grab") : null;
            if (!paused) collision.ResolveGraze(bullets,p);

            // A forced regular spell break cannot award a clean capture, even if it zeroed HP.
            bool timeout = !card.Survival && (spell.Timer >= spell.AutoBreakFrames
                || (zoo != null && spell.Timer >= 4199 && zoo.HitsLanded < 4));
            bool done = !boss.Alive || boss.CurrentSpell != spell;
            bool final = cause != null || timeout || done || frame == limit;
            bool playing = spell.Timer>0 && !locked && !paused;
            if (playing) active++;
            if (playing && vulnerable)
            {
                damageable++;
                if (boss.Hp<beforeHp) drought=0;
                else if (++drought==30) dry+=30;
                else if (drought>30) dry++;
            }
            else drought=0;
            if (trace != null && spell.Timer > 0 && !locked)
                trace.Add(new(spell.Timer,p.X,p.Y,boss.X,boss.Y,boss.Hp,move.X,move.Y,move.Focus));
            bool record = tape != null && frame >= recordFrom && (frame%3 == 0 || final);
            if (frame%3 == 0 || final)
            {
                double gap = Measure(bullets,boss,p,paused,record ? tape : null,frame,spell.Timer,hit);
                if (playing && frame%3==0 && cause==null)
                {
                    samples++;
                    if (gap<8) closeSamples++;
                }
                if (gap < 8) close++;
                gaps.Add(gap);
            }
            if (cause != null) return End(Outcome.Hit,cause);
            if (timeout) return End(Outcome.Timeout,"Timeout");
            if (done) return End(Outcome.Capture,card.Survival ? "Survival" : "Defeat");
            if (frame == limit) return End(Outcome.Limit,"FrameLimit");
            bullets.ClearFx.Clear();
            bullets.Compact();
        }
        throw new ArgumentOutOfRangeException(nameof(limit));
    }

    // One legal key or click per interval. Rotate the device along the top and right edges.
    static void PuzzleInput(TerminalPuzzle puzzle)
    {
        if (puzzle.Complete) return;
        if (puzzle.Kind == PuzzleKind.Order) { puzzle.Move(puzzle.Cells[puzzle.Progress]); return; }
        for (int i = 0; i < puzzle.Cells.Length; i++)
        {
            bool click = puzzle.Kind switch
            {
                PuzzleKind.Color => !puzzle.Marked[i] && puzzle.Cells[i] == puzzle.TargetColor,
                PuzzleKind.Panes => puzzle.Cells[i] == 1,
                _ => i > 0 && i < puzzle.Cells.Length-1 &&
                     (i < puzzle.Columns-1 ? puzzle.Cells[i] != 1 : i%puzzle.Columns == puzzle.Columns-1 && puzzle.Cells[i] != 2)
            };
            if (click) { puzzle.Activate(i); return; }
        }
    }

    static double Measure(BulletManager bullets, BossEntity boss, PlayerState p, bool paused,
                          List<Snapshot>? tape, int frame, int timer, BulletEntity? hit)
    {
        double gap = 64;
        List<int>? dots = tape == null ? null : [], lines = tape == null ? null : [];
        void Check(Shape s, bool fatal)
        {
            if (!paused) gap = Math.Min(gap,s.Gap(p.X,p.Y));
            if (tape == null) return;
            int r = (int)Math.Max(1,Math.Round(s.Radius*2))*(fatal ? -1 : 1);
            if (s.Line) lines!.AddRange([(int)s.X,(int)s.Y,(int)(s.X+s.Dx),(int)(s.Y+s.Dy),r]);
            else if (s.X >= -s.Radius && s.X <= 576+s.Radius && s.Y >= -s.Radius && s.Y <= 670+s.Radius)
                dots!.AddRange([(int)s.X,(int)s.Y,r]);
        }
        foreach (var b in bullets.EnemyBullets)
            if (b.Alive && b.CancelTimer == 0 && !b.Harmless) Check(Shape.From(b),b == hit);
        if (boss.Stage5Pattern is NuclearState n) Check(new(boss.X,boss.Y,n.Radius),false);
        if (boss.Stage6Pattern is Stage6Spells.RayState { Active: true } ray)
            foreach (double angle in ray.Angles)
                Check(Shape.Beam(ray.Origin.X,ray.Origin.Y,angle,ray.Length,ray.HalfWidth),false);
        tape?.Add(new(frame,timer,p.X,p.Y,boss.X,boss.Y,boss.Hp,p.Focused,dots!.ToArray(),lines!.ToArray()));
        return gap;
    }
}
