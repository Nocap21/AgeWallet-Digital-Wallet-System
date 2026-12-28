using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AgeWallet.Api.Data;
using AgeWallet.Api.DTOs;

namespace AgeWallet.Tests;

public sealed class WalletTests : IClassFixture<WalletWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly WalletWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public WalletTests(WalletWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task CreateWallet_Succeeds_AndSecondCreateReturns409()
    {
        var auth = await RegisterUserAsync();

        // Before creation -> GET returns 404.
        using var getMissingReq = AuthorizedRequest(HttpMethod.Get, "/api/wallet", auth.Token);
        var getMissingRes = await _client.SendAsync(getMissingReq);
        Assert.Equal(HttpStatusCode.NotFound, getMissingRes.StatusCode);

        // First create -> 201 with 0.00 balance.
        using var createReq1 = AuthorizedRequest(HttpMethod.Post, "/api/wallet", auth.Token);
        var createRes1 = await _client.SendAsync(createReq1);
        Assert.Equal(HttpStatusCode.Created, createRes1.StatusCode);

        var wallet = await createRes1.Content.ReadFromJsonAsync<WalletDto>(JsonOptions);
        Assert.NotNull(wallet);
        Assert.Equal(0.00m, wallet.Balance);
        Assert.False(wallet.IsFrozen);

        // GET after creation -> 200.
        using var getReq = AuthorizedRequest(HttpMethod.Get, "/api/wallet", auth.Token);
        var getRes = await _client.SendAsync(getReq);
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);

        // Second create -> 409.
        using var createReq2 = AuthorizedRequest(HttpMethod.Post, "/api/wallet", auth.Token);
        var createRes2 = await _client.SendAsync(createReq2);
        Assert.Equal(HttpStatusCode.Conflict, createRes2.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(10.123)]
    [InlineData(1000000.01)]
    public async Task DepositAndWithdraw_InvalidAmounts_Return400_AndChangeNothing(decimal invalidAmount)
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(auth.Token, 50.00m, Guid.NewGuid().ToString("N"));
        var initialTxCount = await GetTransactionCountForWalletAsync(walletId);

        foreach (var path in new[] { "/api/wallet/deposit", "/api/wallet/withdraw" })
        {
            using var req = AuthorizedRequest(HttpMethod.Post, path, auth.Token, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { amount = invalidAmount });
            var res = await _client.SendAsync(req);

            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            Assert.Equal(50.00m, await GetWalletBalanceAsync(walletId));
            Assert.Equal(initialTxCount, await GetTransactionCountForWalletAsync(walletId));
        }
    }

    [Fact]
    public async Task DepositAndWithdraw_MissingOrTooLongIdempotencyKey_Return400_AndChangeNothing()
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(auth.Token, 50.00m, Guid.NewGuid().ToString("N"));
        var initialTxCount = await GetTransactionCountForWalletAsync(walletId);

        foreach (var path in new[] { "/api/wallet/deposit", "/api/wallet/withdraw" })
        {
            // Missing header
            using var missingReq = AuthorizedRequest(HttpMethod.Post, path, auth.Token);
            missingReq.Content = JsonContent.Create(new { amount = 10.00m });
            var missingRes = await _client.SendAsync(missingReq);
            Assert.Equal(HttpStatusCode.BadRequest, missingRes.StatusCode);

            // Over 100 chars
            using var longReq = AuthorizedRequest(HttpMethod.Post, path, auth.Token, new string('k', 101));
            longReq.Content = JsonContent.Create(new { amount = 10.00m });
            var longRes = await _client.SendAsync(longReq);
            Assert.Equal(HttpStatusCode.BadRequest, longRes.StatusCode);

            Assert.Equal(50.00m, await GetWalletBalanceAsync(walletId));
            Assert.Equal(initialTxCount, await GetTransactionCountForWalletAsync(walletId));
        }
    }

    [Fact]
    public async Task Withdraw_InsufficientBalance_Returns422_AndChangesNothing()
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(auth.Token, 40.00m, Guid.NewGuid().ToString("N"));
        var initialTxCount = await GetTransactionCountForWalletAsync(walletId);

        using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", auth.Token, Guid.NewGuid().ToString("N"));
        req.Content = JsonContent.Create(new { amount = 40.01m });
        var res = await _client.SendAsync(req);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal(40.00m, await GetWalletBalanceAsync(walletId));
        Assert.Equal(initialTxCount, await GetTransactionCountForWalletAsync(walletId));
    }

    [Fact]
    public async Task DepositAndWithdraw_FrozenWallet_Return422_AndChangeNothing()
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(auth.Token, 100.00m, Guid.NewGuid().ToString("N"));
        var initialTxCount = await GetTransactionCountForWalletAsync(walletId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var wallet = await db.Wallets.FirstAsync(w => w.Id == walletId);
            wallet.IsFrozen = true;
            await db.SaveChangesAsync();
        }

        foreach (var path in new[] { "/api/wallet/deposit", "/api/wallet/withdraw" })
        {
            using var req = AuthorizedRequest(HttpMethod.Post, path, auth.Token, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { amount = 10.00m });
            var res = await _client.SendAsync(req);

            Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
            Assert.Equal(100.00m, await GetWalletBalanceAsync(walletId));
            Assert.Equal(initialTxCount, await GetTransactionCountForWalletAsync(walletId));
        }
    }

    [Fact]
    public async Task Deposit_SameKeyTwice_MovesMoneyOnce_AndReturnsOriginalResult_AndDifferentAmountReturns409()
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        var key1 = Guid.NewGuid().ToString("N");

        var first = await DepositAsync(auth.Token, 100.00m, key1);
        Assert.Equal(100.00m, first.BalanceAfter);

        // Move balance forward with a second deposit so current balance differs from first.BalanceAfter.
        var second = await DepositAsync(auth.Token, 50.00m, Guid.NewGuid().ToString("N"));
        Assert.Equal(150.00m, second.BalanceAfter);
        var txCountAfterTwo = await GetTransactionCountForWalletAsync(walletId);

        // Replay key1 -> returns original transaction id and original BalanceAfter (100.00), not 150.00.
        var replay = await DepositAsync(auth.Token, 100.00m, key1);
        Assert.Equal(first.TransactionId, replay.TransactionId);
        Assert.Equal(100.00m, replay.BalanceAfter);
        Assert.Equal(150.00m, await GetWalletBalanceAsync(walletId));
        Assert.Equal(txCountAfterTwo, await GetTransactionCountForWalletAsync(walletId));

        // Same key1 with a different amount -> 409 Conflict, balance and row count unchanged.
        using var conflictReq = AuthorizedRequest(HttpMethod.Post, "/api/wallet/deposit", auth.Token, key1);
        conflictReq.Content = JsonContent.Create(new { amount = 25.00m });
        var conflictRes = await _client.SendAsync(conflictReq);

        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);
        Assert.Equal(150.00m, await GetWalletBalanceAsync(walletId));
        Assert.Equal(txCountAfterTwo, await GetTransactionCountForWalletAsync(walletId));
    }

    [Fact]
    public async Task Withdraw_10ParallelOf100_WithBalance100_ExactlyOneSucceeds()
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(auth.Token, 100.00m, Guid.NewGuid().ToString("N"));

        var tasks = Enumerable.Range(0, 10).Select(async _ =>
        {
            using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", auth.Token, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { amount = 100.00m });
            var res = await _client.SendAsync(req);
            return res.StatusCode;
        });

        var statuses = await Task.WhenAll(tasks);

        Assert.Equal(1, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(9, statuses.Count(s => s == HttpStatusCode.UnprocessableEntity));
        Assert.DoesNotContain(statuses, s => s == HttpStatusCode.InternalServerError);
        Assert.Equal(0.00m, await GetWalletBalanceAsync(walletId));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var withdrawalCount = await db.Transactions
            .CountAsync(t => t.FromWalletId == walletId && t.Type == "Withdrawal");
        Assert.Equal(1, withdrawalCount);
    }

    [Fact]
    public async Task Deposit_10ParallelWithSameKey_MovesMoneyOnce()
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        var sharedKey = Guid.NewGuid().ToString("N");

        var tasks = Enumerable.Range(0, 10).Select(async _ =>
        {
            using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet/deposit", auth.Token, sharedKey);
            req.Content = JsonContent.Create(new { amount = 75.00m });
            var res = await _client.SendAsync(req);
            var body = await res.Content.ReadFromJsonAsync<TransactionResultDto>(JsonOptions);
            return (res.StatusCode, body);
        });

        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var transactionIds = results.Select(r => r.body!.TransactionId).Distinct().ToList();
        Assert.Single(transactionIds);
        Assert.Equal(75.00m, await GetWalletBalanceAsync(walletId));
        Assert.Equal(1, await GetTransactionCountForWalletAsync(walletId));
    }

    [Fact]
    public async Task DepositAndWithdraw_TriggerThrowsOnTransactions_RollsBackBalance()
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(auth.Token, 100.00m, Guid.NewGuid().ToString("N"));
        var initialTxCount = await GetTransactionCountForWalletAsync(walletId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlRawAsync(@"
CREATE TRIGGER dbo.TR_Transactions_TestFail
ON dbo.Transactions
AFTER INSERT
AS
BEGIN
    THROW 50001, 'Simulated trigger failure', 1;
END;");
        }

        try
        {
            foreach (var path in new[] { "/api/wallet/deposit", "/api/wallet/withdraw" })
            {
                using var req = AuthorizedRequest(HttpMethod.Post, path, auth.Token, Guid.NewGuid().ToString("N"));
                req.Content = JsonContent.Create(new { amount = 25.00m });
                var res = await _client.SendAsync(req);

                Assert.Equal(HttpStatusCode.InternalServerError, res.StatusCode);
                Assert.Equal(100.00m, await GetWalletBalanceAsync(walletId));
                Assert.Equal(initialTxCount, await GetTransactionCountForWalletAsync(walletId));
            }
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER IF EXISTS dbo.TR_Transactions_TestFail;");
        }
    }

    [Fact]
    public async Task WalletEndpoints_WithAdminToken_Return403()
    {
        var loginRes = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            email = WalletWebApplicationFactory.TestAdminEmail,
            password = WalletWebApplicationFactory.TestAdminPassword
        });
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        var adminAuth = await loginRes.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(adminAuth);

        using var postWallet = AuthorizedRequest(HttpMethod.Post, "/api/wallet", adminAuth.Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(postWallet)).StatusCode);

        using var getWallet = AuthorizedRequest(HttpMethod.Get, "/api/wallet", adminAuth.Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(getWallet)).StatusCode);

        using var deposit = AuthorizedRequest(HttpMethod.Post, "/api/wallet/deposit", adminAuth.Token, Guid.NewGuid().ToString("N"));
        deposit.Content = JsonContent.Create(new { amount = 10.00m });
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(deposit)).StatusCode);

        using var withdraw = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", adminAuth.Token, Guid.NewGuid().ToString("N"));
        withdraw.Content = JsonContent.Create(new { amount = 10.00m });
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(withdraw)).StatusCode);
    }

    [Fact]
    public async Task DepositAndWithdraw_WithNoWallet_Return404_AndChangeNothing()
    {
        var auth = await RegisterUserAsync();

        foreach (var path in new[] { "/api/wallet/deposit", "/api/wallet/withdraw" })
        {
            using var req = AuthorizedRequest(HttpMethod.Post, path, auth.Token, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { amount = 10.00m });
            var res = await _client.SendAsync(req);

            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(0, await db.Transactions.CountAsync(t => t.RequestedByUserId == auth.User.Id));
    }

    [Fact]
    public async Task Withdraw_SameKeyTwice_ReturnsOriginalIdAndBalance()
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(auth.Token, 200.00m, Guid.NewGuid().ToString("N"));

        var withdrawKey = Guid.NewGuid().ToString("N");
        using var req1 = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", auth.Token, withdrawKey);
        req1.Content = JsonContent.Create(new { amount = 50.00m });
        var res1 = await _client.SendAsync(req1);
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        var first = await res1.Content.ReadFromJsonAsync<TransactionResultDto>(JsonOptions);
        Assert.NotNull(first);
        Assert.Equal(150.00m, first.BalanceAfter);

        // Perform another deposit so current balance (175.00) differs from first.BalanceAfter (150.00).
        await DepositAsync(auth.Token, 25.00m, Guid.NewGuid().ToString("N"));
        var txCountBeforeReplay = await GetTransactionCountForWalletAsync(walletId);

        using var req2 = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", auth.Token, withdrawKey);
        req2.Content = JsonContent.Create(new { amount = 50.00m });
        var res2 = await _client.SendAsync(req2);
        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        var replay = await res2.Content.ReadFromJsonAsync<TransactionResultDto>(JsonOptions);
        Assert.NotNull(replay);

        Assert.Equal(first.TransactionId, replay.TransactionId);
        Assert.Equal(150.00m, replay.BalanceAfter);
        Assert.Equal(175.00m, await GetWalletBalanceAsync(walletId));
        Assert.Equal(txCountBeforeReplay, await GetTransactionCountForWalletAsync(walletId));
    }

    [Fact]
    public async Task Withdraw_ReusingDepositKey_Returns409_AndChangesNothing()
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        var sharedKey = Guid.NewGuid().ToString("N");
        await DepositAsync(auth.Token, 100.00m, sharedKey);
        var txCount = await GetTransactionCountForWalletAsync(walletId);

        using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", auth.Token, sharedKey);
        req.Content = JsonContent.Create(new { amount = 100.00m });
        var res = await _client.SendAsync(req);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal(100.00m, await GetWalletBalanceAsync(walletId));
        Assert.Equal(txCount, await GetTransactionCountForWalletAsync(walletId));
    }

    [Fact]
    public async Task ApiTimestamps_AreSerializedAsUtcEndingInZ()
    {
        var (auth, _) = await RegisterAndCreateWalletAsync();

        using var getWalletReq = AuthorizedRequest(HttpMethod.Get, "/api/wallet", auth.Token);
        var getWalletJson = await (await _client.SendAsync(getWalletReq)).Content.ReadAsStringAsync();
        using (var doc = JsonDocument.Parse(getWalletJson))
        {
            var createdAt = doc.RootElement.GetProperty("createdAt").GetString();
            Assert.NotNull(createdAt);
            Assert.EndsWith("Z", createdAt, StringComparison.Ordinal);
        }

        using var depositReq = AuthorizedRequest(HttpMethod.Post, "/api/wallet/deposit", auth.Token, Guid.NewGuid().ToString("N"));
        depositReq.Content = JsonContent.Create(new { amount = 50.00m });
        var depositJson = await (await _client.SendAsync(depositReq)).Content.ReadAsStringAsync();
        using (var doc = JsonDocument.Parse(depositJson))
        {
            var createdAt = doc.RootElement.GetProperty("createdAt").GetString();
            Assert.NotNull(createdAt);
            Assert.EndsWith("Z", createdAt, StringComparison.Ordinal);
        }

        using var withdrawReq = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", auth.Token, Guid.NewGuid().ToString("N"));
        withdrawReq.Content = JsonContent.Create(new { amount = 10.00m });
        var withdrawJson = await (await _client.SendAsync(withdrawReq)).Content.ReadAsStringAsync();
        using (var doc = JsonDocument.Parse(withdrawJson))
        {
            var createdAt = doc.RootElement.GetProperty("createdAt").GetString();
            Assert.NotNull(createdAt);
            Assert.EndsWith("Z", createdAt, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task FrozenAndInsufficientBalance_ReturnDistinct422Messages()
    {
        var (auth, walletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(auth.Token, 20.00m, Guid.NewGuid().ToString("N"));

        // 1. Insufficient balance -> 422
        using var insufficientReq = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", auth.Token, Guid.NewGuid().ToString("N"));
        insufficientReq.Content = JsonContent.Create(new { amount = 50.00m });
        var insufficientRes = await _client.SendAsync(insufficientReq);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, insufficientRes.StatusCode);
        var insufficientBody = await insufficientRes.Content.ReadAsStringAsync();
        using var insufficientDoc = JsonDocument.Parse(insufficientBody);
        var insufficientDetail = insufficientDoc.RootElement.GetProperty("detail").GetString();

        // 2. Freeze wallet -> 422
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var wallet = await db.Wallets.FirstAsync(w => w.Id == walletId);
            wallet.IsFrozen = true;
            await db.SaveChangesAsync();
        }

        using var frozenReq = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", auth.Token, Guid.NewGuid().ToString("N"));
        frozenReq.Content = JsonContent.Create(new { amount = 10.00m });
        var frozenRes = await _client.SendAsync(frozenReq);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, frozenRes.StatusCode);
        var frozenBody = await frozenRes.Content.ReadAsStringAsync();
        using var frozenDoc = JsonDocument.Parse(frozenBody);
        var frozenDetail = frozenDoc.RootElement.GetProperty("detail").GetString();

        Assert.False(string.IsNullOrWhiteSpace(insufficientDetail));
        Assert.False(string.IsNullOrWhiteSpace(frozenDetail));
        Assert.NotEqual(insufficientDetail, frozenDetail);
    }

    private async Task<AuthResponse> RegisterUserAsync()
    {
        var email = $"wallet-{Guid.NewGuid():N}@example.com";
        var res = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            fullName = "Wallet User",
            password = "Password123!"
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var auth = await res.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(auth);
        return auth;
    }

    private async Task<(AuthResponse Auth, int WalletId)> RegisterAndCreateWalletAsync()
    {
        var auth = await RegisterUserAsync();
        using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet", auth.Token);
        var res = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var wallet = await res.Content.ReadFromJsonAsync<WalletDto>(JsonOptions);
        Assert.NotNull(wallet);
        return (auth, wallet.Id);
    }

    private async Task<TransactionResultDto> DepositAsync(string token, decimal amount, string idempotencyKey)
    {
        using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet/deposit", token, idempotencyKey);
        req.Content = JsonContent.Create(new { amount });
        var res = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var dto = await res.Content.ReadFromJsonAsync<TransactionResultDto>(JsonOptions);
        Assert.NotNull(dto);
        return dto;
    }

    private async Task<decimal> GetWalletBalanceAsync(int walletId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Wallets
            .AsNoTracking()
            .Where(w => w.Id == walletId)
            .Select(w => w.Balance)
            .FirstAsync();
    }

    private async Task<int> GetTransactionCountForWalletAsync(int walletId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Transactions
            .AsNoTracking()
            .CountAsync(t => t.FromWalletId == walletId || t.ToWalletId == walletId);
    }

    private static HttpRequestMessage AuthorizedRequest(
        HttpMethod method,
        string url,
        string token,
        string? idempotencyKey = null)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (idempotencyKey is not null)
        {
            req.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return req;
    }
}
