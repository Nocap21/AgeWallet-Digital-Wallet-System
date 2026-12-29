using AgeWallet.Api.Entities;

namespace AgeWallet.Api.DTOs;

public sealed class TransactionQueryParameters
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public string? Type { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = DefaultPageSize;

    public bool TryValidate(out string? normalizedType, out string? errorDetail)
    {
        normalizedType = null;
        errorDetail = null;

        if (!string.IsNullOrWhiteSpace(Type))
        {
            var trimmed = Type.Trim();
            if (trimmed.Equals(TransactionTypes.Deposit, StringComparison.OrdinalIgnoreCase))
            {
                normalizedType = TransactionTypes.Deposit;
            }
            else if (trimmed.Equals(TransactionTypes.Withdrawal, StringComparison.OrdinalIgnoreCase))
            {
                normalizedType = TransactionTypes.Withdrawal;
            }
            else if (trimmed.Equals(TransactionTypes.Transfer, StringComparison.OrdinalIgnoreCase))
            {
                normalizedType = TransactionTypes.Transfer;
            }
            else
            {
                errorDetail = "Type must be Deposit, Withdrawal, or Transfer.";
                return false;
            }
        }

        if (Page < 1)
        {
            errorDetail = "Page must be at least 1.";
            return false;
        }

        if (PageSize < 1 || PageSize > MaxPageSize)
        {
            errorDetail = $"PageSize must be between 1 and {MaxPageSize}.";
            return false;
        }

        if (From.HasValue && To.HasValue && From.Value > To.Value)
        {
            errorDetail = "'from' must be less than or equal to 'to'.";
            return false;
        }

        return true;
    }
}

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record WalletTransactionDto(
    int Id,
    string Type,
    string Direction,
    decimal Amount,
    decimal BalanceAfter,
    string? CounterpartyName,
    string? CounterpartyEmail,
    DateTime CreatedAt);

public sealed record AdminTransactionDto(
    int Id,
    string Type,
    decimal Amount,
    int? FromWalletId,
    string? FromUserName,
    string? FromUserEmail,
    int? ToWalletId,
    string? ToUserName,
    string? ToUserEmail,
    DateTime CreatedAt);

public sealed record AdminUserDto(
    int Id,
    string Email,
    string FullName,
    string Role,
    DateTime CreatedAt,
    int? WalletId,
    bool? IsFrozen);
