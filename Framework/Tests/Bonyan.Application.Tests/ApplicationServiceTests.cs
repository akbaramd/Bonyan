using System.Net;
using System.Net.Http.Json;
using Bonyan.Application.Dto;
using Bonyan.Application.Exceptions;
using Bonyan.Application.Services;
using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Domain.Entities;
using Bonyan.Domain.Repository.Abstractions;
using Bonyan.EntityFrameworkCore;
using Bonyan.EntityFrameworkCore.Repositories;
using Bonyan.ExceptionHandling;
using Bonyan.Http.Client;
using Bonyan.Modularity;
using Bonyan.ObjectMapping;
using Bonyan.Validation;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bonyan.Application.Tests;

public sealed class ApplicationServiceTests
{
    [Fact]
    public async Task CrudUsesSeparateListAndDetailDtosAndPersistsWrites()
    {
        await using var db = await Database.CreateAsync();
        IBonCrudAppService<int, BonPaginateDto, Create, Update, Detail, ListItem> service = db.Service;
        var created = await service.CreateAsync(new Create("one"));
        Assert.True(created.IsSuccess);
        Assert.True(created.Result.Id > 0);
        var id = created.Result.Id;
        var updated = await service.UpdateAsync(id, new Update("changed"));
        Assert.Equal("changed", updated.Result.Name);
        var detail = await service.DetailAsync(id);
        Assert.Equal("changed", detail.Result.Name);
        var page = await service.PaginatedAsync(new BonPaginateDto { Take = 1 });
        Assert.Equal(1, page.Result.TotalCount);
        Assert.IsType<ListItem>(Assert.Single(page.Result.Results));
        Assert.True((await service.DeleteAsync(id)).IsSuccess);
        Assert.Equal(0, await db.Context.Items.CountAsync());
    }

    [Fact]
    public async Task MissingEntitiesAndCancellationHaveDistinctOutcomes()
    {
        await using var db = await Database.CreateAsync();
        Assert.Equal("NotFound", (await db.Service.DetailAsync(99)).ErrorCode);
        Assert.Equal("NotFound", (await db.Service.UpdateAsync(99, new Update("changed"))).ErrorCode);
        Assert.Equal("NotFound", (await db.Service.DeleteAsync(99)).ErrorCode);
        using var source = new CancellationTokenSource();
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => db.Service.CreateAsync(new Create("cancel"), source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => db.Service.PaginatedAsync(new BonPaginateDto(), source.Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => db.Service.PaginatedAsync(new BonPaginateDto { Take = -1 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => db.Service.PaginatedAsync(new BonPaginateDto { Take = BonPaginateDto.MaxPageSize + 1 }));
        Assert.Equal(0, await db.Context.Items.CountAsync());
    }

    [Fact]
    public async Task DefaultPageUsesStableKeyOrder()
    {
        await using var db = await Database.CreateAsync();
        db.Context.Items.AddRange(new Item { Id = 20, Name = "last" }, new Item { Id = 10, Name = "first" });
        await db.Context.SaveChangesAsync();
        var page = await db.Service.PaginatedAsync(new BonPaginateDto { Skip = 1, Take = 1 });
        Assert.Equal("last", Assert.Single(page.Result.Results).Name);
        Assert.Equal(2, page.Result.TotalCount);
    }

    [Fact]
    public async Task InfrastructureErrorsAreNotConvertedToBusinessFailure()
    {
        await using var db = await Database.CreateAsync();
        db.Mapper.Fail = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.Service.CreateAsync(new Create("failure")));
        Assert.Equal(0, await db.Context.Items.CountAsync());
    }

    [Fact]
    public async Task UpdateCannotChangeIdentityThroughMapping()
    {
        await using var db = await Database.CreateAsync();
        var id = (await db.Service.CreateAsync(new Create("one"))).Result.Id;
        db.Mapper.ChangeIdentity = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.Service.UpdateAsync(id, new Update("changed")));
        db.Context.ChangeTracker.Clear();
        Assert.Equal("one", (await db.Context.Items.SingleAsync()).Name);
    }

    [Fact]
    public async Task DefaultValidationModuleActuallyValidatesInputAndPreservesDetails()
    {
        await using var app = new BonModularityApplication<BonValidationModule>(new ServiceCollection(), "validation", "Validation");
        using var scope = app.ServiceProvider.CreateScope();
        var validator = scope.ServiceProvider.GetRequiredService<IMethodInvocationValidator>();
        var method = typeof(ValidatedService).GetMethod(nameof(ValidatedService.Run))!;
        var target = new ValidatedService();
        var invalid = new MethodInvocationValidationContext(target, method,
            [new BonPaginateDto { Take = -1 }, CancellationToken.None]);
        var failure = await Assert.ThrowsAsync<BonyanValidationException>(() => validator.ValidateAsync(invalid));
        Assert.Contains(failure.Errors, error => error.MemberNames.Contains("Take"));
        await validator.ValidateAsync(new MethodInvocationValidationContext(target, method,
            [new BonPaginateDto { Take = 1 }, CancellationToken.None]));
    }

    [Fact]
    public void HttpBoundaryMapsExpectedErrorsAndHidesUnexpectedDetails()
    {
        var mapper = new DefaultExceptionToHttpResultMapper();
        var context = new DefaultHttpContext();
        Assert.Equal(409, mapper.MapToHttpResult(new BonApplicationException(BonApplicationErrorKind.Conflict, "conflict"), context).StatusCode);
        var result = mapper.MapToHttpResult(new InvalidOperationException("private connection string"), context);
        Assert.Equal(500, result.StatusCode);
        var body = Assert.IsType<HttpExceptionModel>(result.ResponseBody);
        Assert.DoesNotContain("private connection string", body.Message);
        var validation = mapper.MapToHttpResult(new BonyanValidationException([new("required", ["Name"])]), context);
        Assert.Equal(400, validation.StatusCode);
        Assert.Equal("VALIDATION_FAILED", Assert.IsType<HttpExceptionModel>(validation.ResponseBody).Code);
    }

    [Fact]
    public async Task RemoteProxyDeserializesResultAndPassesCancellation()
    {
        using var handler = new FakeRemoteHandler();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://example.test/") };
        var service = BonApplicationServiceClientProxy<IRemoteService>.Create(client, new BonRemoteServiceClientOptions());
        var result = await service.DetailAsync(7, CancellationToken.None);
        Assert.Equal(7, result.Result.Id);
        Assert.Equal("remote", result.Result.Name);
        Assert.Equal("/api/app/items/7", handler.Path);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.DetailAsync(7, cancellation.Token));
    }

    public interface IRemoteService : IBonApplicationService
    {
        Task<ServiceResult<Detail>> DetailAsync(int id, CancellationToken cancellationToken = default);
    }

    private sealed class FakeRemoteHandler : HttpMessageHandler
    {
        public string? Path { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Path = request.RequestUri!.AbsolutePath;
            object payload = Path == "/api/bonyan/application-services"
                ? new BonRemoteServiceDescription[]
                {
                    new("items", [typeof(IRemoteService).FullName!],
                        [new("DetailAsync", "detail", "GET", "/api/app/items/{id}",
                            [new("id", "System.Int32", "Path", false),
                             new("cancellationToken", "System.Threading.CancellationToken", "Special", true)])])
                }
                : ServiceResult<Detail>.Success(new(7, "remote"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(payload, payload.GetType()) });
        }
    }

    public sealed class ValidatedService
    {
        public void Run(BonPaginateDto input, CancellationToken cancellationToken) { }
    }

    public sealed record Create(string Name);
    public sealed record Update(string Name);
    public sealed record Detail(int Id, string Name);
    public sealed record ListItem(string Name);

    public sealed class Item : BonEntity<int>
    {
        public string Name { get; set; } = "";
    }

    public sealed class ItemService : AbstractCrudAppService<Item, int, BonPaginateDto, Detail, ListItem, Create, Update>;

    private sealed class TestMapper : IBonObjectMapper
    {
        public bool Fail { get; set; }
        public bool ChangeIdentity { get; set; }

        public TDestination Map<TDestination>(object source)
        {
            if (Fail) throw new InvalidOperationException("Mapping engine unavailable.");
            object result = source switch
            {
                Create create => new Item { Name = create.Name },
                Item item when typeof(TDestination) == typeof(Detail) => new Detail(item.Id, item.Name),
                Item item when typeof(TDestination) == typeof(ListItem) => new ListItem(item.Name),
                _ => throw new NotSupportedException()
            };
            return (TDestination)result;
        }

        public TDestination Map<TSource, TDestination>(TSource source) => Map<TDestination>(source!);

        public TDestination Map<TSource, TDestination>(TSource source, TDestination destination)
        {
            if (source is Update update && destination is Item item)
            {
                item.Name = update.Name;
                if (ChangeIdentity) item.Id = 100;
                return destination;
            }
            throw new NotSupportedException();
        }
    }

    public sealed class Context(DbContextOptions<Context> options) : BonDbContext<Context>(options)
    {
        public DbSet<Item> Items => Set<Item>();
    }

    private sealed class ContextProvider(Context context) : IBonDbContextProvider<Context>
    {
        public Task<Context> GetDbContextAsync() => Task.FromResult(context);
    }

    private sealed class Database(SqliteConnection connection, Context context, ServiceProvider provider, TestMapper mapper) : IAsyncDisposable
    {
        public Context Context { get; } = context;
        public TestMapper Mapper { get; } = mapper;
        public ItemService Service { get; } = new() { LazyServiceProvider = new BonLazyServiceProvider(provider) };

        public static async Task<Database> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var context = new Context(new DbContextOptionsBuilder<Context>().UseSqlite(connection).Options);
            await context.Database.EnsureCreatedAsync();
            var mapper = new TestMapper();
            var services = new ServiceCollection()
                .AddSingleton<IBonDbContextProvider<Context>>(new ContextProvider(context))
                .AddSingleton<IBonObjectMapper>(mapper)
                .AddScoped<IBonRepository<Item, int>>(sp => new EfCoreBonRepository<Item, int, Context>
                    { LazyServiceProvider = new BonLazyServiceProvider(sp) })
                .AddScoped<IBonReadOnlyRepository<Item, int>>(sp => new EfCoreReadonlyRepository<Item, int, Context>
                    { LazyServiceProvider = new BonLazyServiceProvider(sp), IsChangeTrackingEnabled = false });
            return new Database(connection, context, services.BuildServiceProvider(), mapper);
        }

        public async ValueTask DisposeAsync()
        {
            await provider.DisposeAsync();
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
