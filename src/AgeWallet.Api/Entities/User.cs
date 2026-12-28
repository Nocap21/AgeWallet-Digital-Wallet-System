namespace AgeWallet.Api.Entities;

public static class UserRoles
{
    public const string User = "User";
    public const string Admin = "Admin";
}

/// <summary>
/// Represents an application user account.
/// </summary>
public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Role { get; set; } = UserRoles.User;
    public DateTime CreatedAt { get; set; }

    public Wallet? Wallet { get; set; }
}
