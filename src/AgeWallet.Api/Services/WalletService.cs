using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using AgeWallet.Api.Data;
using AgeWallet.Api.DTOs;
using AgeWallet.Api.Entities;

namespace AgeWallet.Api.Services;

public sealed record ServiceResult<T>(
    bool Succeeded,
    T? Value = default,
    int StatusCode = StatusCodes.Status200OK,
    string? ErrorTitle = null,
    string? ErrorDetail = null)
{
    public static ServiceResult<T> Success(T value, int statusCode = StatusCodes.Status200OK) =>
        new(true, value, statusCode);

    public static ServiceResult<T> Failure(int statusCode, string title, string detail) =>
        new(false, default, statusCode, title, detail);
}

public interface IWalletService
{
    Task<ServiceResult<WalletDto>> CreateWalletAsync(int userId, CancellationToken cancellationToken = default);
    Task<ServiceResult<WalletDto>> GetWalletAsync(int userId, CancellationToken cancellationToken = default);
    Task<ServiceResult<TransactionResultDto>> DepositAsync(
        int userId,
        decimal amount,
        string idempotencyKey,
        CancellationToken cancellationToken = default);
    Task<ServiceResult<TransactionResultDto>> WithdrawAsync(
        int userId,
        decimal amount,
        string idempotencyKey,
        CancellationToken cancellationToken = default);
    Task<ServiceResult<TransferResultDto>> TransferAsync(
        int senderUserId,
        string recipientEmail,
        decimal amount,
        string idempotencyKey,
        CancellationToken cancellationToken = default);
    Task<ServiceResult<PagedResult<WalletTransactionDto>>> GetTransactionsAsync(
        int userId,
        string? type,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}

public sealed class WalletService : IWalletService
{
    private readonly AppDbContext _db;

    public WalletService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<ServiceResult<WalletDto>> CreateWalletAsync(int userId, CancellationToken cancellationToken = default)
    {
        var exists = await _db.Wallets
            .AsNoTracking()
            .AnyAsync(w => w.UserId == userId, cancellationToken);

        if (exists)
        {
            return ServiceResult<WalletDto>.Failure(
                StatusCodes.Status409Conflict,
                "Wallet already exists",
                "User already has a wallet.");
        }

        var wallet = new Entities.Wallet
        {
            UserId = userId,
            Balance = 0.00m,
            IsFrozen = false,
            CreatedAt = DateTime.UtcNow
        };

        _db.Wallets.Add(wallet);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            return ServiceResult<WalletDto>.Failure(
                StatusCodes.Status409Conflict,
                "Wallet already exists",
                "User already has a wallet.");
        }

        return ServiceResult<WalletDto>.Success(
            ToDto(wallet),
            StatusCodes.Status201Created);
    }

    public async Task<ServiceResult<WalletDto>> GetWalletAsync(int userId, CancellationToken cancellationToken = default)
    {
        var wallet = await _db.Wallets
            .AsNoTracking()
            .Where(w => w.UserId == userId)
            .Select(w => new WalletDto(w.Id, w.Balance, w.IsFrozen, w.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

        if (wallet is null)
        {
            return ServiceResult<WalletDto>.Failure(
                StatusCodes.Status404NotFound,
                "Wallet not found",
                "The user does not have a wallet.");
        }

        return ServiceResult<WalletDto>.Success(wallet);
    }

    public Task<ServiceResult<TransactionResultDto>> DepositAsync(
        int userId,
        decimal amount,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        ExecuteMoneyProcedureAsync("dbo.usp_Deposit", userId, amount, idempotencyKey, cancellationToken);

    public Task<ServiceResult<TransactionResultDto>> WithdrawAsync(
        int userId,
        decimal amount,
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        ExecuteMoneyProcedureAsync("dbo.usp_Withdraw", userId, amount, idempotencyKey, cancellationToken);

    public async Task<ServiceResult<TransferResultDto>> TransferAsync(
        int senderUserId,
        string recipientEmail,
        decimal amount,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var normalizedRecipientEmail = recipientEmail.Trim().ToLowerInvariant();
        var connection = _db.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "dbo.usp_Transfer";
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add(new SqlParameter("@SenderUserId", SqlDbType.Int) { Value = senderUserId });
            command.Parameters.Add(new SqlParameter("@RecipientEmail", SqlDbType.NVarChar, 256)
            {
                Value = normalizedRecipientEmail
            });
            command.Parameters.Add(new SqlParameter("@Amount", SqlDbType.Decimal)
            {
                Precision = 18,
                Scale = 2,
                Value = amount
            });
            command.Parameters.Add(new SqlParameter("@IdempotencyKey", SqlDbType.NVarChar, 100)
            {
                Value = idempotencyKey
            });

            var statusCodeParam = new SqlParameter("@StatusCode", SqlDbType.Int)
            {
                Direction = ParameterDirection.Output
            };
            var transactionIdParam = new SqlParameter("@TransactionId", SqlDbType.Int)
            {
                Direction = ParameterDirection.Output
            };
            var typeParam = new SqlParameter("@Type", SqlDbType.NVarChar, 20)
            {
                Direction = ParameterDirection.Output
            };
            var outAmountParam = new SqlParameter("@OutAmount", SqlDbType.Decimal)
            {
                Precision = 18,
                Scale = 2,
                Direction = ParameterDirection.Output
            };
            var balanceAfterParam = new SqlParameter("@BalanceAfter", SqlDbType.Decimal)
            {
                Precision = 18,
                Scale = 2,
                Direction = ParameterDirection.Output
            };
            var outRecipientEmailParam = new SqlParameter("@OutRecipientEmail", SqlDbType.NVarChar, 256)
            {
                Direction = ParameterDirection.Output
            };
            var createdAtParam = new SqlParameter("@CreatedAt", SqlDbType.DateTime2)
            {
                Direction = ParameterDirection.Output
            };

            command.Parameters.Add(statusCodeParam);
            command.Parameters.Add(transactionIdParam);
            command.Parameters.Add(typeParam);
            command.Parameters.Add(outAmountParam);
            command.Parameters.Add(balanceAfterParam);
            command.Parameters.Add(outRecipientEmailParam);
            command.Parameters.Add(createdAtParam);

            await command.ExecuteNonQueryAsync(cancellationToken);

            var statusCode = (int)statusCodeParam.Value;
            return statusCode switch
            {
                StatusCodes.Status200OK => ServiceResult<TransferResultDto>.Success(
                    new TransferResultDto(
                        (int)transactionIdParam.Value,
                        (string)typeParam.Value,
                        (decimal)outAmountParam.Value,
                        (decimal)balanceAfterParam.Value,
                        (string)outRecipientEmailParam.Value,
                        DateTime.SpecifyKind((DateTime)createdAtParam.Value, DateTimeKind.Utc))),
                StatusCodes.Status400BadRequest => ServiceResult<TransferResultDto>.Failure(
                    StatusCodes.Status400BadRequest,
                    "Self-transfer not allowed",
                    "Cannot transfer to your own wallet."),
                4041 => ServiceResult<TransferResultDto>.Failure(
                    StatusCodes.Status404NotFound,
                    "Sender wallet not found",
                    "Sender wallet was not found."),
                4042 => ServiceResult<TransferResultDto>.Failure(
                    StatusCodes.Status404NotFound,
                    "Recipient wallet not found",
                    "Recipient wallet was not found."),
                StatusCodes.Status409Conflict => ServiceResult<TransferResultDto>.Failure(
                    StatusCodes.Status409Conflict,
                    "Idempotency key conflict",
                    "Idempotency-Key was already used with a different request."),
                4221 => ServiceResult<TransferResultDto>.Failure(
                    StatusCodes.Status422UnprocessableEntity,
                    "Sender wallet frozen",
                    "Sender wallet is frozen."),
                4223 => ServiceResult<TransferResultDto>.Failure(
                    StatusCodes.Status422UnprocessableEntity,
                    "Recipient unavailable",
                    "The recipient cannot receive money right now"),
                4222 => ServiceResult<TransferResultDto>.Failure(
                    StatusCodes.Status422UnprocessableEntity,
                    "Insufficient balance",
                    "Insufficient wallet balance."),
                _ => throw new InvalidOperationException(
                    $"Unexpected status code {statusCode} returned from dbo.usp_Transfer.")
            };
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    public async Task<ServiceResult<PagedResult<WalletTransactionDto>>> GetTransactionsAsync(
        int userId,
        string? type,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var walletId = await _db.Wallets
            .AsNoTracking()
            .Where(w => w.UserId == userId)
            .Select(w => (int?)w.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (walletId is null)
        {
            return ServiceResult<PagedResult<WalletTransactionDto>>.Failure(
                StatusCodes.Status404NotFound,
                "Wallet not found",
                "The user does not have a wallet.");
        }

        var query = _db.Transactions
            .AsNoTracking()
            .Where(t => t.FromWalletId == walletId || t.ToWalletId == walletId);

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
            return ServiceResult<PagedResult<WalletTransactionDto>>.Success(
                new PagedResult<WalletTransactionDto>([], totalCount, page, pageSize));
        }

        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.Id)
            .Skip((int)skip)
            .Take(pageSize)
            .Select(t => new WalletTransactionDto(
                t.Id,
                t.Type,
                t.ToWalletId == walletId ? "Credit" : "Debit",
                t.Amount,
                t.ToWalletId == walletId ? t.ToBalanceAfter!.Value : t.FromBalanceAfter!.Value,
                t.Type == TransactionTypes.Transfer
                    ? (t.ToWalletId == walletId ? t.FromWallet!.User.FullName : t.ToWallet!.User.FullName)
                    : null,
                t.Type == TransactionTypes.Transfer
                    ? (t.ToWalletId == walletId ? t.FromWallet!.User.Email : t.ToWallet!.User.Email)
                    : null,
                t.CreatedAt))
            .ToListAsync(cancellationToken);

        return ServiceResult<PagedResult<WalletTransactionDto>>.Success(
            new PagedResult<WalletTransactionDto>(items, totalCount, page, pageSize));
    }

    private async Task<ServiceResult<TransactionResultDto>> ExecuteMoneyProcedureAsync(
        string procedureName,
        int userId,
        decimal amount,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var connection = _db.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = procedureName;
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add(new SqlParameter("@UserId", SqlDbType.Int) { Value = userId });
            command.Parameters.Add(new SqlParameter("@Amount", SqlDbType.Decimal)
            {
                Precision = 18,
                Scale = 2,
                Value = amount
            });
            command.Parameters.Add(new SqlParameter("@IdempotencyKey", SqlDbType.NVarChar, 100)
            {
                Value = idempotencyKey
            });

            var statusCodeParam = new SqlParameter("@StatusCode", SqlDbType.Int)
            {
                Direction = ParameterDirection.Output
            };
            var transactionIdParam = new SqlParameter("@TransactionId", SqlDbType.Int)
            {
                Direction = ParameterDirection.Output
            };
            var typeParam = new SqlParameter("@Type", SqlDbType.NVarChar, 20)
            {
                Direction = ParameterDirection.Output
            };
            var outAmountParam = new SqlParameter("@OutAmount", SqlDbType.Decimal)
            {
                Precision = 18,
                Scale = 2,
                Direction = ParameterDirection.Output
            };
            var balanceAfterParam = new SqlParameter("@BalanceAfter", SqlDbType.Decimal)
            {
                Precision = 18,
                Scale = 2,
                Direction = ParameterDirection.Output
            };
            var createdAtParam = new SqlParameter("@CreatedAt", SqlDbType.DateTime2)
            {
                Direction = ParameterDirection.Output
            };

            command.Parameters.Add(statusCodeParam);
            command.Parameters.Add(transactionIdParam);
            command.Parameters.Add(typeParam);
            command.Parameters.Add(outAmountParam);
            command.Parameters.Add(balanceAfterParam);
            command.Parameters.Add(createdAtParam);

            await command.ExecuteNonQueryAsync(cancellationToken);

            var statusCode = (int)statusCodeParam.Value;
            return statusCode switch
            {
                StatusCodes.Status200OK => ServiceResult<TransactionResultDto>.Success(
                    new TransactionResultDto(
                        (int)transactionIdParam.Value,
                        (string)typeParam.Value,
                        (decimal)outAmountParam.Value,
                        (decimal)balanceAfterParam.Value,
                        DateTime.SpecifyKind((DateTime)createdAtParam.Value, DateTimeKind.Utc))),
                StatusCodes.Status404NotFound => ServiceResult<TransactionResultDto>.Failure(
                    StatusCodes.Status404NotFound,
                    "Wallet not found",
                    "The user does not have a wallet."),
                StatusCodes.Status409Conflict => ServiceResult<TransactionResultDto>.Failure(
                    StatusCodes.Status409Conflict,
                    "Idempotency key conflict",
                    "Idempotency-Key was already used with a different request."),
                4221 => ServiceResult<TransactionResultDto>.Failure(
                    StatusCodes.Status422UnprocessableEntity,
                    "Wallet frozen",
                    "Wallet is frozen."),
                4222 => ServiceResult<TransactionResultDto>.Failure(
                    StatusCodes.Status422UnprocessableEntity,
                    "Insufficient balance",
                    "Insufficient wallet balance."),
                _ => throw new InvalidOperationException(
                    $"Unexpected status code {statusCode} returned from {procedureName}.")
            };
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);

    private static WalletDto ToDto(Entities.Wallet wallet) =>
        new(wallet.Id, wallet.Balance, wallet.IsFrozen, wallet.CreatedAt);
}
