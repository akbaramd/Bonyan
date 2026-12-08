using Bonyan.Messaging.Abstractions;
using Bonyan.Messaging.Saga;
using Bonyan.StateMachine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Reflection;

namespace Bonyan.Messaging.RabbitMQ.HostedServices;

/// <summary>Routes broker deliveries to a durable saga executor; no in-memory fallback is permitted.</summary>
public class RabbitMqSagaBackgroundService(
    IServiceProvider services, RabbitMQSagaTypeAccessor registrations,
    IBonMessageSubscriber subscriber, ILogger<RabbitMqSagaBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var mappings = registrations.GetAllSagas().ToArray();
        if (mappings.Length > 0) _ = services.GetRequiredService<IBonSagaExecutor>();
        foreach (var registration in mappings)
        {
            typeof(RabbitMqSagaBackgroundService).GetMethod(nameof(Register), BindingFlags.NonPublic | BindingFlags.Instance)!
                .MakeGenericMethod(registration.SagaType, registration.InstanceType)
                .Invoke(this, [registration.QueueName, stoppingToken]);
        }
        try { await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private void Register<TSaga, TInstance>(string queue, CancellationToken stoppingToken)
        where TSaga : BonMessagingSagaMachine<TInstance>
        where TInstance : class, IStateInstance, new()
    {
        using var scope = services.CreateScope();
        var saga = scope.ServiceProvider.GetRequiredService<TSaga>();
        foreach (var eventType in saga.DefinedEvents)
            typeof(RabbitMqSagaBackgroundService).GetMethod(nameof(Subscribe), BindingFlags.NonPublic | BindingFlags.Instance)!
                .MakeGenericMethod(typeof(TSaga), typeof(TInstance), eventType).Invoke(this, [queue, stoppingToken]);
    }

    private void Subscribe<TSaga, TInstance, TEvent>(string queue, CancellationToken stoppingToken)
        where TSaga : BonMessagingSagaMachine<TInstance>
        where TInstance : class, IStateInstance, new()
        where TEvent : class
    {
        subscriber.Subscribe<TEvent>($"saga.{queue}.{typeof(TEvent).Name}", async context =>
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                using var delivery = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, context.CancellationToken);
                await using var scope = services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IBonSagaExecutor>()
                    .ExecuteAsync<TSaga, TInstance, TEvent>(queue, context, delivery.Token);
            }
            catch (Exception failure)
            {
                logger.LogError(failure, "Saga {Saga} failed for message {MessageId}.", queue, context.MessageId);
                throw;
            }
        });
    }
}
