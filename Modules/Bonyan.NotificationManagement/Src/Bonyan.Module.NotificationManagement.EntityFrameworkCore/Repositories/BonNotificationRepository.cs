using Bonyan.EntityFrameworkCore.Repositories;
using Bonyan.DependencyInjection.ServiceProvider;
using Bonyan.Domain;
using Bonyan.Module.NotificationManagement.Domain.Notifications;
using Bonyan.Module.NotificationManagement.Domain.Notifications.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Repositories;

public class BonEfCoreNotificationRepository : EfCoreBonRepository<BonNotification, Guid, IBonNotificationManagementDbContext>, IBonNotificationRepository
{
    public BonEfCoreNotificationRepository(IBonLazyServiceProvider lazyServiceProvider)
    {
        LazyServiceProvider = lazyServiceProvider ?? throw new ArgumentNullException(nameof(lazyServiceProvider));
    }

    protected override IQueryable<BonNotification> PrepareQuery(DbSet<BonNotification> dbSet)
    {
        return base.PrepareQuery(dbSet);
    }

    public async Task<IEnumerable<BonNotification>> GetUnreadAsync(string userId)
    {
        var query = await GetQueryableAsync();
        return await query
            .Where(x => x.UserId == userId && !x.IsRead)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task<IEnumerable<BonNotification>> GetUnsentAsync()
    {
        var query = await GetQueryableAsync();
        return await query
            .Where(x => !x.IsSent)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task<IEnumerable<BonNotification>> GetByPurposeAsync(string purpose)
    {
        var query = await GetQueryableAsync();
        return await query
            .Where(x => x.Purpose == purpose)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task<IEnumerable<BonNotification>> GetByPurposeAsync(string userId, string purpose)
    {
        var query = await GetQueryableAsync();
        return await query
            .Where(x => x.UserId == userId && x.Purpose == purpose)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task MarkAllAsReadAsync(string userId)
    {
        var unreadNotifications = await (await GetQueryableAsync())
            .Where(x => x.UserId == userId && !x.IsRead)
            .ToListAsync();

        foreach (var notification in unreadNotifications)
        {
            notification.MarkAsRead();
        }
    }

    public async Task MarkAsSentAsync(Guid notificationId)
    {
        var notification = await FindByIdAsync(notificationId);
        if (notification != null)
        {
            notification.MarkAsSent();
        }
    }

    public async Task<int> CountUnsentAsync()
    {
        var query = await GetQueryableAsync();
        return await query
            .CountAsync(x => !x.IsSent);
    }
}

public class BonEfCoreNotificationReadOnlyRepository : EfCoreReadonlyRepository<BonNotification, Guid, IBonNotificationManagementDbContext>, IBonNotificationReadOnlyRepository
{
    public BonEfCoreNotificationReadOnlyRepository(IBonLazyServiceProvider lazyServiceProvider)
    {
        LazyServiceProvider = lazyServiceProvider ?? throw new ArgumentNullException(nameof(lazyServiceProvider));
    }

    protected override IQueryable<BonNotification> PrepareQuery(DbSet<BonNotification> dbSet)
    {
        return base.PrepareQuery(dbSet);
    }

    public async Task<IEnumerable<BonNotification>> GetUnreadAsync(string userId)
    {
        var query = await GetQueryableAsync();
        return await query
            .Where(x => x.UserId == userId && !x.IsRead)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task<IEnumerable<BonNotification>> GetUnsentAsync()
    {
        var query = await GetQueryableAsync();
        return await query
            .Where(x => !x.IsSent)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task<IEnumerable<BonNotification>> GetByPurposeAsync(string purpose)
    {
        var query = await GetQueryableAsync();
        return await query
            .Where(x => x.Purpose == purpose)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task<IEnumerable<BonNotification>> GetByPurposeAsync(string userId, string purpose)
    {
        var query = await GetQueryableAsync();
        return await query
            .Where(x => x.UserId == userId && x.Purpose == purpose)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();
    }

    public async Task<int> CountUnreadAsync(string userId)
    {  
        var query = await GetQueryableAsync();
        return await query
            .CountAsync(x => x.UserId == userId && !x.IsRead);
    }

    public async Task<int> CountUnsentAsync()
    {
        var query = await GetQueryableAsync();
        return await query
            .CountAsync(x => !x.IsSent);
    }
}
