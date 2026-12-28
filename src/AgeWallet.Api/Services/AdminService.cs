using Microsoft.EntityFrameworkCore;
using AgeWallet.Api.Data;
using AgeWallet.Api.DTOs;

namespace AgeWallet.Api.Services;

public interface IAdminService
{
    Task<IReadOnlyList<UserDto>> GetUsersAsync(CancellationToken cancellationToken = default);
}

public sealed class AdminService : IAdminService
{
    private readonly AppDbContext _db;

    public AdminService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<UserDto>> GetUsersAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Users
            .AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => new UserDto(u.Id, u.Email, u.FullName, u.Role, u.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}
