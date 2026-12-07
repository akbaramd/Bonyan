namespace Bonyan.UnitOfWork;

/// <summary>Utilities for state scoped to the owning unit of work.</summary>
public static class UnitOfWorkExtensions
{
    public static bool IsReservedFor(this IBonUnitOfWork unitOfWork, string reservationName)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentException.ThrowIfNullOrWhiteSpace(reservationName);
        return unitOfWork.IsReserved && string.Equals(unitOfWork.ReservationName, reservationName, StringComparison.Ordinal);
    }

    public static void AddItem<TValue>(this IBonUnitOfWork unitOfWork, string key, TValue value) where TValue : class
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        lock (unitOfWork.Items) unitOfWork.Items[key] = value;
    }

    public static TValue? GetItemOrDefault<TValue>(this IBonUnitOfWork unitOfWork, string key) where TValue : class
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (unitOfWork.Items)
            return unitOfWork.Items.TryGetValue(key, out var value) ? (TValue)value : null;
    }

    public static TValue GetOrAddItem<TValue>(this IBonUnitOfWork unitOfWork, string key, Func<string, TValue> factory) where TValue : class
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);
        lock (unitOfWork.Items)
        {
            if (unitOfWork.Items.TryGetValue(key, out var value)) return (TValue)value;
            var created = factory(key) ?? throw new InvalidOperationException("The item factory returned null.");
            unitOfWork.Items.Add(key, created);
            return created;
        }
    }

    public static void RemoveItem(this IBonUnitOfWork unitOfWork, string key)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (unitOfWork.Items) unitOfWork.Items.Remove(key);
    }
}
