namespace Bonyan.Messaging.Abstractions;

/// <summary>Commits a consumer's enlisted database effects at most once per stable message ID. A rolled-back handler may run again.</summary>
public interface IBonMessageInbox
{
    Task<bool> ExecuteAsync(string consumerKey, Guid messageId,
        Func<IServiceProvider, CancellationToken, Task> handler, CancellationToken cancellationToken = default);
}
