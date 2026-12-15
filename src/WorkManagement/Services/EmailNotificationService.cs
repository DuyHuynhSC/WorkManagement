using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using WorkManagement.Helpers;
using WorkManagement.Models;

namespace WorkManagement.Services;

public class EmailNotificationService
{
    private readonly AppLogger _logger;

    public EmailNotificationService(AppLogger logger)
    {
        _logger = logger;
    }

    public static List<string> ParseRecipientEmails(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return new List<string>();
        }

        var tokens = rawInput.Split(new[] { ';', ',', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var token in tokens)
        {
            if (MailAddress.TryCreate(token, out var mailAddr) && !string.IsNullOrWhiteSpace(mailAddr.Address))
            {
                if (seen.Add(mailAddr.Address))
                {
                    result.Add(mailAddr.Address);
                }
            }
        }

        return result;
    }

    public static string ResolveSenderEmail(FtpSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.SenderEmail))
        {
            return settings.SenderEmail.Trim();
        }

        string user = settings.SmtpUser?.Trim() ?? string.Empty;
        if (user.Contains('@'))
        {
            return user;
        }

        string host = settings.SmtpHost?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(user) && !string.IsNullOrWhiteSpace(host))
        {
            string domain = host;
            foreach (var prefix in new[] { "smtp.", "mail.", "imap.", "pop.", "pop3." })
            {
                if (domain.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && domain.Length > prefix.Length)
                {
                    domain = domain.Substring(prefix.Length);
                    break;
                }
            }

            return $"{user}@{domain}";
        }

        return user;
    }

    public string BuildPreviewSubject(
        FtpSettings settings,
        int candidateCount,
        DateTime scanTime,
        IReadOnlyList<FtpFileCandidate>? candidates = null,
        bool? isMultiProfileOverride = null)
    {
        var distinctProfiles = candidates?
            .Where(c => c.IsSelected && !string.IsNullOrWhiteSpace(c.ProfileName))
            .Select(c => c.ProfileName.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? new List<string>();

        bool isMultiProfile = isMultiProfileOverride == true
            || distinctProfiles.Count > 1
            || (isMultiProfileOverride == null && (settings.SelectedScanProfileNames?.Count ?? 0) > 1);

        string profile;
        if (isMultiProfile)
        {
            profile = "Multi Profile";
        }
        else if (distinctProfiles.Count == 1)
        {
            profile = distinctProfiles[0];
        }
        else if (settings.SelectedScanProfileNames?.Count == 1 && !string.IsNullOrWhiteSpace(settings.SelectedScanProfileNames[0]))
        {
            profile = settings.SelectedScanProfileNames[0].Trim();
        }
        else
        {
            profile = string.IsNullOrWhiteSpace(settings.SelectedProfileName) ? "Default" : settings.SelectedProfileName;
        }
        return $"[WorkManagement] Kết quả Xem trước ({candidateCount} file) - Profile: {profile} ({scanTime:yyyy-MM-dd HH:mm})";
    }

    public string BuildPreviewHtmlBody(FtpSettings settings, IReadOnlyList<FtpFileCandidate> candidates, DateTime scanTime)
    {
        var activeList = candidates?.Where(c => c.IsSelected).ToList() ?? new List<FtpFileCandidate>();
        long totalBytes = activeList.Sum(c => c.Size);
        double totalMb = totalBytes / (1024.0 * 1024.0);
        string remotePathsHtml = BuildRemotePathsHtml(settings);
        string retentionConditionHtml = BuildRetentionConditionHtml(settings);

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html><head><meta charset='utf-8'/></head>");
        sb.AppendLine("<body style='font-family: Segoe UI, Roboto, Arial, sans-serif; color: #1E293B; line-height: 1.5; margin: 0; padding: 16px; background-color: #F8FAFC;'>");
        sb.AppendLine("<div style='max-width: 960px; margin: 0 auto; background: #FFFFFF; border-radius: 8px; border: 1px solid #E2E8F0; overflow: hidden;'>");

        // Header
        sb.AppendLine("<div style='background-color: #283593; color: #FFFFFF; padding: 16px 20px;'>");
        sb.AppendLine("<h2 style='margin: 0; font-size: 18px;'>WorkManagement - Báo Cáo Xem Trước File Cần Xóa</h2>");
        sb.AppendLine($"<p style='margin: 4px 0 0 0; font-size: 13px; opacity: 0.9;'>Thời gian tạo báo cáo: {scanTime:yyyy-MM-dd HH:mm:ss}</p>");
        sb.AppendLine("</div>");

        var distinctProfiles = activeList
            .Select(c => c.ProfileName)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        bool isMultiProfile = distinctProfiles.Count > 1;

        // Summary Info
        sb.AppendLine("<div style='padding: 16px 20px;'>");
        sb.AppendLine("<table style='width: 100%; border-collapse: collapse; margin-bottom: 16px; font-size: 13px; background-color: #F1F5F9; border-radius: 6px;'>");
        if (isMultiProfile)
        {
            sb.AppendLine($"<tr><td style='padding: 8px 12px; font-weight: bold; width: 210px;'>Phạm vi quét (Profiles):</td><td style='padding: 8px 12px;'>{string.Join(", ", distinctProfiles.Select(WebUtility.HtmlEncode))} ({distinctProfiles.Count} Site Profiles)</td></tr>");
        }
        else
        {
            string profName = distinctProfiles.Count == 1 ? distinctProfiles[0] : settings.SelectedProfileName;
            sb.AppendLine($"<tr><td style='padding: 8px 12px; font-weight: bold; width: 210px;'>Site Profile:</td><td style='padding: 8px 12px;'>{WebUtility.HtmlEncode(profName)}</td></tr>");
            sb.AppendLine($"<tr><td style='padding: 8px 12px; font-weight: bold;'>FTP Server:</td><td style='padding: 8px 12px;'>{WebUtility.HtmlEncode(settings.Host)}:{settings.Port} ({WebUtility.HtmlEncode(settings.EncryptionMode)} TLS)</td></tr>");
            sb.AppendLine($"<tr><td style='padding: 8px 12px; font-weight: bold;'>Thư mục quét (Remote Paths):</td><td style='padding: 8px 12px;'>{remotePathsHtml}</td></tr>");
        }
        sb.AppendLine($"<tr><td style='padding: 8px 12px; font-weight: bold;'>Điều kiện lọc ngày:</td><td style='padding: 8px 12px;'>{retentionConditionHtml}</td></tr>");
        sb.AppendLine($"<tr><td style='padding: 8px 12px; font-weight: bold;'>Chế độ Backup trước xóa:</td><td style='padding: 8px 12px;'>{(settings.EnableBackup ? $"Bật ({WebUtility.HtmlEncode(settings.LocalBackupPath)})" : "Tắt (Xóa trực tiếp)")}</td></tr>");
        sb.AppendLine($"<tr><td style='padding: 8px 12px; font-weight: bold;'>Tổng số file dự kiến xóa:</td><td style='padding: 8px 12px; font-weight: bold; color: #D32F2F;'>{activeList.Count:N0} file ({totalMb:N2} MB)</td></tr>");
        sb.AppendLine("</table>");

        // Table of files
        if (activeList.Count == 0)
        {
            sb.AppendLine("<div style='padding: 16px; background-color: #E8F5E9; color: #2E7D32; border-radius: 6px; font-weight: 600;'>");
            sb.AppendLine("Không có file nào thỏa điều kiện xóa tại thời điểm kiểm tra.");
            sb.AppendLine("</div>");
        }
        else
        {
            sb.AppendLine("<h3 style='margin: 16px 0 8px 0; font-size: 15px; color: #1E293B;'>Danh sách chi tiết các file thỏa điều kiện xóa:</h3>");
            sb.AppendLine("<table style='width: 100%; border-collapse: collapse; font-size: 12.5px; border: 1px solid #CBD5E1;'>");
            sb.AppendLine("<thead>");
            sb.AppendLine("<tr style='background-color: #1E293B; color: #FFFFFF; text-align: left;'>");
            sb.AppendLine("<th style='padding: 8px 10px; border: 1px solid #334155; width: 45px; text-align: center;'>STT</th>");
            if (isMultiProfile)
            {
                sb.AppendLine("<th style='padding: 8px 10px; border: 1px solid #334155; width: 120px;'>Site Profile</th>");
            }
            sb.AppendLine("<th style='padding: 8px 10px; border: 1px solid #334155; width: 130px;'>Tên dự án</th>");
            sb.AppendLine("<th style='padding: 8px 10px; border: 1px solid #334155;'>Đường dẫn FTP (Remote Path)</th>");
            sb.AppendLine("<th style='padding: 8px 10px; border: 1px solid #334155; width: 150px;'>Ngày Upload</th>");
            sb.AppendLine("<th style='padding: 8px 10px; border: 1px solid #334155; width: 130px; text-align: right;'>Dung lượng (MB)</th>");
            sb.AppendLine("<th style='padding: 8px 10px; border: 1px solid #334155; width: 140px;'>Trạng thái</th>");
            sb.AppendLine("</tr>");
            sb.AppendLine("</thead>");
            sb.AppendLine("<tbody>");

            for (int i = 0; i < activeList.Count; i++)
            {
                var item = activeList[i];
                string rowBg = i % 2 == 0 ? "#FFFFFF" : "#F8FAFC";
                sb.AppendLine($"<tr style='background-color: {rowBg};'>");
                sb.AppendLine($"<td style='padding: 6px 10px; border: 1px solid #E2E8F0; text-align: center;'>{i + 1}</td>");
                if (isMultiProfile)
                {
                    string pName = string.IsNullOrWhiteSpace(item.ProfileName) ? settings.SelectedProfileName : item.ProfileName;
                    sb.AppendLine($"<td style='padding: 6px 10px; border: 1px solid #E2E8F0; font-weight: 600;'>{WebUtility.HtmlEncode(pName)}</td>");
                }
                string projectName = ExtractProjectName(item.FullPath);
                sb.AppendLine($"<td style='padding: 6px 10px; border: 1px solid #E2E8F0; font-weight: 600;'>{WebUtility.HtmlEncode(projectName)}</td>");
                sb.AppendLine($"<td style='padding: 6px 10px; border: 1px solid #E2E8F0; font-family: Consolas, monospace;'>{WebUtility.HtmlEncode(item.FullPath)}</td>");
                sb.AppendLine($"<td style='padding: 6px 10px; border: 1px solid #E2E8F0;'>{item.ModifiedDate:yyyy-MM-dd HH:mm:ss}</td>");
                sb.AppendLine($"<td style='padding: 6px 10px; border: 1px solid #E2E8F0; text-align: right;'>{item.SizeMb:N2}</td>");
                sb.AppendLine($"<td style='padding: 6px 10px; border: 1px solid #E2E8F0;'>{WebUtility.HtmlEncode(item.Status)}</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody>");
            sb.AppendLine("</table>");
        }

        sb.AppendLine("<p style='margin-top: 16px; font-size: 11.5px; color: #64748B;'>Email này được gửi tự động từ công cụ <strong>WorkManagement</strong>.</p>");
        sb.AppendLine("</div></div></body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// Extracts the project name from the 2nd folder segment of a remote FTP file path.
    /// </summary>
    public static string ExtractProjectName(string? remoteFilePath)
    {
        if (string.IsNullOrWhiteSpace(remoteFilePath)) return string.Empty;

        var segments = remoteFilePath
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return segments.Length >= 3 ? segments[1] : string.Empty;
    }

    /// <summary>
    /// Prepares an HTML email body for direct WYSIWYG editing inside a WPF WebBrowser control.
    /// </summary>
    public static string PrepareEditablePreviewHtml(string htmlBody)
    {
        string result = htmlBody ?? string.Empty;

        if (!Regex.IsMatch(result, @"<meta[^>]*http-equiv\s*=\s*[""']X-UA-Compatible[""']", RegexOptions.IgnoreCase))
        {
            if (Regex.IsMatch(result, @"<head\b[^>]*>", RegexOptions.IgnoreCase))
            {
                result = Regex.Replace(
                    result,
                    @"(<head\b[^>]*>)",
                    "$1<meta http-equiv='X-UA-Compatible' content='IE=edge'/>",
                    RegexOptions.IgnoreCase);
            }
            else
            {
                result = "<head><meta http-equiv='X-UA-Compatible' content='IE=edge'/></head>" + result;
            }
        }

        if (!Regex.IsMatch(result, @"<body\b[^>]*\bcontenteditable\b", RegexOptions.IgnoreCase))
        {
            result = Regex.Replace(
                result,
                @"<body(?=\s|>)",
                "<body contenteditable=\"true\"",
                RegexOptions.IgnoreCase);
        }

        const string previewScript = """
<script id="__wm_preview_script">
function __wmGetCleanHtml() {
    var clone = document.documentElement.cloneNode(true);
    var s = clone.querySelector('#__wm_preview_script');
    if (s && s.parentNode) s.parentNode.removeChild(s);
    var b = clone.querySelector('body');
    if (b) b.removeAttribute('contenteditable');
    return '<!DOCTYPE html>\n' + clone.outerHTML;
}
</script>
""";

        if (!result.Contains("__wm_preview_script", StringComparison.OrdinalIgnoreCase))
        {
            if (Regex.IsMatch(result, @"</body>", RegexOptions.IgnoreCase))
            {
                result = Regex.Replace(
                    result,
                    @"</body>",
                    previewScript + "\n</body>",
                    RegexOptions.IgnoreCase);
            }
            else
            {
                result += "\n" + previewScript;
            }
        }

        return result;
    }

    /// <summary>
    /// Removes temporary preview/editing attributes and scripts from an edited HTML email body.
    /// </summary>
    public static string SanitizeEditedHtml(string? rawHtml)
    {
        if (string.IsNullOrWhiteSpace(rawHtml)) return string.Empty;

        string cleaned = Regex.Replace(
            rawHtml,
            @"<script[^>]*id\s*=\s*[""']__wm_preview_script[""'][^>]*>[\s\S]*?</script>",
            string.Empty,
            RegexOptions.IgnoreCase);

        cleaned = Regex.Replace(
            cleaned,
            @"<meta[^>]*http-equiv\s*=\s*[""']X-UA-Compatible[""'][^>]*\/?>",
            string.Empty,
            RegexOptions.IgnoreCase);

        cleaned = Regex.Replace(
            cleaned,
            @"\s+contenteditable(?:\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+))?",
            string.Empty,
            RegexOptions.IgnoreCase);

        return cleaned.Trim();
    }

    private static string BuildRemotePathsHtml(FtpSettings settings)
    {
        var rules = RemotePathRetentionHelper.GetEffectiveFolderRules(
            settings.RemotePaths,
            settings.RemotePathRetentionDays,
            settings.RetentionDays);
        return string.Join("; ", rules.Select(r => $"{WebUtility.HtmlEncode(r.Path)} (+{r.RetentionDays} ngày)"));
    }

    private static string BuildRetentionConditionHtml(FtpSettings settings)
    {
        var rules = RemotePathRetentionHelper.GetEffectiveFolderRules(
            settings.RemotePaths,
            settings.RemotePathRetentionDays,
            settings.RetentionDays);
        var distinctDays = rules.Select(r => r.RetentionDays).Distinct().ToList();

        if (distinctDays.Count == 1)
        {
            return $"SystemDate.Date &gt; UploadDate.Date + {distinctDays[0]} ngày";
        }

        string details = string.Join("; ", rules.Select(r => $"{WebUtility.HtmlEncode(r.Path)}: +{r.RetentionDays} ngày"));
        return $"SystemDate.Date &gt; UploadDate.Date + N ngày (Theo thư mục: {details})";
    }

    public async Task SendPreviewReportAsync(
        FtpSettings settings,
        IReadOnlyList<FtpFileCandidate> candidates,
        CancellationToken ct = default,
        bool? isMultiProfile = null)
    {
        DateTime now = DateTime.Now;
        int selectedCount = candidates?.Count(c => c.IsSelected) ?? 0;
        string subject = BuildPreviewSubject(settings, selectedCount, now, candidates, isMultiProfile);
        string htmlBody = BuildPreviewHtmlBody(settings, candidates ?? Array.Empty<FtpFileCandidate>(), now);

        await SendCustomEmailAsync(settings, subject, htmlBody, overrideRecipients: null, ct: ct);
    }

    /// <summary>
    /// Sends an HTML email with custom subject, body, and optional recipient override.
    /// </summary>
    public async Task SendCustomEmailAsync(
        FtpSettings settings,
        string subject,
        string htmlBody,
        IReadOnlyList<string>? overrideRecipients = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settings.SmtpHost))
        {
            throw new InvalidOperationException("Chưa cấu hình địa chỉ máy chủ SMTP (SmtpHost). Vui lòng mở 'Cấu hình Email' để thiết lập.");
        }

        if (settings.SmtpPort is 143 or 993 or 110 or 995)
        {
            throw new InvalidOperationException(
                $"Port {settings.SmtpPort} là cổng NHẬN mail (IMAP/POP3), không phải cổng GỬI mail (SMTP).\n\n" +
                "Vui lòng đổi Port sang 25 (hoặc 587) của Outgoing Server (SMTP) trong Thunderbird!");
        }

        var recipientSource = overrideRecipients ?? settings.RecipientEmails;
        var recipients = recipientSource?
            .SelectMany(ParseRecipientEmails)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? new List<string>();

        if (recipients.Count == 0)
        {
            throw new InvalidOperationException("Danh sách người nhận (Recipient Emails) đang trống hoặc không hợp lệ. Vui lòng nhập ít nhất 1 địa chỉ email.");
        }

        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new InvalidOperationException("Tiêu đề email (Subject) không được để trống.");
        }

        string fromAddress = ResolveSenderEmail(settings);
        if (string.IsNullOrWhiteSpace(fromAddress) || !MailAddress.TryCreate(fromAddress, out _))
        {
            throw new InvalidOperationException("Địa chỉ Email người gửi (Sender Email) chưa hợp lệ (VD: duy-hd@fujinet.net).");
        }

        int smtpPort = settings.SmtpPort > 0 ? settings.SmtpPort : 25;
        _logger.Info($"Đang gửi email báo cáo Xem trước tới {recipients.Count} thành viên ({string.Join(", ", recipients)}) qua {settings.SmtpHost}:{smtpPort}...");

        using var message = new MailMessage
        {
            From = new MailAddress(fromAddress, "WorkManagement Notification", Encoding.UTF8),
            Subject = subject.Trim(),
            SubjectEncoding = Encoding.UTF8,
            Body = htmlBody ?? string.Empty,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = true
        };

        foreach (var email in recipients)
        {
            message.To.Add(new MailAddress(email));
        }

        using var client = new SmtpClient(settings.SmtpHost.Trim(), smtpPort)
        {
            EnableSsl = settings.SmtpEnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 30000
        };

        if (!string.IsNullOrWhiteSpace(settings.SmtpUser))
        {
            client.UseDefaultCredentials = false;
            client.Credentials = new NetworkCredential(settings.SmtpUser.Trim(), settings.SmtpPassword);
        }
        else
        {
            client.UseDefaultCredentials = true;
        }

        await client.SendMailAsync(message, ct);
        _logger.Info($"Đã gửi email báo cáo Xem trước thành công tới: {string.Join(", ", recipients)}.");
    }
}
