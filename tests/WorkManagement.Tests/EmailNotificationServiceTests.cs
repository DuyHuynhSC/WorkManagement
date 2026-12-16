using System;
using System.Collections.Generic;
using WorkManagement.Models;
using WorkManagement.Services;
using Xunit;

namespace WorkManagement.Tests;

public class EmailNotificationServiceTests
{
    [Fact]
    public void ParseRecipientEmails_SplitsMultiDelimitersAndDeduplicates()
    {
        string raw = " alice@company.com ; bob@company.com, charlie@company.com \r\n ALICE@company.com ; invalid-email ; dave@sub.domain.vn ";
        var parsed = EmailNotificationService.ParseRecipientEmails(raw);

        Assert.Equal(4, parsed.Count);
        Assert.Equal(new[]
        {
            "alice@company.com",
            "bob@company.com",
            "charlie@company.com",
            "dave@sub.domain.vn"
        }, parsed);
    }

    [Fact]
    public void BuildPreviewHtmlBody_ContainsProfileAndCandidateDetails()
    {
        var logger = new AppLogger();
        var service = new EmailNotificationService(logger);
        var settings = new FtpSettings
        {
            SelectedProfileName = "PROD_SITE",
            Host = "ftp.example.com",
            Port = 6021,
            RetentionDays = 7,
            RemotePaths = new List<string> { "/Data/In", "/Data/Out" }
        };

        var candidates = new List<FtpFileCandidate>
        {
            new()
            {
                FullPath = "/Data/In/order_01.csv",
                FileName = "order_01.csv",
                ModifiedDate = new DateTime(2026, 10, 15, 8, 30, 0),
                Size = 2 * 1024 * 1024,
                Status = "Chờ xử lý",
                IsSelected = true
            },
            new()
            {
                FullPath = "/Data/Out/ignored.csv",
                FileName = "ignored.csv",
                ModifiedDate = new DateTime(2026, 10, 16, 9, 0, 0),
                Size = 1024,
                Status = "Bỏ qua",
                IsSelected = false
            }
        };

        string html = service.BuildPreviewHtmlBody(settings, candidates, new DateTime(2026, 10, 30, 11, 30, 0));

        Assert.Contains("PROD_SITE", html);
        Assert.Contains("ftp.example.com:6021", html);
        Assert.Contains("/Data/In/order_01.csv", html);
        Assert.Contains("Dung lượng (MB)", html);
        Assert.Contains("2.00 MB", html);
        Assert.Contains("2.00", html);
        Assert.DoesNotContain("Dung lượng (Bytes)", html);
        Assert.DoesNotContain("bytes", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/Data/Out/ignored.csv", html);
    }

    [Fact]
    public void ResolveSenderEmail_InfersDomainFromSmtpHostWhenUserHasNoDomain()
    {
        var settings = new FtpSettings
        {
            SmtpHost = "mail.fujinet.net",
            SmtpUser = "duy-hd",
            SenderEmail = ""
        };

        string resolved = EmailNotificationService.ResolveSenderEmail(settings);
        Assert.Equal("duy-hd@fujinet.net", resolved);
    }

    [Fact]
    public void BuildPreviewSubject_SingleProfile_UsesProfileName()
    {
        var service = new EmailNotificationService(new AppLogger());
        var settings = new FtpSettings
        {
            SelectedProfileName = "PROD_SITE",
            SelectedScanProfileNames = new List<string> { "PROD_SITE" }
        };

        string subject = service.BuildPreviewSubject(settings, 3, new DateTime(2026, 12, 2, 10, 0, 0));

        Assert.Contains("Profile: PROD_SITE", subject);
    }

    [Fact]
    public void BuildPreviewSubject_WhenAllProfilesSelected_UsesMultiProfileInsteadOfLastProfile()
    {
        var service = new EmailNotificationService(new AppLogger());
        var settings = new FtpSettings
        {
            SelectedProfileName = "LAST_PROFILE",
            SelectedScanProfileNames = new List<string> { "SITE_A", "SITE_B", "LAST_PROFILE" }
        };
        var candidates = new List<FtpFileCandidate>
        {
            new() { ProfileName = "LAST_PROFILE", FullPath = "/a.log", IsSelected = true }
        };

        string subject = service.BuildPreviewSubject(settings, 1, new DateTime(2026, 12, 2, 10, 0, 0), candidates);

        Assert.Contains("Profile: Multi Profile", subject);
        Assert.DoesNotContain("LAST_PROFILE", subject);
    }

    [Fact]
    public void BuildPreviewSubject_WhenIsMultiProfileOverrideTrue_UsesMultiProfile()
    {
        var service = new EmailNotificationService(new AppLogger());
        var settings = new FtpSettings
        {
            SelectedProfileName = "LAST_PROFILE"
        };
        var candidates = new List<FtpFileCandidate>
        {
            new() { ProfileName = "SITE_A", FullPath = "/a.log", IsSelected = true }
        };

        string subject = service.BuildPreviewSubject(settings, 1, new DateTime(2026, 12, 2, 10, 0, 0), candidates, isMultiProfileOverride: true);

        Assert.Contains("Profile: Multi Profile", subject);
    }

    [Fact]
    public void BuildPreviewSubject_WhenCandidatesSpanMultipleProfiles_UsesMultiProfile()
    {
        var service = new EmailNotificationService(new AppLogger());
        var settings = new FtpSettings
        {
            SelectedProfileName = "SITE_B"
        };
        var candidates = new List<FtpFileCandidate>
        {
            new() { ProfileName = "SITE_A", FullPath = "/a.log", IsSelected = true },
            new() { ProfileName = "SITE_B", FullPath = "/b.log", IsSelected = true }
        };

        string subject = service.BuildPreviewSubject(settings, 2, new DateTime(2026, 12, 2, 10, 0, 0), candidates, isMultiProfileOverride: false);

        Assert.Contains("Profile: Multi Profile", subject);
    }

    [Theory]
    [InlineData("/FJNtoUCD/CUORE/20261130_納品_CUORE.zip", "CUORE")]
    [InlineData("/FJNtoUCD/DKS/20261130/DKSDEV_USR1.zip", "DKS")]
    [InlineData("/UCDtoFJN/KII/20261210/024_喜一工具様WMS導入.xlsx", "KII")]
    [InlineData("\\UCDtoFJN\\KII\\file.txt", "KII")]
    [InlineData("/FJNtoUCD/file_at_level1.zip", "")]
    [InlineData("/root.zip", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void ExtractProjectName_ReturnsSecondFolderOrEmpty(string? remotePath, string expectedProjectName)
    {
        string actual = EmailNotificationService.ExtractProjectName(remotePath);
        Assert.Equal(expectedProjectName, actual);
    }

    [Fact]
    public void BuildPreviewHtmlBody_IncludesProjectNameColumnAfterSiteProfile()
    {
        var service = new EmailNotificationService(new AppLogger());
        var settings = new FtpSettings
        {
            SelectedProfileName = "SC"
        };

        var candidates = new List<FtpFileCandidate>
        {
            new()
            {
                ProfileName = "SC",
                FullPath = "/FJNtoUCD/CUORE/20261130_CUORE.zip",
                FileName = "20261130_CUORE.zip",
                Size = 1024,
                ModifiedDate = new DateTime(2026, 11, 30, 8, 0, 0),
                IsSelected = true
            },
            new()
            {
                ProfileName = "OTHER",
                FullPath = "/FJNtoUCD/DKS/20261130/DKSDEV_USR1.zip",
                FileName = "DKSDEV_USR1.zip",
                Size = 2048,
                ModifiedDate = new DateTime(2026, 11, 30, 9, 0, 0),
                IsSelected = true
            },
            new()
            {
                ProfileName = "SC",
                FullPath = "/UCDtoFJN/KII/20261210/KII20261210_RMT.zip",
                FileName = "KII20261210_RMT.zip",
                Size = 4096,
                ModifiedDate = new DateTime(2026, 12, 10, 10, 0, 0),
                IsSelected = true
            }
        };

        string html = service.BuildPreviewHtmlBody(settings, candidates, new DateTime(2026, 12, 15, 11, 0, 0));

        int siteProfileIdx = html.IndexOf("Site Profile</th>", StringComparison.Ordinal);
        int projectNameIdx = html.IndexOf("Tên dự án</th>", StringComparison.Ordinal);
        int remotePathIdx = html.IndexOf("Đường dẫn FTP (Remote Path)</th>", StringComparison.Ordinal);

        Assert.True(siteProfileIdx > 0);
        Assert.True(projectNameIdx > siteProfileIdx);
        Assert.True(remotePathIdx > projectNameIdx);

        Assert.Contains(">CUORE<", html);
        Assert.Contains(">DKS<", html);
        Assert.Contains(">KII<", html);
    }

    [Fact]
    public void PrepareEditablePreviewHtml_And_SanitizeEditedHtml_RoundTripCleanly()
    {
        const string originalHtml = "<!DOCTYPE html><html><head><meta charset='utf-8'/></head><body><p>Nội dung gốc</p></body></html>";

        string editable = EmailNotificationService.PrepareEditablePreviewHtml(originalHtml);
        Assert.Contains("contenteditable=\"true\"", editable);
        Assert.Contains("__wmGetCleanHtml", editable);

        string edited = editable.Replace("Nội dung gốc", "Nội dung đã chỉnh sửa");
        string sanitized = EmailNotificationService.SanitizeEditedHtml(edited);

        Assert.Contains("Nội dung đã chỉnh sửa", sanitized);
        Assert.DoesNotContain("contenteditable", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("__wm_preview_script", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("X-UA-Compatible", sanitized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildPreviewHtmlBody_SingleProfile_AlwaysShowsSiteProfileColumnBeforeProjectName()
    {
        var service = new EmailNotificationService(new AppLogger());
        var settings = new FtpSettings
        {
            SelectedProfileName = "SC"
        };

        var candidates = new List<FtpFileCandidate>
        {
            new()
            {
                ProfileName = "SC",
                FullPath = "/FJNtoUCD/V10CORE/20261201_release.zip",
                FileName = "20261201_release.zip",
                Size = 1024,
                ModifiedDate = new DateTime(2026, 12, 1, 7, 44, 42),
                IsSelected = true
            }
        };

        string html = service.BuildPreviewHtmlBody(settings, candidates, new DateTime(2026, 12, 16, 10, 40, 0));

        int siteProfileIdx = html.IndexOf("Site Profile</th>", StringComparison.Ordinal);
        int projectNameIdx = html.IndexOf("Tên dự án</th>", StringComparison.Ordinal);

        Assert.True(siteProfileIdx > 0);
        Assert.True(projectNameIdx > siteProfileIdx);
        Assert.Contains(">SC<", html);
        Assert.Contains(">V10CORE<", html);
    }
}
