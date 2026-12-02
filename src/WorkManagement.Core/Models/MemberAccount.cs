using System;

namespace WorkManagement.Models;

public enum MemberRole
{
    ReadOnly = 0,
    Editor = 1,
    Admin = 2
}

public class MemberAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public MemberRole Role { get; set; } = MemberRole.ReadOnly;

    /// <summary>
    /// Cho phép tài khoản ReadOnly xem/copy mật khẩu VM &amp; DBA hay không (Admin/Editor mặc định có quyền).
    /// </summary>
    public bool CanViewSecrets { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }

    public bool EffectiveCanViewSecrets => Role is MemberRole.Admin or MemberRole.Editor || CanViewSecrets;
    public bool CanEdit => Role is MemberRole.Admin or MemberRole.Editor;
    public bool IsAdmin => Role == MemberRole.Admin;
}
