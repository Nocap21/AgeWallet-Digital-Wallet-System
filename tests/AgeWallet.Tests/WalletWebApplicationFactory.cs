using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AgeWallet.Api.Data;

namespace AgeWallet.Tests;

/// <summary>
/// Test host factory using an isolated SQL Server LocalDB database and Testing environment.
/// </summary>
public sealed class WalletWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestAdminEmail = "admin@wallet.test";
    public const string TestAdminPassword = "AdminPassword123!";
    public const string TestJwtKey = "test-only-super-secret-signing-key-32-bytes-min";

    private readonly string _databaseName = $"AgeWallet_{Guid.NewGuid():N}_Test";
    private string ConnectionString =>
        $"Server=(localdb)\\mssqllocaldb;Database={_databaseName};Trusted_Connection=True;MultipleActiveResultSets=true";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // UseSetting applies before Program.cs reads builder.Configuration.
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Jwt:Key", TestJwtKey);
        builder.UseSetting("Jwt:Issuer", "AgeWallet.Api");
        builder.UseSetting("Jwt:Audience", "AgeWallet.Client");
        builder.UseSetting("Jwt:ExpiryMinutes", "60");
        builder.UseSetting("Admin:Email", TestAdminEmail);
        builder.UseSetting("Admin:Password", TestAdminPassword);
    }

    public Task InitializeAsync()
    {
        // Trigger host startup (runs MigrateAsync and AdminSeeder in Testing environment).
        _ = Services;
        return Task.CompletedTask;
    }

    public new async Task DisposeAsync()
    {
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var databaseName = db.Database.GetDbConnection().Database;
            if (!databaseName.EndsWith("_Test", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Refusing to delete database '{databaseName}' because its name does not end with '_Test'.");
            }

            await db.Database.EnsureDeletedAsync();
        }

        await base.DisposeAsync();
    }
}
