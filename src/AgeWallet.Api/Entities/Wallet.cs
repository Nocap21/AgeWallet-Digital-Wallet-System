namespace AgeWallet.Api.Entities;

/// <summary>
/// Represents a user's INR digital wallet.
/// </summary>
public class Wallet
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public decimal Balance { get; set; }
    public bool IsFrozen { get; set; }
    public DateTime CreatedAt { get; set; }

    public User User { get; set; } = null!;
}
