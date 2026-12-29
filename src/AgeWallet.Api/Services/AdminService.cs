using Microsoft.EntityFrameworkCore;
using AgeWallet.Api.Data;
using AgeWallet.Api.DTOs;

namespace AgeWallet.Api.Services;

public interface IAdminService
{
    Task<IReadOnlyList<AdminUserDto>> GetUsersAsync(CancellationToken cancellationToken = default);
    Task<WalletDto?> SetWalletFrozenAsync(int walletId, bool isFrozen, CancellationToken cancellationToken = default);
    Task<PagedResult<AdminTransactionDto>> GetTransactionsAsync(
        string? type,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}

public sealed class AdminService : IAdminService
{
    private readonly AppDbContext _db;

    public AdminService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<AdminUserDto>> GetUsersAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Users
            .AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => new AdminUserDto(
                u.Id,
                u.Email,
                u.FullName,
                u.Role,
                u.CreatedAt,
                u.Wallet != null ? u.Wallet.Id : null,
                u.Wallet != null ? u.Wallet.IsFrozen : null))
            .ToListAsync(cancellationToken);
    }

    public async Task<WalletDto?> SetWalletFrozenAsync(
        int walletId,
        bool isFrozen,
        CancellationToken cancellationToken = default)
    {
        var updated = await _db.Wallets
            .Where(w => w.Id == walletId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.IsFrozen, isFrozen), cancellationToken);

        if (updated == 0)
        {
            return null;
        }

        return await _db.Wallets
            .AsNoTracking()
            .Where(w => w.Id == walletId)
            .Select(w => new WalletDto(w.Id, w.Balance, w.IsFrozen, w.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<PagedResult<AdminTransactionDto>> GetTransactionsAsync(
        string? type,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Transactions.AsNoTracking();

        if (!string.IsNullOrEmpty(type))
        {
            query = query.Where(t => t.Type == type);
        }

        if (from.HasValue)
        {
            var fromUtc = from.Value.UtcDateTime;
            query = query.Where(t => t.CreatedAt >= fromUtc);
        }

        if (to.HasValue)
        {
            var toUtc = to.Value.UtcDateTime;
            query = query.Where(t => t.CreatedAt < toUtc);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var skip = (long)(page - 1) * pageSize;
        if (skip >= totalCount)
        {
            return new PagedResult<AdminTransactionDto>([], totalCount, page, pageSize);
        }

        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.Id)
            .Skip((int)skip)
            .Take(pageSize)
            .Select(t => new AdminTransactionDto(
                t.Id,
                t.Type,
                t.Amount,
                t.FromWalletId,
                t.FromWallet != null ? t.FromWallet.User.FullName : null,
                t.FromWallet != null ? t.FromWallet.User.Email : null,
                t.ToWalletId,
                t.ToWallet != null ? t.ToWallet.User.FullName : null,
                t.ToWallet != null ? t.ToWallet.User.Email : null,
                t.CreatedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<AdminTransactionDto>(items, totalCount, page, pageSize);
    }
}
