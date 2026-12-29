using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AgeWallet.Api.DTOs;
using AgeWallet.Api.Entities;
using AgeWallet.Api.Services;

namespace AgeWallet.Api.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = UserRoles.Admin)]
public sealed class AdminController : ControllerBase
{
    private readonly IAdminService _adminService;

    public AdminController(IAdminService adminService)
    {
        _adminService = adminService;
    }

    [HttpGet("users")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminUserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AdminUserDto>>> GetUsers(CancellationToken cancellationToken)
    {
        var users = await _adminService.GetUsersAsync(cancellationToken);
        return Ok(users);
    }

    [HttpGet("transactions")]
    [ProducesResponseType(typeof(PagedResult<AdminTransactionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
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

        var result = await _adminService.GetTransactionsAsync(
            normalizedType,
            query.From,
            query.To,
            query.Page,
            query.PageSize,
            cancellationToken);

        return Ok(result);
    }

    [HttpPost("wallets/{id:int}/freeze")]
    [ProducesResponseType(typeof(WalletDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> FreezeWallet(int id, CancellationToken cancellationToken)
    {
        var wallet = await _adminService.SetWalletFrozenAsync(id, true, cancellationToken);
        if (wallet is null)
        {
            return Problem(
                title: "Wallet not found",
                detail: "Wallet was not found.",
                statusCode: StatusCodes.Status404NotFound);
        }

        return Ok(wallet);
    }

    [HttpPost("wallets/{id:int}/unfreeze")]
    [ProducesResponseType(typeof(WalletDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UnfreezeWallet(int id, CancellationToken cancellationToken)
    {
        var wallet = await _adminService.SetWalletFrozenAsync(id, false, cancellationToken);
        if (wallet is null)
        {
            return Problem(
                title: "Wallet not found",
                detail: "Wallet was not found.",
                statusCode: StatusCodes.Status404NotFound);
        }

        return Ok(wallet);
    }
}
