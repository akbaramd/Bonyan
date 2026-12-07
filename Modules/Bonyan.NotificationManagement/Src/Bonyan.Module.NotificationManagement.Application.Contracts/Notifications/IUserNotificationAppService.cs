using Bonyan.Layer.Application.Services;

namespace Bonyan.Module.NotificationManagement.Application.Contracts.Notifications;

public interface IUserNotificationAppService : IBonApplicationService
{
    Task<UserNotificationListResult> GetListAsync(
        UserNotificationListInput input,
        CancellationToken cancellationToken = default);

    Task<int> GetUnreadCountAsync(CancellationToken cancellationToken = default);

    Task<UserNotificationDto> MarkAsReadAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<int> MarkAllAsReadAsync(CancellationToken cancellationToken = default);
}

public sealed record UserNotificationListInput(
    bool? IsRead = null,
    int Skip = 0,
    int Take = 20);

public sealed record UserNotificationListResult(
    IReadOnlyList<UserNotificationDto> Items,
    int TotalCount,
    int UnreadCount,
    int Skip,
    int Take);

public sealed record UserNotificationDto(
    Guid Id,
    string Title,
    string Message,
    string? Link,
    string? Purpose,
    string? Context,
    bool IsRead,
    DateTime? ReadAt,
    DateTime CreatedAt);
