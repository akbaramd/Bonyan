using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bonyan.Layer.Application.Services;
using Bonyan.Module.NotificationManagement.Application.Contracts.Notifications;
using Bonyan.Module.NotificationManagement.Domain.Notifications;
using Bonyan.Module.NotificationManagement.Domain.Notifications.Repositories;

namespace Bonyan.Module.NotificationManagement.Application.Notifications;

public class UserNotificationAppService(
    IBonNotificationRepository repository,
    IBonNotificationReadOnlyRepository readOnlyRepository)
    : BonApplicationService, IUserNotificationAppService
{
    public virtual async Task<UserNotificationListResult> GetListAsync(
        UserNotificationListInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();
        var userId = GetRequiredUserId();
        var skip = Math.Max(0, input.Skip);
        var take = Math.Clamp(input.Take, 1, 100);

        var notifications = await readOnlyRepository.FindAsync(notification =>
            notification.UserId == userId &&
            (!input.IsRead.HasValue || notification.IsRead == input.IsRead.Value));
        var ordered = notifications.OrderByDescending(notification => notification.CreatedAt).ToArray();
        var unreadCount = await readOnlyRepository.CountUnreadAsync(userId);

        return new UserNotificationListResult(
            ordered.Skip(skip).Take(take).Select(Map).ToArray(),
            ordered.Length,
            unreadCount,
            skip,
            take);
    }

    public virtual Task<int> GetUnreadCountAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return readOnlyRepository.CountUnreadAsync(GetRequiredUserId());
    }

    public virtual async Task<UserNotificationDto> MarkAsReadAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var notification = await repository.FindByIdAsync(id);
        EnsureOwnedByCurrentUser(notification);
        notification!.MarkAsRead();
        await repository.UpdateAsync(notification, autoSave: true);
        return Map(notification);
    }

    public virtual async Task<int> MarkAllAsReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var userId = GetRequiredUserId();
        await repository.MarkAllAsReadAsync(userId);
        return 0;
    }

    private string GetRequiredUserId()
    {
        if (!BonCurrentUser.IsAuthenticated || !BonCurrentUser.Id.HasValue)
        {
            throw new UnauthorizedAccessException("Authentication is required.");
        }

        return BonCurrentUser.Id.Value.ToString("D");
    }

    private void EnsureOwnedByCurrentUser(BonNotification? notification)
    {
        if (notification == null ||
            !string.Equals(notification.UserId, GetRequiredUserId(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The notification was not found.");
        }
    }

    private static UserNotificationDto Map(BonNotification notification) => new(
        notification.Id,
        notification.Title,
        notification.Message,
        notification.Link,
        notification.Purpose,
        notification.Context,
        notification.IsRead,
        notification.ReadAt,
        notification.CreatedAt);
}
