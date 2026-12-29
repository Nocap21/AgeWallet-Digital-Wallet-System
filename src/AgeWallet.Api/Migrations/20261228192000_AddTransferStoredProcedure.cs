using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgeWallet.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddTransferStoredProcedure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE PROCEDURE dbo.usp_Transfer
    @SenderUserId INT,
    @RecipientEmail NVARCHAR(256),
    @Amount DECIMAL(18,2),
    @IdempotencyKey NVARCHAR(100),
    @StatusCode INT OUTPUT,
    @TransactionId INT OUTPUT,
    @Type NVARCHAR(20) OUTPUT,
    @OutAmount DECIMAL(18,2) OUTPUT,
    @BalanceAfter DECIMAL(18,2) OUTPUT,
    @OutRecipientEmail NVARCHAR(256) OUTPUT,
    @CreatedAt DATETIME2 OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @SenderWalletId INT = NULL;
        DECLARE @RecipientUserId INT = NULL;
        DECLARE @RecipientWalletId INT = NULL;

        SELECT @SenderWalletId = Id
        FROM dbo.Wallets
        WHERE UserId = @SenderUserId;

        SELECT
            @RecipientUserId = u.Id,
            @RecipientWalletId = w.Id
        FROM dbo.Users u
        LEFT JOIN dbo.Wallets w ON w.UserId = u.Id
        WHERE u.Email = @RecipientEmail;

        DECLARE @SenderBalance DECIMAL(18,2) = NULL;
        DECLARE @SenderFrozen BIT = NULL;
        DECLARE @RecipientBalance DECIMAL(18,2) = NULL;
        DECLARE @RecipientFrozen BIT = NULL;

        IF @SenderWalletId IS NOT NULL AND @RecipientWalletId IS NOT NULL
        BEGIN
            IF @SenderWalletId = @RecipientWalletId
            BEGIN
                SELECT @SenderBalance = Balance, @SenderFrozen = IsFrozen
                FROM dbo.Wallets WITH (UPDLOCK, HOLDLOCK)
                WHERE Id = @SenderWalletId;
            END
            ELSE IF @SenderWalletId < @RecipientWalletId
            BEGIN
                SELECT @SenderBalance = Balance, @SenderFrozen = IsFrozen
                FROM dbo.Wallets WITH (UPDLOCK, HOLDLOCK)
                WHERE Id = @SenderWalletId;

                SELECT @RecipientBalance = Balance, @RecipientFrozen = IsFrozen
                FROM dbo.Wallets WITH (UPDLOCK, HOLDLOCK)
                WHERE Id = @RecipientWalletId;
            END
            ELSE
            BEGIN
                SELECT @RecipientBalance = Balance, @RecipientFrozen = IsFrozen
                FROM dbo.Wallets WITH (UPDLOCK, HOLDLOCK)
                WHERE Id = @RecipientWalletId;

                SELECT @SenderBalance = Balance, @SenderFrozen = IsFrozen
                FROM dbo.Wallets WITH (UPDLOCK, HOLDLOCK)
                WHERE Id = @SenderWalletId;
            END
        END
        ELSE
        BEGIN
            IF @SenderWalletId IS NOT NULL
            BEGIN
                SELECT @SenderBalance = Balance, @SenderFrozen = IsFrozen
                FROM dbo.Wallets WITH (UPDLOCK, HOLDLOCK)
                WHERE Id = @SenderWalletId;
            END

            IF @RecipientWalletId IS NOT NULL
            BEGIN
                SELECT @RecipientBalance = Balance, @RecipientFrozen = IsFrozen
                FROM dbo.Wallets WITH (UPDLOCK, HOLDLOCK)
                WHERE Id = @RecipientWalletId;
            END
        END

        DECLARE @ExistingId INT = NULL;
        DECLARE @ExistingType NVARCHAR(20) = NULL;
        DECLARE @ExistingAmount DECIMAL(18,2) = NULL;
        DECLARE @ExistingToWalletId INT = NULL;
        DECLARE @ExistingBalanceAfter DECIMAL(18,2) = NULL;
        DECLARE @ExistingCreatedAt DATETIME2 = NULL;

        SELECT
            @ExistingId = Id,
            @ExistingType = [Type],
            @ExistingAmount = Amount,
            @ExistingToWalletId = ToWalletId,
            @ExistingBalanceAfter = FromBalanceAfter,
            @ExistingCreatedAt = CreatedAt
        FROM dbo.Transactions
        WHERE RequestedByUserId = @SenderUserId
          AND IdempotencyKey = @IdempotencyKey;

        IF @ExistingId IS NOT NULL
        BEGIN
            IF @ExistingType = N'Transfer'
               AND @ExistingAmount = @Amount
               AND @RecipientWalletId IS NOT NULL
               AND @ExistingToWalletId = @RecipientWalletId
            BEGIN
                SET @StatusCode = 200;
                SET @TransactionId = @ExistingId;
                SET @Type = @ExistingType;
                SET @OutAmount = @ExistingAmount;
                SET @BalanceAfter = @ExistingBalanceAfter;
                SET @OutRecipientEmail = @RecipientEmail;
                SET @CreatedAt = @ExistingCreatedAt;
                COMMIT TRANSACTION;
                RETURN;
            END

            SET @StatusCode = 409;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @RecipientUserId = @SenderUserId
        BEGIN
            SET @StatusCode = 400;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @SenderWalletId IS NULL
        BEGIN
            SET @StatusCode = 4041;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @RecipientWalletId IS NULL
        BEGIN
            SET @StatusCode = 4042;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @SenderFrozen = 1
        BEGIN
            SET @StatusCode = 4221;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @RecipientFrozen = 1
        BEGIN
            SET @StatusCode = 4223;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        IF @SenderBalance < @Amount
        BEGIN
            SET @StatusCode = 4222;
            ROLLBACK TRANSACTION;
            RETURN;
        END

        DECLARE @NewSenderBalance DECIMAL(18,2) = @SenderBalance - @Amount;
        DECLARE @NewRecipientBalance DECIMAL(18,2) = @RecipientBalance + @Amount;
        DECLARE @Now DATETIME2 = SYSUTCDATETIME();

        UPDATE dbo.Wallets
        SET Balance = @NewSenderBalance
        WHERE Id = @SenderWalletId;

        UPDATE dbo.Wallets
        SET Balance = @NewRecipientBalance
        WHERE Id = @RecipientWalletId;

        INSERT INTO dbo.Transactions
            ([Type], FromWalletId, ToWalletId, Amount, FromBalanceAfter, ToBalanceAfter, RequestedByUserId, IdempotencyKey, CreatedAt)
        VALUES
            (N'Transfer', @SenderWalletId, @RecipientWalletId, @Amount, @NewSenderBalance, @NewRecipientBalance, @SenderUserId, @IdempotencyKey, @Now);

        SET @TransactionId = CAST(SCOPE_IDENTITY() AS INT);
        SET @StatusCode = 200;
        SET @Type = N'Transfer';
        SET @OutAmount = @Amount;
        SET @BalanceAfter = @NewSenderBalance;
        SET @OutRecipientEmail = @RecipientEmail;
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
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_Transfer;");
        }
    }
}
