namespace Bonyan.EntityFrameworkCore;

public interface IBonDbContextProvider<TDbContext>
  where TDbContext : IEfDbContext
{
  Task<TDbContext> GetDbContextAsync();

  async Task<TDbContext> GetDbContextAsync(CancellationToken cancellationToken)
  {
      cancellationToken.ThrowIfCancellationRequested();
      var context = await GetDbContextAsync();
      cancellationToken.ThrowIfCancellationRequested();
      return context;
  }
}
