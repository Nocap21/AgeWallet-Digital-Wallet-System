namespace AgeWallet.Api.Entities;

public static class TransactionTypes
{
    public const string Deposit = "Deposit";
    public const string Withdrawal = "Withdrawal";
    public const string Transfer = "Transfer";
}

/// <summary>
/// Represents a ledger entry for a deposit, withdrawal, or transfer.
/// </summary>
public class Transaction
{
    public int Id { get; set; }
    public string Type { get; set; } = string.Empty;
    public int? FromWalletId { get; set; }
    public int? ToWalletId { get; set; }
    public decimal Amount { get; set; }
    public decimal? FromBalanceAfter { get; set; }
    public decimal? ToBalanceAfter { get; set; }
    public int RequestedByUserId { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    public Wallet? FromWallet { get; set; }
    public Wallet? ToWallet { get; set; }
    public User RequestedByUser { get; set; } = null!;
}
