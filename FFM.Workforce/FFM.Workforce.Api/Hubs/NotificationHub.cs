using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace FFM.Workforce.Api.Hubs;

[Authorize]
public class NotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                  ?? Context.User?.FindFirst("userId")?.Value;
        if (!string.IsNullOrWhiteSpace(userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");
        }

        var roles = Context.User?.FindAll(ClaimTypes.Role).Select(c => c.Value)
                 ?? Enumerable.Empty<string>();
        foreach (var role in roles.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"role:{role.ToUpperInvariant()}");
        }

        await base.OnConnectedAsync();
    }
}
