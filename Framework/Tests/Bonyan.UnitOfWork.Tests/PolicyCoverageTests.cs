using System.Data;
using System.Reflection;
using Bonyan.Castle.DynamicProxy;
using Bonyan.Exceptions;
using Bonyan.UnitOfWork.Exceptions;
using Castle.DynamicProxy;
using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork.Tests;

public sealed class PolicyCoverageTests
{
    [Fact]
    public void AttributeConstructorsPreserveExplicitAndDefaultOptions()
    {
        var options = new BonUnitOfWorkOptions(true, IsolationLevel.Serializable, 1000);
        new BonUnitOfWorkAttribute().SetOptions(options);
        Assert.True(options.IsTransactional);
        Assert.Equal(1000, options.Timeout);
        new BonUnitOfWorkAttribute(2000).SetOptions(options);
        Assert.Equal(2000, options.Timeout);
        new BonUnitOfWorkAttribute(false, 3000).SetOptions(options);
        Assert.False(options.IsTransactional);
        Assert.Equal(3000, options.Timeout);
        new BonUnitOfWorkAttribute(true, IsolationLevel.ReadCommitted).SetOptions(options);
        Assert.Equal(IsolationLevel.ReadCommitted, options.IsolationLevel);
        new BonUnitOfWorkAttribute(false, IsolationLevel.RepeatableRead, 5000) { AllowMultipleTransactions = true }.SetOptions(options);
        Assert.False(options.IsTransactional);
        Assert.Equal(5000, options.Timeout);
        Assert.Equal(IsolationLevel.RepeatableRead, options.IsolationLevel);
        Assert.True(options.AllowMultipleTransactions);
        Assert.Throws<BonException>(() => new BonUnitOfWorkDefaultOptions { TransactionBehavior = (UnitOfWorkTransactionBehavior)99 }.CalculateIsTransactional(true));
        Assert.Throws<ArgumentException>(() => new UnitOfWorkEventRecord(typeof(int), "wrong", 1));
        Assert.Equal("missing", new BonUnitOfWorkNotFoundException("missing").Message);
    }

    [Fact]
    public void PolicyResolutionHonorsMethodClassAndInterfacePrecedence()
    {
        Assert.True(BonUnitOfWorkHelper.IsUnitOfWorkType(typeof(ConventionService).GetTypeInfo()));
        Assert.True(BonUnitOfWorkHelper.IsUnitOfWorkType(typeof(ClassPolicy).GetTypeInfo()));
        Assert.True(BonUnitOfWorkHelper.IsUnitOfWorkType(typeof(MethodPolicy).GetTypeInfo()));
        Assert.True(BonUnitOfWorkHelper.IsUnitOfWorkType(typeof(InterfacePolicy).GetTypeInfo()));
        Assert.True(BonUnitOfWorkHelper.IsUnitOfWorkType(typeof(ConflictingPolicy).GetTypeInfo()));
        Assert.False(BonUnitOfWorkHelper.IsUnitOfWorkType(typeof(object).GetTypeInfo()));
        Assert.False(BonUnitOfWorkHelper.IsUnitOfWorkMethod(typeof(ClassPolicy).GetMethod(nameof(ClassPolicy.Disabled))!, out var disabled));
        Assert.True(disabled!.IsDisabled);
        Assert.True(BonUnitOfWorkHelper.IsUnitOfWorkMethod(typeof(ClassPolicy).GetMethod(nameof(ClassPolicy.Enabled))!, out var enabled));
        Assert.True(enabled!.IsTransactional);
        Assert.True(BonUnitOfWorkHelper.GetUnitOfWorkAttributeOrNull(typeof(InterfacePolicy).GetMethod(nameof(InterfacePolicy.Run))!)!.IsTransactional);
        Assert.Throws<InvalidOperationException>(() => BonUnitOfWorkHelper.IsUnitOfWorkMethod(typeof(ConflictingPolicy).GetMethod(nameof(ConflictingPolicy.Run))!, out _));
        Assert.False(BonUnitOfWorkHelper.IsUnitOfWorkMethod(typeof(ConventionService).GetMethod(nameof(ConventionService.Static))!, out _));
        Assert.False(BonUnitOfWorkHelper.IsUnitOfWorkMethod(typeof(ConventionService).GetMethod("Private", BindingFlags.NonPublic | BindingFlags.Instance)!, out _));
        Assert.False(BonUnitOfWorkHelper.IsUnitOfWorkMethod(typeof(object).GetMethod(nameof(ToString))!, null, out _));
    }

    [Fact]
    public async Task ConventionInterceptorUsesAmbientAndExplicitProviderPolicies()
    {
        await using var environment = new TestEnvironment();
        var service = new ConventionService(environment.Manager);
        IConvention proxy = MakeProxy(environment, service, new NullUnitOfWorkTransactionBehaviourProvider());
        Assert.False(await proxy.Get());
        Assert.False(await proxy.Find());
        Assert.False(await proxy.Count());
        Assert.False(await proxy.Exists());
        Assert.False(await proxy.Detail());
        Assert.False(await proxy.Paginated());
        Assert.True(await proxy.Write());
        Assert.False(await proxy.Disabled());
        await Assert.ThrowsAsync<IOException>(() => proxy.Throw());
        Assert.Null(environment.Manager.Current);
        await using (var owner = environment.Manager.Begin(isTransactional: true))
        {
            Assert.True(await proxy.Get());
            await owner.CompleteAsync();
        }
        proxy = MakeProxy(environment, service, new ExplicitBehaviour(false));
        Assert.False(await proxy.Write());
    }

    private static IConvention MakeProxy(TestEnvironment environment, ConventionService service, IUnitOfWorkTransactionBehaviourProvider behaviour)
        => new ProxyGenerator().CreateInterfaceProxyWithTarget<IConvention>(service,
            new BonAsyncDeterminationInterceptor<BonUnitOfWorkInterceptor>(new(environment.Manager, Options.Create(new BonUnitOfWorkDefaultOptions()), behaviour)));

    private sealed record ExplicitBehaviour(bool? IsTransactional) : IUnitOfWorkTransactionBehaviourProvider;

    public interface IConvention
    {
        Task<bool> Get();
        Task<bool> Find();
        Task<bool> Count();
        Task<bool> Exists();
        Task<bool> Detail();
        Task<bool> Paginated();
        Task<bool> Write();
        [BonUnitOfWork(IsDisabled = true)] Task<bool> Disabled();
        Task Throw();
    }

    public sealed class ConventionService(IBonUnitOfWorkManager manager) : IConvention, IBonUnitOfWorkEnabled
    {
        private Task<bool> Current() => Task.FromResult(manager.Current!.Options.IsTransactional);
        public Task<bool> Get() => Current();
        public Task<bool> Find() => Current();
        public Task<bool> Count() => Current();
        public Task<bool> Exists() => Current();
        public Task<bool> Detail() => Current();
        public Task<bool> Paginated() => Current();
        public Task<bool> Write() => Current();
        public Task<bool> Disabled() => Task.FromResult(manager.Current is not null);
        public Task Throw() => Task.FromException(new IOException("handler"));
        public static void Static() { }
        private void Private() { }
    }

    [BonUnitOfWork(true)]
    private sealed class ClassPolicy
    {
        [BonUnitOfWork(IsDisabled = true)] public void Disabled() { }
        public void Enabled() { }
    }

    private sealed class MethodPolicy { [BonUnitOfWork] public void Run() { } }
    [BonUnitOfWork(true)] private interface IContract { void Run(); }
    private sealed class InterfacePolicy : IContract { public void Run() { } }
    [BonUnitOfWork(false)] private interface IOtherContract { void Run(); }
    private sealed class ConflictingPolicy : IContract, IOtherContract { public void Run() { } }
}
