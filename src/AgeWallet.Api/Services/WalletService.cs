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
