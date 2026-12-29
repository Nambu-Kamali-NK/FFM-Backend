using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using FFM.Workforce.Infrastructure;
using Npgsql;

namespace FFM.Workforce.Api.Controllers;

[ApiController]
[Route("api/v1/org-units")]
public class OrgUnitsController : ControllerBase
{
    private readonly WorkforceDbContext _dbContext;

    public OrgUnitsController(WorkforceDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public record CreateOrgUnitRequest(string Name, string? Head, List<string>? Departments);

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> GetOrgUnits(CancellationToken cancellationToken)
    {
        var conn = _dbContext.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open)
            await conn.OpenAsync(cancellationToken);

        var rows = new List<(Guid Id, string Name, string Type, Guid? ParentId)>();
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"SELECT ""Id"", ""Name"", ""Type"", ""ParentId"" FROM ""OrgUnits"" WHERE ""Status"" = 'ACTIVE' ORDER BY ""CreatedAt"" ASC";
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add((
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetGuid(3)
                ));
            }
        }

        var directorates = rows
            .Where(r => r.Type.Equals("DIRECTORATE", StringComparison.OrdinalIgnoreCase) || r.ParentId == null)
            .Select(d => new
            {
                id = d.Id.ToString(),
                name = d.Name,
                head = "—",
                departments = rows
                    .Where(c => c.ParentId == d.Id)
                    .Select(c => c.Name)
                    .ToList()
            })
            .ToList();

        return Ok(new { success = true, data = directorates });
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> CreateOrgUnit([FromBody] CreateOrgUnitRequest request, CancellationToken cancellationToken)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { success = false, message = "Directorate name is required." });

        var dirId = Guid.NewGuid();
        var conn = _dbContext.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open)
            await conn.OpenAsync(cancellationToken);

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"INSERT INTO ""OrgUnits"" (""Id"", ""Name"", ""Type"", ""ParentId"", ""Status"", ""CreatedAt"", ""IsDefault"")
                                VALUES (@id, @name, 'DIRECTORATE', NULL, 'ACTIVE', NOW(), FALSE)";
            cmd.Parameters.Add(new NpgsqlParameter("id", dirId));
            cmd.Parameters.Add(new NpgsqlParameter("name", request.Name.Trim()));
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        var depts = request.Departments?.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct().ToList() ?? new List<string>();
        foreach (var dept in depts)
        {
            await using var dCmd = conn.CreateCommand();
            dCmd.CommandText = @"INSERT INTO ""OrgUnits"" (""Id"", ""Name"", ""Type"", ""ParentId"", ""Status"", ""CreatedAt"", ""IsDefault"")
                                 VALUES (@id, @name, 'DEPARTMENT', @parentId, 'ACTIVE', NOW(), FALSE)";
            dCmd.Parameters.Add(new NpgsqlParameter("id", Guid.NewGuid()));
            dCmd.Parameters.Add(new NpgsqlParameter("name", dept));
            dCmd.Parameters.Add(new NpgsqlParameter("parentId", dirId));
            await dCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        return Ok(new
        {
            success = true,
            data = new
            {
                id = dirId.ToString(),
                name = request.Name.Trim(),
                head = string.IsNullOrWhiteSpace(request.Head) ? "—" : request.Head.Trim(),
                departments = depts
            }
        });
    }
}
