using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Bonyan.Application.Services;
using Bonyan.AspNetCore;
using Bonyan.Modularity;
using Bonyan.Modularity.Abstractions;
using Bonyan.UnitOfWork;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.AspNetCore.Tests;

public sealed class UnitOfWorkHttpTests
{
    [Theory]
    [InlineData("success", true)]
    [InlineData("failure", false)]
    public async Task ActualAutofacProxyAndMiddlewareHonorServiceResult(string mode, bool success)
    {
        await using var host = await Host.StartAsync();
        using var response = await host.Client.PostAsync($"/uow/{mode}", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<ServiceResult<string>>();
        Assert.NotNull(result);
        Assert.Equal(success, result.IsSuccess);
        var transaction = host.Probes[mode];
        Assert.Equal(success ? 1 : 0, transaction.Commits);
        Assert.Equal(success ? 0 : 1, transaction.Rollbacks);
    }

    [Fact]
    public async Task ResponseIsNotSentUntilCommitFinishes()
    {
        await using var host = await Host.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/uow/block");
        var pending = host.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        var transaction = await host.Probes.BlockCreated.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await transaction.CommitEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try { Assert.False(pending.IsCompleted); }
        finally { transaction.ReleaseCommit.TrySetResult(); }
        using var response = await pending;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<ServiceResult<string>>())!.IsSuccess);
        Assert.Equal(1, transaction.Commits);
    }

    [Fact]
    public async Task CommitFailureDiscardsBufferedSuccessResponse()
    {
        await using var host = await Host.StartAsync();
        using var response = await host.Client.PostAsync("/uow/commit-error", null);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private database detail", body);
        Assert.DoesNotContain("successful-body", body);
        Assert.Equal(1, host.Probes["commit-error"].Rollbacks);
    }

    [Fact]
    public async Task OversizeResponseFailsBeforeCommitAndRollsBack()
    {
        await using var host = await Host.StartAsync();
        using var response = await host.Client.PostAsync("/uow/oversize", null);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(0, host.Probes["oversize"].Commits);
        Assert.Equal(1, host.Probes["oversize"].Rollbacks);
    }

    [Fact]
    public async Task IgnoredPathsUseSegmentMatchingAndUnusedReservationsAreSafe()
    {
        await using var host = await Host.StartAsync();
        Assert.Equal("none", await host.Client.GetStringAsync("/stream"));
        Assert.Equal("Reserved", await host.Client.GetStringAsync("/streaming"));
    }

    [Theory]
    [InlineData("GET", "false")]
    [InlineData("HEAD", "false")]
    [InlineData("OPTIONS", "false")]
    [InlineData("POST", "true")]
    public async Task HttpTransactionPolicyUsesRequestSemantics(string method, string expected)
    {
        await using var host = await Host.StartAsync();
        using var request = new HttpRequestMessage(new HttpMethod(method), "/policy");
        using var response = await host.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, Assert.Single(response.Headers.GetValues("X-Transactional")));
    }

    public interface ITestService
    {
        Task<ServiceResult<string>> ExecuteAsync(string mode, CancellationToken cancellationToken = default);
    }

    public class TestService(IBonUnitOfWorkManager manager, ProbeRegistry probes) : ITestService, IBonUnitOfWorkEnabled
    {
        [BonUnitOfWork(true)]
        public virtual async Task<ServiceResult<string>> ExecuteAsync(string mode, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            var current = manager.Current ?? throw new InvalidOperationException("The DI interceptor did not initialize the reservation.");
            var transaction = new ProbeTransaction(mode);
            probes.Add(mode, transaction);
            current.AddTransactionApi("probe", transaction);
            return mode switch
            {
                "failure" => ServiceResult<string>.Failure("expected failure", "Business"),
                "oversize" => ServiceResult<string>.Success(new string('x', 4096)),
                _ => ServiceResult<string>.Success("successful-body")
            };
        }
    }

    public sealed class ProbeRegistry
    {
        private readonly ConcurrentDictionary<string, ProbeTransaction> _transactions = new();
        public TaskCompletionSource<ProbeTransaction> BlockCreated { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ProbeTransaction this[string mode] => _transactions[mode];
        public void Add(string mode, ProbeTransaction transaction)
        {
            _transactions[mode] = transaction;
            if (mode == "block") BlockCreated.TrySetResult(transaction);
        }
    }

    public sealed class ProbeTransaction(string mode) : IBonTransactionApi
    {
        public int Commits { get; private set; }
        public int Rollbacks { get; private set; }
        public TaskCompletionSource CommitEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseCommit { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            CommitEntered.TrySetResult();
            if (mode == "block") await ReleaseCommit.Task.WaitAsync(cancellationToken);
            if (mode == "commit-error") throw new IOException("private database detail");
            Commits++;
        }

        public Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            Rollbacks++;
            return Task.CompletedTask;
        }

        public void Dispose() { }
    }

    public sealed class Root : BonWebModule
    {
        public Root()
        {
            DependOn<BonAspNetCoreModule>();
            DependOn<BonUnitOfWorkModule>();
        }

        public override ValueTask OnApplicationAsync(BonWebApplicationContext context, CancellationToken cancellationToken = default)
        {
            context.Application.UseBonyanExceptionHandling();
            context.Application.UseUnitOfWork();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Host(WebApplication application, HttpClient client, ProbeRegistry probes) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;
        public ProbeRegistry Probes { get; } = probes;

        public static async Task<Host> StartAsync()
        {
            var probes = new ProbeRegistry();
            var builder = BonyanWebApplication.CreateModularBuilder<Root>("uow-http", "UoW HTTP");
            builder.Services.AddSingleton(probes);
            builder.Services.AddTransient<ITestService, TestService>();
            builder.Services.Configure<BonyanAspNetCoreUnitOfWorkOptions>(options =>
            {
                options.IgnoredUrls.Add("/stream");
                options.ResponseMemoryThreshold = 128;
                options.ResponseBufferLimit = 1024;
            });
            var app = await builder.BuildAsync();
            app.Urls.Clear();
            app.Urls.Add("http://127.0.0.1:0");
            app.MapPost("/uow/{mode}", async (string mode, ITestService service, CancellationToken token) =>
                await service.ExecuteAsync(mode, token));
            app.MapGet("/stream", (IBonAmbientBonUnitOfWork ambient) => ambient.UnitOfWork?.State.ToString() ?? "none");
            app.MapGet("/streaming", (IBonAmbientBonUnitOfWork ambient) => ambient.UnitOfWork?.State.ToString() ?? "none");
            app.MapMethods("/policy", ["GET", "HEAD", "OPTIONS", "POST"], (HttpContext context, IUnitOfWorkTransactionBehaviourProvider policy) =>
            {
                context.Response.Headers["X-Transactional"] = policy.IsTransactional == true ? "true" : "false";
                return Results.Ok();
            });
            await app.StartAsync();
            var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!;
            var client = new HttpClient { BaseAddress = new Uri(addresses.Addresses.Single()), Timeout = TimeSpan.FromSeconds(15) };
            return new(app, client, probes);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await application.StopAsync();
            await application.DisposeAsync();
        }
    }
}
