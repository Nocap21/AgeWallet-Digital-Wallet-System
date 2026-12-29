using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AgeWallet.Api.DTOs;

namespace AgeWallet.Tests;

public sealed class HistoryAndAdminTests : IClassFixture<WalletWebApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _client;

    public HistoryAndAdminTests(WalletWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task History_FiltersPagingDirectionOffsetAndPrivacy()
    {
        var (userA, _) = await RegisterAndCreateWalletAsync("Alice One");
        var (userB, _) = await RegisterAndCreateWalletAsync("Bob Two");
        var (userC, _) = await RegisterAndCreateWalletAsync("Charlie Three");

        // User A: Deposit 100, Withdraw 20 (balance 80), Transfer 30 to B (balance 50)
        await DepositAsync(userA.Token, 100.00m);
        await WithdrawAsync(userA.Token, 20.00m);
        var transferOut = await TransferAsync(userA.Token, userB.User.Email, 30.00m);

        // User B: Transfer 10 back to A (A's balance 60)
        await TransferAsync(userB.Token, userA.User.Email, 10.00m);

        // User C: Deposit 500 (must not appear in A's history)
        await DepositAsync(userC.Token, 500.00m);

        // 1. User A full history (4 items, newest first, no idempotencyKey)
        using var histReqA = AuthorizedRequest(HttpMethod.Get, "/api/wallet/transactions", userA.Token);
        var histResA = await _client.SendAsync(histReqA);
        Assert.Equal(HttpStatusCode.OK, histResA.StatusCode);

        var rawJsonA = await histResA.Content.ReadAsStringAsync();
        Assert.DoesNotContain("idempotencyKey", rawJsonA, StringComparison.OrdinalIgnoreCase);

        var pageA = JsonSerializer.Deserialize<PagedResult<WalletTransactionDto>>(rawJsonA, JsonOptions);
        Assert.NotNull(pageA);
        Assert.Equal(4, pageA.TotalCount);
        Assert.Equal(4, pageA.Items.Count);

        // Newest first: Transfer in (+10), Transfer out (-30), Withdrawal (-20), Deposit (+100)
        Assert.Equal("Credit", pageA.Items[0].Direction);
        Assert.Equal(60.00m, pageA.Items[0].BalanceAfter);
        Assert.Equal("Bob Two", pageA.Items[0].CounterpartyName);
        Assert.Equal(userB.User.Email, pageA.Items[0].CounterpartyEmail);

        Assert.Equal("Debit", pageA.Items[1].Direction);
        Assert.Equal(50.00m, pageA.Items[1].BalanceAfter);
        Assert.Equal("Bob Two", pageA.Items[1].CounterpartyName);

        Assert.Equal("Withdrawal", pageA.Items[2].Type);
        Assert.Equal("Debit", pageA.Items[2].Direction);
        Assert.Null(pageA.Items[2].CounterpartyName);
        Assert.Null(pageA.Items[2].CounterpartyEmail);

        Assert.Equal("Deposit", pageA.Items[3].Type);
        Assert.Equal("Credit", pageA.Items[3].Direction);
        Assert.Null(pageA.Items[3].CounterpartyName);
        Assert.Null(pageA.Items[3].CounterpartyEmail);

        // 2. Recipient B's history must never contain A's balance (50.00 / 60.00 / 80.00 / 100.00)
        using var histReqB = AuthorizedRequest(HttpMethod.Get, "/api/wallet/transactions", userB.Token);
        var histB = await (await _client.SendAsync(histReqB)).Content.ReadFromJsonAsync<PagedResult<WalletTransactionDto>>(JsonOptions);
        Assert.NotNull(histB);
        Assert.Equal(2, histB.TotalCount);
        Assert.All(histB.Items, item =>
        {
            Assert.NotEqual(50.00m, item.BalanceAfter);
            Assert.NotEqual(80.00m, item.BalanceAfter);
        });

        // 3. Filter by type=Transfer
        using var typeReq = AuthorizedRequest(HttpMethod.Get, "/api/wallet/transactions?type=Transfer", userA.Token);
        var typePage = await (await _client.SendAsync(typeReq)).Content.ReadFromJsonAsync<PagedResult<WalletTransactionDto>>(JsonOptions);
        Assert.NotNull(typePage);
        Assert.Equal(2, typePage.TotalCount);
        Assert.All(typePage.Items, item => Assert.Equal("Transfer", item.Type));

        // 4. Paging: page=2&pageSize=2
        using var pagedReq = AuthorizedRequest(HttpMethod.Get, "/api/wallet/transactions?page=2&pageSize=2", userA.Token);
        var paged = await (await _client.SendAsync(pagedReq)).Content.ReadFromJsonAsync<PagedResult<WalletTransactionDto>>(JsonOptions);
        Assert.NotNull(paged);
        Assert.Equal(4, paged.TotalCount);
        Assert.Equal(2, paged.Items.Count);
        Assert.Equal("Withdrawal", paged.Items[0].Type);

        // 5. Offset test: +05:30 (URL-encoded %2B05:30) matches exact same range in UTC; to is exclusive
        var targetUtc = transferOut.CreatedAt;
        var fromUtcStr = Uri.EscapeDataString(targetUtc.ToString("O"));
        var toUtcStr = Uri.EscapeDataString(targetUtc.AddTicks(10).ToString("O"));

        var istOffset = TimeSpan.FromHours(5.5);
        var fromIst = new DateTimeOffset(targetUtc, TimeSpan.Zero).ToOffset(istOffset);
        var toIst = new DateTimeOffset(targetUtc.AddTicks(10), TimeSpan.Zero).ToOffset(istOffset);
        var fromIstStr = Uri.EscapeDataString(fromIst.ToString("O"));
        var toIstStr = Uri.EscapeDataString(toIst.ToString("O"));

        using var utcReq = AuthorizedRequest(HttpMethod.Get, $"/api/wallet/transactions?from={fromUtcStr}&to={toUtcStr}", userA.Token);
        var utcPage = await (await _client.SendAsync(utcReq)).Content.ReadFromJsonAsync<PagedResult<WalletTransactionDto>>(JsonOptions);

        using var istReq = AuthorizedRequest(HttpMethod.Get, $"/api/wallet/transactions?from={fromIstStr}&to={toIstStr}", userA.Token);
        var istPage = await (await _client.SendAsync(istReq)).Content.ReadFromJsonAsync<PagedResult<WalletTransactionDto>>(JsonOptions);

        Assert.NotNull(utcPage);
        Assert.NotNull(istPage);
        Assert.Equal(utcPage.TotalCount, istPage.TotalCount);
        Assert.Equal(utcPage.Items.Select(i => i.Id), istPage.Items.Select(i => i.Id));
        Assert.Contains(utcPage.Items, i => i.Id == transferOut.TransactionId);
        Assert.Contains(istPage.Items, i => i.Id == transferOut.TransactionId);

        // Exclusive 'to': to == createdAt excludes that transaction
        var exactToStr = Uri.EscapeDataString(targetUtc.ToString("O"));
        using var exclReq = AuthorizedRequest(HttpMethod.Get, $"/api/wallet/transactions?from={fromUtcStr}&to={exactToStr}", userA.Token);
        var exclPage = await (await _client.SendAsync(exclReq)).Content.ReadFromJsonAsync<PagedResult<WalletTransactionDto>>(JsonOptions);
        Assert.NotNull(exclPage);
        Assert.DoesNotContain(exclPage.Items, i => i.Id == transferOut.TransactionId);

        // 6. Very large page does not overflow or 500 -> returns empty page
        using var hugePageReq = AuthorizedRequest(HttpMethod.Get, $"/api/wallet/transactions?page={int.MaxValue}&pageSize=100", userA.Token);
        var hugePageRes = await _client.SendAsync(hugePageReq);
        Assert.Equal(HttpStatusCode.OK, hugePageRes.StatusCode);
        var hugePage = await hugePageRes.Content.ReadFromJsonAsync<PagedResult<WalletTransactionDto>>(JsonOptions);
        Assert.NotNull(hugePage);
        Assert.Empty(hugePage.Items);
        Assert.Equal(4, hugePage.TotalCount);

        // 7. Invalid query params -> 400
        foreach (var badUrl in new[]
        {
            "/api/wallet/transactions?page=0",
            "/api/wallet/transactions?pageSize=101",
            "/api/wallet/transactions?type=InvalidType"
        })
        {
            using var badReq = AuthorizedRequest(HttpMethod.Get, badUrl, userA.Token);
            Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(badReq)).StatusCode);
        }
    }

    [Fact]
    public async Task AdminEndpoints_EnforceRole_FreezeBlocks_UnfreezeRestores_AndReturnWalletAndTxInfo()
    {
        var (user, walletId) = await RegisterAndCreateWalletAsync("Frozen Target");
        var (other, _) = await RegisterAndCreateWalletAsync("Other User");
        await DepositAsync(user.Token, 100.00m);

        var adminToken = await LoginAdminAsync();

        // User token on admin endpoints -> 403
        using (var userFreeze = AuthorizedRequest(HttpMethod.Post, $"/api/admin/wallets/{walletId}/freeze", user.Token))
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(userFreeze)).StatusCode);
        using (var userUnfreeze = AuthorizedRequest(HttpMethod.Post, $"/api/admin/wallets/{walletId}/unfreeze", user.Token))
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(userUnfreeze)).StatusCode);
        using (var userAdminTx = AuthorizedRequest(HttpMethod.Get, "/api/admin/transactions", user.Token))
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(userAdminTx)).StatusCode);

        // Missing wallet freeze/unfreeze -> 404
        using (var missingFreeze = AuthorizedRequest(HttpMethod.Post, "/api/admin/wallets/999999/freeze", adminToken))
            Assert.Equal(HttpStatusCode.NotFound, (await _client.SendAsync(missingFreeze)).StatusCode);

        // Freeze twice (idempotent) -> 200
        for (var i = 0; i < 2; i++)
        {
            using var freezeReq = AuthorizedRequest(HttpMethod.Post, $"/api/admin/wallets/{walletId}/freeze", adminToken);
            var freezeRes = await _client.SendAsync(freezeReq);
            Assert.Equal(HttpStatusCode.OK, freezeRes.StatusCode);
            var w = await freezeRes.Content.ReadFromJsonAsync<WalletDto>(JsonOptions);
            Assert.True(w!.IsFrozen);
        }

        // Frozen blocks deposit, withdraw, transfer (422)
        using (var depReq = AuthorizedRequest(HttpMethod.Post, "/api/wallet/deposit", user.Token, Guid.NewGuid().ToString("N")))
        {
            depReq.Content = JsonContent.Create(new { amount = 10.00m });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendAsync(depReq)).StatusCode);
        }
        using (var wdReq = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", user.Token, Guid.NewGuid().ToString("N")))
        {
            wdReq.Content = JsonContent.Create(new { amount = 10.00m });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendAsync(wdReq)).StatusCode);
        }
        using (var txReq = AuthorizedRequest(HttpMethod.Post, "/api/transfers", user.Token, Guid.NewGuid().ToString("N")))
        {
            txReq.Content = JsonContent.Create(new { recipientEmail = other.User.Email, amount = 10.00m });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendAsync(txReq)).StatusCode);
        }

        // Admin users includes walletId and isFrozen
        using var usersReq = AuthorizedRequest(HttpMethod.Get, "/api/admin/users", adminToken);
        var users = await (await _client.SendAsync(usersReq)).Content.ReadFromJsonAsync<List<AdminUserDto>>(JsonOptions);
        Assert.NotNull(users);
        var targetUser = users.Single(u => u.Id == user.User.Id);
        Assert.Equal(walletId, targetUser.WalletId);
        Assert.True(targetUser.IsFrozen);

        var adminUser = users.Single(u => u.Role == "Admin");
        Assert.Null(adminUser.WalletId);
        Assert.Null(adminUser.IsFrozen);

        // Unfreeze twice (idempotent) -> 200 and restores operations
        for (var i = 0; i < 2; i++)
        {
            using var unfreezeReq = AuthorizedRequest(HttpMethod.Post, $"/api/admin/wallets/{walletId}/unfreeze", adminToken);
            var unfreezeRes = await _client.SendAsync(unfreezeReq);
            Assert.Equal(HttpStatusCode.OK, unfreezeRes.StatusCode);
            var w = await unfreezeRes.Content.ReadFromJsonAsync<WalletDto>(JsonOptions);
            Assert.False(w!.IsFrozen);
        }

        await DepositAsync(user.Token, 25.00m);
        await TransferAsync(user.Token, other.User.Email, 15.00m);

        // Admin transactions -> paged and includes sender & recipient
        using var adminTxReq = AuthorizedRequest(HttpMethod.Get, "/api/admin/transactions?type=Transfer&page=1&pageSize=10", adminToken);
        var adminTxRes = await _client.SendAsync(adminTxReq);
        Assert.Equal(HttpStatusCode.OK, adminTxRes.StatusCode);
        var adminTxPage = await adminTxRes.Content.ReadFromJsonAsync<PagedResult<AdminTransactionDto>>(JsonOptions);
        Assert.NotNull(adminTxPage);
        Assert.Contains(adminTxPage.Items, t =>
            t.FromUserEmail == user.User.Email &&
            t.ToUserEmail == other.User.Email &&
            t.Amount == 15.00m);

        // Admin transactions with very large page -> 200 empty page, never 500
        using var adminHugePageReq = AuthorizedRequest(HttpMethod.Get, $"/api/admin/transactions?page={int.MaxValue}&pageSize=100", adminToken);
        var adminHugePageRes = await _client.SendAsync(adminHugePageReq);
        Assert.Equal(HttpStatusCode.OK, adminHugePageRes.StatusCode);
        var adminHugePage = await adminHugePageRes.Content.ReadFromJsonAsync<PagedResult<AdminTransactionDto>>(JsonOptions);
        Assert.NotNull(adminHugePage);
        Assert.Empty(adminHugePage.Items);
    }

    private async Task<string> LoginAdminAsync()
    {
        var res = await _client.PostAsJsonAsync("/api/auth/login", new
        {
            email = WalletWebApplicationFactory.TestAdminEmail,
            password = WalletWebApplicationFactory.TestAdminPassword
        });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var auth = await res.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(auth);
        return auth.Token;
    }

    private async Task<(AuthResponse Auth, int WalletId)> RegisterAndCreateWalletAsync(string fullName)
    {
        var email = $"hist-{Guid.NewGuid():N}@example.com";
        var regRes = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            fullName,
            password = "Password123!"
        });
        Assert.Equal(HttpStatusCode.Created, regRes.StatusCode);
        var auth = await regRes.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(auth);

        using var walletReq = AuthorizedRequest(HttpMethod.Post, "/api/wallet", auth.Token);
        var walletRes = await _client.SendAsync(walletReq);
        Assert.Equal(HttpStatusCode.Created, walletRes.StatusCode);
        var wallet = await walletRes.Content.ReadFromJsonAsync<WalletDto>(JsonOptions);
        Assert.NotNull(wallet);

        return (auth, wallet.Id);
    }

    private async Task DepositAsync(string token, decimal amount)
    {
        using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet/deposit", token, Guid.NewGuid().ToString("N"));
        req.Content = JsonContent.Create(new { amount });
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(req)).StatusCode);
    }

    private async Task WithdrawAsync(string token, decimal amount)
    {
        using var req = AuthorizedRequest(HttpMethod.Post, "/api/wallet/withdraw", token, Guid.NewGuid().ToString("N"));
        req.Content = JsonContent.Create(new { amount });
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(req)).StatusCode);
    }

    private async Task<TransferResultDto> TransferAsync(string token, string recipientEmail, decimal amount)
    {
        using var req = AuthorizedRequest(HttpMethod.Post, "/api/transfers", token, Guid.NewGuid().ToString("N"));
        req.Content = JsonContent.Create(new { recipientEmail, amount });
        var res = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var dto = await res.Content.ReadFromJsonAsync<TransferResultDto>(JsonOptions);
        Assert.NotNull(dto);
        return dto;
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
