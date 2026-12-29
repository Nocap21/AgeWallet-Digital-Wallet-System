using System.ComponentModel.DataAnnotations;

namespace AgeWallet.Api.DTOs;

public sealed class TransferRequest : IValidatableObject
{
    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string RecipientEmail { get; set; } = string.Empty;

    [Required]
    public decimal? Amount { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Amount is null)
        {
            yield break;
        }

        var value = Amount.Value;
        if (value <= 0m)
        {
            yield return new ValidationResult(
                "Amount must be greater than 0.",
                new[] { nameof(Amount) });
        }

        if (value > MoneyAmountRequest.MaxAmount)
        {
            yield return new ValidationResult(
                "Amount must be at most 1,000,000.00.",
                new[] { nameof(Amount) });
        }

        if (decimal.Round(value, 2) != value)
        {
            yield return new ValidationResult(
                "Amount must have at most 2 decimal places.",
                new[] { nameof(Amount) });
        }
    }
}

public sealed record TransferResultDto(
    int TransactionId,
    string Type,
    decimal Amount,
    decimal BalanceAfter,
    string RecipientEmail,
    DateTime CreatedAt);
