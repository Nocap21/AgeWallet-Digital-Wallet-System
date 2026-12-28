using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgeWallet.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddWalletStoredProcedures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE PROCEDURE dbo.usp_Deposit
    @UserId INT,
    @Amount DECIMAL(18,2),
    @IdempotencyKey NVARCHAR(100),
    @StatusCode INT OUTPUT,
    @TransactionId INT OUTPUT,
    @Type NVARCHAR(20) OUTPUT,
    @OutAmount DECIMAL(18,2) OUTPUT,
    @BalanceAfter DECIMAL(18,2) OUTPUT,
    @CreatedAt DATETIME2 OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @WalletId INT = NULL;
        DECLARE @Balance DECIMAL(18,2) = NULL;
        DECLARE @IsFrozen BIT = NULL;

        SELECT
            @WalletId = Id,
            @Balance = Balance,
            @IsFrozen = IsFrozen
        FROM dbo.Wallets WITH (UPDLOCK, HOLDLOCK)
        WHERE UserId = @UserId;

        DECLARE @ExistingId INT = NULL;
        DECLARE @ExistingType NVARCHAR(20) = NULL;
        DECLARE @ExistingAmount DECIMAL(18,2) = NULL;
        DECLARE @ExistingBalanceAfter DECIMAL(18,2) = NULL;
        DECLARE @ExistingCreatedAt DATETIME2 = NULL;

        SELECT
            @ExistingId = Id,
            @ExistingType = [Type],
            @ExistingAmount = Amount,
            @ExistingBalanceAfter = ToBalanceAfter,
            @ExistingCreatedAt = CreatedAt
        FROM dbo.Transactions
        WHERE RequestedByUserId = @UserId
          AND IdempotencyKey = @IdempotencyKey;

        IF @ExistingId IS NOT NULL
        BEGIN
            IF @ExistingType = N'Deposit' AND @ExistingAmount = @Amount
            BEGIN
                SET @StatusCode = 200;
                SET @TransactionId = @ExistingId;
                SET @Type = @ExistingType;
                SET @OutAmount = @ExistingAmount;
                SET @BalanceAfter = @ExistingBalanceAfter;
                SET @CreatedAt = @ExistingCreatedAt;
                COMMIT TRANSACTION;
                RETURN;
            END

            SET @StatusCode = 409;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @WalletId IS NULL
        BEGIN
            SET @StatusCode = 404;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @IsFrozen = 1
        BEGIN
            SET @StatusCode = 4221;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        DECLARE @NewBalance DECIMAL(18,2) = @Balance + @Amount;
        DECLARE @Now DATETIME2 = SYSUTCDATETIME();

        UPDATE dbo.Wallets
        SET Balance = @NewBalance
        WHERE Id = @WalletId;

        INSERT INTO dbo.Transactions
            ([Type], FromWalletId, ToWalletId, Amount, FromBalanceAfter, ToBalanceAfter, RequestedByUserId, IdempotencyKey, CreatedAt)
        VALUES
            (N'Deposit', NULL, @WalletId, @Amount, NULL, @NewBalance, @UserId, @IdempotencyKey, @Now);

        SET @TransactionId = CAST(SCOPE_IDENTITY() AS INT);
        SET @StatusCode = 200;
        SET @Type = N'Deposit';
        SET @OutAmount = @Amount;
        SET @BalanceAfter = @NewBalance;
        SET @CreatedAt = @Now;

        COMMIT TRANSACTION;
        RETURN;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
");

            migrationBuilder.Sql(@"
CREATE PROCEDURE dbo.usp_Withdraw
    @UserId INT,
    @Amount DECIMAL(18,2),
    @IdempotencyKey NVARCHAR(100),
    @StatusCode INT OUTPUT,
    @TransactionId INT OUTPUT,
    @Type NVARCHAR(20) OUTPUT,
    @OutAmount DECIMAL(18,2) OUTPUT,
    @BalanceAfter DECIMAL(18,2) OUTPUT,
    @CreatedAt DATETIME2 OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @WalletId INT = NULL;
        DECLARE @Balance DECIMAL(18,2) = NULL;
        DECLARE @IsFrozen BIT = NULL;

        SELECT
            @WalletId = Id,
            @Balance = Balance,
            @IsFrozen = IsFrozen
        FROM dbo.Wallets WITH (UPDLOCK, HOLDLOCK)
        WHERE UserId = @UserId;

        DECLARE @ExistingId INT = NULL;
        DECLARE @ExistingType NVARCHAR(20) = NULL;
        DECLARE @ExistingAmount DECIMAL(18,2) = NULL;
        DECLARE @ExistingBalanceAfter DECIMAL(18,2) = NULL;
        DECLARE @ExistingCreatedAt DATETIME2 = NULL;

        SELECT
            @ExistingId = Id,
            @ExistingType = [Type],
            @ExistingAmount = Amount,
            @ExistingBalanceAfter = FromBalanceAfter,
            @ExistingCreatedAt = CreatedAt
        FROM dbo.Transactions
        WHERE RequestedByUserId = @UserId
          AND IdempotencyKey = @IdempotencyKey;

        IF @ExistingId IS NOT NULL
        BEGIN
            IF @ExistingType = N'Withdrawal' AND @ExistingAmount = @Amount
            BEGIN
                SET @StatusCode = 200;
                SET @TransactionId = @ExistingId;
                SET @Type = @ExistingType;
                SET @OutAmount = @ExistingAmount;
                SET @BalanceAfter = @ExistingBalanceAfter;
                SET @CreatedAt = @ExistingCreatedAt;
                COMMIT TRANSACTION;
                RETURN;
            END

            SET @StatusCode = 409;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @WalletId IS NULL
        BEGIN
            SET @StatusCode = 404;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @IsFrozen = 1
        BEGIN
            SET @StatusCode = 4221;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @Balance < @Amount
        BEGIN
            SET @StatusCode = 4222;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        DECLARE @NewBalance DECIMAL(18,2) = @Balance - @Amount;
        DECLARE @Now DATETIME2 = SYSUTCDATETIME();

        UPDATE dbo.Wallets
        SET Balance = @NewBalance
        WHERE Id = @WalletId;

        INSERT INTO dbo.Transactions
            ([Type], FromWalletId, ToWalletId, Amount, FromBalanceAfter, ToBalanceAfter, RequestedByUserId, IdempotencyKey, CreatedAt)
        VALUES
            (N'Withdrawal', @WalletId, NULL, @Amount, @NewBalance, NULL, @UserId, @IdempotencyKey, @Now);

        SET @TransactionId = CAST(SCOPE_IDENTITY() AS INT);
        SET @StatusCode = 200;
        SET @Type = N'Withdrawal';
        SET @OutAmount = @Amount;
        SET @BalanceAfter = @NewBalance;
        SET @CreatedAt = @Now;

        COMMIT TRANSACTION;
        RETURN;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_Withdraw;");
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_Deposit;");
        }
    }
}
