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
}
