using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FFM.Workforce.Application.DTOs;
using FFM.Workforce.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FFM.Workforce.Api.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Route("api/[controller]")]
[Authorize]
public class RolesController : ControllerBase
{
    private readonly WorkforceDbContext _dbContext;

    public RolesController(WorkforceDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    /// <summary>
    /// Retrieves all active workforce roles dynamically from the database Roles table.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRoles(CancellationToken cancellationToken = default)
    {
        var roles = await _dbContext.Roles
            .AsNoTracking()
            .Where(r => r.Status == "ACTIVE")
            .OrderBy(r => r.Id)
            .Select(r => new
            {
                id = r.Id,
                name = r.Name,
                status = r.Status
            })
            .ToListAsync(cancellationToken);

        return Ok(ApiResponse<object>.Ok(roles, "Roles retrieved successfully"));
    }
}
