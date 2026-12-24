using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PlaywrightTests.Signatures;

/// <summary>
/// A signer opens a signing link on a phone or a computer, without an account, and signs by drawing with the mouse or by typing their
/// name; the signed copy is kept with the request. A used, revoked or expired link says why it can't be signed, and
/// the admin pages list the requests and show the evidence. Every page passes the page checks at both viewports.
/// </summary>
public sealed class SigningJourneyTests
{
    // Real documents hold long addresses and wide tables; neither may make the page wider than a phone.
    private const string LongAddress = "https://www.example.com/terms_2026_general_terms_and_conditions_for_the_delivery_of_services_and_goods.html";
    private const string WideDocument = "<h2>Scope</h2><p>The work is done as agreed, within thirty days of signing.</p>"
        + "<table><tr><th>Stage</th><th>Delivered</th><th>Accepted</th><th>Invoiced</th><th>Paid</th><th>Responsible</th><th>Remarks</th></tr>"
        + "<tr><td>Preparation</td><td>30/09/2026</td><td>15/10/2026</td><td>31/10/2026</td><td>30/11/2026</td><td>Contractor</td><td>Nonrefundable</td></tr></table>"
        + "<ol start=\"4\"><li>The client pays each stage.</li><li>Either side may end this agreement:<ol type=\"a\"><li>in writing;</li><li>with thirty days' notice.</li></ol></li></ol>"
        + "<p>Payment is due on delivery, under " + LongAddress + ".</p>";

    private readonly SiteFixture _site;

    public SigningJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string, string> WaysToSign
    {
        get
        {
            var data = new TheoryData<string, string>();

            foreach (var viewport in Viewport.All)
            {
                data.Add(nameof(AssentMethod.Drawn), viewport.Name);
                data.Add(nameof(AssentMethod.Typed), viewport.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(WaysToSign))]
    public async Task ASignerSigns_AndTheSignedCopyIsKept(string methodName, string viewportName)
    {
        // Arrange
        var method = Enum.Parse<AssentMethod>(methodName);
        var owner = new RecordRef("JourneyRecord", Guid.NewGuid().ToString("n"));
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        var created = await CreateAsync(owner, "Pat Signer");
        var name = $"Sign-{methodName}-{viewportName}";

        // Act
        var response = await page.GotoAsync($"sign/{created.Token}");
        await page.ScreenshotAsync(name);

        // On a phone the wide table scrolls on its own, by keyboard too, and says that there is more.
        var scrollingTables = await page.Page.Locator(".signature-document table[data-scrolls='start'][tabindex='0']").CountAsync();

        // Declining is folded away; opened, its form is checked with the rest of the page.
        await page.Page.Locator("details summary").ClickAsync();
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name + "-decline");

        if (method == AssentMethod.Drawn)
        {
            await page.Page.Locator("#method-drawn").CheckAsync();
            var canvas = page.Page.Locator("[data-signature-pad] canvas");
            await canvas.ScrollIntoViewIfNeededAsync();
            var box = await canvas.BoundingBoxAsync();

            Assert.NotNull(box);

            await page.Page.Mouse.MoveAsync(box.X + 20, box.Y + (box.Height / 2));
            await page.Page.Mouse.DownAsync();
            await page.Page.Mouse.MoveAsync(box.X + (box.Width / 3), box.Y + 30, new() { Steps = 8 });
            await page.Page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + box.Height - 30, new() { Steps = 8 });
            await page.Page.Mouse.MoveAsync(box.X + box.Width - 20, box.Y + 40, new() { Steps = 8 });
            await page.Page.Mouse.UpAsync();
        }
        else
        {
            await page.Page.Locator("#method-typed").CheckAsync();
            await page.Page.Locator("#TypedName").FillAsync("Pat Signer");
        }

        await page.Page.Locator("#Agree").CheckAsync();
        await page.ScreenshotAsync(name + "-filled");
        await page.Page.Locator("[data-signature-form] button[type=submit]").ClickAsync();
        await page.Page.Locator("[data-signature-page='Signed']").WaitForAsync();
        var signedAccessibility = await page.CheckAccessibilityAsync();
        var signedUx = await page.CheckUxAsync();
        await page.ScreenshotAsync(name + "-done");

        // The certificate is kept beside the screenshots, so its look can be reviewed with them.
        var copy = page.Page.Locator("[data-signed-copy]");
        page.ExpectDownload(await copy.EvaluateAsync<string>("link => link.href"));
        var download = await page.Page.RunAndWaitForDownloadAsync(() => copy.ClickAsync());
        await download.SaveAsAsync(Path.Combine(ScreenshotArtifacts.Folder, name + "-certificate.pdf"));

        // Assert
        Assert.True(response?.Ok, $"The signing page answered {response?.Status}.");
        Assert.DoesNotContain(created.Token, page.Page.Url, StringComparison.Ordinal);
        Assert.True(!page.Viewport.IsMobile || scrollingTables == 1, "The wide table should scroll sideways on a phone.");
        PageAssert.NoFindings(name, page, accessibility, ux, []);
        PageAssert.NoFindings(name + "-done", page, signedAccessibility, signedUx, []);

        var (request, certificate) = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var stored = await services.GetRequiredService<ISignatureRequestService>().FindAsync(created.Request.ItemId, TestContext.Current.CancellationToken);
            var file = await services.GetRequiredService<IAttachmentService>().FindAsync(stored.CertificateAttachmentId, TestContext.Current.CancellationToken);

            return (stored, file);
        });

        Assert.Equal(SignatureRequestStatus.Signed, request.Status);
        Assert.Equal(method, request.Evidence.Method);
        Assert.Equal(method == AssentMethod.Drawn, request.Evidence.DrawnImage?.StartsWith("data:image/png;base64,", StringComparison.Ordinal) == true);
        Assert.NotNull(certificate);
        Assert.Equal(new RecordRef(SignaturesConstants.RecordKind, request.ItemId), certificate.Owner);
    }

    public static TheoryData<string, string> ClosedLinks
    {
        get
        {
            var data = new TheoryData<string, string>();

            foreach (var viewport in Viewport.All)
            {
                data.Add(nameof(SignatureLinkState.Signed), viewport.Name);
                data.Add(nameof(SignatureLinkState.Revoked), viewport.Name);
                data.Add(nameof(SignatureLinkState.Expired), viewport.Name);
                data.Add(nameof(SignatureLinkState.Declined), viewport.Name);
                data.Add(nameof(SignatureLinkState.WrongPerson), viewport.Name);
                data.Add(nameof(SignatureLinkState.Invalid), viewport.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ClosedLinks))]
    public async Task ALinkThatCantBeSigned_SaysWhy(string stateName, string viewportName)
    {
        // Arrange
        var wrongPerson = stateName == nameof(SignatureLinkState.WrongPerson);
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: wrongPerson);
        var token = "not-a-token";

        if (stateName != nameof(SignatureLinkState.Invalid))
        {
            var created = await CreateAsync(new RecordRef("JourneyRecord", Guid.NewGuid().ToString("n")), "Robin Reader", wrongPerson ? "robin@example.com" : null);
            token = created.Token;

            await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            {
                var requests = services.GetRequiredService<ISignatureRequestService>();

                switch (stateName)
                {
                    case nameof(SignatureLinkState.Signed):
                        var signed = await requests.SignAsync(created.Token, new SignatureSubmission
                        {
                            SignerName = "Robin Reader",
                            Method = AssentMethod.Typed,
                            TypedName = "Robin Reader",
                            Agreed = true,
                        }, TestContext.Current.CancellationToken);
                        Assert.True(signed.Succeeded, string.Join(" ", signed.Errors));
                        break;
                    case nameof(SignatureLinkState.Revoked):
                        await requests.RevokeAsync(created.Request.ItemId, TestSiteLogin.UserName, "Sent by mistake.", TestContext.Current.CancellationToken);
                        break;
                    case nameof(SignatureLinkState.Declined):
                        await requests.DeclineAsync(created.Token, "The dates are wrong.", cancellationToken: TestContext.Current.CancellationToken);
                        break;
                    case nameof(SignatureLinkState.WrongPerson):
                        break;
                    default:
                        var request = await requests.FindAsync(created.Request.ItemId, TestContext.Current.CancellationToken);
                        request.ExpiresUtc = services.GetRequiredService<IClock>().UtcNow.AddMinutes(-1);
                        await services.GetRequiredService<SignatureRequestStore>().UpdateAsync(request, TestContext.Current.CancellationToken);
                        break;
                }
            });
        }

        var name = $"Sign-{stateName}-{viewportName}";

        // Act
        await page.GotoAsync($"sign/{token}");
        var state = await page.Page.Locator("[data-signature-page]").GetAttributeAsync("data-signature-page");
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        // Assert
        Assert.Equal(stateName, state);
        Assert.Equal(0, await page.Page.Locator("[data-signature-form]").CountAsync());
        PageAssert.NoFindings(name, page, accessibility, ux, []);
    }

    public static TheoryData<string, string> AdminPages
    {
        get
        {
            var data = new TheoryData<string, string>();

            foreach (var viewport in Viewport.All)
            {
                data.Add("Admin/signatures/requests", viewport.Name);
                data.Add("details", viewport.Name);
                data.Add("tampered", viewport.Name);
                data.Add("Admin/Settings/" + SignaturesConstants.SettingsGroupId, viewport.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(AdminPages))]
    public async Task AdminPages_ListTheRequests_AndShowTheEvidence(string path, string viewportName)
    {
        // Arrange: one signed request, so the list has a row and the details page shows evidence.
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var created = await CreateAsync(new RecordRef("JourneyRecord", Guid.NewGuid().ToString("n")), "Ada Admin");

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var signed = await services.GetRequiredService<ISignatureRequestService>().SignAsync(created.Token, new SignatureSubmission
            {
                SignerName = "Ada Admin",
                Method = AssentMethod.Typed,
                TypedName = "Ada Admin",
                Agreed = true,
                RemoteAddress = "203.0.113.7",
                UserAgent = "Journey browser",
            }, TestContext.Current.CancellationToken);

            Assert.True(signed.Succeeded, string.Join(" ", signed.Errors));

            if (path == "tampered")
            {
                signed.Request.DocumentText = "<p>The work is done whenever.</p>";
                await services.GetRequiredService<SignatureRequestStore>().UpdateAsync(signed.Request, TestContext.Current.CancellationToken);
            }
        });

        var details = path is "details" or "tampered";
        var target = details ? $"Admin/signatures/requests/{created.Request.ItemId}" : path;
        var name = $"{(details ? "Admin-signature-request-" + path : path.Replace('/', '-'))}-{viewportName}";

        // Act
        var response = await page.GotoAsync(target);
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        // Assert
        Assert.True(response?.Ok, $"{target} answered {response?.Status}.");

        if (details)
        {
            Assert.Contains("Ada Admin", await page.Page.ContentAsync(), StringComparison.Ordinal);
            Assert.Equal(path == "tampered" ? 1 : 0, await page.Page.Locator("[data-signature-tampered]").CountAsync());
            Assert.Equal(0, await page.Page.Locator("[data-signature-outstanding]").CountAsync());
        }

        // A select picker shows no focus in Orchard Core's admin theme: the picker's style takes the outline away and the
        // theme's takes the shadow that replaces it, as on Admin/Features.
        PageAssert.NoFindings(name, page, accessibility, ux, ["focus-visible: button \"All statuses\""]);
    }

    private Task<SignatureRequestResult> CreateAsync(RecordRef owner, string signerName, string signerEmail = null)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The signing journey creates its requests on the hosted site.");
        }

        return _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var result = await services.GetRequiredService<ISignatureRequestService>().CreateAsync(new SignatureRequestCreate
            {
                Owner = owner,
                DocumentTitle = "Service agreement",
                DocumentVersion = "1",
                DocumentText = WideDocument,
                DocumentIsHtml = true,
                Message = "Please read the terms first: " + LongAddress,
                Signer = new SignatureSigner { Name = signerName, Email = signerEmail },
            }, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result;
        });
    }
}
