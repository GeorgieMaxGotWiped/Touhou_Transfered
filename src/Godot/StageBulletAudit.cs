using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Game;

/// <summary>记录源版与 Godot 同一帧的敌弹差异，分阶段报告首个偏差。</summary>
internal sealed class StageBulletAudit
{
    private readonly Dictionary<string, (int Frame, int Actual, int Expected, double Difference)> _first = new();
    private readonly List<BulletEntity> _alive = new();
    private int _frames;
    private int _disagreements;
    private int _samples;

    public void Compare(int frame, string phase, JsonElement expected, BulletManager bullets)
    {
        _frames++;
        _alive.Clear();
        double sumX = 0, sumY = 0;
        foreach (BulletEntity bullet in bullets.EnemyBullets)
        {
            if (!bullet.Alive)
                continue;
            _alive.Add(bullet);
            sumX += bullet.X;
            sumY += bullet.Y;
        }

        int count = expected[0].GetInt32();
        double delta = Math.Max(Math.Abs(sumX - expected[1].GetDouble()), Math.Abs(sumY - expected[2].GetDouble()));
        JsonElement positions = expected[3];
        int sampleCount = positions.GetArrayLength();
        bool different = count != _alive.Count || delta > 0.5;
        if (count == _alive.Count)
        {
            _samples += sampleCount;
            for (int i = 0; i < sampleCount; i++)
            {
                BulletEntity bullet = _alive[i * (count - 1) / Math.Max(1, sampleCount - 1)];
                JsonElement reference = positions[i];
                double positionDelta = Math.Max(Math.Abs(bullet.X - reference[0].GetDouble()),
                    Math.Abs(bullet.Y - reference[1].GetDouble()));
                double velocityDelta = Math.Max(Math.Abs(bullet.Vx - reference[2].GetDouble()),
                    Math.Abs(bullet.Vy - reference[3].GetDouble()));
                different |= positionDelta > 1e-3 || velocityDelta > 1e-3;
                delta = Math.Max(delta, Math.Max(positionDelta, velocityDelta));
            }
        }
        if (different)
        {
            _disagreements++;
            _first.TryAdd(phase, (frame, _alive.Count, count, delta));
        }
    }

    public bool Print(int stage, int expectedFrames)
    {
        foreach (var (phase, entry) in _first.OrderBy(item => item.Value.Frame))
        {
            GD.Print($"[Parity] {phase} 首差第 {entry.Frame} 帧，敌弹 {entry.Actual}/{entry.Expected}，" +
                     $"坐标或速度偏差 {entry.Difference:0.######}");
        }
        bool pass = _disagreements == 0 && _frames == expectedFrames;
        GD.Print($"[Parity] 第 {stage} 面弹幕 {_frames}/{expectedFrames} 帧，" +
                 $"{_disagreements} 帧有差异，相同弹数下比对 {_samples} 发样本");
        return pass;
    }
}
