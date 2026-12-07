using Bonyan.Layer.Domain.Aggregate;

namespace Bonyan.Module.NotificationManagement.Domain.Notifications;

/// <summary>
/// A very simple notification entity that targets a single user and contains only minimal information.
/// </summary>
public class BonNotification : BonFullAggregateRoot<Guid>
{
    /// <summary>
    /// The identifier of the user who should see this notification.
    /// If null, the notification is considered a broadcast to all users.
    /// </summary>
    public string? UserId { get; private set; }

    /// <summary>
    /// The title or short text of the notification.
    /// </summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>
    /// The main body/content of the notification.
    /// </summary>
    public string Message { get; private set; } = string.Empty;

    /// <summary>
    /// Optional link associated with the notification (e.g., a page the user should navigate to).
    /// </summary>
    public string? Link { get; private set; }

    /// <summary>
    /// Indicates whether the user has read this notification.
    /// </summary>
    public bool IsRead { get; private set; }

    /// <summary>
    /// The date/time the notification was read.
    /// </summary>
    public DateTime? ReadAt { get; private set; }

    /// <summary>
    /// The purpose or context of this notification (e.g., "payment_success", "order_confirmation", "welcome", etc.)
    /// </summary>
    public string? Purpose { get; private set; }

    /// <summary>
    /// Indicates whether the notification has been sent to the user.
    /// </summary>
    public bool IsSent { get; private set; }

    /// <summary>
    /// The date/time the notification was sent to the user.
    /// </summary>
    public DateTime? SentAt { get; private set; }

    /// <summary>
    /// Additional context or metadata for the notification (JSON string).
    /// </summary>
    public string? Context { get; private set; }

    protected BonNotification() { }

    public BonNotification(string? userId, string title, string message, string? link = null, string? purpose = null, string? context = null)
    {
        ValidateContent(title, message, link, purpose, context);
        if (userId?.Length > 256)
        {
            throw new ArgumentException("User ID cannot exceed 256 characters.", nameof(userId));
        }

        Id = Guid.NewGuid();
        CreatedAt = DateTime.UtcNow;
        UserId = string.IsNullOrWhiteSpace(userId) ? null : userId.Trim();
        Title = title.Trim();
        Message = message.Trim();
        Link = string.IsNullOrWhiteSpace(link) ? null : link.Trim();
        Purpose = string.IsNullOrWhiteSpace(purpose) ? null : purpose.Trim();
        Context = string.IsNullOrWhiteSpace(context) ? null : context;
        IsRead = false;
        IsSent = false;
    }

    /// <summary>
    /// Marks this notification as read.
    /// </summary>
    public void MarkAsRead()
    {
        if (!IsRead)
        {
            IsRead = true;
            ReadAt = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Marks this notification as sent.
    /// </summary>
    public void MarkAsSent()
    {
        if (!IsSent)
        {
            IsSent = true;
            SentAt = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Updates the message content (admin/internal use).
    /// </summary>
    public void UpdateMessage(string title, string message, string? link = null)
    {
        ValidateContent(title, message, link, Purpose, Context);
        Title = title.Trim();
        Message = message.Trim();
        Link = string.IsNullOrWhiteSpace(link) ? null : link.Trim();
        UpdateModifiedDate();
    }

    /// <summary>
    /// Updates the purpose and context of the notification.
    /// </summary>
    public void UpdatePurpose(string? purpose, string? context = null)
    {
        ValidateContent(Title, Message, Link, purpose, context);
        Purpose = string.IsNullOrWhiteSpace(purpose) ? null : purpose.Trim();
        Context = string.IsNullOrWhiteSpace(context) ? null : context;
        UpdateModifiedDate();
    }

    private static void ValidateContent(
        string title,
        string message,
        string? link,
        string? purpose,
        string? context)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Length > 500)
            throw new ArgumentException("Title is required and cannot exceed 500 characters.", nameof(title));
        if (string.IsNullOrWhiteSpace(message) || message.Length > 4000)
            throw new ArgumentException("Message is required and cannot exceed 4000 characters.", nameof(message));
        if (link?.Length > 1000)
            throw new ArgumentException("Link cannot exceed 1000 characters.", nameof(link));
        if (purpose?.Length > 100)
            throw new ArgumentException("Purpose cannot exceed 100 characters.", nameof(purpose));
        if (context?.Length > 2000)
            throw new ArgumentException("Context cannot exceed 2000 characters.", nameof(context));
    }
}
