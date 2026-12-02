using System;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace WorkManagement.Helpers;

public static class WindowsAuthHelper
{
    private const int Logon32LogonNetwork = 3;
    private const int Logon32LogonInteractive = 2;
    private const int Logon32ProviderDefault = 0;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LogonUserW(
        string lpszUsername,
        string? lpszDomain,
        string lpszPassword,
        int dwLogonType,
        int dwLogonProvider,
        out IntPtr phToken);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    /// <summary>
    /// Xác thực tài khoản Windows (Local hoặc Domain: DOMAIN\user, user@domain, hoặc user).
    /// Trả về tên tài khoản chuẩn hóa nếu hợp lệ, ngược lại trả về null.
    /// </summary>
    public static string? AuthenticateWindowsAccount(string username, string password)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        string raw = username.Trim();
        string user = raw;
        string? domain = null;

        int slashIdx = raw.IndexOf('\\');
        if (slashIdx > 0 && slashIdx < raw.Length - 1)
        {
            domain = raw[..slashIdx].Trim();
            user = raw[(slashIdx + 1)..].Trim();
        }
        else if (raw.Contains('@'))
        {
            // UPN format (user@domain.local) -> để domain = null theo chuẩn Win32 LogonUserW
            domain = null;
            user = raw;
        }
        else
        {
            domain = ".";
        }

        IntPtr token = IntPtr.Zero;
        try
        {
            bool ok = LogonUserW(user, domain, password, Logon32LogonNetwork, Logon32ProviderDefault, out token);
            if (!ok)
            {
                ok = LogonUserW(user, domain, password, Logon32LogonInteractive, Logon32ProviderDefault, out token);
            }

            if (!ok || token == IntPtr.Zero)
            {
                return null;
            }

            return raw;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (token != IntPtr.Zero)
            {
                CloseHandle(token);
            }
        }
    }

    public static string? GetCurrentWindowsUsername()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity?.Name;
        }
        catch
        {
            return null;
        }
    }
}
