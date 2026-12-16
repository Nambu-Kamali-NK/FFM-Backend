using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FFM.Workforce.Application.DTOs;
using FFM.Workforce.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FFM.Workforce.Api.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class LookupsController : ControllerBase
{
    private readonly WorkforceDbContext _dbContext;

    public LookupsController(WorkforceDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet("dropdowns")]
    public async Task<IActionResult> GetDropdowns(CancellationToken cancellationToken)
    {
        var orgUnits = await _dbContext.OrgUnits
            .AsNoTracking()
            .Where(o => o.Type == "DIRECTORATE" || o.Name != "Default Organization")
            .Select(o => new { o.Id, o.Name })
            .ToListAsync(cancellationToken);

        var attendanceStatuses = await _dbContext.AttendanceStatuses
            .AsNoTracking()
            .Select(s => new { s.Id, s.Code })
            .ToListAsync(cancellationToken);

        var accountStatuses = new List<object>();
        try
        {
            var accRows = await _dbContext.AccountStatuses
                .AsNoTracking()
                .OrderBy(s => s.Id)
                .Select(s => new { s.Id, s.Code, s.Name })
                .ToListAsync(cancellationToken);
            accountStatuses.AddRange(accRows);
        }
        catch
        {
            accountStatuses.AddRange(new object[]
            {
                new { Id = 1, Code = "ACTIVATED", Name = "Activated" },
                new { Id = 2, Code = "DEACTIVATED", Name = "Deactivated" },
                new { Id = 3, Code = "SUSPENDED", Name = "Suspended" }
            });
        }

        var directorates = orgUnits.Count > 0
            ? orgUnits.Select(o => o.Name).Distinct().ToList()
            : new List<string> { "Roads", "Parks", "Waste", "Planning", "Water", "Events", "Health & Inspection", "IT" };

        var taskPriorities = new List<string> { "High", "Medium", "Low" };
        var taskStatuses = new List<string> { "Pending", "In Progress", "On Site", "Completed", "Delayed" };
        var defaultStatuses = new List<string>
        {
            "Present", "Absent", "Late", "On Break", "Completed", "Corrected", "Incomplete", "On Field"
        };
        var attStatusNames = attendanceStatuses.Count > 0
            ? attendanceStatuses.Select(s => s.Code).Concat(defaultStatuses).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : defaultStatuses;

        var shiftGracePeriods = new List<string> { "0 min", "10 min", "15 min", "30 min" };
        var shiftTypes = new List<string> { "Fixed", "Continuous", "Flexible", "Split" };

        return Ok(ApiResponse<object>.Ok(new
        {
            directorates,
            taskPriorities,
            taskStatuses,
            attendanceStatuses = attStatusNames,
            accountStatuses,
            shiftGracePeriods,
            shiftTypes,
            orgUnits,
            attendanceStatusLookups = attendanceStatuses
        }, "Dropdown lookups retrieved successfully."));
    }
}
