using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Stage;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game;

/// <summary>
/// 对拍回放器：读 tools/parity_player.py 采到的 JSONL，用同一组输入跑 C# 逻辑，
/// 逐帧比对位置。这是验收 A1（逐帧 ≤0.5px）的执行体。
/// </summary>
public static partial class ParityRunner
{
    private const double Tolerance = 0.5;

    /// <summary>弹幕运动对拍：用 meta 里的初速重建子弹，逐帧喂同一组玩家坐标。</summary>
    public static int RunBullets(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到文件：{path}");
            return 1;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2)
        {
            GD.PrintErr("[Parity] 文件内容不足");
            return 1;
        }

        using JsonDocument meta = JsonDocument.Parse(lines[0]);
        JsonElement root = meta.RootElement;
        double dt = root.TryGetProperty("dt", out JsonElement dtElement) ? dtElement.GetDouble() : 1.0 / 60.0;

        var bullets = new List<BulletEntity>();
        foreach (JsonElement spec in root.GetProperty("bullets").EnumerateArray())
        {
            var b = new BulletEntity(
                spec.GetProperty("id").GetInt32(),
                spec.GetProperty("x").GetDouble(),
                spec.GetProperty("y").GetDouble(),
                spec.GetProperty("vx").GetDouble(),
                spec.GetProperty("vy").GetDouble());

            b.Accel = Num(spec, "accel");
            b.Ax = Num(spec, "ax");
            b.Ay = Num(spec, "ay");
            b.SteerSpeed = Num(spec, "steer_speed");
            b.TurnRate = Num(spec, "turn_rate");
            b.Brake = Num(spec, "brake");
            b.BrakeDelay = (int)Num(spec, "brake_delay");
            b.BrakeFloor = Num(spec, "brake_floor");
            b.AimX = Num(spec, "aim_x");
            b.AimRange = Num(spec, "aim_range");
            b.WobbleAmp = Num(spec, "wobble_amp");
            b.WobbleFreq = Num(spec, "wobble_freq");
            b.WobblePhase = Num(spec, "wobble_phase");
            b.RayLength = Num(spec, "ray_length");
            double lifetime = Num(spec, "lifetime");
            if (lifetime > 0)
                b.Lifetime = (int)lifetime;

            bullets.Add(b);
        }

        int frames = 0;
        double maxPos = 0;
        double maxVel = 0;
        int firstBadFrame = -1;
        double firstBadError = 0;
        int aliveMismatchFrame = -1;

        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
                continue;

            using JsonDocument doc = JsonDocument.Parse(lines[i]);
            JsonElement e = doc.RootElement;
            double px = e.GetProperty("px").GetDouble();
            double py = e.GetProperty("py").GetDouble();

            foreach (BulletEntity bullet in bullets)
            {
                if (bullet.Alive)
                    bullet.Update(dt, px, py);
            }

            var expected = new Dictionary<int, JsonElement>();
            foreach (JsonElement entry in e.GetProperty("b").EnumerateArray())
                expected[entry[0].GetInt32()] = entry;

            int aliveCount = 0;
            foreach (BulletEntity bullet in bullets)
            {
                if (bullet.Alive)
                    aliveCount++;
            }

            if (aliveCount != expected.Count && aliveMismatchFrame < 0)
                aliveMismatchFrame = e.GetProperty("f").GetInt32();

            foreach (BulletEntity bullet in bullets)
            {
                if (!bullet.Alive || !expected.TryGetValue(bullet.Id, out JsonElement want))
                    continue;

                double dx = Math.Abs(bullet.X - want[1].GetDouble());
                double dy = Math.Abs(bullet.Y - want[2].GetDouble());
                double dvx = Math.Abs(bullet.Vx - want[3].GetDouble());
                double dvy = Math.Abs(bullet.Vy - want[4].GetDouble());
                double posErr = Math.Max(dx, dy);
                double velErr = Math.Max(dvx, dvy);
                maxPos = Math.Max(maxPos, posErr);
                maxVel = Math.Max(maxVel, velErr);

                if (posErr > Tolerance && firstBadFrame < 0)
                {
                    firstBadFrame = e.GetProperty("f").GetInt32();
                    firstBadError = posErr;
                }
            }

            frames++;
        }

        GD.Print($"[Parity] 场景 bullet_motion  {frames} 帧  {bullets.Count} 颗弹");
        GD.Print($"[Parity] 位置最大偏差 {maxPos:0.######} px   速度最大偏差 {maxVel:0.######} px/帧");
        if (aliveMismatchFrame >= 0)
            GD.PrintErr($"[Parity] 第 {aliveMismatchFrame} 帧存活数量与源版不一致");

        if (firstBadFrame >= 0 || aliveMismatchFrame >= 0)
        {
            GD.Print($"[Parity] 首次超差：第 {firstBadFrame} 帧（{firstBadError:0.###}px）");
            GD.Print("[Parity] 判定：未通过 A1（弹幕运动）");
            return 3;
        }

        GD.Print("[Parity] 判定：通过（弹幕运动逐帧一致）");
        return 0;
    }

    private static double Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement value) ? value.GetDouble() : 0.0;

    /// <summary>
    /// 自机射击对拍：四台机体各自模拟一段（火力爬坡 + 低速/高速交替），
    /// 逐帧比对场上所有自机弹的位置、速度、伤害、射线长度与贴图参数。
    /// </summary>
    public static int RunPlayerShots(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到文件：{path}");
            return 1;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2)
        {
            GD.PrintErr("[Parity] 文件内容不足");
            return 1;
        }

        using JsonDocument meta = JsonDocument.Parse(lines[0]);
        JsonElement root = meta.RootElement;
        double dt = root.TryGetProperty("dt", out JsonElement dtElement)
            ? dtElement.GetDouble()
            : 1.0 / 60.0;
        int fireEvery = root.TryGetProperty("fire_every", out JsonElement fe)
            ? fe.GetInt32()
            : 4;

        var results = new Dictionary<string, (int Frames, int MaxCount, double PosErr,
                                              double ValueErr, int BadFrame, string Reason)>();
        var order = new List<string>();

        BulletManager? manager = null;
        PlayerShotEmitter? emitter = null;
        string current = string.Empty;

        double maxPos = 0;
        double maxValue = 0;
        int firstBadFrame = -1;
        string firstBadWhy = string.Empty;
        int maxCount = 0;
        int frames = 0;

        void Flush()
        {
            if (manager == null || current.Length == 0)
                return;
            results[current] = (frames, maxCount, maxPos, maxValue, firstBadFrame, firstBadWhy);
        }

        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
                continue;

            using JsonDocument doc = JsonDocument.Parse(lines[i]);
            JsonElement e = doc.RootElement;
            string character = e.GetProperty("c").GetString() ?? string.Empty;

            if (character != current)
            {
                Flush();
                current = character;
                order.Add(character);
                manager = new BulletManager();
                emitter = new PlayerShotEmitter(PlayerShotSpec.Get(character));
                maxPos = 0;
                maxValue = 0;
                firstBadFrame = -1;
                firstBadWhy = string.Empty;
                maxCount = 0;
                frames = 0;
            }

            int frame = e.GetProperty("f").GetInt32();
            double px = e.GetProperty("px").GetDouble();
            double py = e.GetProperty("py").GetDouble();

            var ctx = new PlayerShotContext
            {
                PlayerX = px,
                PlayerY = py,
                Power = e.GetProperty("power").GetInt32(),
                Focused = e.GetProperty("focused").GetBoolean(),
            };

            manager!.Update(dt, px, py);
            manager.Compact();
            emitter!.TickCadence();
            if (frame % fireEvery == 0)
                emitter.Fire(manager, ctx);

            JsonElement want = e.GetProperty("b");
            int wantCount = e.GetProperty("n").GetInt32();
            maxCount = Math.Max(maxCount, wantCount);

            if (firstBadFrame < 0 && manager.PlayerBullets.Count != wantCount)
            {
                firstBadFrame = frame;
                firstBadWhy = $"弹数 {manager.PlayerBullets.Count} != {wantCount}";
            }

            int pairs = Math.Min(manager.PlayerBullets.Count, want.GetArrayLength());
            for (int k = 0; k < pairs; k++)
            {
                BulletEntity b = manager.PlayerBullets[k];
                JsonElement row = want[k];

                double posErr = Math.Max(Math.Abs(b.X - row[0].GetDouble()),
                                         Math.Abs(b.Y - row[1].GetDouble()));
                maxPos = Math.Max(maxPos, posErr);

                double[] got =
                {
                    b.Vx, b.Vy, b.Damage, b.RayLength, b.Lifetime,
                    b.Pierce ? 1 : 0, b.Homing ? 1 : 0, b.AimX,
                };
                double valueErr = 0;
                for (int n = 0; n < got.Length; n++)
                {
                    double wantValue = n switch
                    {
                        0 => row[2].GetDouble(),
                        1 => row[3].GetDouble(),
                        2 => row[4].GetDouble(),
                        3 => row[5].GetDouble(),
                        4 => row[6].GetInt32(),
                        5 => row[7].GetInt32(),
                        6 => row[8].GetInt32(),
                        _ => row[9].GetDouble(),
                    };
                    valueErr = Math.Max(valueErr, Math.Abs(got[n] - wantValue));
                }

                maxValue = Math.Max(maxValue, valueErr);

                string wantSprite = row[11].GetString() ?? string.Empty;
                bool spriteMismatch = b.SpriteSize != row[10].GetInt32() ||
                                      !string.Equals(b.SpritePath ?? string.Empty, wantSprite,
                                                     StringComparison.Ordinal);
                if (spriteMismatch && firstBadFrame < 0)
                {
                    firstBadFrame = frame;
                    firstBadWhy = $"贴图 {b.SpritePath ?? "(默认)"}/{b.SpriteSize} " +
                                  $"!= {wantSprite}/{row[10].GetInt32()}";
                }

                if (posErr > Tolerance && firstBadFrame < 0)
                {
                    firstBadFrame = frame;
                    firstBadWhy = $"位置偏差 {posErr:0.###}px";
                }

                if (valueErr > 1e-6 && firstBadFrame < 0)
                {
                    firstBadFrame = frame;
                    firstBadWhy = $"数值偏差 {valueErr:0.######}";
                }
            }

            frames++;
        }

        Flush();

        bool ok = true;
        foreach (string key in order)
        {
            (int charFrames, int charMax, double posErr, double valueErr,
             int badFrame, string reason) = results[key];
            GD.Print($"[Parity] {key,-13} {charFrames,3} 帧  同屏最多 {charMax,3} 发  " +
                     $"位置 {posErr:0.######} px  数值 {valueErr:0.######}");
            if (badFrame >= 0)
            {
                GD.PrintErr($"[Parity] {key} 第 {badFrame} 帧不一致：{reason}");
                ok = false;
            }
        }

        if (!ok)
        {
            GD.Print("[Parity] 判定：未通过（自机射击）");
            return 3;
        }

        GD.Print("[Parity] 判定：通过（四机体自机弹逐帧一致）");
        return 0;
    }

    private static bool Has(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement value) && value.ValueKind != JsonValueKind.Null;

    private static bool Flag(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    private static BulletKind KindOf(JsonElement e, string name, BulletKind fallback) =>
        e.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? KindByName(value.GetString()!, fallback)
            : fallback;

    private static BulletKind KindByName(string name, BulletKind fallback) => name switch
    {
        "circle" => BulletKind.Circle,
        "dot" => BulletKind.Dot,
        "rice" => BulletKind.Rice,
        "arrow" => BulletKind.Arrow,
        "big" => BulletKind.Big,
        "big_orb" => BulletKind.BigOrb,
        "knife" => BulletKind.Knife,
        "beam" => BulletKind.Beam,
        "laser" => BulletKind.Laser,
        _ => fallback,
    };

    /// <summary>
    /// 特殊行为对拍：分裂 / 持续发射 / 公转 / 飞行激光 / 到期自爆。
    /// 与 RunBullets 的差别是走完整 BulletManager（含列表压缩与新弹延迟一帧的时序）。
    /// </summary>
    public static int RunBehaviors(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到文件：{path}");
            return 1;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2)
        {
            GD.PrintErr("[Parity] 文件内容不足");
            return 1;
        }

        using JsonDocument meta = JsonDocument.Parse(lines[0]);
        JsonElement root = meta.RootElement;
        double dt = root.TryGetProperty("dt", out JsonElement dtElement)
            ? dtElement.GetDouble()
            : 1.0 / 60.0;

        // 消弹时长带全局序号（20 + rank%3），两侧都从 0 起算才能对上
        BulletEntity.ResetCancelSerial();

        var manager = new BulletManager();
        int seedCount = 0;

        foreach (JsonElement seed in root.GetProperty("seeds").EnumerateArray())
        {
            seedCount++;

            if (seed.TryGetProperty("laser", out JsonElement laser))
            {
                double laserSpeed = Has(laser, "speed") ? Num(laser, "speed") : 6.0;
                double laserRadius = Has(laser, "radius") ? Num(laser, "radius") : 3.0;
                BulletEntity l = BulletEntity.CreateTravelingLaser(
                    laser.GetProperty("x").GetDouble(),
                    laser.GetProperty("y").GetDouble(),
                    laser.GetProperty("angle").GetDouble(),
                    laserSpeed, laserRadius);
                manager.AddEnemyBullet(l);
                continue;
            }

            var b = new BulletEntity(
                seed.GetProperty("x").GetDouble(),
                seed.GetProperty("y").GetDouble(),
                seed.GetProperty("vx").GetDouble(),
                seed.GetProperty("vy").GetDouble());

            double lifetime = Num(seed, "lifetime");
            if (lifetime > 0)
                b.Lifetime = (int)lifetime;
            b.ExplodeOnExpire = Flag(seed, "explode_on_expire");

            if (seed.TryGetProperty("split", out JsonElement split))
            {
                // 先取源版默认值（count 5 / spread 0.35 / speed 2.4 / rice / 2.5），再按存在的键覆盖
                var spec = new SplitSpec
                {
                    Timer = (int)Num(split, "timer"),
                    Aimed = Flag(split, "aimed"),
                    Ring = Flag(split, "ring"),
                    Stream = Flag(split, "stream"),
                };
                if (Has(split, "count"))
                    spec.Count = (int)Num(split, "count");
                if (Has(split, "spread"))
                    spec.Spread = Num(split, "spread");
                if (Has(split, "speed"))
                    spec.Speed = Num(split, "speed");
                if (Has(split, "radius"))
                    spec.Radius = Num(split, "radius");
                if (Has(split, "type"))
                    spec.Kind = KindOf(split, "type", BulletKind.Rice);
                if (Has(split, "core_radius"))
                    spec.CoreRadius = Num(split, "core_radius");
                if (Has(split, "duration"))
                    spec.StreamDuration = Num(split, "duration");
                if (Has(split, "base_angle"))
                    spec.BaseAngle = Num(split, "base_angle");
                if (Has(split, "interval"))
                    spec.EmitInterval = (int)Num(split, "interval");
                if (Has(split, "angle_step"))
                    spec.EmitAngleStep = Num(split, "angle_step");
                if (Has(split, "child_accel"))
                    spec.EmitChildAccel = Num(split, "child_accel");
                if (Has(split, "child_lifetime"))
                    spec.EmitChildLifetime = (int)Num(split, "child_lifetime");
                b.Split = spec;
            }

            if (seed.TryGetProperty("emit", out JsonElement emit))
            {
                var spec = new EmitSpec();
                if (Has(emit, "duration"))
                    spec.Duration = (int)Num(emit, "duration");
                if (Has(emit, "interval"))
                    spec.Interval = (int)Num(emit, "interval");
                if (Has(emit, "count"))
                    spec.Count = (int)Num(emit, "count");
                if (Has(emit, "angle_step"))
                    spec.AngleStep = Num(emit, "angle_step");
                if (Has(emit, "downward"))
                    spec.Downward = Flag(emit, "downward");
                if (Has(emit, "sweep_amp"))
                    spec.SweepAmp = Num(emit, "sweep_amp");
                if (Has(emit, "sweep_speed"))
                    spec.SweepSpeed = Num(emit, "sweep_speed");
                if (Has(emit, "group_count"))
                    spec.GroupCount = (int)Num(emit, "group_count");
                if (Has(emit, "group_spread"))
                    spec.GroupSpread = Num(emit, "group_spread");
                if (Has(emit, "base_angle"))
                    spec.BaseAngle = Num(emit, "base_angle");
                if (Has(emit, "speed"))
                    spec.Speed = Num(emit, "speed");
                if (Has(emit, "type"))
                    spec.Kind = KindOf(emit, "type", BulletKind.Knife);
                if (Has(emit, "radius"))
                    spec.Radius = Num(emit, "radius");
                if (Has(emit, "child_accel"))
                    spec.ChildAccel = Num(emit, "child_accel");
                if (Has(emit, "child_lifetime"))
                    spec.ChildLifetime = (int)Num(emit, "child_lifetime");
                if (Has(emit, "child_wobble_amp"))
                    spec.ChildWobbleAmp = Num(emit, "child_wobble_amp");
                if (Has(emit, "child_wobble_freq"))
                    spec.ChildWobbleFreq = Num(emit, "child_wobble_freq");
                b.Emit = spec;
            }

            if (seed.TryGetProperty("orbit", out JsonElement orbit))
            {
                JsonElement center = orbit.GetProperty("center");
                b.Orbiting = true;
                b.OrbitCenterX = center[0].GetDouble();
                b.OrbitCenterY = center[1].GetDouble();
                b.OrbitRadius = Num(orbit, "radius");
                b.OrbitAngle = Num(orbit, "angle");
                b.OrbitSpeed = Num(orbit, "speed");
                b.OrbitGrow = Num(orbit, "grow");
                b.OrbitBreak = Num(orbit, "break");
                b.OrbitBreakSpeed = Num(orbit, "break_speed");
                b.OrbitBreakInField = Flag(orbit, "in_field");
            }

            manager.AddEnemyBullet(b);
        }

        int frames = 0;
        double maxPos = 0;
        double maxVel = 0;
        int firstBadFrame = -1;
        double firstBadError = 0;
        int firstCountFrame = -1;
        int firstCountDelta = 0;
        int firstCancelFrame = -1;

        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
                continue;

            using JsonDocument doc = JsonDocument.Parse(lines[i]);
            JsonElement e = doc.RootElement;
            int frame = e.GetProperty("f").GetInt32();
            double px = e.GetProperty("px").GetDouble();
            double py = e.GetProperty("py").GetDouble();

            manager.Update(dt, px, py);
            manager.Compact();

            JsonElement want = e.GetProperty("b");
            int wantCount = e.GetProperty("n").GetInt32();

            if (firstCountFrame < 0 && manager.EnemyBullets.Count != wantCount)
            {
                firstCountFrame = frame;
                firstCountDelta = manager.EnemyBullets.Count - wantCount;
            }

            int pairs = Math.Min(manager.EnemyBullets.Count, want.GetArrayLength());
            for (int k = 0; k < pairs; k++)
            {
                BulletEntity b = manager.EnemyBullets[k];
                JsonElement row = want[k];

                double posErr = Math.Max(Math.Abs(b.X - row[0].GetDouble()),
                                         Math.Abs(b.Y - row[1].GetDouble()));
                double velErr = Math.Max(Math.Abs(b.Vx - row[2].GetDouble()),
                                         Math.Abs(b.Vy - row[3].GetDouble()));
                maxPos = Math.Max(maxPos, posErr);
                maxVel = Math.Max(maxVel, velErr);

                if (posErr > Tolerance && firstBadFrame < 0)
                {
                    firstBadFrame = frame;
                    firstBadError = posErr;
                }

                if (firstCancelFrame < 0 && b.CancelTimer != row[5].GetInt32())
                    firstCancelFrame = frame;
            }

            frames++;
        }

        GD.Print($"[Parity] 场景 bullet_behaviors  {frames} 帧  {seedCount} 条种子  " +
                 $"终场 {manager.EnemyBullets.Count} 颗");
        GD.Print($"[Parity] 位置最大偏差 {maxPos:0.######} px   速度最大偏差 {maxVel:0.######} px/帧");

        bool ok = true;
        if (firstCountFrame >= 0)
        {
            GD.PrintErr($"[Parity] 第 {firstCountFrame} 帧场上弹数不一致（差 {firstCountDelta:+0;-0}）");
            ok = false;
        }

        if (firstBadFrame >= 0)
        {
            GD.PrintErr($"[Parity] 第 {firstBadFrame} 帧首次超过 {Tolerance}px（{firstBadError:0.###}px）");
            ok = false;
        }

        if (firstCancelFrame >= 0)
        {
            GD.PrintErr($"[Parity] 第 {firstCancelFrame} 帧消弹计时不一致");
            ok = false;
        }

        if (!ok)
        {
            GD.Print("[Parity] 判定：未通过（特殊行为弹）");
            return 3;
        }

        GD.Print("[Parity] 判定：通过（分裂 / 发射器 / 公转 / 激光 / 消弹逐帧一致）");
        return 0;
    }

    public static int RunPlayer(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到文件：{path}");
            return 1;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2)
        {
            GD.PrintErr("[Parity] 文件内容不足");
            return 1;
        }

        using JsonDocument meta = JsonDocument.Parse(lines[0]);
        JsonElement root = meta.RootElement;
        if (root.GetProperty("kind").GetString() != "meta")
        {
            GD.PrintErr("[Parity] 首行不是 meta");
            return 1;
        }

        JsonElement start = root.GetProperty("start");
        var player = new PlayerState(start[0].GetDouble(), start[1].GetDouble());

        int frames = 0;
        double maxDx = 0;
        double maxDy = 0;
        int firstBadFrame = -1;
        double firstBadError = 0;
        var samples = new List<string>();

        for (int i = 1; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.Length == 0)
                continue;

            using JsonDocument doc = JsonDocument.Parse(line);
            JsonElement e = doc.RootElement;

            string keys = e.GetProperty("k").GetString() ?? string.Empty;
            bool focus = e.GetProperty("s").GetBoolean();

            player.HandleInput(new PlayerInput
            {
                Left = keys.Contains('L'),
                Right = keys.Contains('R'),
                Up = keys.Contains('U'),
                Down = keys.Contains('D'),
                Focus = focus,
            });
            player.Step();

            double dx = Math.Abs(player.X - e.GetProperty("x").GetDouble());
            double dy = Math.Abs(player.Y - e.GetProperty("y").GetDouble());
            maxDx = Math.Max(maxDx, dx);
            maxDy = Math.Max(maxDy, dy);

            double err = Math.Max(dx, dy);
            if (err > Tolerance && firstBadFrame < 0)
            {
                firstBadFrame = e.GetProperty("f").GetInt32();
                firstBadError = err;
            }

            if (frames < 3 && samples.Count < 3)
                samples.Add($"f{e.GetProperty("f").GetInt32()} 源({e.GetProperty("x").GetDouble():0.###},{e.GetProperty("y").GetDouble():0.###}) " +
                            $"本({player.X:0.###},{player.Y:0.###})");

            frames++;
        }

        GD.Print($"[Parity] 场景 player_move  {frames} 帧");
        GD.Print($"[Parity] 位置最大偏差 dx={maxDx:0.######} px  dy={maxDy:0.######} px");
        foreach (string sample in samples)
            GD.Print($"         {sample}");

        if (firstBadFrame >= 0)
        {
            GD.PrintErr($"[Parity] 第 {firstBadFrame} 帧首次超过 {Tolerance}px（{firstBadError:0.###}px）");
            GD.Print("[Parity] 判定：未通过 A1");
            return 3;
        }

        GD.Print($"[Parity] 判定：通过 A1（逐帧 ≤{Tolerance}px）");
        return 0;
    }

    // ==================== C3 碰撞 ====================

    /// <summary>对拍用的目标桩：判定盒与血量全部来自参考数据，判定照样走 CollisionMath。</summary>
    private sealed class ParityTarget : TouhouTransfered.Core.Combat.ICombatTarget
    {
        public double X;
        public double Y;
        public double Rx;
        public double Ry;
        public double Hp;
        public bool Ellipse;

        public bool Alive => Hp > 0.0;

        public TouhouTransfered.Core.Combat.Hitbox Hitbox
            => new(X, Y, Rx, Ry);

        public bool CollidesWithBullet(double bx, double by, double br)
            => Ellipse
                ? TouhouTransfered.Core.Collision.CollisionMath.CircleEllipse(bx, by, br, X, Y, Rx, Ry)
                : TouhouTransfered.Core.Collision.CollisionMath.CircleCircle(bx, by, br, X, Y, Rx);

        public bool TakeDamage(double amount, TouhouTransfered.Core.Combat.DamageSource source)
        {
            Hp -= amount;
            return Hp <= 0.0;
        }
    }

    /// <summary>
    /// 碰撞结算对拍：回放源版逐帧的生成序列，比较**碰撞事件序列**与目标血量。
    ///
    /// 事件顺序是这套逻辑的核心（先打敌人再判自机受伤、擦弹只在低速、
    /// 穿透弹同一目标只结算一次），所以这里比的是有序序列而不是集合。
    /// </summary>
    public static int RunCollision(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到文件：{path}");
            return 1;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2)
        {
            GD.PrintErr("[Parity] 文件内容不足");
            return 1;
        }

        using JsonDocument meta = JsonDocument.Parse(lines[0]);
        JsonElement root = meta.RootElement;
        double dt = root.TryGetProperty("dt", out JsonElement dtElement)
            ? dtElement.GetDouble()
            : 1.0 / 60.0;

        var targets = new List<ParityTarget>();
        foreach (JsonElement t in root.GetProperty("targets").EnumerateArray())
        {
            targets.Add(new ParityTarget
            {
                X = t.GetProperty("x").GetDouble(),
                Y = t.GetProperty("y").GetDouble(),
                Rx = t.GetProperty("rx").GetDouble(),
                Ry = t.GetProperty("ry").GetDouble(),
                Hp = t.GetProperty("hp").GetDouble(),
                Ellipse = t.TryGetProperty("ellipse", out JsonElement el) && el.GetBoolean(),
            });
        }

        double[] mults = new double[targets.Count];
        int mi = 0;
        foreach (JsonElement m in root.GetProperty("mults").EnumerateArray())
        {
            if (mi < mults.Length)
                mults[mi++] = m.GetDouble();
        }

        var manager = new BulletManager();
        var player = new PlayerState(288.0, 540.0);
        var system = new TouhouTransfered.Core.Combat.CollisionSystem();

        var expected = new List<(string Kind, int BulletId, int Target, double Value)>();
        var actual = new List<(string Kind, int BulletId, int Target, double Value)>();

        int badFrame = -1;
        string badWhy = string.Empty;
        int totalEvents = 0;
        int totalSpawns = 0;
        int frames = 0;
        double maxHpError = 0.0;
        var kindCount = new Dictionary<string, int>();

        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                continue;

            using JsonDocument doc = JsonDocument.Parse(lines[i]);
            JsonElement row = doc.RootElement;
            int frame = row.GetProperty("f").GetInt32();
            double px = row.GetProperty("px").GetDouble();
            double py = row.GetProperty("py").GetDouble();
            bool focused = row.GetProperty("focused").GetBoolean();

            player.X = px;
            player.Y = py;
            player.HandleInput(new PlayerInput { Focus = focused });
            player.Step();

            manager.Update(dt, px, py);

            foreach (JsonElement s in row.GetProperty("spawn").EnumerateArray())
            {
                bool isPlayer = string.Equals(s[0].GetString(), "p", StringComparison.Ordinal);
                BulletKind kind = KindByName(s[5].GetString() ?? "circle", BulletKind.Circle);
                var b = new BulletEntity(s[1].GetDouble(), s[2].GetDouble(),
                                         s[3].GetDouble(), s[4].GetDouble())
                {
                    Kind = kind,
                    Radius = s[6].GetDouble(),
                    CollisionRadius = s[7].GetDouble(),
                    Damage = s[8].GetDouble(),
                    Pierce = s[9].GetInt32() != 0,
                    Lifetime = s[11].GetInt32(),
                };

                if (kind == BulletKind.Laser)
                {
                    b.LaserHalfLength = s[10].GetDouble();
                    b.LaserExitDistance = s[12].GetDouble();
                    b.IgnoreOffscreen = true;
                }
                else
                {
                    b.RayLength = s[10].GetDouble();
                    b.ClearRadiusOnHit = s[12].GetDouble();
                }

                if (isPlayer)
                    manager.AddPlayerBullet(b);
                else
                    manager.AddEnemyBullet(b);
                totalSpawns++;
            }

            // --- 结算（顺序必须与源版一致）---
            system.Frame = frame;
            system.ClearEvents();
            system.ResolvePlayerBullets(manager, targets,
                t => mults[targets.IndexOf((ParityTarget)t)]);
            if (system.ResolvePlayerHit(manager, player) != null)
                player.Hit();
            system.ResolveGraze(manager, player);

            // --- 比对 ---
            expected.Clear();
            foreach (JsonElement e in row.GetProperty("ev").EnumerateArray())
            {
                string kind = e[0].GetString() ?? string.Empty;
                expected.Add((kind, e[1].GetInt32(), e[2].GetInt32(), e[3].GetDouble()));
            }

            actual.Clear();
            foreach (TouhouTransfered.Core.Combat.CollisionEvent ev in system.Events)
            {
                string name = ev.Kind switch
                {
                    TouhouTransfered.Core.Combat.CollisionEventKind.BulletHit => "hit",
                    TouhouTransfered.Core.Combat.CollisionEventKind.EnemyDamaged => "dmg",
                    TouhouTransfered.Core.Combat.CollisionEventKind.EnemyKilled => "kill",
                    TouhouTransfered.Core.Combat.CollisionEventKind.PlayerHit => "phit",
                    TouhouTransfered.Core.Combat.CollisionEventKind.Graze => "graze",
                    _ => "?",
                };
                actual.Add((name, ev.BulletId, ev.TargetIndex, ev.Value));
                kindCount.TryGetValue(name, out int n);
                kindCount[name] = n + 1;
            }

            totalEvents += expected.Count;

            if (badFrame < 0)
            {
                if (expected.Count != actual.Count)
                {
                    badFrame = frame;
                    badWhy = $"事件数 {actual.Count} != {expected.Count}" +
                             FirstDiff(expected, actual);
                }
                else
                {
                    for (int k = 0; k < expected.Count; k++)
                    {
                        if (expected[k].Kind != actual[k].Kind ||
                            expected[k].BulletId != actual[k].BulletId ||
                            expected[k].Target != actual[k].Target ||
                            Math.Abs(expected[k].Value - actual[k].Value) > 1e-6)
                        {
                            badFrame = frame;
                            badWhy = $"第 {k} 条事件 源({Fmt(expected[k])}) 本({Fmt(actual[k])})";
                            break;
                        }
                    }
                }
            }

            // 血量：源版每帧导出一份（死亡记 0）
            if (row.TryGetProperty("hp", out JsonElement hpRow))
            {
                int ti = 0;
                foreach (JsonElement hv in hpRow.EnumerateArray())
                {
                    if (ti < targets.Count)
                    {
                        double mine = Math.Max(0.0, targets[ti].Hp);
                        maxHpError = Math.Max(maxHpError, Math.Abs(mine - hv.GetDouble()));
                        ti++;
                    }
                }
            }

            // 源版同帧清掉死亡弹
            manager.Compact();
            frames++;
        }

        GD.Print($"[Parity] 场景 collision  {frames} 帧  生成 {totalSpawns} 发  事件 {totalEvents} 条");
        var parts = new List<string>();
        foreach (KeyValuePair<string, int> kv in kindCount)
            parts.Add($"{kv.Key}={kv.Value}");
        GD.Print($"[Parity] 事件构成 {string.Join(" ", parts)}   血量最大偏差 {maxHpError:0.######}");

        if (badFrame >= 0)
        {
            GD.PrintErr($"[Parity] 第 {badFrame} 帧不一致：{badWhy}");
            GD.Print("[Parity] 判定：未通过 C3");
            return 3;
        }

        if (maxHpError > 1e-6)
        {
            GD.PrintErr($"[Parity] 血量偏差 {maxHpError:0.######} 超过 1e-6");
            GD.Print("[Parity] 判定：未通过 C3");
            return 3;
        }

        GD.Print("[Parity] 判定：通过 C3（事件序列与血量逐帧一致）");
        return 0;
    }

    private static string Fmt((string Kind, int BulletId, int Target, double Value) e)
        => $"{e.Kind} b{e.BulletId} t{e.Target} {e.Value:0.####}";

    private static string FirstDiff(List<(string Kind, int BulletId, int Target, double Value)> expected,
                                    List<(string Kind, int BulletId, int Target, double Value)> actual)
    {
        int n = Math.Min(expected.Count, actual.Count);
        for (int i = 0; i < n; i++)
        {
            if (expected[i].Kind != actual[i].Kind || expected[i].BulletId != actual[i].BulletId)
                return $"；首差 #{i} 源({Fmt(expected[i])}) 本({Fmt(actual[i])})";
        }

        return expected.Count > n ? $"；本少了 #{n} 起的 {Fmt(expected[n])}"
                                  : string.Empty;
    }

    // ================================================================ C4 敌机

    /// <summary>
    /// C4 对拍：五个兵种的入场/移动/下潜/射击，加上顺序波次与时间轴波次的推进。
    /// 逐帧比对「在场敌人（位置/血量/存活/入场完成/下潜阶段）」+ 该帧新生成的敌弹参数。
    /// </summary>
    public static int RunEnemies(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到文件：{path}");
            return 1;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2)
        {
            GD.PrintErr("[Parity] 文件内容不足");
            return 1;
        }

        using JsonDocument meta = JsonDocument.Parse(lines[0]);
        JsonElement root = meta.RootElement;
        int frames = root.GetProperty("frames").GetInt32();

        var manager = new EnemyManager();
        var byId = new Dictionary<int, EnemyEntity>();

        foreach (JsonElement wave in root.GetProperty("waves").EnumerateArray())
        {
            var list = new List<EnemyEntity>();
            foreach (JsonElement seed in wave.GetProperty("enemies").EnumerateArray())
                list.Add(BuildEnemy(seed, byId));
            manager.AddWave(new EnemyWave(list, (int)Num(wave, "delay")));
        }

        foreach (JsonElement wave in root.GetProperty("timed").EnumerateArray())
        {
            var list = new List<EnemyEntity>();
            foreach (JsonElement seed in wave.GetProperty("enemies").EnumerateArray())
                list.Add(BuildEnemy(seed, byId));
            manager.AddTimedWave((int)Num(wave, "t"), new EnemyWave(list));
        }

        var kill = new Dictionary<int, int>();
        foreach (JsonElement pair in root.GetProperty("kill").EnumerateArray())
            kill[pair[0].GetInt32()] = pair[1].GetInt32();

        var player = new (double X, double Y)[frames];
        int pi = 0;
        foreach (JsonElement pos in root.GetProperty("player").EnumerateArray())
        {
            if (pi >= frames)
                break;
            player[pi++] = (pos[0].GetDouble(), pos[1].GetDouble());
        }

        var bullets = new BulletManager();
        double dt = 1.0 / 60.0;
        int seen = 0;
        double worstEnemy = 0.0;
        double worstBullet = 0.0;
        int firstBadFrame = -1;
        string firstBadWhy = string.Empty;

        for (int row = 0; row < lines.Length - 1 && row < frames; row++)
        {
            JsonElement record = JsonDocument.Parse(lines[row + 1]).RootElement;
            int frame = record.GetProperty("f").GetInt32();

            foreach ((int id, int at) in kill)
            {
                if (frame == at && byId.TryGetValue(id, out EnemyEntity? victim))
                    victim.TakeDamage(1e9);
            }

            manager.Update(dt, bullets, player[row].X, player[row].Y);

            JsonElement expected = record.GetProperty("e");
            if (expected.GetArrayLength() != manager.ActiveEnemies.Count)
            {
                if (firstBadFrame < 0)
                {
                    firstBadFrame = frame;
                    firstBadWhy = $"在场数量 {manager.ActiveEnemies.Count} != 源 {expected.GetArrayLength()}";
                }
            }
            else
            {
                for (int i = 0; i < expected.GetArrayLength(); i++)
                {
                    JsonElement e = expected[i];
                    EnemyEntity actual = manager.ActiveEnemies[i];
                    double dx = Math.Abs(actual.X - e[1].GetDouble());
                    double dy = Math.Abs(actual.Y - e[2].GetDouble());
                    double dh = Math.Abs(actual.Hp - e[3].GetDouble());
                    double worst = Math.Max(Math.Max(dx, dy), dh);
                    if (worst > worstEnemy)
                        worstEnemy = worst;

                    bool sameAlive = actual.Alive == (e[4].GetInt32() == 1);
                    bool sameEntry = actual.EntryDone == (e[6].GetInt32() == 1);
                    bool samePhase = PhaseName(actual.Phase) == e[7].GetString();
                    bool sameAge = actual.Age == e[5].GetInt32();
                    if ((!sameAlive || !sameEntry || !samePhase || !sameAge || worst > 1e-6)
                        && firstBadFrame < 0)
                    {
                        firstBadFrame = frame;
                        firstBadWhy = $"敌人 #{actual.Id} 位置 ({actual.X:0.######},{actual.Y:0.######})" +
                                      $" vs 源 ({e[1]},{e[2]})；血量 {actual.Hp:0.##}/{e[3]}；" +
                                      $"存活 {actual.Alive}/{e[4]}；入场 {actual.EntryDone}/{e[6]}；" +
                                      $"阶段 {PhaseName(actual.Phase)}/{e[7]}；帧 {actual.Age}/{e[5]}";
                    }
                }
            }

            JsonElement spawn = record.GetProperty("s");
            int fresh = bullets.EnemyBullets.Count - seen;
            if (fresh != spawn.GetArrayLength())
            {
                if (firstBadFrame < 0)
                {
                    firstBadFrame = frame;
                    firstBadWhy = $"新弹数 {fresh} != 源 {spawn.GetArrayLength()}";
                }
            }
            else
            {
                for (int i = 0; i < fresh; i++)
                {
                    JsonElement b = spawn[i];
                    BulletEntity actual = bullets.EnemyBullets[seen + i];
                    double worst = Math.Max(
                        Math.Max(Math.Abs(actual.X - b[0].GetDouble()), Math.Abs(actual.Y - b[1].GetDouble())),
                        Math.Max(Math.Abs(actual.Vx - b[2].GetDouble()), Math.Abs(actual.Vy - b[3].GetDouble())));
                    // 源版记录的是生成半径 `radius`，对应 C# 的 ScaledRadius（不是 visual_radius）
                    worst = Math.Max(worst, Math.Abs(actual.ScaledRadius - b[5].GetDouble()));
                    worst = Math.Max(worst, Math.Abs(actual.TurnRate - b[6].GetDouble()));
                    worst = Math.Max(worst, Math.Abs(actual.Brake - b[7].GetDouble()));
                    if (worst > worstBullet)
                        worstBullet = worst;

                    bool sameKind = KindName(actual.Kind) == b[4].GetString();
                    bool sameOwner = actual.OwnerId == b[8].GetInt32();
                    if ((!sameKind || !sameOwner || worst > 1e-6) && firstBadFrame < 0)
                    {
                        firstBadFrame = frame;
                        firstBadWhy = $"新弹 #{i} ({actual.X:0.###},{actual.Y:0.###}) v({actual.Vx:0.###},{actual.Vy:0.###})" +
                                      $" {KindName(actual.Kind)}/{b[4]} r{actual.ScaledRadius}/{b[5]}" +
                                      $" owner {actual.OwnerId}/{b[8]}";
                    }
                }
            }

            seen = bullets.EnemyBullets.Count;
        }

        if (firstBadFrame >= 0)
        {
            GD.PrintErr($"[Parity] 第 {firstBadFrame} 帧出错：{firstBadWhy}");
            GD.Print("[Parity] 判定：未通过 C4");
            return 3;
        }

        GD.Print($"[Parity] 敌人位置/血量最大偏差 {worstEnemy:0.######}px，弹参数最大偏差 {worstBullet:0.######}");
        GD.Print($"[Parity] 共 {frames} 帧 × {manager.ActiveEnemies.Count} 在场，{seen} 发敌弹");
        GD.Print("[Parity] 判定：通过 C4（兵种与波次逐帧一致）");
        return 0;
    }

    private static EnemyEntity BuildEnemy(JsonElement seed, Dictionary<int, EnemyEntity> byId)
    {
        string kind = seed.GetProperty("c").GetString() ?? "fairy";
        double x = Num(seed, "x");
        double y = Num(seed, "y");

        EnemyEntity enemy = kind switch
        {
            "volley" => new FairyVolleyEnemy(
                x, y,
                (int)Num(seed, "ix"),
                (int)Num(seed, "stagger"),
                0,
                seed.GetProperty("side").GetString(),
                (int)Num(seed, "ways"),
                Num(seed, "spread"),
                (int)Num(seed, "interval")),
            "spirit" => new SpiritEnemy(x, y, MoveByName(seed, "move")),
            "guard" => new GuardEnemy(x, y, (int)Num(seed, "tier")),
            "caster" => new GraveCasterEnemy(x, y, Num(seed, "deploy_y"), (int)Num(seed, "rings")),
            _ => new FairyEnemy(x, y, MoveByName(seed, "move")),
        };

        // 侧入齐射的首弹延迟是「绝对帧数」，构造后直接覆盖，避免重复叠加 idx*stagger
        if (seed.TryGetProperty("shoot_timer", out JsonElement timer))
            enemy.ShootTimer = timer.GetInt32();

        if (seed.TryGetProperty("vx", out JsonElement vx))
            enemy.Vx = vx.GetDouble();
        if (seed.TryGetProperty("vy", out JsonElement vy))
            enemy.Vy = vy.GetDouble();

        int id = (int)Num(seed, "id");
        enemy.Id = id;
        byId[id] = enemy;
        return enemy;
    }

    private static MovePattern MoveByName(JsonElement e, string name) =>
        (e.TryGetProperty(name, out JsonElement v) ? v.GetString() : "static") switch
        {
            "linear" => MovePattern.Linear,
            "sin" => MovePattern.Sin,
            "strafe" => MovePattern.Strafe,
            "descend" => MovePattern.Descend,
            _ => MovePattern.Static,
        };

    private static string KindName(BulletKind kind) => kind switch
    {
        BulletKind.Circle => "circle",
        BulletKind.Dot => "dot",
        BulletKind.Rice => "rice",
        BulletKind.Arrow => "arrow",
        BulletKind.Big => "big",
        BulletKind.BigOrb => "big_orb",
        BulletKind.Knife => "knife",
        BulletKind.Beam => "beam",
        BulletKind.Laser => "laser",
        _ => "circle",
    };

    private static string PhaseName(DropPhase phase) => phase switch
    {
        DropPhase.Dive => "dive",
        DropPhase.Slow => "slow",
        _ => string.Empty,
    };

    // ================================================================ C5 Boss

    /// <summary>
    /// C5 对拍：符卡容器的状态机。三个场景分别覆盖「血阈值流 / 时间触发+超时击破 /
    /// 连续开符」，逐帧比对阶段、血量、符卡计时、位置、无敌、抗性、血环预算与新生成敌弹。
    /// </summary>
    public static int RunBoss(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到文件：{path}");
            return 1;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2)
        {
            GD.PrintErr("[Parity] 文件内容不足");
            return 1;
        }

        using JsonDocument meta = JsonDocument.Parse(lines[0]);
        JsonElement root = meta.RootElement;
        int frames = root.GetProperty("frames").GetInt32();

        int row = 0;
        int totalBullets = 0;
        double worstHp = 0.0;
        double worstPos = 0.0;
        double worstBullet = 0.0;
        int firstBadFrame = -1;
        string firstBadWhy = string.Empty;
        string firstBadScene = string.Empty;

        foreach (JsonElement scene in root.GetProperty("scenes").EnumerateArray())
        {
            string name = scene.GetProperty("name").GetString() ?? "";
            double damage = Num(scene, "damage");
            var rng = new RandomSource(RandomScript(scene));
            BossEntity boss = BuildBoss(name, rng);
            var manager = new BulletManager();
            double dt = 1.0 / 60.0;
            int seen = 0;

            var player = new (double X, double Y)[frames];
            int pi = 0;
            foreach (JsonElement pos in scene.GetProperty("player").EnumerateArray())
            {
                if (pi >= frames)
                    break;
                player[pi++] = (pos[0].GetDouble(), pos[1].GetDouble());
            }

            for (int t = 0; t < frames; t++)
            {
                if (row >= lines.Length - 1)
                    break;
                JsonElement record = JsonDocument.Parse(lines[row + 1]).RootElement;
                row++;

                if (boss.Alive)
                    boss.TakeDamage(damage);

                boss.Update(dt, manager, player[t].X, player[t].Y);

                JsonElement e = record.GetProperty("s");
                double dHp = Math.Abs(boss.Hp - e[1].GetDouble());
                double dPos = Math.Max(Math.Abs(boss.X - e[4].GetDouble()),
                                       Math.Abs(boss.Y - e[5].GetDouble()));
                worstHp = Math.Max(worstHp, dHp);
                worstPos = Math.Max(worstPos, dPos);

                bool same = true;
                string why = string.Empty;
                if (PhaseName(boss.Phase) != e[0].GetString())
                    same = false;
                if (boss.CurrentSpellIndex != e[2].GetInt32())
                    same = false;
                if ((boss.CurrentSpell?.Timer ?? -1) != e[3].GetInt32())
                    same = false;
                if (boss.Alive != (e[6].GetInt32() == 1))
                    same = false;
                if (boss.Invincible != (e[7].GetInt32() == 1))
                    same = false;
                if (Math.Abs(boss.Resistance - e[8].GetDouble()) > 1e-6)
                    same = false;
                if (boss.NonSpellTimer != e[9].GetInt32())
                    same = false;
                if (boss.SpellBannerActive != (e[10].GetInt32() == 1))
                    same = false;
                if (dHp > 1e-3 || dPos > 1e-6)
                    same = false;

                if (!same && firstBadFrame < 0)
                {
                    firstBadFrame = record.GetProperty("f").GetInt32();
                    firstBadScene = name;
                    why = $"阶段 {PhaseName(boss.Phase)}/{e[0]}；索引 {boss.CurrentSpellIndex}/{e[2]}；" +
                          $"符卡帧 {boss.CurrentSpell?.Timer ?? -1}/{e[3]}；血量 {boss.Hp:0.####}/{e[1]}；" +
                          $"位置 ({boss.X:0.####},{boss.Y:0.####})/{e[4]},{e[5]}；" +
                          $"存活 {boss.Alive}/{e[6]}；无敌 {boss.Invincible}/{e[7]}；" +
                          $"抗性 {boss.Resistance}/{e[8]}；非符帧 {boss.NonSpellTimer}/{e[9]}；" +
                          $"横幅 {boss.SpellBannerActive}/{e[10]}";
                    firstBadWhy = why;
                }

                JsonElement expected = record.GetProperty("b");
                int fresh = manager.EnemyBullets.Count - seen;
                if (fresh != expected.GetArrayLength())
                {
                    if (firstBadFrame < 0)
                    {
                        firstBadFrame = record.GetProperty("f").GetInt32();
                        firstBadScene = name;
                        firstBadWhy = $"新弹数 {fresh} != 源 {expected.GetArrayLength()}";
                    }
                }
                else
                {
                    for (int i = 0; i < fresh; i++)
                    {
                        JsonElement b = expected[i];
                        BulletEntity actual = manager.EnemyBullets[seen + i];
                        double worst = Math.Max(
                            Math.Max(Math.Abs(actual.X - b[0].GetDouble()), Math.Abs(actual.Y - b[1].GetDouble())),
                            Math.Max(Math.Abs(actual.Vx - b[2].GetDouble()), Math.Abs(actual.Vy - b[3].GetDouble())));
                        worstBullet = Math.Max(worstBullet, worst);
                        bool sameKind = KindName(actual.Kind) == b[4].GetString();
                        if ((!sameKind || worst > 1e-6) && firstBadFrame < 0)
                        {
                            firstBadFrame = record.GetProperty("f").GetInt32();
                            firstBadScene = name;
                            firstBadWhy = $"新弹 #{i} ({actual.X:0.###},{actual.Y:0.###}) v({actual.Vx:0.###},{actual.Vy:0.###})" +
                                          $" {KindName(actual.Kind)}/{b[4]}";
                        }
                    }
                }

                seen = manager.EnemyBullets.Count;
                totalBullets += fresh;
            }
        }

        if (firstBadFrame >= 0)
        {
            GD.PrintErr($"[Parity] 场景 {firstBadScene} 第 {firstBadFrame} 帧出错：{firstBadWhy}");
            GD.Print("[Parity] 判定：未通过 C5");
            return 3;
        }

        GD.Print($"[Parity] 血量最大偏差 {worstHp:0.######}，位置最大偏差 {worstPos:0.######}px，" +
                 $"弹参数最大偏差 {worstBullet:0.######}");
        GD.Print($"[Parity] 共 {row} 帧，{totalBullets} 发敌弹");
        GD.Print("[Parity] 判定：通过 C5（符卡容器状态机逐帧一致）");
        return 0;
    }

    /// <summary>把导出的 (a,b,v) 反解成 [0,1) 序列，喂给 RandomSource 回放。</summary>
    private static IEnumerable<double> RandomScript(JsonElement scene)
    {
        var list = new List<double>();
        foreach (JsonElement item in scene.GetProperty("randoms").EnumerateArray())
        {
            double a = item[0].GetDouble();
            double b = item[1].GetDouble();
            double v = item[2].GetDouble();
            list.Add(Math.Abs(b - a) < 1e-12 ? 0.0 : (v - a) / (b - a));
        }

        return list;
    }

    private static BossEntity BuildBoss(string name, RandomSource rng)
    {
        BossEntity boss;
        switch (name)
        {
            case "hp_flow":
                boss = new BossEntity("TestA", 3000.0, 288.0, 100.0, 20.0)
                {
                    NonSpellLevel = 1,
                    NonSpellDuration = 120,
                    NonSpellMinDuration = 30,
                };
                boss.AddSpellCard(new SpellCard("Spell A1", CommonSpells.SpiralWave, 0.75));
                boss.AddSpellCard(new SpellCard("Spell A2", CommonSpells.CrossRings, 0.50));
                boss.AddSpellCard(new SpellCard("Spell A3", CommonSpells.LaserWeb, 0.25));
                boss.SetLastSpell(new SpellCard("Last A", CommonSpells.RainHoming, 0.0,
                                                timeSpell: true, autoBreakFrames: 180));
                break;

            case "time_flow":
                boss = new BossEntity("TestB", 2400.0, 288.0, 100.0, 20.0)
                {
                    NonSpellLevel = 2,
                    NonSpellDuration = 40,
                };
                boss.AddSpellCard(new SpellCard("Spell B1", CommonSpells.CrossRings,
                                                hpThreshold: 0.10, endHpThreshold: 0.40,
                                                autoBreakFrames: 120));
                boss.AddSpellCard(new SpellCard("Spell B2", CommonSpells.SpiralWave,
                                                hpThreshold: 0.60, autoBreakFrames: 90));
                boss.SetLastSpell(new SpellCard("Last B", CommonSpells.LaserWeb, 0.0,
                                                timeSpell: true, autoBreakFrames: 120));
                break;

            default:
                boss = new BossEntity("TestC", 2000.0, 288.0, 100.0, 20.0)
                {
                    NonSpellLevel = 0,
                    NonSpellDuration = 60,
                };
                boss.AddSpellCard(new SpellCard("Spell C1", CommonSpells.SpiralWave,
                                                hpThreshold: 0.80, directNext: true));
                boss.AddSpellCard(new SpellCard("Spell C2", CommonSpells.CrossRings, 0.40));
                boss.SetLastSpell(new SpellCard("Last C", CommonSpells.RainHoming, 0.0,
                                                timeSpell: true, autoBreakFrames: 120));
                break;
        }

        boss.Random = rng;
        return boss;
    }


    // ================================================================ C6 整关

    /// <summary>
    /// C6 对拍：**一整面**。源版按 frame 采集了阶段、在场小怪、敌弹总量与 Boss 状态，
    /// 这里用同一套 Core（StageDirector + EnemyManager + BulletManager + 真符卡）回放，
    /// 逐帧比对。玩家固定站位不开火，血量与清场由两端同一套确定性脚本推动
    /// （每 N 帧清场、Boss 每帧固定伤害），所以比的是关卡编排本身。
    /// </summary>
    public static int RunStage(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到文件：{path}");
            return 1;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2)
        {
            GD.PrintErr("[Parity] 文件内容不足");
            return 1;
        }

        using JsonDocument meta = JsonDocument.Parse(lines[0]);
        JsonElement root = meta.RootElement;

        int frames = root.GetProperty("frames").GetInt32();
        double px = root.GetProperty("player")[0].GetDouble();
        double py = root.GetProperty("player")[1].GetDouble();
        double bossDamage = root.GetProperty("boss_damage").GetDouble();
        int clearEvery = root.GetProperty("enemy_clear_every").GetInt32();
        int stageNum = root.TryGetProperty("stage", out JsonElement stage) ? stage.GetInt32() : 1;
        if (stageNum == 5)
            return RunStage5(root, lines);
        if (stageNum == 6)
            return RunStage6(root, lines);

        var expectedEvents = new List<(string Kind, int Frame, string Value)>();
        foreach (JsonElement item in root.GetProperty("events").EnumerateArray())
            expectedEvents.Add((item[0].GetString() ?? string.Empty, item[1].GetInt32(),
                                item[2].GetString() ?? string.Empty));

        var rng = new RandomSource(RandomScript(root));
        if (stageNum is not (1 or 2 or 3 or 4) || frames <= 0 || lines.Length != frames + 1)
        {
            GD.PrintErr("[Parity] 面号或帧数无效");
            return 1;
        }
        StageTimeline timeline = Battle.StagePlan.ForStage(stageNum).Timeline;
        var director = new StageDirector(timeline);
        var enemies = new EnemyManager();
        var bullets = new BulletManager { DeferScreenCancel = stageNum is 3 or 4 };
        director.Start(enemies);

        BossEntity? boss = null;
        var events = new List<(string Kind, int Frame, string Value)>();

        double dt = 1.0 / 60.0;
        int row = 0;
        double worstEnemy = 0.0;
        double worstBullet = 0.0;
        double worstBulletPosition = 0.0;
        double worstBoss = 0.0;
        int firstBadFrame = -1;
        string firstBadWhy = string.Empty;
        int totalBullets = 0;
        int sadanDialogueSeen = 0;
        bool bonzoRevivalSeen = false;

        for (int i = 0; i < frames && i + 1 < lines.Length; i++)
        {
            using JsonDocument frameRecord = JsonDocument.Parse(lines[i + 1]);
            JsonElement record = frameRecord.RootElement;
            int frame = record.GetProperty("f").GetInt32();

            // 1) 弹幕推进（与源版 PlayingState 同序：先弹，再关卡）
            bullets.Update(dt, px, py);

            // 2) 清场 / 输出：与源版同一套确定性脚本
            if (clearEvery > 0 && frame % clearEvery == 0)
            {
                foreach (EnemyEntity enemy in enemies.ActiveEnemies)
                {
                    if (enemy.Alive)
                        enemy.TakeDamage(1e9);
                }
            }

            if (boss is { Alive: true, CombatEnabled: true })
            {
                if (!Stage4Spells.UsesGiantTargets(boss))
                    boss.TakeDamage(bossDamage);
                else if (boss.Stage4Pattern?.Giants?.Age >= 180)
                    Stage4Spells.CurrentGiantTarget(boss)?.TakeDamage(bossDamage);
            }

            // 3) 关卡推进
            // 3) 关卡推进（源版只在道中三个阶段推进小怪）
            if (director.Phase is StagePhase.Intro or StagePhase.MidBoss
                or StagePhase.PostMidBoss)
                enemies.Update(dt, bullets, px, py);

            if (boss is { Alive: true })
                boss.Update(dt, bullets, px, py);

            if (stageNum == 3 && boss is { Phase: BossPhase.Reviving } && !bonzoRevivalSeen)
            {
                bonzoRevivalSeen = true;
                bullets.CancelAllEnemyBullets();
                events.Add(("dialogue", frame, "boss_resume"));
            }

            if (stageNum == 4 && director.Phase == StagePhase.Boss && boss is { Phase: BossPhase.NonSpell } &&
                boss.CurrentSpellIndex is 1 or 2 && boss.CurrentSpellIndex > sadanDialogueSeen)
            {
                sadanDialogueSeen = boss.CurrentSpellIndex;
                bullets.CancelAllEnemyBullets();
                events.Add(("dialogue", frame, "boss_resume"));
            }

            StageSignal signal = director.Tick(enemies, boss?.Alive ?? false, boss?.Alive ?? false);
            switch (signal)
            {
                case StageSignal.MidBossSpawn:
                    enemies.DismissAll();   // 源版 _begin_mid_boss 先清场
                    boss = timeline.CreateMidBoss?.Invoke();
                    if (boss != null)
                    {
                        boss.Random = rng;
                        if (stageNum != 1)
                            boss.ArmCombat(36);
                    }
                    if (stageNum != 1)
                        events.Add(("dialogue", frame, "mid_boss_pre"));
                    events.Add(("phase", frame, "mid_boss"));
                    break;

                case StageSignal.MidBossDefeated:
                    if (stageNum != 1)
                        events.Add(("dialogue", frame, "mid_boss_post"));
                    events.Add(("phase", frame, "post_midboss"));
                    break;

                case StageSignal.BossSpawn:
                    if (stageNum == 1)
                        enemies.DismissAll();   // 一面的 _start_dialogue 会清空列表
                    boss = timeline.CreateBoss?.Invoke();
                    if (boss != null)
                    {
                        boss.Random = rng;
                        boss.ArmCombat(36);   // 对话被跳过 → 等 BOSS_COMBAT_DELAY 后开打
                    }

                    events.Add(("dialogue", frame, "boss_pre"));
                    events.Add(("phase", frame, "boss"));
                    break;

                case StageSignal.Cleared:
                    enemies.DismissAll();
                    events.Add(("dialogue", frame, "boss_post"));
                    events.Add(("phase", frame, "cleared"));
                    break;
            }

            // 4) 逐帧比对
            string expectedPhase = record.GetProperty("p").GetString() ?? string.Empty;
            if (expectedPhase != PhaseText(director.Phase) && firstBadFrame < 0)
            {
                firstBadFrame = frame;
                firstBadWhy = $"阶段 {PhaseText(director.Phase)} != 源 {expectedPhase}";
            }

            JsonElement expectedEnemies = record.GetProperty("e");
            if (expectedEnemies.GetArrayLength() != enemies.ActiveEnemies.Count && firstBadFrame < 0)
            {
                firstBadFrame = frame;
                firstBadWhy = $"在场小怪 {enemies.ActiveEnemies.Count} != 源 {expectedEnemies.GetArrayLength()}";
            }

            int count = Math.Min(expectedEnemies.GetArrayLength(), enemies.ActiveEnemies.Count);
            for (int k = 0; k < count; k++)
            {
                JsonElement want = expectedEnemies[k];
                EnemyEntity got = enemies.ActiveEnemies[k];
                double dPos = Math.Max(Math.Abs(got.X - want[0].GetDouble()),
                                       Math.Abs(got.Y - want[1].GetDouble()));
                double dHp = Math.Abs(got.Hp - want[2].GetDouble());
                worstEnemy = Math.Max(worstEnemy, Math.Max(dPos, dHp));

                bool ok = dPos <= 1e-3 && dHp <= 1e-3
                          && (got.Alive ? 1 : 0) == want[3].GetInt32()
                          && got.Age == want[4].GetInt32();
                if (!ok && firstBadFrame < 0)
                {
                    firstBadFrame = frame;
                    firstBadWhy = $"小怪#{k} 位置差 {dPos:0.######} 血量差 {dHp:0.######} " +
                                  $"存活 {got.Alive}/{want[3].GetInt32()} 寿命 {got.Age}/{want[4].GetInt32()}";
                }
            }

            int expectedBullets = record.GetProperty("b").GetInt32();
            JsonElement expectedPositions = default;
            if (stageNum is 2 or 3)
                expectedPositions = record.GetProperty("bullets");
            var unorderedBullets = stageNum == 3 ? new List<(double X, double Y)>(expectedBullets) : null;
            double sumX = 0.0;
            double sumY = 0.0;
            int aliveBullets = 0;
            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive)
                    continue;
                unorderedBullets?.Add((b.X, b.Y));
                if (stageNum == 2 && aliveBullets < expectedPositions.GetArrayLength())
                {
                    JsonElement want = expectedPositions[aliveBullets];
                    double deviation = Math.Max(Math.Abs(b.X - want[0].GetDouble()),
                                                Math.Abs(b.Y - want[1].GetDouble()));
                    worstBulletPosition = Math.Max(worstBulletPosition, deviation);
                    if (deviation > 1e-3 && firstBadFrame < 0)
                    {
                        firstBadFrame = frame;
                        firstBadWhy = $"敌弹#{aliveBullets} 位置偏差 {deviation:0.######} px " +
                            $"({b.X:0.###}, {b.Y:0.###}) vs ({want[0].GetDouble():0.###}, {want[1].GetDouble():0.###})";
                    }
                }
                aliveBullets++;
                sumX += b.X;
                sumY += b.Y;
            }

            if (unorderedBullets != null && unorderedBullets.Count == expectedPositions.GetArrayLength())
            {
                var reference = expectedPositions.EnumerateArray()
                    .Select(item => (X: item[0].GetDouble(), Y: item[1].GetDouble())).ToList();
                // 消弹后两端的存储顺序不同。逐发核对位置集合，保留所有重叠弹的数量。
                unorderedBullets.Sort(CompareBulletPositions);
                reference.Sort(CompareBulletPositions);
                for (int k = 0; k < reference.Count; k++)
                {
                    var got = unorderedBullets[k];
                    var want = reference[k];
                    double difference = Math.Max(Math.Abs(got.X - want.X), Math.Abs(got.Y - want.Y));
                    worstBulletPosition = Math.Max(worstBulletPosition, difference);
                    if (difference > 1e-3 && firstBadFrame < 0)
                    {
                        firstBadFrame = frame;
                        firstBadWhy = $"单发敌弹位置偏差 {difference:0.######} px " +
                            $"({got.X:0.###}, {got.Y:0.###}) vs ({want.X:0.###}, {want.Y:0.###})";
                    }
                }
            }

            totalBullets += expectedBullets;
            double dBullet = Math.Max(Math.Abs(sumX - record.GetProperty("bx").GetDouble()),
                                      Math.Abs(sumY - record.GetProperty("by").GetDouble()));
            if (aliveBullets == expectedBullets)
                worstBullet = Math.Max(worstBullet, dBullet);
            if (firstBadFrame < 0 && (aliveBullets != expectedBullets || dBullet > 0.5))
            {
                firstBadFrame = frame;
                firstBadWhy = $"敌弹数量 {aliveBullets}/{expectedBullets}，位置和偏差 {dBullet:0.###}";
            }

            if (record.GetProperty("bh").ValueKind != JsonValueKind.Null)
            {
                JsonElement want = record.GetProperty("bh");
                if (boss == null)
                {
                    if (firstBadFrame < 0)
                    {
                        firstBadFrame = frame;
                        firstBadWhy = "源有 Boss，C# 没有";
                    }
                }
                else
                {
                    double dHp = Math.Abs(boss.Hp - want[0].GetDouble());
                    double dMax = Math.Abs(boss.MaxHp - want[1].GetDouble());
                    worstBoss = Math.Max(worstBoss, Math.Max(dHp, dMax));

                    bool ok = dHp <= 1e-3 && dMax <= 1e-3
                              && PhaseName(boss.Phase) == want[2].GetString()
                              && boss.CurrentSpellIndex == want[3].GetInt32()
                              && (boss.Alive ? 1 : 0) == want[4].GetInt32();
                    if (!ok && firstBadFrame < 0)
                    {
                        firstBadFrame = frame;
                        firstBadWhy = $"Boss 血量 {boss.Hp:0.####}/{boss.MaxHp:0} vs " +
                                      $"{want[0].GetDouble():0.####}/{want[1].GetDouble():0} " +
                                      $"阶段 {PhaseName(boss.Phase)} vs {want[2].GetString()} " +
                                      $"符卡 {boss.CurrentSpellIndex} vs {want[3].GetInt32()}";
                    }
                }
            }
            else if (boss is { Alive: true } && firstBadFrame < 0)
            {
                firstBadFrame = frame;
                firstBadWhy = "C# 有 Boss，源没有";
            }

            row++;
        }

        // 事件序列比对（阶段切换与对话触发帧）
        int eventDiff = -1;
        int common = Math.Min(expectedEvents.Count, events.Count);
        for (int i = 0; i < common; i++)
        {
            if (expectedEvents[i] != events[i])
            {
                eventDiff = i;
                break;
            }
        }

        if (expectedEvents.Count != events.Count && eventDiff < 0)
            eventDiff = common;

        if (eventDiff >= 0 && firstBadFrame < 0)
        {
            (string Kind, int Frame, string Value) got =
                eventDiff < events.Count ? events[eventDiff] : ("<缺失>", 0, "");
            (string Kind, int Frame, string Value) want =
                eventDiff < expectedEvents.Count ? expectedEvents[eventDiff] : ("<多余>", 0, "");
            GD.PrintErr($"[Parity] 事件序列第 {eventDiff} 条不一致：" +
                        $"C# {got.Kind}@{got.Frame} {got.Value} / 源 {want.Kind}@{want.Frame} {want.Value}");
        }

        GD.Print($"[Parity] 小怪最大偏差 {worstEnemy:0.######}，Boss 最大偏差 {worstBoss:0.######}，" +
                 $"弹幕位置和最大偏差 {worstBullet:0.###}");
        GD.Print($"[Parity] 共 {row} 帧，累计敌弹 {totalBullets} 发，事件 {events.Count}/{expectedEvents.Count} 条");
        if (stageNum is 2 or 3)
            GD.Print($"[Parity] 单发敌弹位置最大偏差 {worstBulletPosition:0.######} px");

        if (firstBadFrame >= 0)
        {
            GD.PrintErr($"[Parity] 第 {firstBadFrame} 帧起不一致：{firstBadWhy}");
            GD.PrintErr("[Parity] 判定：不通过 C6");
            return 1;
        }

        if (eventDiff >= 0)
        {
            GD.PrintErr("[Parity] 判定：不通过 C6（事件序列不一致）");
            return 1;
        }

        bool pass = worstEnemy <= 1e-3 && worstBoss <= 1e-3 && worstBullet <= 0.5;
        GD.Print(pass
            ? $"[Parity] 判定：通过 C6（第 {stageNum} 面整关：阶段 / 波次 / Boss / 弹幕逐帧一致）"
            : "[Parity] 判定：不通过 C6（偏差超阈值）");
        return pass ? 0 : 1;
    }

    private static int CompareBulletPositions((double X, double Y) left, (double X, double Y) right)
    {
        int x = Math.Round(left.X, 4).CompareTo(Math.Round(right.X, 4));
        return x == 0 ? left.Y.CompareTo(right.Y) : x;
    }

    // ================= S-03：仓库 / 背包 / 效果聚合 =================

    /// <summary>
    /// 物品系统对拍：读 tools/parity_items.py 采的指令序列（加物品 / 扣物品 / 装备 /
    /// 换装 / 重铸 / 合并），用同一份 `ItemInventory` 重放，逐条比对状态快照。
    ///
    /// 指令与期望都来自 JSONL —— 两边不会各写一套操作顺序，也不靠人肉核对。
    /// 物品定义（名字 / 稀有度 / 效果 / 价格 / 掉落表）由 tools/export_items.py
    /// 从源版整表导出，所以这里验的是「行为」，不是「把定义再抄一遍」。
    /// </summary>
    public static int RunItems(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到文件：{path}");
            return 1;
        }

        ItemCatalog catalog;
        try
        {
            catalog = ItemData.Catalog;
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Parity] 物品表读取失败：{ex.Message}");
            return 1;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2)
        {
            GD.PrintErr("[Parity] 文件内容不足");
            return 1;
        }

        var inv = new ItemInventory(catalog);
        object? last = null;
        int states = 0;
        int badStates = 0;
        int badLeaves = 0;
        string firstBadLabel = string.Empty;
        var firstDiffs = new List<string>();

        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
                continue;

            using JsonDocument doc = JsonDocument.Parse(lines[i]);
            JsonElement e = doc.RootElement;
            string op = e.GetProperty("op").GetString() ?? string.Empty;

            if (op != "state")
            {
                last = ExecItemOp(inv, op, e.GetProperty("args"));
                continue;
            }

            states++;
            string label = e.TryGetProperty("label", out JsonElement lbl) ? lbl.GetString() ?? string.Empty : string.Empty;

            var actual = new Dictionary<string, Leaf>();
            FlattenObject(ItemsSnapshot(inv, last), string.Empty, actual);

            var expected = new Dictionary<string, Leaf>();
            FlattenJson(e.GetProperty("d"), string.Empty, expected);

            List<string> diffs = CompareLeaves(expected, actual);
            if (diffs.Count == 0)
                continue;

            badStates++;
            badLeaves += diffs.Count;
            if (firstBadLabel.Length == 0)
            {
                firstBadLabel = label;
                firstDiffs.AddRange(diffs.Take(6));
            }
        }

        if (badStates == 0)
        {
            GD.Print($"[Parity] 判定：通过 S1（仓库 / 背包 / 效果聚合逐项一致，{states} 个状态快照）");
            return 0;
        }

        GD.PrintErr($"[Parity] 判定：未通过 S1 —— {badStates}/{states} 个状态快照不一致，" +
                    $"{badLeaves} 处字段不同");
        GD.PrintErr($"[Parity] 首个不一致：{firstBadLabel}");
        foreach (string diff in firstDiffs)
            GD.PrintErr($"[Parity]   {diff}");
        return 1;
    }

    /// <summary>一条对拍指令，返回源版同名调用的返回值（写进下一份快照的 last）。</summary>
    private static object? ExecItemOp(ItemInventory inv, string op, JsonElement args)
    {
        string Arg(int index) =>
            index < args.GetArrayLength() && args[index].ValueKind == JsonValueKind.String
                ? args[index].GetString() ?? string.Empty
                : string.Empty;

        string? ArgOrNull(int index) =>
            index < args.GetArrayLength() && args[index].ValueKind != JsonValueKind.Null
                ? args[index].GetString()
                : null;

        switch (op)
        {
            case "add":
                inv.AddItem(Arg(0), args[1].GetInt32(), ArgOrNull(2));
                return null;

            case "remove":
                return inv.RemoveItem(Arg(0), args[1].GetInt32(), ArgOrNull(2));

            case "add_coins":
                inv.AddCoins(args[0].GetInt32());
                return null;

            case "spend_coins":
                return inv.SpendCoins(args[0].GetInt32());

            case "equip":
            {
                (bool ok, string? error) = inv.Equip(Arg(0), ArgOrNull(1));
                return new List<object?> { ok ? 1 : 0, error ?? string.Empty };
            }

            case "unequip_slot":
                return inv.UnequipSlot(Arg(0));

            case "unequip_item":
                return inv.UnequipItem(Arg(0));

            case "toggle":
                return inv.ToggleEquip(Arg(0), ArgOrNull(1));

            case "reforge":
            {
                (bool ok, string? error) = inv.ApplyReForge(Arg(0), Arg(1), ArgOrNull(2));
                return new List<object?> { ok ? 1 : 0, error ?? string.Empty };
            }

            case "merge":
            {
                ItemInventory other = ItemInventory.FromData(inv.Catalog, args[0]);
                inv.MergeFrom(other);
                return true;
            }

            default:
                throw new InvalidOperationException($"未知的物品对拍指令：{op}");
        }
    }

    /// <summary>与 parity_items.py 的 snap() 一一对应。</summary>
    private static Dictionary<string, object?> ItemsSnapshot(ItemInventory inv, object? last)
    {
        var stacks = new List<object?>();
        foreach ((string id, string? prefix, int count) in inv.IterStacks())
        {
            if (count > 0)
                stacks.Add(new List<object?> { id, prefix ?? string.Empty, count });
        }
        SortTriples(stacks);

        var equipment = new Dictionary<string, object?>();
        foreach (string slot in ItemCatalog.EquipmentSlots)
        {
            string? id = inv.Equipment.TryGetValue(slot, out string? equipped) ? equipped : null;
            equipment[slot] = id == null
                ? new List<object?> { string.Empty, string.Empty }
                : new List<object?> { id, inv.GetEquippedPrefix(slot) ?? string.Empty };
        }

        var entries = new List<object?>();
        foreach (ItemStackEntry entry in inv.GetInventoryEntries())
        {
            entries.Add(new List<object?>
            {
                entry.Id, entry.Prefix ?? string.Empty, entry.Count,
                entry.DisplayName, entry.EquippedSlot ?? string.Empty,
            });
        }

        (List<ForgeStoneEntry> stones, List<ForgeItemEntry> forgeItems) = inv.GetForgeEntries();
        var forge = new Dictionary<string, object?>
        {
            ["stones"] = stones.Select(s => (object?)new List<object?>
            {
                s.Id, s.Prefix ?? string.Empty, s.Count,
            }).ToList(),
            ["items"] = forgeItems.Select(s => (object?)new List<object?>
            {
                s.Id, s.Prefix ?? string.Empty, s.Count, s.Cost, s.DisplayName, s.Equipped ? 1 : 0,
            }).ToList(),
        };

        var sellable = inv.GetSellableEntries()
            .Select(s => (object?)new List<object?>
            {
                s.Id, s.Prefix ?? string.Empty, s.Count, s.SellPrice,
            })
            .ToList();

        var stats = new Dictionary<string, object?>();
        foreach (KeyValuePair<string, double> kv in inv.GetEquippedStats().OrderBy(kv => kv.Key, StringComparer.Ordinal))
            stats[kv.Key] = Math.Round(kv.Value, 6);

        return new Dictionary<string, object?>
        {
            ["stacks"] = stacks,
            ["equipment"] = equipment,
            ["coins"] = inv.Coins,
            ["last"] = last,
            ["entries"] = entries,
            ["forge"] = forge,
            ["sellable"] = sellable,
            ["stats"] = stats,
            ["effects1"] = EffectsMap(inv, 1),
            ["effects3"] = EffectsMap(inv, 3),
            ["data"] = NormalizedData(inv),
            ["c_skill"] = inv.GetCSkillEquippedId() ?? string.Empty,
        };
    }

    private static Dictionary<string, object?> EffectsMap(ItemInventory inv, int stageNum)
    {
        ItemEffects effects = ItemEffects.Aggregate(inv, stageNum);
        var map = new Dictionary<string, object?>();
        foreach (KeyValuePair<string, EffectValue> kv in effects.Values.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            map[kv.Key] = kv.Value.IsBool
                ? (kv.Value.Flag ? 1 : 0)
                : Math.Round(kv.Value.Number, 6);
        }
        return map;
    }

    /// <summary>
    /// `to_data()` 的 `inventory` 数组按 (id, prefix, count) 排序后再比对 ——
    /// Python 与 C# 的字典删除后重插顺序不一致，排序只影响「比较口径」，
    /// 不动落盘结构（`Warehouse.Save` 仍按原顺序写）。
    /// </summary>
    private static Dictionary<string, object?> NormalizedData(ItemInventory inv)
    {
        Dictionary<string, object?> data = inv.ToData();
        if (data["inventory"] is List<object?> rows)
        {
            // 落盘条目是字典；比对时换成 [id, prefix, count] 三元组再排序，
            // 与 parity_items.py 的 snap() 同口径
            var triples = new List<object?>();
            foreach (object? row in rows)
            {
                var entry = (Dictionary<string, object?>)row!;
                triples.Add(new List<object?>
                {
                    entry["id"] ?? string.Empty,
                    entry["prefix"] ?? string.Empty,
                    entry["count"] ?? 0,
                });
            }
            SortTriples(triples);
            data["inventory"] = triples;
        }
        return data;
    }

    private static void SortTriples(List<object?> rows)
    {
        rows.Sort((a, b) =>
        {
            var left = (List<object?>)a!;
            var right = (List<object?>)b!;
            int byId = string.CompareOrdinal((string)left[0]!, (string)right[0]!);
            if (byId != 0)
                return byId;
            int byPrefix = string.CompareOrdinal((string)left[1]!, (string)right[1]!);
            if (byPrefix != 0)
                return byPrefix;
            return Convert.ToInt32(left[2]).CompareTo(Convert.ToInt32(right[2]));
        });
    }

    // ---- 快照扁平化：两边都变成「路径 → 叶子」再逐项比较 ----

    private readonly struct Leaf
    {
        public readonly double Number;
        public readonly string? Text;
        public readonly bool IsNumber;

        private Leaf(double number, string? text, bool isNumber)
        {
            Number = number;
            Text = text;
            IsNumber = isNumber;
        }

        public static Leaf Num(double v) => new(v, null, true);
        public static Leaf Str(string? v) => new(0, v, false);
    }

    private static void FlattenObject(object? value, string path, Dictionary<string, Leaf> into)
    {
        switch (value)
        {
            case null:
                into[path] = Leaf.Str(null);
                return;
            case bool b:
                into[path] = Leaf.Num(b ? 1 : 0);
                return;
            case int i:
                into[path] = Leaf.Num(i);
                return;
            case double d:
                into[path] = Leaf.Num(d);
                return;
            case string s:
                into[path] = Leaf.Str(s);
                return;
            case Dictionary<string, object?> map:
            {
                into[path + "#keys"] = Leaf.Num(map.Count);
                foreach (KeyValuePair<string, object?> kv in map.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                    FlattenObject(kv.Value, path + "." + kv.Key, into);
                return;
            }
            case List<object?> list:
            {
                into[path + "#len"] = Leaf.Num(list.Count);
                for (int i = 0; i < list.Count; i++)
                    FlattenObject(list[i], $"{path}[{i}]", into);
                return;
            }
            default:
                into[path] = Leaf.Str(value.ToString());
                return;
        }
    }

    private static void FlattenJson(JsonElement element, string path, Dictionary<string, Leaf> into)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Null:
                into[path] = Leaf.Str(null);
                return;
            case JsonValueKind.True:
                into[path] = Leaf.Num(1);
                return;
            case JsonValueKind.False:
                into[path] = Leaf.Num(0);
                return;
            case JsonValueKind.Number:
                into[path] = Leaf.Num(element.GetDouble());
                return;
            case JsonValueKind.String:
                into[path] = Leaf.Str(element.GetString());
                return;
            case JsonValueKind.Object:
            {
                int count = 0;
                foreach (JsonProperty _ in element.EnumerateObject())
                    count++;
                into[path + "#keys"] = Leaf.Num(count);
                foreach (JsonProperty p in element.EnumerateObject())
                    FlattenJson(p.Value, path + "." + p.Name, into);
                return;
            }
            case JsonValueKind.Array:
            {
                int index = 0;
                into[path + "#len"] = Leaf.Num(element.GetArrayLength());
                foreach (JsonElement item in element.EnumerateArray())
                {
                    FlattenJson(item, $"{path}[{index}]", into);
                    index++;
                }
                return;
            }
        }
    }

    private static List<string> CompareLeaves(Dictionary<string, Leaf> expected, Dictionary<string, Leaf> actual)
    {
        var diffs = new List<string>();
        foreach (KeyValuePair<string, Leaf> kv in expected)
        {
            if (!actual.TryGetValue(kv.Key, out Leaf got))
            {
                diffs.Add($"{kv.Key}: 缺少（源版 {Describe(kv.Value)}）");
                continue;
            }
            if (kv.Value.IsNumber || got.IsNumber)
            {
                if (!kv.Value.IsNumber || !got.IsNumber || Math.Abs(kv.Value.Number - got.Number) > 1e-9)
                    diffs.Add($"{kv.Key}: 源版 {Describe(kv.Value)} ≠ C# {Describe(got)}");
                continue;
            }
            if (!string.Equals(kv.Value.Text, got.Text, StringComparison.Ordinal))
                diffs.Add($"{kv.Key}: 源版 \"{kv.Value.Text}\" ≠ C# \"{got.Text}\"");
        }

        foreach (string key in actual.Keys)
        {
            if (!expected.ContainsKey(key))
                diffs.Add($"{key}: 多出（C# {Describe(actual[key])}）");
        }

        return diffs;
    }

    private static string Describe(Leaf leaf) =>
        leaf.IsNumber ? leaf.Number.ToString("0.######") : leaf.Text ?? "null";

    private static string PhaseText(StagePhase phase) => phase switch
    {
        StagePhase.Intro => "intro",
        StagePhase.MidBoss => "mid_boss",
        StagePhase.PostMidBoss => "post_midboss",
        StagePhase.Dialogue => "dialogue",
        StagePhase.Boss => "boss",
        _ => "cleared",
    };

    private static string PhaseName(BossPhase phase) => phase switch
    {
        BossPhase.Entry => "entry",
        BossPhase.NonSpell => "non_spell",
        BossPhase.Spell => "spell",
        BossPhase.Reviving => "reviving",
        _ => "defeated",
    };

    // ==================================================================
    // S2：战斗内装备效果（BattleEffects）
    // ==================================================================

    /// <summary>
    /// 重放 `tools/parity_battle_effects.py` 的用例：同一组装备，
    /// 源版按 `menu.py` 的公式算一组数值，这边用 <see cref="BattleEffects"/> 算一遍，
    /// 逐字段比对（容差 1e-6；整数严格相等）。
    /// </summary>
    public static int RunBattleEffects(string path)
    {
        if (!File.Exists(path))
        {
            GD.PrintErr($"[Parity] 找不到文件：{path}");
            return 1;
        }

        ItemCatalog catalog;
        try
        {
            catalog = ItemData.Catalog;
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Parity] 物品表读取失败：{ex.Message}");
            return 1;
        }

        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2)
        {
            GD.PrintErr("[Parity] 文件内容不足");
            return 1;
        }

        int stageNum = 1;
        using (JsonDocument meta = JsonDocument.Parse(lines[0]))
            stageNum = meta.RootElement.TryGetProperty("stage", out JsonElement st) ? st.GetInt32() : 1;

        int cases = 0;
        int badCases = 0;
        string firstBad = string.Empty;
        var diffs = new List<string>();

        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
                continue;

            using JsonDocument doc = JsonDocument.Parse(lines[i]);
            JsonElement row = doc.RootElement;
            if (row.GetProperty("kind").GetString() != "case")
                continue;

            cases++;
            string name = row.GetProperty("name").GetString() ?? $"case{cases}";
            JsonElement expect = row.GetProperty("expect");

            // --- 装备 ---
            var inv = new ItemInventory(catalog);
            foreach (JsonElement itemEl in row.GetProperty("equipped").EnumerateArray())
            {
                string id = itemEl[0].GetString() ?? string.Empty;
                string? prefix = itemEl[1].GetString();
                if (id.Length == 0)
                    continue;
                if (string.IsNullOrEmpty(prefix))
                    prefix = null;
                inv.AddItem(id, 1, prefix);
                inv.Equip(id, prefix);
            }

            ItemEffects agg = ItemEffects.Aggregate(inv, stageNum);
            var fx = new BattleEffects(agg, stageNum, itemFree: false);
            fx.ResetForStage();

            bool fast = expect.GetProperty("fast").GetInt32() != 0;
            bool nearGraze = expect.GetProperty("near_graze").GetInt32() != 0;
            int livesLost = expect.GetProperty("lives_lost").GetInt32();

            int caseBad = diffs.Count;

            void Num(string key, double actual)
            {
                double want = expect.GetProperty(key).GetDouble();
                if (Math.Abs(actual - want) > 1e-6)
                    diffs.Add($"{name}.{key}: {actual:0.######} != {want:0.######}");
            }

            Num("hitbox", fx.HitboxRadius);
            Num("speed_mult", fx.SpeedMultiplier(!fast, nearGraze));
            Num("bomb_mult", fx.BombDamageMult);
            Num("coin_mult", fx.CoinValueMult);
            Num("drop_mult", fx.DropRateMult);
            Num("epic_mult", fx.EpicDropRateMult);
            Num("target_minion", fx.TargetDamageMult(KillKind.Minion, false));
            Num("target_midboss", fx.TargetDamageMult(KillKind.MidBoss, false));
            Num("target_wither", fx.TargetDamageMult(KillKind.MidBoss, true));

            (int startLives, int startBombs) = fx.StageStartBonus();
            if (startLives != expect.GetProperty("start_lives").GetInt32())
                diffs.Add($"{name}.start_lives: {startLives} != {expect.GetProperty("start_lives").GetInt32()}");
            if (startBombs != expect.GetProperty("start_bombs").GetInt32())
                diffs.Add($"{name}.start_bombs: {startBombs} != {expect.GetProperty("start_bombs").GetInt32()}");

            // --- 击杀序列 ---
            int coins = 0, rewardLives = 0, rewardBombs = 0;
            foreach (JsonElement killEl in row.GetProperty("kills").EnumerateArray())
            {
                string kindText = killEl.GetProperty("kind").GetString() ?? "minion";
                int count = killEl.GetProperty("count").GetInt32();
                KillKind kind = kindText switch
                {
                    "boss" => KillKind.Boss,
                    "midboss" => KillKind.MidBoss,
                    _ => KillKind.Minion,
                };

                for (int n = 0; n < count; n++)
                {
                    KillReward reward = fx.OnKill(kind);
                    coins += reward.Coins;
                    rewardLives += reward.Lives;
                    rewardBombs += reward.Bombs;
                }
            }

            Num("damage_pct", fx.DamagePct);
            Num("shadow", fx.ShadowDamage);

            if (coins != expect.GetProperty("coins").GetInt32())
                diffs.Add($"{name}.coins: {coins} != {expect.GetProperty("coins").GetInt32()}");
            if (rewardLives != expect.GetProperty("reward_lives").GetInt32())
                diffs.Add($"{name}.reward_lives: {rewardLives} != {expect.GetProperty("reward_lives").GetInt32()}");
            if (rewardBombs != expect.GetProperty("reward_bombs").GetInt32())
                diffs.Add($"{name}.reward_bombs: {rewardBombs} != {expect.GetProperty("reward_bombs").GetInt32()}");
            if (fx.KillCounter != expect.GetProperty("kill_counter").GetInt32())
                diffs.Add($"{name}.kill_counter: {fx.KillCounter} != {expect.GetProperty("kill_counter").GetInt32()}");

            // --- 关卡结束（先按本关失残机次数累计） ---
            for (int n = 0; n < livesLost; n++)
                fx.OnMiss();

            (int endLives, int endBombs) = fx.StageEndBonus();
            if (endLives != expect.GetProperty("end_lives").GetInt32())
                diffs.Add($"{name}.end_lives: {endLives} != {expect.GetProperty("end_lives").GetInt32()}");
            if (endBombs != expect.GetProperty("end_bombs").GetInt32())
                diffs.Add($"{name}.end_bombs: {endBombs} != {expect.GetProperty("end_bombs").GetInt32()}");

            if (diffs.Count > caseBad)
            {
                badCases++;
                if (firstBad.Length == 0)
                    firstBad = name;
            }
        }

        if (badCases > 0)
        {
            for (int i = 0; i < diffs.Count && i < 12; i++)
                GD.PrintErr($"[Parity] {diffs[i]}");
            GD.PrintErr($"[Parity] 判定：未通过 S2（{badCases}/{cases} 个用例不一致，首个：{firstBad}）");
            return 3;
        }

        GD.Print($"[Parity] 判定：通过 S2（{cases} 个装备组合的战斗内效果逐项一致）");
        return 0;
    }
}
