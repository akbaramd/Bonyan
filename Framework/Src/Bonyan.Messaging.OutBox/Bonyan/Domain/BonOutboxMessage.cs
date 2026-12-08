using System.ComponentModel.DataAnnotations;
using Bonyan.Domain.Aggregate;

namespace Bonyan.Domain;

/// <summary>A persisted message and its delivery state. A lease identifies one delivery attempt.</summary>
public class BonOutboxMessage : BonFullAggregateRoot<Guid>
{
    public string Destination { get; private set; } = null!;
    public string Payload { get; private set; } = null!;
    public string MessageType { get; private set; } = null!;
    public string CorrelationId { get; private set; } = null!;
    public string Headers { get; private set; } = null!;
    public string ReplyQueueName { get; private set; } = null!;

    public int Attempts { get; private set; }
    public DateTime? NextAttemptAtUtc { get; private set; }
    public Guid? LeaseId { get; private set; }
    public DateTime? LeaseUntilUtc { get; private set; }
    public DateTime? DeadLetteredAtUtc { get; private set; }
    [MaxLength(1024)]
    public string? LastError { get; private set; }

    private BonOutboxMessage() { }

    public static BonOutboxMessage Create(string destination, string payload, string messageType,
        string headers, string? replyQueueName, string? correlationId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        ArgumentException.ThrowIfNullOrWhiteSpace(messageType);
        ArgumentNullException.ThrowIfNull(headers);
        return new()
        {
            Id = Guid.NewGuid(), Destination = destination, Payload = payload,
            MessageType = messageType, Headers = headers,
            ReplyQueueName = replyQueueName ?? string.Empty,
            CorrelationId = string.IsNullOrWhiteSpace(correlationId) ? Guid.NewGuid().ToString() : correlationId
        };
    }

    public void UpdatePayload(string newPayload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newPayload);
        EnsureNotAttempted();
        Payload = newPayload;
    }

    public void UpdateCorrelationId(string? newCorrelationId)
    {
        EnsureNotAttempted();
        CorrelationId = string.IsNullOrWhiteSpace(newCorrelationId) ? Guid.NewGuid().ToString() : newCorrelationId;
    }

    private void EnsureNotAttempted()
    {
        if (Attempts != 0 || LeaseId is not null || DeadLetteredAtUtc is not null)
            throw new InvalidOperationException("An attempted outbox message cannot be modified.");
    }

    internal BonOutboxMessage Snapshot() => (BonOutboxMessage)MemberwiseClone();
    internal void Claim(Guid id, DateTime until) { LeaseId = id; LeaseUntilUtc = until; Attempts++; }
    internal void Renew(DateTime until) => LeaseUntilUtc = until;
    internal void Fail(DateTime now, DateTime? next, string error)
    {
        LeaseId = null; LeaseUntilUtc = null; NextAttemptAtUtc = next; LastError = error;
        DeadLetteredAtUtc = next is null ? now : null;
    }
    internal void Requeue() { Attempts = 0; LeaseId = null; LeaseUntilUtc = null; NextAttemptAtUtc = null; DeadLetteredAtUtc = null; LastError = null; }
}
