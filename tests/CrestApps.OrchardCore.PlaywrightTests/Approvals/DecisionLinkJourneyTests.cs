using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.PlaywrightTests.Approvals;

/// <summary>
/// An approver opens the Approve or Reject link of an e-mail on a phone or a computer: the site asks them to sign in,
/// brings them back to the decision, and decides once they confirm. A link that can't decide says why and where to go,
/// and one that was sent to someone else shows nothing of the request.
/// </summary>
/// <remarks>
/// The request is of a kind no module registered, as a workflow may ask for, so its link needs a signed-in approver.
/// </remarks>
public sealed class DecisionLinkJourneyTests
{
    private const string SubjectKind = "JourneyContract";
    private const string Title = "Sign the backup vendor contract for the northern offices";

    private readonly SiteFixture _site;

    public DecisionLinkJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string, string> Decisions
    {
        get
        {
            var data = new TheoryData<string, string>();

            foreach (var viewport in Viewport.All)
            {
                data.Add(nameof(ApprovalDecisionKind.Approve), viewport.Name);
                data.Add(nameof(ApprovalDecisionKind.Reject), viewport.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Decisions))]
    public async Task AnApprover_SignsIn_ComesBackToTheDecision_AndDecides(string kindName, string viewportName)
    {
        // Arrange
        var kind = Enum.Parse<ApprovalDecisionKind>(kindName);
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        var (requestId, token) = await CreateLinkAsync(kind);
        var name = $"Approval-link-{kindName}";

        // Act: the link asks to sign in first, and shows nothing of the request.
        await page.GotoAsync($"approvals/decision/{token}");
        var signInUrl = page.Page.Url;
        var signInPage = await page.Page.ContentAsync();
        await page.ScreenshotAsync(name + "-sign-in");

        // Signing in on that page leads back to the decision.
        await page.Page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.Page.WaitForURLAsync(url => url.Contains("/approvals/decision/", StringComparison.OrdinalIgnoreCase) && !url.Contains("ReturnUrl", StringComparison.OrdinalIgnoreCase));
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var heading = await page.Page.Locator("h1:visible").InnerTextAsync();
        var decisionPage = await page.Page.Locator("body").InnerTextAsync();
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);
        await page.Page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = ColorScheme.Dark });

        // Bootstrap fades its colors, so the picture waits until they have settled.
        await page.Page.WaitForTimeoutAsync(500);
        await page.ScreenshotAsync(name + "-dark");
        await page.Page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = ColorScheme.Light });

        // The keyboard alone writes the note and decides: Tab goes from the note to the button.
        await page.Page.Locator("#Note").FocusAsync();
        await page.Page.Keyboard.TypeAsync("Checked with the finance team.");
        await page.Page.Keyboard.PressAsync("Tab");
        await page.Page.Keyboard.PressAsync("Enter");
        await page.Page.Locator(".alert-success[role='status']").WaitForAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var doneAccessibility = await page.CheckAccessibilityAsync();
        var doneUx = await page.CheckUxAsync();
        await page.ScreenshotAsync(name + "-done");

        // Assert
        Assert.Contains("/Login?ReturnUrl=", signInUrl, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Title, signInPage, StringComparison.Ordinal);
        Assert.Contains(Title, decisionPage, StringComparison.Ordinal);
        Assert.Equal(kindName + " request", heading);
        PageAssert.NoFindings(name, page, accessibility, ux, []);
        PageAssert.NoFindings(name + "-done", page, doneAccessibility, doneUx, []);

        var request = await FindAsync(requestId);
        var decision = Assert.Single(request.Decisions);

        Assert.Equal(kind == ApprovalDecisionKind.Approve ? ApprovalStatus.Approved : ApprovalStatus.Rejected, request.Status);
        Assert.Equal("Checked with the finance team.", decision.Note);
        Assert.True(decision.ByDecisionLink);
    }

    public static TheoryData<string, string> ClosedLinks
    {
        get
        {
            var data = new TheoryData<string, string>();

            foreach (var viewport in Viewport.All)
            {
                data.Add("Expired", viewport.Name);
                data.Add("Used", viewport.Name);
                data.Add("WrongPerson", viewport.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ClosedLinks))]
    public async Task ALinkThatCantDecide_SaysWhy_AndWhereToGo(string state, string viewportName)
    {
        // Arrange: an expired link says so to anyone; the others are opened by the signed-in administrator.
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: state != "Expired");
        var (requestId, token) = await CreateLinkAsync(ApprovalDecisionKind.Reject, expired: state == "Expired", toSomeoneElse: state == "WrongPerson");

        if (state == "Used")
        {
            await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            {
                var used = await services.GetRequiredService<ApprovalDecisionLinks>().DecideAsync(token, await AdministratorAsync(services), "Too expensive.", TestContext.Current.CancellationToken);

                Assert.True(used.Succeeded, string.Join(" ", used.Errors));
            });
        }

        var name = $"Approval-link-{state}";

        // Act
        var response = await page.GotoAsync($"approvals/decision/{token}");
        var content = await page.Page.Locator("body").InnerTextAsync();
        var target = await page.Page.Locator("[data-approval-link] a.btn").GetAttributeAsync("href");
        var forms = await page.Page.Locator("[data-approval-link] form").CountAsync();
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        // Assert
        Assert.True(response?.Ok, $"The page answered {response?.Status}.");
        Assert.Equal(0, forms);
        PageAssert.NoFindings(name, page, accessibility, ux, []);

        switch (state)
        {
            case "Expired":
                Assert.Contains("The link has expired or is not valid.", content, StringComparison.Ordinal);
                Assert.EndsWith("/Admin/approvals", target, StringComparison.OrdinalIgnoreCase);
                break;
            case "Used":
                Assert.Contains("The link was already used.", content, StringComparison.Ordinal);
                Assert.EndsWith("/Admin/approvals/decide/" + requestId, target, StringComparison.OrdinalIgnoreCase);
                break;
            default:
                Assert.Contains("The link was sent to someone else.", content, StringComparison.Ordinal);
                Assert.DoesNotContain(Title, content, StringComparison.Ordinal);
                Assert.EndsWith("/Admin/approvals", target, StringComparison.OrdinalIgnoreCase);
                break;
        }
    }

    private Task<ApprovalRequest> FindAsync(string requestId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services => await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(requestId, TestContext.Current.CancellationToken));

    // A request someone else asked for, which the administrator decides, and a link for the administrator.
    private async Task<(string RequestId, string Token)> CreateLinkAsync(ApprovalDecisionKind kind, bool expired = false, bool toSomeoneElse = false)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The approval journey creates its requests on the hosted site.");
        }

        var cancellationToken = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("n")[..8];

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var administrator = await AdministratorAsync(services);
            var policy = await policies.NewAsync(cancellationToken: cancellationToken);

            policy.Name = "Journey" + suffix;
            policy.Title = "Vendor contracts";
            policy.Types = [SubjectKind];
            policy.Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Users, Value = administrator.FindFirstValue(ClaimTypes.NameIdentifier) }];
            await policies.CreateAsync(policy, cancellationToken);
        });

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var administrator = await AdministratorAsync(services);
            var requested = await services.GetRequiredService<IApprovalService>().RequestAsync(new ApprovalSubmission
            {
                Policy = "Journey" + suffix,
                SubjectKind = SubjectKind,
                SubjectId = suffix,
                Title = Title,
                Amount = 12500m,
                Currency = "USD",
            }, new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "robin-id"), new Claim(ClaimTypes.Name, "robin.requester")], "Journey")), cancellationToken);

            Assert.True(requested.Succeeded, string.Join(" ", requested.Errors));

            var approverId = toSomeoneElse ? await OrchardTestHost.CreateUserAsync(services, "approver-" + suffix) : administrator.FindFirstValue(ClaimTypes.NameIdentifier);
            var token = expired
                ? services.GetRequiredService<SignedTokenService>().Protect(ApprovalDecisionLinks.Purpose, "anything", TimeSpan.FromSeconds(-1))
                : await services.GetRequiredService<ApprovalDecisionLinks>().CreateTokenAsync(requested.Request, approverId, kind);

            return (requested.Request.ItemId, token);
        });
    }

    private async Task<ClaimsPrincipal> AdministratorAsync(IServiceProvider services)
        => await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(_site.UserName));
}
