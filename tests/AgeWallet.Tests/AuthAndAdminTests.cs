using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AgeWallet.Api.DTOs;

namespace AgeWallet.Tests;

public sealed class AuthAndAdminTests : IClassFixture<WalletWebApplicationFactory>
{
    private readonly HttpClient _client;

    public AuthAndAdminTests(WalletWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Register_ValidRequest_Succeeds_AndDuplicateEmailReturns409()
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";
        var registerPayload = new
        {
            email,
            fullName = "Alice Tester",
            password = "Password123!"
        };

        var response = await _client.PostAsJsonAsync("/api/auth/register", registerPayload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", body, StringComparison.OrdinalIgnoreCase);

        var auth = JsonSerializer.Deserialize<AuthResponse>(body, JsonOptions);
        Assert.NotNull(auth);
        Assert.False(string.IsNullOrWhiteSpace(auth.Token));
        Assert.Equal("User", auth.User.Role);
        Assert.Equal(email.ToLowerInvariant(), auth.User.Email);

        // Duplicate email with different casing must return 409 Conflict.
        var duplicatePayload = new
        {
            email = email.ToUpperInvariant(),
            fullName = "Alice Duplicate",
            password = "Password123!"
        };
        var duplicateResponse = await _client.PostAsJsonAsync("/api/auth/register", duplicatePayload);
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);
    }

    [Fact]
    public async Task Register_WithRoleInPayload_IgnoresRoleAndCreatesUser()
    {
        var email = $"role-test-{Guid.NewGuid():N}@example.com";
        var payload = new
        {
            email,
            fullName = "Role Spoofer",
            password = "Password123!",
            role = "Admin"
        };

        var response = await _client.PostAsJsonAsync("/api/auth/register", payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(auth);
        Assert.Equal("User", auth.User.Role);
    }

    [Theory]
    [InlineData("not-an-email", "Valid Name", "Password123!")]
    [InlineData("valid@example.com", "", "Password123!")]
    [InlineData("valid@example.com", "Valid Name", "short7")]
    public async Task Register_InvalidInput_Returns400(string email, string fullName, string password)
    {
        var payload = new { email, fullName, password };
        var response = await _client.PostAsJsonAsync("/api/auth/register", payload);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401()
    {
        var email = $"login-{Guid.NewGuid():N}@example.com";
        var registerResponse = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            fullName = "Bob Tester",
            password = "CorrectPassword123!"
        });
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            email,
            password = "WrongPassword123!"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, loginResponse.StatusCode);
    }

    [Fact]
    public async Task AdminUsers_EnforcesAuthenticationAndAdminRole()
    {
        // 1. No token -> 401
        using var unauthRequest = new HttpRequestMessage(HttpMethod.Get, "/api/admin/users");
        var unauthResponse = await _client.SendAsync(unauthRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        // 2. User token -> 403
        var userEmail = $"regular-{Guid.NewGuid():N}@example.com";
        var regResponse = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email = userEmail,
            fullName = "Regular User",
            password = "Password123!"
        });
        Assert.Equal(HttpStatusCode.Created, regResponse.StatusCode);
        var userAuth = await regResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(userAuth);

        using var userRequest = new HttpRequestMessage(HttpMethod.Get, "/api/admin/users");
        userRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", userAuth.Token);
        var userResponse = await _client.SendAsync(userRequest);
        Assert.Equal(HttpStatusCode.Forbidden, userResponse.StatusCode);

        // 3. Admin token -> 200 and no passwordHash in payload
        var adminLoginResponse = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            email = WalletWebApplicationFactory.TestAdminEmail,
            password = WalletWebApplicationFactory.TestAdminPassword
        });
        Assert.Equal(HttpStatusCode.OK, adminLoginResponse.StatusCode);
        var adminAuth = await adminLoginResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(adminAuth);

        using var adminRequest = new HttpRequestMessage(HttpMethod.Get, "/api/admin/users");
        adminRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth.Token);
        var adminResponse = await _client.SendAsync(adminRequest);
        Assert.Equal(HttpStatusCode.OK, adminResponse.StatusCode);

        var body = await adminResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", body, StringComparison.OrdinalIgnoreCase);

        var users = JsonSerializer.Deserialize<List<UserDto>>(body, JsonOptions);
        Assert.NotNull(users);
        Assert.Contains(users, u => u.Email == WalletWebApplicationFactory.TestAdminEmail && u.Role == "Admin");
        Assert.Contains(users, u => u.Email == userEmail.ToLowerInvariant() && u.Role == "User");
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
}
