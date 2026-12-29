using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AgeWallet.Api.DTOs;
using AgeWallet.Api.Entities;
using AgeWallet.Api.Services;

namespace AgeWallet.Api.Controllers;

[ApiController]
[Route("api/wallet")]
[Authorize(Roles = UserRoles.User)]
public sealed class WalletController : ControllerBase
{
    private const int MaxIdempotencyKeyLength = 100;
    private readonly IWalletService _walletService;

    public WalletController(IWalletService walletService)
    {
        _walletService = walletService;
    }

    [HttpPost]
    [ProducesResponseType(typeof(WalletDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateWallet(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var result = await _walletService.CreateWalletAsync(userId, cancellationToken);
        return ToActionResult(result);
    }

    [HttpGet]
    [ProducesResponseType(typeof(WalletDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetWallet(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var result = await _walletService.GetWalletAsync(userId, cancellationToken);
        return ToActionResult(result);
    }

    [HttpPost("deposit")]
    [ProducesResponseType(typeof(TransactionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Deposit(
        [FromHeader(Name = "Idempotency-Key"), Required, MaxLength(MaxIdempotencyKeyLength)] string? idempotencyKey,
        [FromBody] MoneyAmountRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedKey = idempotencyKey?.Trim();
        if (string.IsNullOrEmpty(normalizedKey) || normalizedKey.Length > MaxIdempotencyKeyLength)
        {
            return Problem(
                title: "Invalid Idempotency-Key",
                detail: "Idempotency-Key header is required and must be at most 100 characters.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var userId = GetUserId();
        var result = await _walletService.DepositAsync(
            userId,
            request.Amount!.Value,
            normalizedKey,
            cancellationToken);

        return ToActionResult(result);
    }

    [HttpPost("withdraw")]
    [ProducesResponseType(typeof(TransactionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Withdraw(
        [FromHeader(Name = "Idempotency-Key"), Required, MaxLength(MaxIdempotencyKeyLength)] string? idempotencyKey,
        [FromBody] MoneyAmountRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedKey = idempotencyKey?.Trim();
        if (string.IsNullOrEmpty(normalizedKey) || normalizedKey.Length > MaxIdempotencyKeyLength)
        {
            return Problem(
                title: "Invalid Idempotency-Key",
                detail: "Idempotency-Key header is required and must be at most 100 characters.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var userId = GetUserId();
        var result = await _walletService.WithdrawAsync(
            userId,
            request.Amount!.Value,
            normalizedKey,
            cancellationToken);

        return ToActionResult(result);
    }

    [HttpGet("transactions")]
    [ProducesResponseType(typeof(PagedResult<WalletTransactionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTransactions(
        [FromQuery] TransactionQueryParameters query,
        CancellationToken cancellationToken)
    {
        if (!query.TryValidate(out var normalizedType, out var errorDetail))
        {
            return Problem(
                title: "Invalid query parameters",
                detail: errorDetail,
                statusCode: StatusCodes.Status400BadRequest);
        }

        var userId = GetUserId();
        var result = await _walletService.GetTransactionsAsync(
            userId,
            normalizedType,
            query.From,
            query.To,
            query.Page,
            query.PageSize,
            cancellationToken);

        return ToActionResult(result);
    }

    private int GetUserId()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("User id claim is missing from JWT.");
        return int.Parse(claim);
    }

    private IActionResult ToActionResult<T>(ServiceResult<T> result)
    {
        if (!result.Succeeded)
        {
            return Problem(
                title: result.ErrorTitle,
                detail: result.ErrorDetail,
                statusCode: result.StatusCode);
        }

        return StatusCode(result.StatusCode, result.Value);
    }
}
