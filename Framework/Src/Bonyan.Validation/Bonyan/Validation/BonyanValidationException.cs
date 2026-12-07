using System.ComponentModel.DataAnnotations;

namespace Bonyan.Validation;

/// <summary>Reports input validation failures with their associated members.</summary>
public sealed class BonyanValidationException : Exception
{
    public BonyanValidationException(IEnumerable<ValidationResult> errors)
        : base("One or more input values are invalid.")
    {
        ArgumentNullException.ThrowIfNull(errors);
        Errors = Array.AsReadOnly(errors.Select(error =>
            new ValidationResult(error.ErrorMessage, error.MemberNames.ToArray())).ToArray());
        if (Errors.Count == 0) throw new ArgumentException("At least one validation error is required.", nameof(errors));
    }

    public IReadOnlyList<ValidationResult> Errors { get; }
}
