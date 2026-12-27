using Godot;
using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Core.State;
using TouhouTransfered.Game.Assets;
using TouhouTransfered.Game.Rendering;

namespace TouhouTransfered.Game.Bench;

/// <summary>
/// 弹幕性能基准（验收 A2：3000 发弹幕 + 20 敌机稳定 60FPS）。
///
/// 弹幕走真实图集槽位（20 种），位置/速度/自转都按战斗区范围随机，
/// 越界后从对面补进来——场上数量恒定，测的是稳定态而不是空场景。
/// </summary>
public sealed class BulletBench : IGameState
{
    private const int BattleX = DisplayOptions.BattleOffsetX;
    private const int BattleY = DisplayOptions.BattleOffsetY;
    private const int BattleW = DisplayOptions.BattleAreaWidth;
    private const int BattleH = DisplayOptions.BattleAreaHeight;

    private static readonly string[] SlotNames =
    {
        "g01_00", "g01_01", "g01_02", "g01_03", "g01_04", "g01_05", "g01_06", "g01_07",
        "g03_00", "g03_01", "g03_02", "g03_03", "g03_04", "g03_05", "g03_06", "g03_07",
        "big0", "big1", "big2", "big3",
    };

    private readonly GameRoot _root;
    private readonly int _targetCount;
    private readonly int _totalFrames;
    private readonly int _warmupFrames = 60;

    private Node2D? _layer;
    private BulletAtlas? _atlas;
    private BulletRenderer? _renderer;
    private BulletField? _field;
    private Pseudo3DBackground? _background;
    private readonly List<Sprite2D> _enemies = new();
    private readonly float[] _enemyPhase = new float[20];
    private readonly Random _random = new(20261106);

    private readonly List<double> _intervals = new();
    private readonly List<double> _workMs = new();
    private int _frame;
    private double _elapsed;
    private ulong _lastUsec;
    private bool _finished;

    public BulletBench(GameRoot root, int count, int totalFrames)
    {
        _root = root;
        _targetCount = Math.Max(1, count);
        _totalFrames = Math.Max(_warmupFrames + 30, totalFrames);
    }

    public void Enter()
    {
        _layer = new Node2D { Name = "BulletBenchLayer" };
        _root.Presenter.Viewport.AddChild(_layer);

        var backdrop = new BenchBackdrop();
        _layer.AddChild(backdrop);

        // 真实的伪 3D 背景：验证「shader 背景 + MultiMesh 弹幕」能叠在一起跑
        _background = new Pseudo3DBackground();
        _layer.AddChild(_background);
        _background.Setup("backgrounds/stage1/floor.png", "backgrounds/stage1/wall2.png",
                          new Color(8 / 255f, 8 / 255f, 24 / 255f),
                          BattleW, BattleH,
                          "_generated/tiles/stage1_floor.png", "_generated/tiles/stage1_wall.png");

        _atlas = new BulletAtlas();
        _renderer = new BulletRenderer(_layer);
        _field = new BulletField(_targetCount + 256);

        for (int i = 0; i < SlotNames.Length; i++)
        {
            Texture2D? texture = _atlas.Get(SlotNames[i]);
            if (texture != null)
                _renderer.Register(i, texture, _targetCount + 64);
        }

        SpawnEnemies();
        for (int i = 0; i < _targetCount; i++)
            SpawnBullet(randomY: true);

        GD.Print($"[Bench] 开始：{_targetCount} 发弹幕 + {_enemies.Count} 敌机，共 {_totalFrames} 帧");
    }

    public void Exit()
    {
        _background = null;
        _layer?.QueueFree();
        _layer = null;
    }

    public void Pause() { }
    public void Resume() { }

    public void Update(double dt)
    {
        if (_finished)
            return;

        ulong t0 = Time.GetTicksUsec();
        if (_lastUsec != 0 && _frame >= _warmupFrames)
            _intervals.Add((t0 - _lastUsec) / 1000.0);
        _lastUsec = t0;

        _elapsed += dt;
        _frame++;

        _background?.Advance(dt, 0.6);

        // 1) 推进弹幕，掉出场的从顶端补回来，保持数量恒定
        _field!.Update(dt, 0, 0, BattleW, BattleH);
        int spawnBudget = _targetCount - _field.Alive;
        for (int i = 0; i < spawnBudget; i++)
            SpawnBullet(randomY: false);

        // 2) 敌机做正弦横移（占位，模拟 20 个会动的实体）
        UpdateEnemies(dt);

        // 3) 提交渲染：每帧把存活子弹写进各自的 MultiMesh
        _renderer!.Begin();
        for (int i = 0; i < _field.Capacity; i++)
        {
            if (!_field.IsAlive(i))
                continue;

            (byte r, byte g, byte b) = _field.Tint(i);
            float size = SlotNames[_field.Visual(i)].StartsWith("big") ? 32f : 16f;
            _renderer.Submit(_field.Visual(i),
                             _field.X(i) + BattleX,
                             _field.Y(i) + BattleY,
                             _field.Angle(i),
                             size * _field.Scale(i),
                             new Color(r / 255f, g / 255f, b / 255f, 1f));
        }
        _renderer.End();

        ulong t1 = Time.GetTicksUsec();
        _workMs.Add((t1 - t0) / 1000.0);

        _root.ExtraStatus = new[]
        {
            $"基准：{_field.Alive}/{_targetCount} 发弹幕 · {_enemies.Count} 敌机 · 第 {_frame}/{_totalFrames} 帧",
            $"本帧 CPU {_workMs[^1]:0.00} ms    批次 {_renderer.BatchCount}    实例 {_field.Alive}",
        };

        if (_frame >= _totalFrames)
            Finish();
    }

    private void SpawnBullet(bool randomY)
    {
        float y = randomY ? (float)(_random.NextDouble() * BattleH) : -12f;
        float x = (float)(_random.NextDouble() * BattleW);
        double angle = _random.NextDouble() * Math.PI * 2;
        float speed = 40f + (float)_random.NextDouble() * 160f;
        int visual = _random.Next(SlotNames.Length);

        _field!.Spawn(x, y,
                      (float)Math.Cos(angle) * speed,
                      (float)Math.Sin(angle) * speed + 20f,
                      (float)(_random.NextDouble() * Math.PI * 2),
                      (float)((_random.NextDouble() - 0.5) * 3.0),
                      0.85f + (float)_random.NextDouble() * 0.3f,
                      visual,
                      (byte)(180 + _random.Next(76)),
                      (byte)(180 + _random.Next(76)),
                      (byte)(200 + _random.Next(56)));
    }

    private void SpawnEnemies()
    {
        Texture2D? fairy = AssetLibrary.LoadTexture("sprites/enemies/stage1/fairy.png");
        for (int i = 0; i < 20; i++)
        {
            var sprite = new Sprite2D
            {
                Texture = fairy,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                // 源版敌机贴图是 320×320，按目标高度 64px 缩放（enemy.py 的 sprite_height 口径）
                Position = new Vector2(BattleX + 70 + (i % 5) * 110, BattleY + 90 + (i / 5) * 130),
                Scale = new Vector2(0.2f, 0.2f),
            };
            _layer!.AddChild(sprite);
            _enemies.Add(sprite);
            _enemyPhase[i] = (float)(_random.NextDouble() * Math.PI * 2);
        }
    }

    private void UpdateEnemies(double dt)
    {
        for (int i = 0; i < _enemies.Count; i++)
        {
            _enemyPhase[i] += (float)dt * 0.8f;
            Vector2 basePos = _enemies[i].Position;
            basePos.X += (float)Math.Sin(_enemyPhase[i]) * 30f * (float)dt;
            basePos.Y += (float)Math.Cos(_enemyPhase[i] * 0.7f) * 18f * (float)dt;
            _enemies[i].Position = basePos;
        }
    }

    private void Finish()
    {
        _finished = true;

        if (_intervals.Count == 0)
        {
            GD.PrintErr("[Bench] 没有采样到任何帧");
            _root.GetTree().Quit(1);
            return;
        }

        var sorted = new List<double>(_intervals);
        sorted.Sort();
        double avg = 0;
        foreach (double v in _intervals) avg += v;
        avg /= _intervals.Count;
        double p99 = sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(sorted.Count * 0.99))];
        double max = sorted[^1];
        int drops = 0;
        foreach (double v in _intervals)
            if (v > 25.0) drops++;

        var workSorted = new List<double>(_workMs);
        workSorted.Sort();
        double workAvg = 0;
        foreach (double v in _workMs) workAvg += v;
        workAvg /= _workMs.Count;
        double workP99 = workSorted[(int)Math.Min(workSorted.Count - 1, Math.Floor(workSorted.Count * 0.99))];

        int instances = _renderer!.RenderedCount;
        GD.Print($"[Bench] 场景：{instances} 发弹幕 + {_enemies.Count} 敌机，批次 {_renderer.BatchCount}");
        GD.Print($"[Bench] 帧间隔：平均 {avg:0.00} ms  P99 {p99:0.00} ms  最大 {max:0.00} ms  → {1000.0 / avg:0.0} FPS");
        GD.Print($"[Bench] 掉帧（>25ms）：{drops}/{_intervals.Count}（{100.0 * drops / _intervals.Count:0.00}%）");
        GD.Print($"[Bench] 本帧 CPU（推进+提交）：平均 {workAvg:0.00} ms  P99 {workP99:0.00} ms");
        GD.Print($"[Bench] 判定：{(drops == 0 && avg <= 17.0 ? "通过 A2（60FPS 稳定）" : "未通过 A2")}");

        string? capture = _root.CapturePath;
        if (!string.IsNullOrEmpty(capture))
            _root.SaveCapture(capture);

        _root.GetTree().Quit(drops == 0 && avg <= 17.0 ? 0 : 2);
    }
}
