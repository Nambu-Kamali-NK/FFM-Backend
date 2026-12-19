using System;

namespace FFM.Workforce.Domain.Entities
{
    public class AppNotification
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Category { get; set; } = "system"; // attendance | field | hr | system
        public string Priority { get; set; } = "NORMAL"; // NORMAL | HIGH | CRITICAL
        public string TargetRole { get; set; } = "ALL"; // ALL | ADMIN | MANAGER | SUPERVISOR | EMPLOYEE
        public int? TargetUserId { get; set; }
        public string Channel { get; set; } = "IN_APP";
        public bool IsRead { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
