using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using AgeWallet.Api.Data;
using AgeWallet.Api.DTOs;
using AgeWallet.Api.Entities;

namespace AgeWallet.Api.Services;

public sealed record AuthResult(
    bool Succeeded,
    AuthResponse? Response = null,
    int StatusCode = StatusCodes.Status200OK,
    string? ErrorTitle = null,
    string? ErrorDetail = null)
{
    public static AuthResult Success(AuthResponse response, int statusCode = StatusCodes.Status200OK) =>
        new(true, response, statusCode);

    public static AuthResult Failure(int statusCode, string title, string detail) =>
        new(false, null, statusCode, title, detail);
}

public interface IAuthService
{
    Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
}

public sealed class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IJwtTokenService _jwtTokenService;

    public AuthService(
        AppDbContext db,
        IPasswordHasher<User> passwordHasher,
        IJwtTokenService jwtTokenService)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _jwtTokenService = jwtTokenService;
    }

    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);

        var exists = await _db.Users
            .AsNoTracking()
            .AnyAsync(u => u.Email == normalizedEmail, cancellationToken);

        if (exists)
        {
            return AuthResult.Failure(
                StatusCodes.Status409Conflict,
                "Duplicate email",
                "An account with this email already exists.");
        }

        var user = new User
        {
            Email = normalizedEmail,
            FullName = request.FullName.Trim(),
            Role = UserRoles.User, // Public registration always creates a User.
            CreatedAt = DateTime.UtcNow
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        _db.Users.Add(user);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            return AuthResult.Failure(
                StatusCodes.Status409Conflict,
                "Duplicate email",
                "An account with this email already exists.");
        }

        var (token, expiresAt) = _jwtTokenService.GenerateToken(user);
        return AuthResult.Success(
            new AuthResponse(token, expiresAt, ToDto(user)),
            StatusCodes.Status201Created);
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);

        var user = await _db.Users
            .FirstOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

        if (user is null)
        {
            return AuthResult.Failure(
                StatusCodes.Status401Unauthorized,
                "Invalid credentials",
                "Invalid email or password.");
        }

        var verification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            return AuthResult.Failure(
                StatusCodes.Status401Unauthorized,
                "Invalid credentials",
                "Invalid email or password.");
        }

        var (token, expiresAt) = _jwtTokenService.GenerateToken(user);
        return AuthResult.Success(new AuthResponse(token, expiresAt, ToDto(user)));
    }

    private static string NormalizeEmail(string email) =>
        email.Trim().ToLowerInvariant();

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);

    private static UserDto ToDto(User user) =>
        new(user.Id, user.Email, user.FullName, user.Role, user.CreatedAt);
}
