using System.Security.Claims;
using Bonyan.Security.Claims;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bonyan.AspNetCore.Security;

/// <summary>
/// Middleware that maps claims from one type to another based on configuration.
/// Part of the microkernel architecture - provides pluggable claims transformation.
/// </summary>
public class BonyanClaimsMapMiddleware : IMiddleware
{
    private readonly BonyanClaimsMapOptions _options;
    private readonly ILogger<BonyanClaimsMapMiddleware>? _logger;

    public BonyanClaimsMapMiddleware(
        IOptions<BonyanClaimsMapOptions> options,
        ILogger<BonyanClaimsMapMiddleware>? logger = null)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        try
        {
            var currentPrincipalAccessor = context.RequestServices
                .GetRequiredService<IBonCurrentPrincipalAccessor>();

            if (currentPrincipalAccessor.Principal?.Identity?.IsAuthenticated != true)
            {
                _logger?.LogDebug("No authenticated principal found, skipping claims mapping");
            }
            else
            {
                var principal = currentPrincipalAccessor.Principal;
                var mapClaims = principal.Claims
                    .Where(claim => _options.Maps.ContainsKey(claim.Type))
                    .ToList();

                if (mapClaims.Count > 0)
                {
                    var mappedClaims = mapClaims
                        .Select(claim =>
                        {
                            var targetClaimType = _options.Maps[claim.Type]();
                            return new Claim(
                                targetClaimType,
                                claim.Value,
                                claim.ValueType,
                                claim.Issuer,
                                claim.OriginalIssuer);
                        })
                        .Where(mapped => !principal.Claims.Any(existing =>
                            existing.Type == mapped.Type && existing.Value == mapped.Value))
                        .ToList();

                    if (mappedClaims.Count > 0)
                    {
                        principal.AddIdentity(new ClaimsIdentity(mappedClaims));
                    }

                    _logger?.LogDebug("Mapped {ClaimCount} claims for principal", mappedClaims.Count);
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error in claims mapping middleware");
            throw;
        }

        // The rest of the request pipeline is intentionally outside the mapping
        // guard. Downstream failures belong to their originating component and
        // must not be misreported as claims-mapping errors.
        await next(context);
    }
}
