using System;
using System.Threading;
using System.Threading.Tasks;
using FFM.Workforce.Api.Hubs;
using FFM.Workforce.Domain.Entities;
using FFM.Workforce.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace FFM.Workforce.Api.Services
{
    public interface INotificationService
    {
        Task NotifyAsync(
            string title,
            string message,
            string category = "system",
            string priority = "NORMAL",
            string targetRole = "ALL",
            int? targetUserId = null,
            string channel = "IN_APP",
            CancellationToken cancellationToken = default);
    }

    public class NotificationService : INotificationService
    {
        private readonly WorkforceDbContext _dbContext;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly ILogger<NotificationService> _logger;

        public NotificationService(
            WorkforceDbContext dbContext,
            IHubContext<NotificationHub> hubContext,
            ILogger<NotificationService> logger)
        {
            _dbContext = dbContext;
            _hubContext = hubContext;
            _logger = logger;
        }

        public async Task NotifyAsync(
            string title,
            string message,
            string category = "system",
            string priority = "NORMAL",
            string targetRole = "ALL",
            int? targetUserId = null,
            string channel = "IN_APP",
            CancellationToken cancellationToken = default)
        {
            var entity = new AppNotification
            {
                Title = title,
                Message = message,
                Category = category,
                Priority = priority,
                TargetRole = string.IsNullOrWhiteSpace(targetRole) ? "ALL" : targetRole.ToUpperInvariant(),
                TargetUserId = targetUserId,
                Channel = channel,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            };

            try
            {
                _dbContext.AppNotifications.Add(entity);
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[NotificationService] Could not persist AppNotification to DB.");
            }

            var payload = new
            {
                id = entity.Id > 0 ? entity.Id.ToString() : Guid.NewGuid().ToString("N"),
                title = entity.Title,
                message = entity.Message,
                type = entity.Category,
                priority = entity.Priority,
                targetRole = entity.TargetRole,
                targetUserId = entity.TargetUserId,
                channel = entity.Channel,
                isRead = false,
                createdAt = entity.CreatedAt
            };

            try
            {
                if (targetUserId.HasValue && targetUserId.Value > 0)
                {
                    await _hubContext.Clients.Group($"user:{targetUserId.Value}")
                        .SendAsync("ReceiveNotification", payload, cancellationToken);
                }
                else if (!entity.TargetRole.Equals("ALL", StringComparison.OrdinalIgnoreCase))
                {
                    await _hubContext.Clients.Group($"role:{entity.TargetRole}")
                        .SendAsync("ReceiveNotification", payload, cancellationToken);
                }
                else
                {
                    await _hubContext.Clients.All
                        .SendAsync("ReceiveNotification", payload, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[NotificationService] SignalR broadcast failed.");
            }
        }
    }
}
