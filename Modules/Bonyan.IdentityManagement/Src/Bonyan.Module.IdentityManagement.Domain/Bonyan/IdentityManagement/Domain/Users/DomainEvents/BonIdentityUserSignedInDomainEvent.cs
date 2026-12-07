using Bonyan.Layer.Domain.DomainEvent.Abstractions;

namespace Bonyan.IdentityManagement.Domain.Users.DomainEvents;

public sealed record BonIdentityUserSignedInDomainEvent(
    Guid EventId,
    Guid UserId,
    string UserName,
    string AuthenticationMethod,
    DateTime OccurredAtUtc) : IBonDomainEvent
{
    public static BonIdentityUserSignedInDomainEvent Create(
        BonIdentityUser user,
        string authenticationMethod)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (string.IsNullOrWhiteSpace(authenticationMethod))
        {
            throw new ArgumentException("Authentication method is required.", nameof(authenticationMethod));
        }

        return new BonIdentityUserSignedInDomainEvent(
            Guid.NewGuid(),
            user.Id.Value,
            user.UserName,
            authenticationMethod.Trim(),
            DateTime.UtcNow);
    }
}
