using System;

namespace TouhouTransfered.Core.Bullets;

/// <summary>
/// 弹幕场：数组化的子弹容器（结构数组改成并行数组，避免每个对象一次 GC）。
///
/// 位置单位是**逻辑像素**（960×720 坐标系），速度单位是**像素/秒**——
/// 源版按「像素/帧」写，迁移时统一换算成按秒，再乘 dt，才能在不同帧率下一致。
/// </summary>
public sealed class BulletField
{
    private readonly float[] _x;
    private readonly float[] _y;
    private readonly float[] _vx;
    private readonly float[] _vy;
    private readonly float[] _angle;
    private readonly float[] _spin;
    private readonly float[] _scale;
    private readonly int[] _visual;
    private readonly byte[] _r;
    private readonly byte[] _g;
    private readonly byte[] _b;
    private readonly bool[] _alive;

    public BulletField(int capacity)
    {
        Capacity = Math.Max(1, capacity);
        _x = new float[Capacity];
        _y = new float[Capacity];
        _vx = new float[Capacity];
        _vy = new float[Capacity];
        _angle = new float[Capacity];
        _spin = new float[Capacity];
        _scale = new float[Capacity];
        _visual = new int[Capacity];
        _r = new byte[Capacity];
        _g = new byte[Capacity];
        _b = new byte[Capacity];
        _alive = new bool[Capacity];
    }

    public int Capacity { get; }
    public int Alive { get; private set; }

    public bool IsAlive(int index) => _alive[index];
    public float X(int index) => _x[index];
    public float Y(int index) => _y[index];
    public float Angle(int index) => _angle[index];
    public float Scale(int index) => _scale[index];
    public int Visual(int index) => _visual[index];
    public (byte R, byte G, byte B) Tint(int index) => (_r[index], _g[index], _b[index]);

    /// <summary>返回子弹下标；满了返回 -1（调用方可选择淘汰最老的一发）。</summary>
    public int Spawn(float x, float y, float vx, float vy, float angle, float spin, float scale,
                     int visual, byte r = 255, byte g = 255, byte b = 255)
    {
        if (Alive >= Capacity)
            return -1;

        for (int i = 0; i < Capacity; i++)
        {
            if (_alive[i])
                continue;

            _x[i] = x;
            _y[i] = y;
            _vx[i] = vx;
            _vy[i] = vy;
            _angle[i] = angle;
            _spin[i] = spin;
            _scale[i] = scale;
            _visual[i] = visual;
            _r[i] = r;
            _g[i] = g;
            _b[i] = b;
            _alive[i] = true;
            Alive++;
            return i;
        }

        return -1;
    }

    public void Kill(int index)
    {
        if (!_alive[index])
            return;
        _alive[index] = false;
        Alive--;
    }

    public void Clear()
    {
        Array.Clear(_alive);
        Alive = 0;
    }

    /// <summary>推进一帧。越界的子弹直接回收（源版也是出界即失效）。</summary>
    public void Update(double dt, float minX, float minY, float maxX, float maxY, float margin = 48f)
    {
        float f = (float)dt;
        for (int i = 0; i < Capacity; i++)
        {
            if (!_alive[i])
                continue;

            _x[i] += _vx[i] * f;
            _y[i] += _vy[i] * f;
            _angle[i] += _spin[i] * f;

            if (_x[i] < minX - margin || _x[i] > maxX + margin ||
                _y[i] < minY - margin || _y[i] > maxY + margin)
            {
                _alive[i] = false;
                Alive--;
            }
        }
    }
}
