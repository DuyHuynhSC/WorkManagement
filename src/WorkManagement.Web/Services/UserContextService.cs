using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using WorkManagement.Models;

namespace WorkManagement.Web.Services;

public record CurrentWebUser(
    string MemberId,
    string Username,
    string DisplayName,
    MemberRole Role,
    bool CanViewSecrets)
{
    public bool IsAuthenticated => !string.IsNullOrEmpty(Username);
    public bool IsAdmin => Role == MemberRole.Admin;
    public bool CanEdit => Role is MemberRole.Admin or MemberRole.Editor;
    public bool EffectiveCanViewSecrets => CanEdit || CanViewSecrets;
}

public class UserContextService
{
    private readonly AuthenticationStateProvider _authStateProvider;

    public UserContextService(AuthenticationStateProvider authStateProvider)
    {
        _authStateProvider = authStateProvider;
    }

    public async Task<CurrentWebUser> GetCurrentUserAsync()
    {
        var state = await _authStateProvider.GetAuthenticationStateAsync();
        return FromPrincipal(state.User);
    }

    public static CurrentWebUser FromPrincipal(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return new CurrentWebUser(string.Empty, string.Empty, string.Empty, MemberRole.ReadOnly, false);
        }

        string memberId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        string username = user.Identity.Name ?? string.Empty;
        string displayName = user.FindFirstValue("DisplayName") ?? username;
        string roleStr = user.FindFirstValue(ClaimTypes.Role) ?? nameof(MemberRole.ReadOnly);
        bool canViewSecrets = string.Equals(user.FindFirstValue("CanViewSecrets"), "true", StringComparison.OrdinalIgnoreCase);

        if (!Enum.TryParse<MemberRole>(roleStr, out var role))
        {
            role = MemberRole.ReadOnly;
        }

        return new CurrentWebUser(memberId, username, displayName, role, canViewSecrets);
    }
}
