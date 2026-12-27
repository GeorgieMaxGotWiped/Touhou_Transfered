using System;
using System.Collections.Generic;
using TouhouTransfered.Core.State;
using TouhouTransfered.Core.Time;

namespace TouhouTransfered.Tests;

public class StateMachineTests
{
    [Theory]
    [InlineData(0.25, 4, 1)]
    [InlineData(1, 1, 1)]
    [InlineData(2, 1, 2)]
    public void AccumulatesLogicSteps(double factor, int frames, int expected)
    {
        var speed = new SpeedAccumulator();
        speed.SetSpeed(factor);
        int total = 0;
        for (int i = 0; i < frames; i++) total += speed.Advance();
        Assert.Equal(expected, total);
    }

    [Fact]
    public void PushWaitsForBlackoutAndConsumesInput()
    {
        var speed = new SpeedAccumulator();
        var log = new List<string>();
        var machine = new StateMachine();
        var a = new FakeState("A", log);
        var b = new FakeState("B", log);
        machine.Push(a);
        Assert.Same(a, machine.Current);
        machine.LoopStarted = true;
        machine.Push(b);
        Assert.NotNull(machine.Transition);
        Assert.Equal(new[] { "A.Enter" }, log);
        int cleared = 0;
        machine.Tick(0.06, speed, () => cleared++);
        Assert.Same(a, machine.Current);
        Assert.Equal(0, a.Updates);
        Assert.True(cleared > 0);
        machine.Tick(0.06, speed, () => cleared++);
        Assert.Same(b, machine.Current);
        Assert.Equal(new[] { "A.Enter", "A.Pause", "B.Enter" }, log);
        machine.Tick(0.16, speed, () => cleared++);
        Assert.Null(machine.Transition);
        speed.SetSpeed(2);
        speed.ResetAccumulator();
        int before = b.Updates;
        machine.Tick(0.016, speed, () => cleared++);
        Assert.Equal(2, b.Updates - before);
    }

    [Fact]
    public void SwitchStopsRemainingStepsAndResetsAccumulator()
    {
        var machine = new StateMachine();
        var speed = new SpeedAccumulator();
        var log = new List<string>();
        var state = new FakeState("S", log);
        state.OnUpdate = _ => machine.Switch(new FakeState("T", log));
        machine.Push(state);
        machine.LoopStarted = true;
        speed.SetSpeed(2);
        machine.Tick(0.016, speed, () => { });
        Assert.Equal(1, state.Updates);
        Assert.Same(state, machine.Current);
        Assert.NotNull(machine.Transition);
        Assert.Equal(0, speed.Accumulator, 9);
    }

    private sealed class FakeState : Core.State.IGameState
    {
        private readonly string _name;
        private readonly List<string> _log;

        public FakeState(string name, List<string> log)
        {
            _name = name;
            _log = log;
        }

        public int Updates { get; private set; }
        public Action<FakeState>? OnUpdate { get; set; }

        public void Enter() => _log.Add($"{_name}.Enter");
        public void Exit() => _log.Add($"{_name}.Exit");
        public void Pause() => _log.Add($"{_name}.Pause");
        public void Resume() => _log.Add($"{_name}.Resume");

        public void Update(double dt)
        {
            Updates++;
            OnUpdate?.Invoke(this);
        }
    }
}
