using ArmaFit_API.Data;
using ArmaFit_API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArmaFit_API.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Roles = nameof(UserRole.Admin))]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public class UsersController(AppDbContext db) : ControllerBase
{
    /// <summary>List all users. Admins only.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<UserDto>>(StatusCodes.Status200OK)]
    public async Task<PagedResult<UserDto>> GetAll(int page = 1, int pageSize = 20)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var total = await db.Users.CountAsync();
        var users = await db.Users.OrderBy(u => u.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var result = new PagedResult<UserDto>(users.Select(UserDto.From).ToList(), page, pageSize, total);
        return result with { Links = this.PageLinks(page, result.TotalPages) };
    }

    /// <summary>Block or unblock a user. Blocking logs them out everywhere at once. Admins only.</summary>
    [HttpPatch("{id:int}")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<UserDto>> Update(int id, UserStatusRequest req)
    {
        if (id == User.UserId())
            return Problem("You cannot block or unblock yourself.", statusCode: StatusCodes.Status422UnprocessableEntity);

        var user = await db.Users.FindAsync(id);
        if (user == null) return Problem($"User {id} not found.", statusCode: StatusCodes.Status404NotFound);

        user.IsActive = req.IsActive!.Value;
        await db.SaveChangesAsync();

        // Revoke the sessions as well, so unblocking later does not bring back tokens issued before the block.
        if (!user.IsActive)
            await db.Sessions.Where(s => s.UserId == id && s.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow));

        return UserDto.From(user);
    }
}
