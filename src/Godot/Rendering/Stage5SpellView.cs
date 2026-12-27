using System;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Game.Assets;
using static TouhouTransfered.Core.Boss.Stage5Spells;

namespace TouhouTransfered.Game.Rendering;

internal sealed partial class Stage5SpellView : Node2D
{
    private const string ThornAssets = "sprites/enemies/stage5/thorn/";
    private const string LividAssets = "sprites/enemies/stage5/livid/";
    private const string Guardians = "sprites/enemies/stage5/professor/";
    private static readonly Rect2 Area = new(0, 0, (float)BossEntity.AreaWidth, (float)BossEntity.AreaHeight);
    private static readonly string[] Arrows = ["▲", "▶", "▼", "◀"];
    private static readonly string[] ColorNames = ["红", "橙", "黄", "绿", "青", "蓝", "紫", "粉", "白"];
    private static GradientTexture2D? _sun;
    private static GradientTexture2D? _sunCorona;
    private static GradientTexture2D? _sunCoreFlare;
    private static readonly Vector2[] _rayVerts = new Vector2[3];
    private static readonly Color[] _rayColors = new Color[3];
    private BossEntity? _boss;
    private Texture2D? _bossArt;
    private ColorRect? _stormShade;
    private NuclearSunGlowLayer? _sunGlow;
    private Texture2D? _tntTex;
    private Texture2D? _pillarTileTex;
    private Texture2D? _pillarCapTex;
    private Texture2D? _stormTargetTex;
    private Texture2D? _terminalOffTex;
    private Texture2D? _terminalOnTex;
    private Texture2D? _paneLightGrayTex;
    private bool _stage5AssetsLoaded;

    private void EnsureStage5Assets()
    {
        if (_stage5AssetsLoaded)
            return;
        _stage5AssetsLoaded = true;
        _tntTex = LoadOptional("sprites/stage5/tnt.png");
        _pillarTileTex = LoadOptional("sprites/stage5/storm_pillar_tile.png");
        _pillarCapTex = LoadOptional("sprites/stage5/storm_pillar_cap.png");
        _stormTargetTex = LoadOptional("gui/mc_icons/arrow_right.png");
        _terminalOffTex = LoadOptional("sprites/stage5/terminal_off.png");
        _terminalOnTex = LoadOptional("sprites/stage5/terminal_on.png");
        _paneLightGrayTex = LoadOptional("gui/mc_icons/pane_lightgray.png");
    }

    private static Texture2D? LoadOptional(string rel) =>
        AssetLibrary.Exists(rel) ? AssetLibrary.LoadTexture(rel) : null;

    public void Refresh(BossEntity boss, Texture2D? bossArt)
    {
        _boss = boss;
        _bossArt = bossArt;
        // 终符的脉冲圈和激光位于 Boss 身后，避免遮挡三首、实弹与自机判定点。
        ZIndex = boss.Stage5Pattern is FrenzyState ? 0 : 4;
        if (Visible || boss.Stage5Pattern != null)
            QueueRedraw();
        Visible = boss.Alive && boss.Stage5Pattern != null;
        RefreshStormShade(boss.Stage5Pattern as StormState);
        RefreshSunGlow(boss);
    }

    private void RefreshSunGlow(BossEntity boss)
    {
        bool active = boss.Alive && boss.Stage5Pattern is NuclearState;
        if (active && _sunGlow == null)
        {
            _sunGlow = new NuclearSunGlowLayer { Name = "NuclearSunGlow", ZIndex = 1 };
            AddChild(_sunGlow);
        }
        if (_sunGlow != null)
        {
            _sunGlow.Refresh(boss, active);
        }
    }

    public override void _Draw()
    {
        if (_boss is not { Alive: true } boss)
            return;
        EnsureStage5Assets();

        switch (boss.Stage5Pattern)
        {
            case ProfessorState professor:
                Art(Guardians + "Elder_Guardian.png", Point(professor.GiantX, professor.GiantY), 84);
                foreach (var guardian in professor.Guardians)
                    if (guardian.Alive)
                        Art(Guardians + "Guardian.png", Point(guardian.X, guardian.Y), 42);
                Warnings(professor.Warnings, professor.WarningAge, 74);
                break;
            case ZooState zoo:
                DrawZoo(zoo);
                break;
            case LividState livid:
                DrawLivid(livid);
                break;
            case MaxorState maxor:
                DrawMaxor(boss, maxor);
                break;
            case StormState storm:
                DrawStorm(boss, storm);
                break;
            case TerminalState terminal:
                DrawTerminal(terminal);
                break;
            case RageState rage:
                Circle(Point(boss.X, boss.Y), 108, Color.Color8(248, 203, 105, 115), 2);
                Circle(Point(boss.X, boss.Y), 85, Color.Color8(255, 229, 160, 85), 1);
                for (int i = 0; i < 4; i++)
                {
                    float angle = (float)rage.Angle + i * Mathf.Pi / 2;
                    Vector2 center = Point(boss.X, boss.Y) + Vector2.FromAngle(angle) * 108;
                    DrawSetTransform(center, angle + Mathf.Pi / 2);
                    Art("sprites/enemies/stage5/goldor/Big_Sword.png", Vector2.Zero, 96);
                }
                DrawSetTransform(Vector2.Zero);
                break;
            case NuclearState nuclear:
                DrawNuclearSun(Point(boss.X, boss.Y), nuclear);
                break;
            case FrenzyState frenzy:
                DrawFrenzy(Point(boss.X, boss.Y), frenzy);
                break;
        }
    }

    private void Warnings(double[] lanes, int age, int length)
    {
        if (age < 0)
            return;
        float alpha = Mathf.Lerp(.15f, .8f, age / (float)length);
        foreach (double x in lanes)
            DrawDashedLine(Point(x, 8), Point(x, Area.Size.Y - 8), new Color(.62f, .94f, 1, alpha), 2, 9);
    }

    private void DrawZoo(ZooState state)
    {
        int aliveBeasts = 0;
        foreach (SpiritBeast beast in state.Beasts)
        {
            if (!beast.Alive)
                continue;
            aliveBeasts++;
            Vector2 position = Point(beast.X, beast.Y);
            switch (beast.Kind)
            {
                case SpiritBeastKind.Chicken:
                    Art(ThornAssets + "Chicken_(Temperate).png", position, 36);
                    break;
                case SpiritBeastKind.Rabbit:
                    Art(AssetLibrary.LoadGif(ThornAssets + "Rabbit")?.FrameAt(beast.Age * (1000.0 / 60))
                        ?? AssetLibrary.LoadTexture(ThornAssets + "Rabbit.png"), position, 36);
                    break;
                case SpiritBeastKind.Cow:
                    Art(ThornAssets + "Cow_(Temperate).png", position, 42);
                    break;
                case SpiritBeastKind.Bat:
                    Texture2D? frame = AssetLibrary.LoadGif(ThornAssets + "Bat")?.FrameAt(beast.Age * (1000.0 / 60))
                        ?? AssetLibrary.LoadTexture(ThornAssets + "Bat.png");
                    Art(frame, position, 30);
                    break;
            }
            if (beast.Target.Hp < beast.Target.MaxHp)
                DrawZooHpBar(position + new Vector2(0, 22), 34, beast.Target.Hp / beast.Target.MaxHp, Color.Color8(130, 235, 195));
        }

        if (state.Bear is { Alive: true } bear)
        {
            Vector2 bearPos = Point(bear.X, bear.Y);
            Art(ThornAssets + "Spirit_Bear.png", bearPos, 136);
            DrawZooHpBar(bearPos + new Vector2(0, 52), 76, bear.Target.Hp / bear.Target.MaxHp, Color.Color8(216, 152, 255));
        }

        if (state.Stage is ZooStage.BowDrop or ZooStage.BowReady)
        {
            float bob = state.Stage == ZooStage.BowDrop ? Mathf.Sin(state.StageTimer * 0.10f) * 5f : 0f;
            Art(ThornAssets + "Spirit_Bow.png", Point(state.BowX, state.BowY + bob), 56);
        }
        else if (state.Stage == ZooStage.ArrowFly)
        {
            DrawSetTransform(Point(state.ArrowX, state.ArrowY), Mathf.Pi);
            Art(ThornAssets + "arrow.png", Vector2.Zero, 88);
            DrawSetTransform(Vector2.Zero);
        }

        string status = state.Stage switch
        {
            ZooStage.Bear => $"灵弓命中 {state.HitsLanded}/4 · 击破灵熊获取 Spirit Bow",
            ZooStage.BowDrop => $"灵弓命中 {state.HitsLanded}/4 · 拾取 Spirit Bow！",
            ZooStage.BowReady => $"灵弓命中 {state.HitsLanded}/4 · 已持有灵弓，瞄准 Thorn 按 X 射箭！",
            ZooStage.ArrowFly => $"灵弓命中 {state.HitsLanded}/4 · Spirit Arrow 发射！",
            _ => state.MissNoticeTimer > 0
                ? $"灵箭偏离！击破 {aliveBeasts} 只灵兽重唤灵熊"
                : $"灵弓命中 {state.HitsLanded}/4 · 击破灵兽唤出灵熊（剩 {aliveBeasts}）",
        };
        Text(status, new Vector2(288, 636), 14, Color.Color8(218, 206, 255));
    }

    private void DrawZooHpBar(Vector2 center, float width, double ratio, Color fill)
    {
        float clamped = Mathf.Clamp((float)ratio, 0f, 1f);
        var bg = new Rect2(center - new Vector2(width * 0.5f, 2f), new Vector2(width, 4f));
        DrawRect(bg, Color.Color8(18, 18, 28, 210));
        DrawRect(new Rect2(bg.Position, new Vector2(width * clamped, 4f)), fill);
    }

    private void DrawLivid(LividState state)
    {
        if (state.Blackout > 0)
        {
            DrawRect(Area, new Color(.02f, .01f, .03f, .95f));
            return;
        }
        foreach (var actor in state.Doubles)
        {
            if (actor.Fake is { Alive: false })
                continue;
            Vector2 origin = Point(actor.X, actor.Y);
            Color glow = ColorOf(actor.Color);
            DrawCircle(origin, 34, new Color(glow, .24f));
            Circle(origin, 34, new Color(glow, .48f), 1);
            const int bodyHeight = 58;
            BossSprites.DrawGlow(this, _bossArt, origin, bodyHeight);
            Art(_bossArt, origin, bodyHeight);
            Art(LividAssets + LividItems[actor.Item] + ".png", origin + Vector2.Down * 44, 30);
        }
    }

    private void DrawMaxor(BossEntity boss, MaxorState state)
    {
        int timer = boss.CurrentSpell?.Timer ?? 0;
        foreach (Shockwave wave in state.Shockwaves)
        {
            float elapsed = (timer - wave.Start) / (float)wave.Duration;
            float radius = Mathf.Lerp((float)wave.StartRadius, (float)wave.EndRadius, elapsed);
            Circle(Point(wave.X, wave.Y), radius, new Color(ColorOf(wave.Color), 1 - elapsed), 2);
        }
        if (state.Phase != MaxorPhase.Spiral)
            Circle(Point(boss.X, boss.Y), 42, Color.Color8(218, 143, 254, 190), 2);
        foreach (var tnt in state.Tnts)
        {
            int left = tnt.Due - timer;
            bool flash = left % 12 < 6;
            Vector2 tntPos = Point(tnt.X, tnt.Y);
            if (_tntTex != null)
            {
                DrawCircle(tntPos, 15f, new Color(1f, flash ? 0.85f : 0.3f, 0.15f, flash ? 0.35f : 0.16f));
                Color tint = flash ? new Color(1.45f, 1.45f, 1.45f, 1f) : Colors.White;
                Art(_tntTex, tntPos, 28f, tint);
            }
            else
            {
                Color color = flash ? Color.Color8(227, 61, 51) : Color.Color8(250, 152, 82);
                var box = new Rect2(Point(tnt.X - 10, tnt.Y - 8), new Vector2(20, 16));
                DrawRect(box, color);
                Text("TNT", Point(tnt.X, tnt.Y + 4), 10, Colors.White);
            }
        }
        if (state.Phase != MaxorPhase.Frenzy)
            return;
        foreach (var crystal in state.Crystals)
        {
            if (crystal.Collected)
                continue;
            Vector2 center = Point(crystal.X, crystal.Y);
            Circle(center, 20, new Color(.6f, .92f, 1, .6f), 1);
            Art("sprites/enemies/stage5/maxor/Nether_Star.png", center, 40);
        }
        Text($"能量水晶 {state.Collected}/{state.Crystals.Length}", new Vector2(288, 625), 15, Color.Color8(170, 238, 255));
    }

    private void DrawStorm(BossEntity boss, StormState state)
    {
        int timer = boss.CurrentSpell?.Timer ?? 0;
        if (state.Phase == StormPhase.Charge)
        {
            float progress = state.Step / 240f;
            DrawRect(new Rect2(40, 10, 496, 8), Color.Color8(30, 40, 60));
            DrawRect(new Rect2(40, 10, 496 * progress, 8), Color.Color8(120, 210, 255));
        }
        for (int i = 0; i < StormState.Pillars.Length; i++)
        {
            var (x, y) = StormState.Pillars[i];
            Vector2 at = Point(x, y);
            Color rim = Color.Color8(155, 226, 255);
            if (!state.Standing[i])
            {
                DrawCircle(at, 12, Color.Color8(28, 31, 40));
                DrawRect(new Rect2(at - new Vector2(3, 14), new Vector2(6, 14)), Color.Color8(46, 50, 60));
                if (state.Phase == StormPhase.Charge && state.Target == i && state.Step is >= 150 and < 176)
                    DrawCircle(at - Vector2.Down * 78, 22, new Color(rim, (176 - state.Step) / 26f));
                continue;
            }
            Vector2 tip = at - Vector2.Down * 78;
            float pulse = .86f + .14f * Mathf.Sin(timer * .2f + (float)x * .05f);
            DrawCircle(at, 34 * pulse, Color.Color8(70, 190, 255, 42));
            Circle(at, 34, new Color(rim, .59f), 2);
            Circle(at, 29, new Color(rim, .35f), 1);

            if (_pillarTileTex != null)
            {
                // 纵向平铺原版石砖柱身
                const float colW = 14f;
                const float segH = 14f;
                for (float yy = tip.Y + 6f; yy < at.Y; yy += segH)
                {
                    float h = Math.Min(segH, at.Y - yy);
                    DrawTextureRect(_pillarTileTex, new Rect2(at.X - colW * 0.5f, yy, colW, h), false);
                }
                DrawRect(new Rect2(at.X - colW * 0.5f, tip.Y + 6f, colW, at.Y - (tip.Y + 6f)),
                    new Color(0.75f, 0.90f, 1f, 0.25f), false, 1f);
            }
            else
            {
                DrawLine(tip - Vector2.Right * 3, at - Vector2.Right * 3, Color.Color8(96, 116, 148), 2);
                DrawLine(tip, at, Color.Color8(170, 195, 225), 3);
                DrawLine(tip + Vector2.Right * 2, at + Vector2.Right * 2, Color.Color8(120, 140, 170), 2);
            }

            if (_pillarCapTex != null)
            {
                float capSize = 18f + 2f * Mathf.Sin(timer * .18f + (float)x * .06f);
                Art(_pillarCapTex, tip, capSize);
            }
            else
            {
                Circle(tip, 9 + 2 * Mathf.Sin(timer * .18f + (float)x * .06f), rim, 2);
                DrawCircle(tip, 4, Color.Color8(225, 248, 255));
            }

            if (state.Phase == StormPhase.Charge && state.Target == i)
            {
                float targetScale = 22f + 2f * Mathf.Sin(timer * 0.25f);
                Vector2 markPos = tip + Vector2.Up * (16f + Mathf.Sin(timer * 0.25f) * 3f);
                if (_stormTargetTex != null)
                {
                    DrawSetTransform(markPos, Mathf.Pi * 0.5f);
                    DrawTextureRect(_stormTargetTex, new Rect2(-targetScale * 0.5f, -targetScale * 0.5f, targetScale, targetScale), false, Color.Color8(255, 117, 82));
                    DrawSetTransform(Vector2.Zero);
                }
                else
                {
                    Text("+", at - new Vector2(0, 82), 22, Color.Color8(255, 117, 82));
                }
            }
        }
        if (state.Phase == StormPhase.Frenzy)
        {
            Circle(Point(boss.X, boss.Y), 33, Color.Color8(255, 90, 70), 2);
            Circle(Point(boss.X, boss.Y), 43, Color.Color8(255, 150, 90), 2);
        }
        else if (boss.Invincible)
        {
            Vector2 origin = Point(boss.X, boss.Y);
            for (int i = 0; i < 10; i++)
            {
                float angle = timer * .055f + i * Mathf.Tau / 10;
                Vector2 tip = origin + Vector2.FromAngle(angle) * 30;
                DrawLine(tip, origin + Vector2.FromAngle(angle + .45f) * 37, Color.Color8(140, 220, 255, 190), 2);
            }
        }
        Warnings(state.Warnings, state.WarningAge, 70);
    }

    private void RefreshStormShade(StormState? storm)
    {
        if (storm?.Phase != StormPhase.Charge)
        {
            if (_stormShade != null)
                _stormShade.Visible = false;
            return;
        }
        if (_stormShade == null)
        {
            var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://resources/shaders/storm_charge.gdshader") };
            _stormShade = new ColorRect
            {
                Material = material,
                ShowBehindParent = true,
                Size = Area.Size,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            AddChild(_stormShade);
        }
        _stormShade.Visible = true;
        var shader = (ShaderMaterial)_stormShade.Material;
        shader.SetShaderParameter("darkness", (60 + 120 * storm.Step / 240f) / 255);
        shader.SetShaderParameter("standing", new Vector4(storm.Standing[0] ? 1 : 0, storm.Standing[1] ? 1 : 0, 1, 1));
    }

    private void DrawTerminal(TerminalState state)
    {
        var frame = new Rect2(40, 40, 496, 590);
        var inside = new Rect2((float)InnerLeft, (float)InnerTop, (float)(InnerRight - InnerLeft), (float)(InnerBottom - InnerTop));
        Color edge = Color.Color8(184, 139, 86, 230);
        DrawRect(frame, edge, false, 3);
        if (!state.CenterOpen)
        {
            DrawRect(inside, Color.Color8(16, 18, 28, 192));
            DrawRect(inside, edge, false, 3);
            DrawLine(Point(40, BarrierY), Point(InnerLeft, BarrierY), Color.Color8(225, 115, 76), 3);
        }
        else
        {
            DrawLine(inside.Position, Point(InnerLeft, DoorTop), edge, 3);
            DrawLine(Point(InnerLeft, DoorBottom), Point(InnerLeft, InnerBottom), edge, 3);
            DrawLine(inside.Position, Point(InnerRight, InnerTop), edge, 3);
            DrawLine(Point(InnerRight, InnerTop), inside.End, edge, 3);
            DrawLine(Point(InnerLeft, InnerBottom), inside.End, edge, 3);
            Circle(new Vector2(288, 335), 29 + state.EnterTimer * .5f, Color.Color8(255, 228, 120), 2);
            Text("中央入口已开启", new Vector2(288, 369), 16, Color.Color8(255, 228, 120));
        }

        for (int i = 0; i < TerminalPositions.Length; i++)
        {
            var (x, y) = TerminalPoint(TerminalPositions[i]);
            bool solved = state.Solved[i];
            Color color = solved ? Color.Color8(114, 244, 152)
                : i == 8 ? Color.Color8(255, 216, 110) : Color.Color8(127, 213, 245);
            Vector2 p = Point(x, y);
            Texture2D? lamp = solved ? _terminalOnTex : _terminalOffTex;
            if (lamp != null)
            {
                DrawCircle(p, 18f, new Color(color, solved ? 0.28f : 0.16f));
                Art(lamp, p, 28f, i == 8 && !solved ? new Color(1.15f, 1.05f, 0.72f) : Colors.White);
                Circle(p, 18f, new Color(color, 0.65f), 1.3f);
            }
            else
            {
                Circle(p, 16, color, 2);
                DrawCircle(p, 5, color);
            }
            string label = TerminalKind(i).ToString().ToUpperInvariant();
            Text(label, Point(x, y - 22), 11, color);
        }
        if (state.Puzzle is { } puzzle)
            DrawPuzzle(puzzle, (float)state.Warning);
    }

    private void DrawPuzzle(TerminalPuzzle puzzle, float warning)
    {
        Rect2 panel = new(puzzle.Left, puzzle.Top, puzzle.Width, puzzle.Height);
        // MC 容器风格斜边外框
        DrawRect(panel.Grow(3f), Color.Color8(22, 22, 28, 245));
        DrawRect(panel, Color.Color8(54, 54, 62, 242));
        DrawLine(panel.Position, new Vector2(panel.End.X, panel.Position.Y), Color.Color8(198, 198, 212), 2f);
        DrawLine(panel.Position, new Vector2(panel.Position.X, panel.End.Y), Color.Color8(198, 198, 212), 2f);
        DrawLine(new Vector2(panel.Position.X, panel.End.Y), panel.End, Color.Color8(28, 28, 36), 2f);
        DrawLine(new Vector2(panel.End.X, panel.Position.Y), panel.End, Color.Color8(28, 28, 36), 2f);
        string label = puzzle.Kind switch
        {
            PuzzleKind.Color => $"选中所有{ColorNames[puzzle.TargetColor]}色",
            PuzzleKind.Order => "按箭头顺序输入方向键",
            PuzzleKind.Panes => "把红色格子全部变绿",
            _ => "旋转箭头，连通绿格与红格",
        };
        Text(label, Point(288, puzzle.Top + 28), 16, Color.Color8(238, 241, 255));

        for (int i = 0; i < puzzle.Cells.Length; i++)
        {
            var (x, y) = puzzle.CellPoint(i);
            Rect2 cell = new(x, y, puzzle.CellSize, puzzle.CellSize);
            bool order = puzzle.Kind == PuzzleKind.Order;
            bool selected = i == (order ? puzzle.Progress : puzzle.Cursor);
            Color fill = puzzle.Kind switch
            {
                PuzzleKind.Color => ColorOf(PuzzleColors[puzzle.Cells[i]]).Darkened(puzzle.Marked[i] ? .58f : 0),
                PuzzleKind.Panes => puzzle.Cells[i] == 1 ? Color.Color8(214, 70, 66) : Color.Color8(90, 205, 110),
                PuzzleKind.Order when i < puzzle.Progress => Color.Color8(36, 104, 76),
                PuzzleKind.Device when i == 0 => Color.Color8(34, 108, 57),
                PuzzleKind.Device when i == puzzle.Cells.Length - 1 => Color.Color8(168, 49, 45),
                PuzzleKind.Device when puzzle.Marked[i] => Color.Color8(60, 107, 122),
                _ => Color.Color8(88, 88, 96),
            };
            // MC 凹槽底与玻璃光泽贴图
            DrawRect(cell.Grow(-1), Color.Color8(38, 38, 44));
            if (_paneLightGrayTex != null)
                DrawTextureRect(_paneLightGrayTex, cell.Grow(-2), false, fill.Lightened(0.28f));
            else
                DrawRect(cell.Grow(-2), fill);
            DrawRect(cell.Grow(-1), selected ? Color.Color8(255, 235, 150) : Color.Color8(146, 146, 162), false, selected ? 3 : 1);
            if (puzzle.ErrorTimer > 0 && puzzle.ErrorCell == i)
                DrawRect(cell.Grow(-2), Color.Color8(255, 62, 62, 150));
            if (order || (puzzle.Kind == PuzzleKind.Device && i != puzzle.Cells.Length - 1))
                Text(Arrows[puzzle.Cells[i]], cell.GetCenter() + new Vector2(0, 8), 22, Colors.White);
        }
        Text(puzzle.Kind == PuzzleKind.Order ? "方向键输入 · Esc 放弃" : "方向键移动 · Z 或点击选择 · Esc 放弃",
            Point(288, panel.End.Y - 47), 13, Colors.White);
        DrawRect(new Rect2(panel.Position.X + 12, panel.End.Y - 22, panel.Size.X - 24, 6), Color.Color8(47, 46, 65));
        DrawRect(new Rect2(panel.Position.X + 12, panel.End.Y - 22, (panel.Size.X - 24) * warning, 6), Color.Color8(250, 104, 66));
    }

    private void DrawFrenzy(Vector2 center, FrenzyState state)
    {
        // 圈沿的亮点对准下一波出生位置，随受击收缩一起移动。
        float radius = (float)state.Radius;
        float charge = state.PulseStep / (float)FrenzyState.PulsePeriod;
        float pulse = 1 - Mathf.Sin(Mathf.Pi * charge);
        _sunCorona ??= CreateSunCorona();
        Vector2 extent = Vector2.One * radius * 1.38f;
        DrawTextureRect(_sunCorona, new Rect2(center - extent, extent * 2), false,
            new Color(1, 1, 1, .35f + .4f * pulse));
        DrawFrenzyWarning(center, state);
        Circle(center, radius, new Color(1, .24f, .04f, .14f + .18f * pulse), 9);
        Circle(center, radius, new Color(1, .52f, .11f, .54f + .36f * pulse), 2);
        for (int i = 0; i < FrenzyState.PulseCount; i++)
        {
            float angle = (float)state.PulseAngle(1) + i * Mathf.Tau / FrenzyState.PulseCount;
            float arc = Mathf.Pi / FrenzyState.PulseCount * Mathf.Lerp(.57f, .15f, charge);
            DrawArc(center, radius, angle - arc, angle + arc, 8,
                new Color(1, .88f, .35f, .36f + .6f * charge), 2 + 3 * charge, true);
        }

        for (int side = -1; side <= 1; side += 2)
            Art(Skull, center + Vector2.Right * 36 * side, 26);
    }

    private void DrawFrenzyWarning(Vector2 center, FrenzyState state)
    {
        if (state.BeamStep >= FrenzyState.WarningFrames)
            return;
        float charge = state.BeamStep / (float)FrenzyState.WarningFrames;
        Color warning = new(.55f, .96f, 1, .38f + .55f * charge);
        for (int i = 0; i < 4; i++)
        {
            var direction = Vector2.FromAngle((float)state.BeamAngle + i * Mathf.Pi / 2);
            DrawDashedLine(center, center + direction * (float)FrenzyState.BeamExtent, warning, 1 + charge, 8);
        }
    }

    private void DrawNuclearSun(Vector2 center, NuclearState nuclear)
    {
        float radius = (float)nuclear.SunRadius;
        if (radius <= 0.5f)
            return;

        _sun ??= CreateSun();
        Vector2 extent = Vector2.One * radius;
        DrawTextureRect(_sun, new Rect2(center - extent, extent * 2), false);
    }

    private sealed partial class NuclearSunGlowLayer : Node2D
    {
        private BossEntity? _boss;

        public NuclearSunGlowLayer()
        {
            Material = new CanvasItemMaterial
            {
                BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
            };
        }

        public void Refresh(BossEntity boss, bool active)
        {
            _boss = boss;
            Visible = active;
            if (active)
                QueueRedraw();
        }

        public override void _Draw()
        {
            if (_boss is not { Alive: true, Stage5Pattern: NuclearState nuclear })
                return;
            float radius = (float)nuclear.SunRadius;
            if (radius <= 0.5f)
                return;

            Vector2 center = Point(_boss.X, _boss.Y);
            float charge = (float)nuclear.Charge;

            _sunCorona ??= CreateSunCorona();
            float coronaRadius = (float)(nuclear.SunRadius * (1.92 - 0.16 * charge + 0.06 * Math.Sin(nuclear.Timer * 0.09)));
            Vector2 coronaExtent = Vector2.One * coronaRadius;
            DrawTextureRect(_sunCorona, new Rect2(center - coronaExtent, coronaExtent * 2), false);

            foreach (var wave in nuclear.Shockwaves)
            {
                float p = Mathf.Clamp((nuclear.Timer - wave.Start) / (float)wave.Duration, 0f, 1f);
                float r = Mathf.Lerp((float)wave.StartR, (float)wave.EndR, 1f - (1f - p) * (1f - p));
                Color c = ColorOf(wave.Color);
                DrawArc(center, r, 0, Mathf.Tau, 48, new Color(c, (1f - p) * 0.35f), 8.0f, true);
                DrawArc(center, r, 0, Mathf.Tau, 48, new Color(c, (1f - p) * 0.85f), 2.5f, true);
            }

            // 12 道炽亮加法日冕光芒
            float baseRayAngle = (float)(nuclear.Timer * 0.009);
            float pulseScale = (float)(nuclear.Pulse * 0.020);
            Color innerRayColor = new(1f, 0.88f, 0.42f, 0.45f + 0.18f * charge);
            Color tipRayColor = new(1f, 0.24f, 0.08f, 0f);
            _rayColors[0] = innerRayColor;
            _rayColors[1] = innerRayColor;
            _rayColors[2] = tipRayColor;
            float innerR = radius * 0.78f;
            for (int i = 0; i < 12; i++)
            {
                float a = baseRayAngle + i * (Mathf.Tau / 12f);
                float halfSpread = i % 2 == 0 ? 0.115f : 0.085f;
                float outer = radius * ((i % 2 == 0 ? 1.66f : 1.38f) + pulseScale
                    + 0.05f * Mathf.Sin(nuclear.Timer * 0.11f + i));
                _rayVerts[0] = center + Vector2.FromAngle(a - halfSpread) * innerR;
                _rayVerts[1] = center + Vector2.FromAngle(a + halfSpread) * innerR;
                _rayVerts[2] = center + Vector2.FromAngle(a) * outer;
                DrawPolygon(_rayVerts, _rayColors);
            }

            // 双重逆向旋转炽亮日冕环
            float innerRingR = radius * (1.03f - 0.05f * charge);
            float outerRingR = radius * (1.16f - 0.07f * charge);
            float innerAngle = (float)(nuclear.Timer * 0.012);
            float outerAngle = -(float)(nuclear.Timer * 0.008);
            Color innerArcColor = new(1f, 0.92f, 0.34f, 0.65f + 0.25f * charge);
            Color outerArcColor = new(1f, 0.30f, 0.18f, 0.50f + 0.22f * charge);
            for (int i = 0; i < 12; i++)
            {
                float a0 = innerAngle + i * (Mathf.Tau / 12f);
                DrawArc(center, innerRingR, a0, a0 + 0.34f, 8, innerArcColor, 2.5f, true);
                float b0 = outerAngle + i * (Mathf.Tau / 12f);
                DrawArc(center, outerRingR, b0, b0 + 0.28f, 8, outerArcColor, 2.0f, true);
            }

            // 中心核爆过曝闪耀（叠加在白核之上，让太阳整体发出强烈光芒）
            _sunCoreFlare ??= CreateSunCoreFlare();
            float flareRadius = (float)(nuclear.SunRadius * (1.22 + 0.04 * Math.Sin(nuclear.Timer * 0.13)));
            Vector2 flareExtent = Vector2.One * flareRadius;
            DrawTextureRect(_sunCoreFlare, new Rect2(center - flareExtent, flareExtent * 2), false);
        }
    }

    private static GradientTexture2D CreateSun() => new()
    {
        Width = 1024,
        Height = 1024,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(.5f, .5f),
        FillTo = new Vector2(1, .5f),
        Gradient = new Gradient
        {
            Offsets = [0, .85f, .91f, .96f, 1],
            Colors =
            [
                new(1f, 1f, 1f, 1f),
                new(1f, 1f, 1f, 1f),
                new(1f, .90f, .24f, .96f),
                new(1f, .20f, .14f, .92f),
                new(1f, .14f, .10f, 0f),
            ],
        },
    };

    private static GradientTexture2D CreateSunCorona() => new()
    {
        Width = 1024,
        Height = 1024,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(.5f, .5f),
        FillTo = new Vector2(1, .5f),
        Gradient = new Gradient
        {
            Offsets = [0f, .46f, .70f, .88f, 1f],
            Colors =
            [
                new(1f, .88f, .32f, .64f),
                new(1f, .54f, .14f, .48f),
                new(1f, .22f, .10f, .28f),
                new(.95f, .12f, .06f, .10f),
                new(.88f, .06f, .04f, 0f),
            ],
        },
    };

    private static GradientTexture2D CreateSunCoreFlare() => new()
    {
        Width = 512,
        Height = 512,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(.5f, .5f),
        FillTo = new Vector2(1, .5f),
        Gradient = new Gradient
        {
            Offsets = [0f, .58f, .82f, 1f],
            Colors =
            [
                new(1f, 1f, .92f, .78f),
                new(1f, .94f, .52f, .54f),
                new(1f, .42f, .14f, .22f),
                new(1f, .20f, .08f, 0f),
            ],
        },
    };

    private static Color ColorOf(BulletColor color) => Color.Color8(color.R, color.G, color.B);
    private static Vector2 Point(double x, double y) => new((float)x, (float)y);
    private void Circle(Vector2 point, float radius, Color color, float width) =>
        DrawArc(point, radius, 0, Mathf.Tau, 48, color, width, true);

    private void Art(string path, Vector2 center, float height) => Art(AssetLibrary.LoadTexture(path), center, height);

    private void Art(Texture2D? texture, Vector2 center, float height, Color? modulate = null)
    {
        if (texture == null)
            return;
        Vector2 size = texture.GetSize() * (height / texture.GetHeight());
        DrawTextureRect(texture, new Rect2(center - size / 2, size), false, modulate ?? Colors.White);
    }

    private void Text(string text, Vector2 center, int size, Color color)
    {
        Font font = FontService.Ui;
        float width = font.GetStringSize(text, fontSize: size).X;
        DrawString(font, center - Vector2.Right * (width / 2), text, fontSize: size, modulate: color);
    }
}
