using Bonyan.Application.Exceptions;
using Bonyan.TenantManagement.Domain;

namespace Bonyan.TenantManagement.Application.Exceptions;

/// <summary>
/// Custom exception thrown when a tenant cannot be found.
/// </summary>
public class BonTenantNotFoundException : BonApplicationException
{
  /// <summary>
  /// Initializes a new instance of the <see cref="BonTenantNotFoundException"/> class.
  /// </summary>
  /// <param name="tenantId">The ID of the tenant that was not found.</param>
  /// <param name="message">The error message, defaulting to a descriptive message.</param>
  /// <param name="errorCode">A specific error code, defaulting to "TenantNotFound".</param>
  /// <param name="parameters">Additional parameters for logging or debugging.</param>
  public BonTenantNotFoundException(
    BonTenantId? tenantId = null,
    string message = "The specified tenant could not be found.",
    string errorCode = "TenantNotFound",
    object? parameters = null
  ) : base( BonApplicationErrorKind.NotFound, $"{message} | Tenant ID: {tenantId?.Value.ToString()}", errorCode, parameters)
  {
    TenantId = tenantId;
  }

  /// <summary>
  /// Gets the ID of the tenant that was not found.
  /// </summary>
  public BonTenantId? TenantId { get; }
}
