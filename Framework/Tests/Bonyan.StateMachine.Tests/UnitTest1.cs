namespace Bonyan.StateMachine.Tests;

public sealed class TestStateMachineTests
{
    [Fact]
    public async Task RegistrationAndConfirmationTransition()
    {
        var machine = new TestStateMachine();
        var state = new TestStateMachine.TestInstance();
        await machine.ProcessAsync(state, new TestStateMachine.RegisterEvent { UserId = "user", Message = "register" });
        Assert.Equal("Registered", state.State);
        Assert.Equal("user", state.Id);
        await machine.ProcessAsync(state, new TestStateMachine.ConfirmEvent { ApproverId = "approver" });
        Assert.Equal("Confirmed", state.State);
        await Assert.ThrowsAsync<InvalidOperationException>(() => machine.ProcessAsync(state, new TestStateMachine.RegisterEvent()));
    }

    [Fact]
    public async Task ExactHandlerWinsAndAsynchronousActionsAreAwaitedInOrder()
    {
        var machine = new OrderedMachine();
        var state = new Instance();
        await machine.ProcessAsync(state, new Event());
        Assert.Equal("Final", state.State);
        Assert.Equal(new[] { "first", "async", "last", "final" }, state.Trace);
        await machine.ProcessAsync(state, new Event());
        Assert.Equal("fallback", state.Trace[^1]);
    }

    [Fact]
    public async Task FailurePropagatesWithoutAdvancingState()
    {
        var machine = new OrderedMachine();
        var state = new Instance();
        Exception? observed = null;
        machine.OnError = (_, error) => observed = error;
        var error = await Assert.ThrowsAsync<IOException>(() => machine.ProcessAsync(state, new Event { Fail = true }));
        Assert.Same(error, observed);
        Assert.Equal("Initial", state.State);
        Assert.Equal(new[] { "first" }, state.Trace);
    }

    private sealed class Instance : IStateInstance
    {
        public string State { get; set; } = "Initial";
        public List<string> Trace { get; } = [];
    }
    private sealed class Event { public bool Fail { get; set; } }

    private sealed class OrderedMachine : BonStateMachine<Instance>
    {
        public OrderedMachine()
        {
            DefineEvent<Event>();
            DuringAny(OnEvent<Event>().Then((state, _) => state.Trace.Add("fallback")));
            Initially(OnEvent<Event>().Then((state, _) => state.Trace.Add("first"))
                .ThenAsync(async (state, message) => { await Task.Yield(); if (message.Fail) throw new IOException("failure"); state.Trace.Add("async"); })
                .Then((state, _) => state.Trace.Add("last")).Finalize());
            Finally(state => state.Trace.Add("final"));
        }
    }
}
