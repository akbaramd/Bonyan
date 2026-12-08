namespace Bonyan.Messaging.OutBox;

/// <summary>Delivery policy. Attempts include claims abandoned by crashed workers.</summary>
public sealed class BonOutboxDeliveryOptions
{
    public int BatchSize { get; set; } = 100;
    /// <summary>Maximum simultaneous deliveries per worker. Higher values require a thread-safe producer and store; ordering is not guaranteed.</summary>
    public int MaxConcurrentDeliveries { get; set; } = 1;
    public int MaxAttempts { get; set; } = 10;
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(2);
    public TimeSpan InitialRetryDelay { get; set; } = TimeSpan.FromSeconds(2);
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    internal BonOutboxDeliveryOptions Snapshot()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(BatchSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxConcurrentDeliveries);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MaxConcurrentDeliveries, 32);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxAttempts);
        if (LeaseDuration < TimeSpan.FromSeconds(3) || InitialRetryDelay < TimeSpan.Zero ||
            MaxRetryDelay < InitialRetryDelay || PollInterval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(LeaseDuration), "Invalid outbox delivery timing.");
        return (BonOutboxDeliveryOptions)MemberwiseClone();
    }

    internal DateTime? NextAttempt(DateTime now, int attempts) =>
        attempts >= MaxAttempts ? null : now.AddTicks((long)Math.Min(MaxRetryDelay.Ticks,
            InitialRetryDelay.Ticks * Math.Pow(2, Math.Min(attempts - 1, 30))));
}
