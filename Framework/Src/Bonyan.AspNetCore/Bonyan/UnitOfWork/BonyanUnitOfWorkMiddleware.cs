using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bonyan.UnitOfWork;

/// <summary>
/// Owns the request reservation and withholds response bytes until persistence has completed.
/// Exclude streaming and large-download routes from this middleware.
/// </summary>
public class BonyanUnitOfWorkMiddleware(
    IBonUnitOfWorkManager manager,
    IOptions<BonyanAspNetCoreUnitOfWorkOptions> options,
    ILogger<BonyanUnitOfWorkMiddleware>? logger = null) : IMiddleware
{
    private readonly BonyanAspNetCoreUnitOfWorkOptions _options = options.Value;

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        if (context.WebSockets.IsWebSocketRequest || _options.IgnoredUrls.Any(path =>
                context.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase)))
        {
            await next(context);
            return;
        }

        if (context.Response.HasStarted)
            throw new InvalidOperationException("Unit-of-work middleware must run before the response starts.");

        await using var uow = manager.Reserve(BonUnitOfWork.UnitOfWorkReservationName);
        var originalFeature = context.Features.Get<IHttpResponseBodyFeature>()
            ?? throw new InvalidOperationException("The HTTP response body feature is missing.");
        await using var buffer = new FileBufferingWriteStream(_options.ResponseMemoryThreshold, _options.ResponseBufferLimit);
        context.Response.Body = buffer;
        try
        {
            await next(context);
            await context.Response.BodyWriter.FlushAsync(context.RequestAborted);
            if (context.Response.HasStarted)
                throw new InvalidOperationException("The response started before the unit of work completed.");

            if (context.Response.StatusCode < 400 && !uow.IsRollbackOnly)
                await uow.CompleteAsync(context.RequestAborted);
            else
                await uow.RollbackAsync(CancellationToken.None);
        }
        catch (Exception failure)
        {
            if (!uow.IsCompleted)
            {
                uow.MarkRollbackOnly(failure);
                try { await uow.RollbackAsync(CancellationToken.None); }
                catch (Exception cleanup)
                {
                    failure.Data["Bonyan.UnitOfWork.RollbackError"] = cleanup;
                    logger?.LogError(cleanup, "Request unit-of-work rollback failed for {Path}.", context.Request.Path);
                }
            }

            // Do not leak a buffered success response into the exception response.
            if (!context.Response.HasStarted)
                context.Response.Headers.Clear();
            else
                context.Abort();
            throw;
        }
        finally
        {
            context.Features.Set(originalFeature);
        }

        // A transport failure here cannot undo a confirmed commit.
        await buffer.DrainBufferAsync(originalFeature.Stream, context.RequestAborted);
    }
}
