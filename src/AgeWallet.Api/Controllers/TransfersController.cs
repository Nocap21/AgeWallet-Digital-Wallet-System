using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AgeWallet.Api.DTOs;
using AgeWallet.Api.Entities;
using AgeWallet.Api.Services;

namespace AgeWallet.Api.Controllers;

[ApiController]
[Route("api/transfers")]
[Authorize(Roles = UserRoles.User)]
public sealed class TransfersController : ControllerBase
{
    private const int MaxIdempotencyKeyLength = 100;
    private readonly IWalletService _walletService;

    public TransfersController(IWalletService walletService)
    {
        _walletService = walletService;
    }

    [HttpPost]
    [ProducesResponseType(typeof(TransferResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Transfer(
        [FromHeader(Name = "Idempotency-Key"), Required, MaxLength(MaxIdempotencyKeyLength)] string? idempotencyKey,
        [FromBody] TransferRequest request,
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

        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("User id claim is missing from JWT.");
        var userId = int.Parse(claim);

        var result = await _walletService.TransferAsync(
            userId,
            request.RecipientEmail,
            request.Amount!.Value,
            normalizedKey,
            cancellationToken);

        if (!result.Succeeded)
        {
            return Problem(
                title: result.ErrorTitle,
                detail: result.ErrorDetail,
                statusCode: result.StatusCode);
        }

        return Ok(result.Value);
    }
}
