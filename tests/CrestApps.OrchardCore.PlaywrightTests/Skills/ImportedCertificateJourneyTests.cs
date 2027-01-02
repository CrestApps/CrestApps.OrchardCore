using CrestApps.OrchardCore.Learning.Business;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Skills;

/// <summary>
/// Certificates another system issued: anybody checks them by the code they came with, the holder sees who issued them,
/// and the people who record certificates see it on the list and on the page of a certificate.
/// </summary>
public sealed class ImportedCertificateJourneyTests
{
    private const string Holder = "fran";

    private readonly SiteFixture _site;

    public ImportedCertificateJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACertificateFromAnotherSystem_IsCheckedByItsCode_AndSaysWhoIssuedIt(string viewportName)
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a site of its own in the hosted site.");
        }

        // Arrange
        var viewport = Viewport.Named(viewportName);
        var tenant = await _site.Host.CreateTenantAsync(LearningBusinessConstants.SetupRecipe);
        var recordId = await _site.Host.InTenantAsync(tenant.Name, ImportAsync);

        // Act 1: anybody with the code.
        await using var visitor = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await visitor.GotoAsync("certificates/verify");
        await visitor.Page.GetByLabel("Verification code").FillAsync("Xk29fPqL0z");
        await CheckAsync(visitor, "certificate-verify");
        await visitor.Page.GetByRole(AriaRole.Button, new() { Name = "Verify", Exact = true }).ClickAsync();
        await visitor.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(visitor.Page.GetByText("Old academy issued this certificate")).ToBeVisibleAsync();
        await Expect(visitor.Page.GetByText("Another academy issued this certificate")).ToBeVisibleAsync();
        await CheckAsync(visitor, "certificate-verify-external");
        await visitor.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await visitor.Page.ReloadAsync();
        await CheckAsync(visitor, "certificate-verify-external-dark");

        // Act 2: the holder.
        await using var holder = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await holder.SignInAsync(Holder, TestSiteLogin.Password);
        await holder.GotoAsync("skills/certificates");
        await Expect(holder.Page.Locator("#my-certificates")).ToContainTextAsync("Issued by Old academy");
        await CheckAsync(holder, "my-certificates-external");

        // Act 3: the people who record certificates.
        await using var owner = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await owner.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await owner.GotoAsync("Admin/certificates");
        await Expect(owner.Page.GetByText("issued by Old academy").First).ToBeVisibleAsync();
        await CheckAsync(owner, "certificates-external", "focus-visible: button \"All certifications\"", "focus-visible: button \"All statuses\"", "focus-visible: button \"Any expiry\"");
        await owner.GotoAsync($"Admin/certificates/edit/{recordId}");
        await Expect(owner.Page.GetByLabel("Issued by", new() { Exact = true })).ToHaveValueAsync("Old academy");
        await CheckAsync(owner, "certificate-external-edit");
    }

    private static async Task CheckAsync(SitePage page, string name, params string[] upstreamFindings)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, upstreamFindings);
    }

    private static async Task<string> ImportAsync(IServiceProvider services)
    {
        var userId = await OrchardTestHost.CreateUserAsync(services, Holder);
        var certifications = services.GetRequiredService<ICertificationManager>();
        var certification = await certifications.NewAsync();

        certification.Name = "First aid at work";
        certification.ReminderDays = [30];
        await certifications.CreateAsync(certification);

        var importer = services.GetRequiredService<ICertificateImporter>();
        var first = await importer.ImportAsync(new CertificateImport { Record = Record(certification.ItemId, userId, "Fran Moved", "old-system", "Old academy") });
        var second = await importer.ImportAsync(new CertificateImport { Record = Record(certification.ItemId, "somebody", "Sam Other", "other-system", "Another academy") });

        Assert.True(first.Succeeded && second.Succeeded, string.Join(" ", first.Errors.Concat(second.Errors)));

        return first.Record.ItemId;
    }

    private static CertificationRecord Record(string certificationId, string userId, string name, string source, string issuer)
        => new()
        {
            CertificationId = certificationId,
            SubjectKind = SkillSubjectKind.User,
            SubjectId = userId,
            SubjectName = name,
            Status = CertificationStatus.Valid,
            IssuedOn = new DateOnly(2024, 3, 14),
            Source = source,
            SourceId = "1",
            ExternalCode = "Xk29fPqL0z",
            ExternalIssuer = issuer,
        };
}
