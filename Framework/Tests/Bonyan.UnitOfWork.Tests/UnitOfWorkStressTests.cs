using System.Diagnostics;
using Xunit.Abstractions;

namespace Bonyan.UnitOfWork.Tests;

/// <summary>Exercises independent async scopes on a shared manager, not concurrent use of a single DbContext.</summary>
public sealed class UnitOfWorkStressTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Stress")]
    public async Task ParallelOwnersCommitOrRollbackWithoutAmbientLeakage()
    {
        const int workers = 8;
        var operations = int.TryParse(Environment.GetEnvironmentVariable("BONYAN_STRESS_UOW_OPERATIONS"), out var configured)
            ? Math.Clamp(configured, 1000, 100_000) : 20_000;
        await using var environment = new TestEnvironment();
        for (var index = 0; index < 100; index++)
        {
            await using var warmup = environment.Manager.Begin(isTransactional: true);
            await warmup.CompleteAsync();
        }

        var timings = new double[operations];
        var commits = 0;
        var rollbacks = 0;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var elapsed = Stopwatch.StartNew();
        await Parallel.ForAsync(0, operations, new ParallelOptions
        {
            MaxDegreeOfParallelism = workers, CancellationToken = timeout.Token
        }, async (index, token) =>
        {
            var start = Stopwatch.GetTimestamp();
            Assert.Null(environment.Manager.Current);
            var transaction = new TransactionApi([]);
            await using (var owner = environment.Manager.Begin(isTransactional: true))
            {
                owner.AddTransactionApi("transaction", transaction);
                owner.AddItem("operation", index.ToString());
                await using (var child = environment.Manager.Begin())
                {
                    Assert.Equal(owner.Id, child.Id);
                    Assert.Equal(index.ToString(), child.GetItemOrDefault<string>("operation"));
                    await child.CompleteAsync(token);
                }
                if (index % 10 == 0) await owner.RollbackAsync(token);
                else await owner.CompleteAsync(token);
            }
            Assert.Equal(1, transaction.Disposals);
            Assert.Equal(1, transaction.Commits + transaction.Rollbacks);
            Assert.Null(environment.Manager.Current);
            Interlocked.Add(ref commits, transaction.Commits);
            Interlocked.Add(ref rollbacks, transaction.Rollbacks);
            timings[index] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        });
        elapsed.Stop();
        Assert.Equal((operations + 9) / 10, rollbacks);
        Assert.Equal(operations - rollbacks, commits);
        Array.Sort(timings);
        output.WriteLine($"UOW_STRESS operations={operations} workers={workers} committed={commits} rolledBack={rollbacks} elapsedMs={elapsed.Elapsed.TotalMilliseconds:F2} opsPerSec={operations / elapsed.Elapsed.TotalSeconds:F2} p50Ms={Percentile(.50):F4} p95Ms={Percentile(.95):F4} p99Ms={Percentile(.99):F4}");
        double Percentile(double percentile) => timings[(int)Math.Ceiling(operations * percentile) - 1];
    }
}
