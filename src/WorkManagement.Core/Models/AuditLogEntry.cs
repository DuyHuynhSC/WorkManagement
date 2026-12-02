using System;

namespace WorkManagement.Models;

public class AuditLogEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string MemberId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;       // Login, Create, Update, Delete, Restore, ConfigChange
    public string EntityType { get; set; } = string.Empty;   // VM, Project, Member, DatabaseConfig, Auth
    public string EntityId { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
