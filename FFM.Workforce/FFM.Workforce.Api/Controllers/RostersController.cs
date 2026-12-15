using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using FFM.Workforce.Application.Commands;
using FFM.Workforce.Application.DTOs;
using FFM.Workforce.Application.Interfaces;
using FFM.Workforce.Application.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace FFM.Workforce.Api.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public class RostersController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly ICurrentUserService _currentUserService;
    private readonly Services.IEmailSender _emailSender;

    public RostersController(IMediator mediator, ICurrentUserService currentUserService, Services.IEmailSender emailSender)
    {
        _mediator = mediator;
        _currentUserService = currentUserService;
        _emailSender = emailSender;
    }

    /// <summary>
    /// Retrieves shift roster assignments for a specified date range and optional employee/zone filter.
    /// Strictly adheres to Zero Path Parameters standard and RBAC role restrictions.
    /// </summary>
    [HttpGet]
    [Authorize(Roles = "SYSTEM_ADMIN,ADMIN,EXECUTIVE,MANAGER,SUPERVISOR,EMPLOYEE")]
    [ProducesResponseType(typeof(ApiResponse<List<RosterAssignmentDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRosters(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int? employeeId,
        [FromQuery] string? zone,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 100,
        CancellationToken cancellationToken = default)
    {
        var query = new GetRostersQuery
        {
            From = from,
            To = to,
            EmployeeId = employeeId,
            Zone = zone,
            ActorUserId = _currentUserService.GetUserId(),
            ActorRole = string.Join(",", _currentUserService.GetRoles())
        };

        var result = await _mediator.Send(query, cancellationToken);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var totalCount = result.Count;
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        var items = result.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return Ok(ApiResponse<object>.Ok(new
        {
            items,
            totalCount,
            page,
            pageSize,
            totalPages
        }, "Roster assignments retrieved successfully."));
    }

    /// <summary>
    /// Assigns a field employee to a specific shift and operational zone for a calendar date.
    /// Strictly adheres to Zero Path Parameters standard and RBAC role restrictions.
    /// </summary>
    /// <param name="request">Roster assignment payload containing employeeId, shiftId, rosterDate, zone, notes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>HTTP 200 OK with the created roster assignment details.</returns>
    [HttpPost("assign")]
    [Authorize(Roles = "SYSTEM_ADMIN,ADMIN,EXECUTIVE,MANAGER,SUPERVISOR")]
    [ProducesResponseType(typeof(ApiResponse<RosterAssignmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Assign(
        [FromBody] AssignRosterRequest request,
        CancellationToken cancellationToken)
    {
        var command = new AssignRosterCommand
        {
            EmployeeId = request.EmployeeId,
            ShiftId = request.ShiftId,
            RosterDate = request.RosterDate,
            Zone = request.Zone,
            Notes = request.Notes,
            ActorUserId = _currentUserService.GetUserId(),
            ActorRole = string.Join(",", _currentUserService.GetRoles())
        };

        var result = await _mediator.Send(command, cancellationToken);
        return Ok(ApiResponse<RosterAssignmentDto>.Ok(result, "Roster assigned successfully."));
    }

    public record DeleteRosterRequest(int? Id, int? EmployeeId, DateTime? RosterDate);

    /// <summary>
    /// Removes/deletes a shift assignment from the roster schedule.
    /// Strictly adheres to Zero Path Parameters standard.
    /// </summary>
    [HttpPost("delete")]
    [Authorize(Roles = "SYSTEM_ADMIN,ADMIN,EXECUTIVE,MANAGER,SUPERVISOR")]
    public async Task<IActionResult> DeleteRoster(
        [FromBody] DeleteRosterRequest request,
        [FromServices] FFM.Workforce.Infrastructure.WorkforceDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (request == null)
            return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "Payload required."));

        FFM.Workforce.Domain.Entities.RosterAssignment? assignment = null;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            assignment = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                dbContext.RosterAssignments, r => r.Id == request.Id.Value, cancellationToken);
        }
        else if (request.EmployeeId.HasValue && request.RosterDate.HasValue)
        {
            var date = DateTime.SpecifyKind(request.RosterDate.Value.Date, DateTimeKind.Utc);
            assignment = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                dbContext.RosterAssignments, r => r.EmployeeId == request.EmployeeId.Value && r.RosterDate.Date == date.Date, cancellationToken);
        }

        if (assignment != null)
        {
            if (assignment.RosterDate.Date <= DateTime.UtcNow.Date)
            {
                return BadRequest(ApiResponse<object>.Fail(
                    "LOCKED_SHIFT",
                    "Shifts for the present date (today) or past dates cannot be deleted or modified. Only future shifts can be modified."));
            }

            dbContext.RosterAssignments.Remove(assignment);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return Ok(ApiResponse<bool>.Ok(true, "Roster shift removed successfully."));
    }

    public record PublishRosterEntryDto(
        int EmployeeId,
        string? EmployeeName,
        string? EmployeeCode,
        string? Email,
        Dictionary<string, string>? ShiftsByDay
    );

    public record PublishRosterNotifyRequest(
        string WeekRange,
        string? TestRecipientEmail,
        List<PublishRosterEntryDto>? Entries
    );

    /// <summary>
    /// Publishes the weekly roster and dispatches schedule emails via SMTP (Mailtrap/production).
    /// Strictly adheres to Zero Path Parameters standard.
    /// </summary>
    [HttpPost("publish-notify")]
    [Authorize(Roles = "SYSTEM_ADMIN,ADMIN,EXECUTIVE,MANAGER,SUPERVISOR")]
    public async Task<IActionResult> PublishAndNotify(
        [FromBody] PublishRosterNotifyRequest request,
        [FromServices] FFM.Workforce.Infrastructure.WorkforceDbContext dbContext,
        CancellationToken cancellationToken)
    {
        if (request == null)
            return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "Payload required."));

        var weekRange = string.IsNullOrWhiteSpace(request.WeekRange) ? "Current Week" : request.WeekRange.Trim();
        var entries = request.Entries ?? new List<PublishRosterEntryDto>();

        var dbEmails = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToDictionaryAsync(
            dbContext.Employees, e => e.Id, e => e.Email, cancellationToken);

        int sentCount = 0;
        int failedCount = 0;
        string? lastError = null;
        var sentTo = new List<string>();

        var testEmail = string.IsNullOrWhiteSpace(request.TestRecipientEmail) ? null : request.TestRecipientEmail.Trim();
        if (!string.IsNullOrWhiteSpace(testEmail))
        {
            var rowsHtml = string.Join("", entries.Select(e =>
            {
                var scheduleSummary = e.ShiftsByDay != null && e.ShiftsByDay.Count > 0
                    ? string.Join(" | ", e.ShiftsByDay.Select(kv => $"<b>{WebUtility.HtmlEncode(kv.Key)}</b>: {WebUtility.HtmlEncode(kv.Value)}"))
                    : "Unassigned";
                return $"<tr><td style='padding:8px 10px;border-bottom:1px solid #d8e4e5;'>{WebUtility.HtmlEncode(e.EmployeeName ?? $"EMP-{e.EmployeeId}")} ({WebUtility.HtmlEncode(e.EmployeeCode ?? "")})</td><td style='padding:8px 10px;border-bottom:1px solid #d8e4e5;'>{scheduleSummary}</td></tr>";
            }));

            var htmlBody = $@"
<!DOCTYPE html>
<html>
<body style='font-family: -apple-system, BlinkMacSystemFont, ""Segoe UI"", Roboto, Arial, sans-serif; background:#f3f7f7; padding:24px; color:#1a2b2c;'>
  <div style='max-width:640px;margin:0 auto;background:#fff;border-radius:16px;border:1px solid #d8e4e5;overflow:hidden;'>
    <div style='background:#1C585C;padding:20px 24px;color:#fff;'>
      <h2 style='margin:0;font-size:18px;'>Muscat Municipality — Weekly Shift Roster Published</h2>
      <p style='margin:6px 0 0;font-size:13px;opacity:0.9;'>Schedule Period: {WebUtility.HtmlEncode(weekRange)}</p>
    </div>
    <div style='padding:20px 24px;'>
      <p style='font-size:14px;margin-top:0;'>The official weekly shift allocation has been published. Summary for <b>{entries.Count}</b> staff:</p>
      <table style='width:100%;border-collapse:collapse;font-size:12px;'>
        <thead>
          <tr style='background:#f3f7f7;text-align:left;'>
            <th style='padding:8px 10px;border-bottom:1px solid #d8e4e5;'>Employee</th>
            <th style='padding:8px 10px;border-bottom:1px solid #d8e4e5;'>Weekly Shifts</th>
          </tr>
        </thead>
        <tbody>{rowsHtml}</tbody>
      </table>
    </div>
  </div>
</body>
</html>";
            var testRecipients = testEmail
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(e => !string.IsNullOrWhiteSpace(e) && e.Contains('@'))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var recipient in testRecipients)
            {
                var (delivered, error) = await _emailSender.SendEmailAsync(
                    recipient,
                    $"Weekly Shift Roster Published ({weekRange})",
                    htmlBody);
                if (delivered)
                {
                    sentCount++;
                    sentTo.Add(recipient);
                }
                else
                {
                    failedCount++;
                    lastError = error;
                }
            }
        }
        else
        {
            foreach (var entry in entries)
            {
                var recipient = !string.IsNullOrWhiteSpace(entry.Email)
                    ? entry.Email.Trim()
                    : (dbEmails.TryGetValue(entry.EmployeeId, out var dbMail) ? dbMail : null);
                if (string.IsNullOrWhiteSpace(recipient) || !recipient.Contains('@')) continue;

                var rowsHtml = entry.ShiftsByDay != null && entry.ShiftsByDay.Count > 0
                    ? string.Join("", entry.ShiftsByDay.Select(kv =>
                        $"<tr><td style='padding:8px 10px;border-bottom:1px solid #d8e4e5;font-weight:600;'>{WebUtility.HtmlEncode(kv.Key)}</td><td style='padding:8px 10px;border-bottom:1px solid #d8e4e5;'>{WebUtility.HtmlEncode(kv.Value)}</td></tr>"))
                    : "<tr><td colspan='2' style='padding:8px 10px;'>No shifts assigned yet.</td></tr>";

                var htmlBody = $@"
<!DOCTYPE html>
<html>
<body style='font-family: -apple-system, BlinkMacSystemFont, ""Segoe UI"", Roboto, Arial, sans-serif; background:#f3f7f7; padding:24px; color:#1a2b2c;'>
  <div style='max-width:540px;margin:0 auto;background:#fff;border-radius:16px;border:1px solid #d8e4e5;overflow:hidden;'>
    <div style='background:#1C585C;padding:20px 24px;color:#fff;'>
      <h2 style='margin:0;font-size:18px;'>Your Weekly Shift Schedule</h2>
      <p style='margin:6px 0 0;font-size:13px;opacity:0.9;'>Muscat Municipality • {WebUtility.HtmlEncode(weekRange)}</p>
    </div>
    <div style='padding:20px 24px;'>
      <p style='font-size:14px;margin-top:0;'>Hello <b>{WebUtility.HtmlEncode(entry.EmployeeName ?? "Team Member")}</b>,</p>
      <p style='font-size:13px;color:#5A7174;'>Your shift allocation for <b>{WebUtility.HtmlEncode(weekRange)}</b> has been published:</p>
      <table style='width:100%;border-collapse:collapse;font-size:13px;'>{rowsHtml}</table>
    </div>
  </div>
</body>
</html>";
                var (delivered, error) = await _emailSender.SendEmailAsync(
                    recipient,
                    $"Your Weekly Shift Schedule ({weekRange})",
                    htmlBody);
                if (delivered)
                {
                    sentCount++;
                    sentTo.Add(recipient);
                }
                else
                {
                    failedCount++;
                    lastError = error;
                }
            }
        }

        return Ok(ApiResponse<object>.Ok(new
        {
            weekRange,
            sentCount,
            failedCount,
            emailDelivered = sentCount > 0,
            sentTo,
            error = lastError
        }, sentCount > 0 ? $"Roster notifications sent to {sentCount} recipient(s)." : "No emails delivered."));
    }
}
