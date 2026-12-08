using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace Bonyan.EntityFrameworkCore;

/// <summary>Committed receipt of one message by one logical consumer.</summary>
[PrimaryKey(nameof(ConsumerKey), nameof(MessageId))]
public sealed class BonInboxMessage
{
    [MaxLength(200)]
    public string ConsumerKey { get; private set; } = null!;
    public Guid MessageId { get; private set; }
    public DateTime ReceivedAtUtc { get; private set; }

    private BonInboxMessage() { }

    public BonInboxMessage(string consumerKey, Guid messageId, DateTime receivedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerKey);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(consumerKey.Length, 200);
        if (messageId == Guid.Empty) throw new ArgumentException("Message ID must not be empty.", nameof(messageId));
        ConsumerKey = consumerKey;
        MessageId = messageId;
        ReceivedAtUtc = receivedAtUtc;
    }
}
