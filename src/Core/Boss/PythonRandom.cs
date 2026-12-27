namespace TouhouTransfered.Core.Boss;

using System;
using System.Numerics;

/// <summary>Python random.Random 的整数种子、浮点采样和离散抽取。</summary>
internal sealed class PythonRandom
{
    private const int Length = 624;
    private readonly uint[] _state = new uint[Length];
    private int _next = Length;

    public PythonRandom(uint seed)
    {
        unchecked
        {
            _state[0] = 19650218;
            for (int i = 1; i < Length; i++)
            {
                uint previous = _state[i - 1];
                _state[i] = 1812433253 * (previous ^ (previous >> 30)) + (uint)i;
            }
            int index = 1;
            for (int i = 0; i < Length; i++)
            {
                uint previous = _state[index - 1];
                _state[index] = (_state[index] ^ ((previous ^ (previous >> 30)) * 1664525)) + seed;
                AdvanceSeedIndex(ref index);
            }
            for (int i = 0; i < Length - 1; i++)
            {
                uint previous = _state[index - 1];
                _state[index] = (_state[index] ^ ((previous ^ (previous >> 30)) * 1566083941)) - (uint)index;
                AdvanceSeedIndex(ref index);
            }
            _state[0] = 0x80000000;
        }
    }

    private void AdvanceSeedIndex(ref int index)
    {
        if (++index != Length)
            return;
        _state[0] = _state[^1];
        index = 1;
    }

    private uint NextWord()
    {
        if (_next == Length)
        {
            for (int i = 0; i < Length; i++)
            {
                uint joined = (_state[i] & 0x80000000) | (_state[(i + 1) % Length] & 0x7fffffff);
                _state[i] = _state[(i + 397) % Length] ^ (joined >> 1) ^
                    ((joined & 1) != 0 ? 0x9908b0dfU : 0U);
            }
            _next = 0;
        }
        uint value = _state[_next++];
        value ^= value >> 11;
        value ^= (value << 7) & 0x9d2c5680;
        value ^= (value << 15) & 0xefc60000;
        return value ^ (value >> 18);
    }

    public double Uniform(double low, double high)
    {
        uint highBits = NextWord() >> 5, lowBits = NextWord() >> 6;
        double sample = (highBits * 67108864.0 + lowBits) / 9007199254740992.0;
        return low + (high - low) * sample;
    }

    public int NextIndex(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        int shift = BitOperations.LeadingZeroCount((uint)count);
        uint value;
        do
            value = NextWord() >> shift;
        while (value >= count);
        return (int)value;
    }

    public int BinaryChoice() => NextIndex(2);
}
