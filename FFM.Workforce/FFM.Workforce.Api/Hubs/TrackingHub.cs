using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace FFM.Workforce.Api.Hubs;

[AllowAnonymous]
public class TrackingHub : Hub
{
    private readonly ILogger<TrackingHub> _logger;

    public TrackingHub(ILogger<TrackingHub> logger)
    {
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirst("userId")?.Value
            ?? Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? Context.User?.FindFirst("sub")?.Value;

        var role = Context.User?.FindFirst(ClaimTypes.Role)?.Value
            ?? Context.User?.FindFirst("role")?.Value;

        if (!string.IsNullOrEmpty(userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user_{userId}");
        }

        if (!string.IsNullOrEmpty(role) && !string.Equals(role, "EMPLOYEE", StringComparison.OrdinalIgnoreCase))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "supervisors");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, "live_fleet");
        _logger.LogInformation("TrackingHub connected: {ConnectionId} (User: {UserId})", Context.ConnectionId, userId ?? "anonymous");

        await base.OnConnectedAsync();
    }

    public async Task JoinTeamStream(int teamId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"team_{teamId}");
    }

    public async Task TrackUser(int targetUserId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"user_{targetUserId}");
    }
}
