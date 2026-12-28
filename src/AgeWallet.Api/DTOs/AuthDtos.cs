using System.ComponentModel.DataAnnotations;

namespace AgeWallet.Api.DTOs;

public sealed class RegisterRequest
{
    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MinLength(1)]
    [MaxLength(200)]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [MinLength(8)]
    [MaxLength(128)]
    public string Password { get; set; } = string.Empty;
}

public sealed class LoginRequest
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public sealed record UserDto(
    int Id,
    string Email,
    string FullName,
    string Role,
    DateTime CreatedAt);

public sealed record AuthResponse(
    string Token,
    DateTime ExpiresAt,
    UserDto User);
