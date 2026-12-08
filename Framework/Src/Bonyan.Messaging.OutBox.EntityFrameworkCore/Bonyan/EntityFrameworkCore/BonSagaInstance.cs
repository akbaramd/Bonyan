using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace Bonyan.EntityFrameworkCore;

/// <summary>Durable saga state, isolated by saga identity and correlation ID.</summary>
[PrimaryKey(nameof(SagaKey), nameof(CorrelationId))]
public sealed class BonSagaInstance
{
    [MaxLength(200)]
    public string SagaKey { get; private set; } = null!;
    [MaxLength(200)]
    public string CorrelationId { get; private set; } = null!;
    public string StateData { get; private set; } = null!;
    [ConcurrencyCheck]
    public long Version { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private BonSagaInstance() { }

    public BonSagaInstance(string sagaKey, string correlationId, string stateData, DateTime now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sagaKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sagaKey.Length, 200);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(correlationId.Length, 200);
        SagaKey = sagaKey;
        CorrelationId = correlationId;
        Update(stateData, now);
    }

    public void Update(string stateData, DateTime now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateData);
        StateData = stateData;
        Version = checked(Version + 1);
        UpdatedAtUtc = now;
    }
}
