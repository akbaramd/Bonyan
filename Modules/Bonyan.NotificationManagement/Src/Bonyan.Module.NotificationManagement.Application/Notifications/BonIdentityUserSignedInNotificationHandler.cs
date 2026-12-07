using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bonyan.IdentityManagement.Domain.Users.DomainEvents;
using Bonyan.Mediators;
using Bonyan.Module.NotificationManagement.Domain.Notifications;
using Bonyan.Module.NotificationManagement.Domain.Notifications.Repositories;

namespace Bonyan.Module.NotificationManagement.Application.Notifications;

public sealed class BonIdentityUserSignedInNotificationHandler(
    IBonNotificationRepository notificationRepository)
    : IBonEventHandler<BonIdentityUserSignedInDomainEvent>
{
    public async Task HandleAsync(
        BonIdentityUserSignedInDomainEvent @event,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var userId = @event.UserId.ToString("D");
        var eventPurpose = $"security.login.success:{@event.EventId:N}";

        // Event-specific purpose makes retries idempotent while retaining every distinct login.
        if ((await notificationRepository.GetByPurposeAsync(userId, eventPurpose)).Any())
        {
            return;
        }

        var method = @event.AuthenticationMethod switch
        {
            "dejban" => "Dejban",
            "password-registration" => "password after registration",
            _ => "password"
        };

        await notificationRepository.AddAsync(
            new BonNotification(
                userId,
                "Successful sign-in",
                $"Your account was signed in successfully using {method} at {@event.OccurredAtUtc:u}.",
                link: "/account/security",
                purpose: eventPurpose,
                context: $"auth-method:{@event.AuthenticationMethod}"),
            autoSave: true);
    }
}
