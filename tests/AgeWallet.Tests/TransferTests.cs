using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AgeWallet.Api.Data;
using AgeWallet.Api.DTOs;
using AgeWallet.Api.Entities;

namespace AgeWallet.Tests;

public sealed class TransferTests : IClassFixture<WalletWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly WalletWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public TransferTests(WalletWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Transfer_ValidRequest_ChangesBothBalances_AddsOneRow_AndOmitsRecipientBalance()
    {
        var (sender, senderWalletId) = await RegisterAndCreateWalletAsync();
        var (recipient, recipientWalletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(sender.Token, 200.00m);

        using var req = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, Guid.NewGuid().ToString("N"));
        req.Content = JsonContent.Create(new
        {
            recipientEmail = $"  {recipient.User.Email.ToUpperInvariant()}  ",
            amount = 75.50m
        });

        var res = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var body = await res.Content.ReadAsStringAsync();
        Assert.DoesNotContain("recipientBalance", body, StringComparison.OrdinalIgnoreCase);

        var dto = JsonSerializer.Deserialize<TransferResultDto>(body, JsonOptions);
        Assert.NotNull(dto);
        Assert.Equal("Transfer", dto.Type);
        Assert.Equal(75.50m, dto.Amount);
        Assert.Equal(124.50m, dto.BalanceAfter);
        Assert.Equal(recipient.User.Email, dto.RecipientEmail);

        Assert.Equal(124.50m, await GetWalletBalanceAsync(senderWalletId));
        Assert.Equal(75.50m, await GetWalletBalanceAsync(recipientWalletId));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var transfers = await db.Transactions
            .AsNoTracking()
            .Where(t => t.FromWalletId == senderWalletId && t.ToWalletId == recipientWalletId && t.Type == "Transfer")
            .ToListAsync();
        Assert.Single(transfers);
    }

    [Fact]
    public async Task Transfer_FailureCases_ReturnCorrectStatus_AndChangeNothing()
    {
        var (sender, senderWalletId) = await RegisterAndCreateWalletAsync();
        var (recipient, recipientWalletId) = await RegisterAndCreateWalletAsync();
        var noWalletUser = await RegisterUserAsync();
        await DepositAsync(sender.Token, 100.00m);
        var txCount = await GetTotalTransactionCountAsync(senderWalletId, recipientWalletId);

        // 1. Self-transfer -> 400
        using (var selfReq = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, Guid.NewGuid().ToString("N")))
        {
            selfReq.Content = JsonContent.Create(new { recipientEmail = sender.User.Email, amount = 10.00m });
            var selfRes = await _client.SendAsync(selfReq);
            Assert.Equal(HttpStatusCode.BadRequest, selfRes.StatusCode);
        }

        // 2. Unknown recipient -> 404
        using (var unknownReq = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, Guid.NewGuid().ToString("N")))
        {
            unknownReq.Content = JsonContent.Create(new { recipientEmail = "nobody@example.com", amount = 10.00m });
            var unknownRes = await _client.SendAsync(unknownReq);
            Assert.Equal(HttpStatusCode.NotFound, unknownRes.StatusCode);
        }

        // 3. No sender wallet -> 404
        using (var noWalletReq = AuthorizedRequest(HttpMethod.Post, "/api/transfers", noWalletUser.Token, Guid.NewGuid().ToString("N")))
        {
            noWalletReq.Content = JsonContent.Create(new { recipientEmail = recipient.User.Email, amount = 10.00m });
            var noWalletRes = await _client.SendAsync(noWalletReq);
            Assert.Equal(HttpStatusCode.NotFound, noWalletRes.StatusCode);
        }

        // 4. Insufficient balance -> 422
        string? insufficientDetail;
        using (var insuffReq = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, Guid.NewGuid().ToString("N")))
        {
            insuffReq.Content = JsonContent.Create(new { recipientEmail = recipient.User.Email, amount = 150.00m });
            var insuffRes = await _client.SendAsync(insuffReq);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, insuffRes.StatusCode);
            insufficientDetail = await ReadProblemDetailAsync(insuffRes);
        }

        // 5. Frozen recipient -> 422
        await SetFrozenAsync(recipientWalletId, true);
        string? frozenRecipientDetail;
        using (var frozenRecReq = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, Guid.NewGuid().ToString("N")))
        {
            frozenRecReq.Content = JsonContent.Create(new { recipientEmail = recipient.User.Email, amount = 10.00m });
            var frozenRecRes = await _client.SendAsync(frozenRecReq);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, frozenRecRes.StatusCode);
            frozenRecipientDetail = await ReadProblemDetailAsync(frozenRecRes);
        }
        await SetFrozenAsync(recipientWalletId, false);

        // 6. Frozen sender -> 422
        await SetFrozenAsync(senderWalletId, true);
        string? frozenSenderDetail;
        using (var frozenSenderReq = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, Guid.NewGuid().ToString("N")))
        {
            frozenSenderReq.Content = JsonContent.Create(new { recipientEmail = recipient.User.Email, amount = 10.00m });
            var frozenSenderRes = await _client.SendAsync(frozenSenderReq);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, frozenSenderRes.StatusCode);
            frozenSenderDetail = await ReadProblemDetailAsync(frozenSenderRes);
        }
        await SetFrozenAsync(senderWalletId, false);

        Assert.Equal("The recipient cannot receive money right now", frozenRecipientDetail);
        Assert.NotEqual(insufficientDetail, frozenSenderDetail);
        Assert.NotEqual(insufficientDetail, frozenRecipientDetail);
        Assert.NotEqual(frozenSenderDetail, frozenRecipientDetail);

        Assert.Equal(100.00m, await GetWalletBalanceAsync(senderWalletId));
        Assert.Equal(0.00m, await GetWalletBalanceAsync(recipientWalletId));
        Assert.Equal(txCount, await GetTotalTransactionCountAsync(senderWalletId, recipientWalletId));
    }

    [Fact]
    public async Task Transfer_TriggerThrowsAfterBothUpdates_RollsBackBothBalances()
    {
        var (sender, senderWalletId) = await RegisterAndCreateWalletAsync();
        var (recipient, recipientWalletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(sender.Token, 100.00m);
        await DepositAsync(recipient.Token, 50.00m);
        var txCount = await GetTotalTransactionCountAsync(senderWalletId, recipientWalletId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlRawAsync(@"
CREATE TRIGGER dbo.TR_Transactions_TransferTestFail
ON dbo.Transactions
AFTER INSERT
AS
BEGIN
    THROW 50002, 'Simulated transfer trigger failure', 1;
END;");
        }

        try
        {
            using var req = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { recipientEmail = recipient.User.Email, amount = 40.00m });
            var res = await _client.SendAsync(req);

            Assert.Equal(HttpStatusCode.InternalServerError, res.StatusCode);
            Assert.Equal(100.00m, await GetWalletBalanceAsync(senderWalletId));
            Assert.Equal(50.00m, await GetWalletBalanceAsync(recipientWalletId));
            Assert.Equal(txCount, await GetTotalTransactionCountAsync(senderWalletId, recipientWalletId));
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER IF EXISTS dbo.TR_Transactions_TransferTestFail;");
        }
    }

    [Fact]
    public async Task Transfer_SameKeyTwice_MovesMoneyOnce_AndOtherRecipientReturns409()
    {
        var (sender, senderWalletId) = await RegisterAndCreateWalletAsync();
        var (recipient1, recipient1WalletId) = await RegisterAndCreateWalletAsync();
        var (recipient2, recipient2WalletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(sender.Token, 200.00m);

        var key = Guid.NewGuid().ToString("N");
        using var req1 = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, key);
        req1.Content = JsonContent.Create(new { recipientEmail = recipient1.User.Email, amount = 50.00m });
        var res1 = await _client.SendAsync(req1);
        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        var first = await res1.Content.ReadFromJsonAsync<TransferResultDto>(JsonOptions);
        Assert.NotNull(first);

        // Replay same key, amount, and recipient -> 200, money moves once.
        using var req2 = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, key);
        req2.Content = JsonContent.Create(new { recipientEmail = recipient1.User.Email, amount = 50.00m });
        var res2 = await _client.SendAsync(req2);
        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        var replay = await res2.Content.ReadFromJsonAsync<TransferResultDto>(JsonOptions);
        Assert.NotNull(replay);
        Assert.Equal(first.TransactionId, replay.TransactionId);
        Assert.Equal(150.00m, replay.BalanceAfter);

        // Same key with another recipient -> 409.
        using var req3 = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, key);
        req3.Content = JsonContent.Create(new { recipientEmail = recipient2.User.Email, amount = 50.00m });
        var res3 = await _client.SendAsync(req3);
        Assert.Equal(HttpStatusCode.Conflict, res3.StatusCode);

        Assert.Equal(150.00m, await GetWalletBalanceAsync(senderWalletId));
        Assert.Equal(50.00m, await GetWalletBalanceAsync(recipient1WalletId));
        Assert.Equal(0.00m, await GetWalletBalanceAsync(recipient2WalletId));
    }

    [Fact]
    public async Task Transfer_ManyParallelAtoBAndBtoA_NoDeadlockOr500_TotalConserved()
    {
        var (userA, walletA) = await RegisterAndCreateWalletAsync();
        var (userB, walletB) = await RegisterAndCreateWalletAsync();
        await DepositAsync(userA.Token, 500.00m);
        await DepositAsync(userB.Token, 500.00m);

        var tasksAtoB = Enumerable.Range(0, 15).Select(async _ =>
        {
            using var req = AuthorizedRequest(HttpMethod.Post, "/api/transfers", userA.Token, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { recipientEmail = userB.User.Email, amount = 10.00m });
            return (await _client.SendAsync(req)).StatusCode;
        });

        var tasksBtoA = Enumerable.Range(0, 15).Select(async _ =>
        {
            using var req = AuthorizedRequest(HttpMethod.Post, "/api/transfers", userB.Token, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { recipientEmail = userA.User.Email, amount = 10.00m });
            return (await _client.SendAsync(req)).StatusCode;
        });

        var statuses = await Task.WhenAll(tasksAtoB.Concat(tasksBtoA));
        Assert.Equal(30, statuses.Length);
        Assert.All(statuses, s => Assert.Equal(HttpStatusCode.OK, s));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var transferCount = await db.Transactions.AsNoTracking()
                .CountAsync(t =>
                    t.Type == TransactionTypes.Transfer &&
                    (t.FromWalletId == walletA || t.ToWalletId == walletA ||
                     t.FromWalletId == walletB || t.ToWalletId == walletB));
            Assert.Equal(30, transferCount);

            var aToBCount = await db.Transactions.AsNoTracking()
                .CountAsync(t =>
                    t.Type == TransactionTypes.Transfer &&
                    t.FromWalletId == walletA &&
                    t.ToWalletId == walletB);
            var bToACount = await db.Transactions.AsNoTracking()
                .CountAsync(t =>
                    t.Type == TransactionTypes.Transfer &&
                    t.FromWalletId == walletB &&
                    t.ToWalletId == walletA);
            Assert.Equal(15, aToBCount);
            Assert.Equal(15, bToACount);
        }

        var balA = await GetWalletBalanceAsync(walletA);
        var balB = await GetWalletBalanceAsync(walletB);
        Assert.True(balA >= 0m);
        Assert.True(balB >= 0m);
        Assert.Equal(500.00m, balA);
        Assert.Equal(500.00m, balB);
        Assert.Equal(1000.00m, balA + balB);
    }

    [Fact]
    public async Task Transfer_ParallelExceedingBalance_OnlyAffordablePass()
    {
        var (sender, senderWalletId) = await RegisterAndCreateWalletAsync();
        var (recipient, recipientWalletId) = await RegisterAndCreateWalletAsync();
        await DepositAsync(sender.Token, 100.00m);

        var tasks = Enumerable.Range(0, 10).Select(async _ =>
        {
            using var req = AuthorizedRequest(HttpMethod.Post, "/api/transfers", sender.Token, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { recipientEmail = recipient.User.Email, amount = 30.00m });
            return (await _client.SendAsync(req)).StatusCode;
        });

        var statuses = await Task.WhenAll(tasks);

        Assert.Equal(3, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(7, statuses.Count(s => s == HttpStatusCode.UnprocessableEntity));
        Assert.DoesNotContain(statuses, s => s == HttpStatusCode.InternalServerError);
        Assert.Equal(10.00m, await GetWalletBalanceAsync(senderWalletId));
        Assert.Equal(90.00m, await GetWalletBalanceAsync(recipientWalletId));
    }

    [Fact]
    public async Task ParallelMixedOperations_No500_TotalEqualsOpeningPlusDepositsMinusWithdrawals()
    {
        var (userA, walletA) = await RegisterAndCreateWalletAsync();
        var (userB, walletB) = await RegisterAndCreateWalletAsync();
        await DepositAsync(userA.Token, 200.00m);
        await DepositAsync(userB.Token, 200.00m);
        const decimal openingTotal = 400.00m;

        var depositTasks = Enumerable.Range(0, 10).Select(async i =>
        {
            var token = i % 2 == 0 ? userA.Token : userB.Token;
            using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet/deposit", token, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { amount = 15.00m });
            var res = await _client.SendAsync(req);
            return (Kind: "Deposit", res.StatusCode, Amount: 15.00m);
        });

        var withdrawTasks = Enumerable.Range(0, 10).Select(async i =>
        {
            var token = i % 2 == 0 ? userA.Token : userB.Token;
            using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", token, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { amount = 25.00m });
            var res = await _client.SendAsync(req);
            return (Kind: "Withdrawal", res.StatusCode, Amount: 25.00m);
        });

        var transferTasks = Enumerable.Range(0, 10).Select(async i =>
        {
            var (fromToken, toEmail) = i % 2 == 0
                ? (userA.Token, userB.User.Email)
                : (userB.Token, userA.User.Email);
            using var req = AuthorizedRequest(HttpMethod.Post, "/api/transfers", fromToken, Guid.NewGuid().ToString("N"));
            req.Content = JsonContent.Create(new { recipientEmail = toEmail, amount = 20.00m });
            var res = await _client.SendAsync(req);
            return (Kind: "Transfer", res.StatusCode, Amount: 20.00m);
        });

        var results = await Task.WhenAll(depositTasks.Concat(withdrawTasks).Concat(transferTasks));

        Assert.DoesNotContain(results, r => r.StatusCode == HttpStatusCode.InternalServerError);

        var successfulDeposits = results
            .Where(r => r.Kind == "Deposit" && r.StatusCode == HttpStatusCode.OK)
            .Sum(r => r.Amount);
        var successfulWithdrawals = results
            .Where(r => r.Kind == "Withdrawal" && r.StatusCode == HttpStatusCode.OK)
            .Sum(r => r.Amount);

        var balA = await GetWalletBalanceAsync(walletA);
        var balB = await GetWalletBalanceAsync(walletB);
        Assert.True(balA >= 0m);
        Assert.True(balB >= 0m);
        Assert.Equal(openingTotal + successfulDeposits - successfulWithdrawals, balA + balB);
    }

    private async Task<AuthResponse> RegisterUserAsync()
    {
        var email = $"tx-{Guid.NewGuid():N}@example.com";
        var res = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            fullName = "Transfer User",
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

    private async Task DepositAsync(string token, decimal amount)
    {
        using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet/deposit", token, Guid.NewGuid().ToString("N"));
        req.Content = JsonContent.Create(new { amount });
        var res = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    private async Task<decimal> GetWalletBalanceAsync(int walletId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Wallets.AsNoTracking().Where(w => w.Id == walletId).Select(w => w.Balance).FirstAsync();
    }

    private async Task<int> GetTotalTransactionCountAsync(int walletA, int walletB)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Transactions.AsNoTracking()
            .CountAsync(t => t.FromWalletId == walletA || t.ToWalletId == walletA || t.FromWalletId == walletB || t.ToWalletId == walletB);
    }

    private async Task SetFrozenAsync(int walletId, bool isFrozen)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Wallets.Where(w => w.Id == walletId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.IsFrozen, isFrozen));
    }

    private static async Task<string?> ReadProblemDetailAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("detail").GetString();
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
