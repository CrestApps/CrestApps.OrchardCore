using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.KnowledgeBase;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.KnowledgeBase.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Environment.Shell;
using OrchardCore.Markdown.Models;
using OrchardCore.Title.Models;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.PlaywrightTests.KnowledgeBase;

/// <summary>
/// The life cycle of an article of a governed category: publishing it asks for approval, and approving publishes the text
/// that was reviewed. An article edited after approval was asked is not published: the approver reads that it changed,
/// opens it, publishes it again, which asks for approval of the new text, and that text is then approved.
/// </summary>
public sealed class ArticleLifecycleJourneyTests
{
    private const string SummaryField = "textarea[name$='.Summary']";

    private readonly SiteFixture _site;

    public ArticleLifecycleJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Approver_ApprovesAnArticleNobodyEdited_AndItIsPublished(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var title = $"Reset a password on a {viewportName}";
        var articleId = await AddDraftAsync(title);

        // Act: publishing asks for approval.
        await PublishFromTheEditorAsync(page, articleId, "How to choose a new password.");
        await Expect(page.Page.Locator(".toast-body")).ToContainTextAsync("Approval was asked");
        Assert.Null(await PublishedSummaryAsync(articleId));

        // Act: the approver opens the request, then the article it is about.
        await OpenRequestAsync(page, title);
        await Expect(page.Page.Locator(".knowledge-article-changed")).ToHaveCountAsync(0);
        await CheckAsync(page, "knowledge-article-request");
        var requestUrl = page.Page.Url;
        await page.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Open what this is about" }).ClickAsync();
        await Expect(page.Page.Locator(SummaryField)).ToHaveValueAsync("How to choose a new password.");
        await Expect(page.Page.Locator(".knowledge-article-changed")).ToHaveCountAsync(0);
        await CheckEditorAsync(page, "knowledge-article-editor");

        // Act: they approve it.
        await page.Page.GotoAsync(requestUrl);
        await DecideAsync(page, "Approve");

        // Assert
        await Expect(page.Page.GetByText("Approved. The request has the approvals it needs.")).ToBeVisibleAsync();
        Assert.Equal("How to choose a new password.", await PublishedSummaryAsync(articleId));
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Approver_IsRefusedAnArticleThatChanged_AndApprovesItOnceAskedAgain(string viewportName)
    {
        // Arrange: approval is asked, then the draft is edited in place.
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var title = $"Set up a printer on a {viewportName}";
        var articleId = await AddDraftAsync(title);
        await PublishFromTheEditorAsync(page, articleId, "The text that was reviewed.");
        await OpenRequestAsync(page, title);

        await using var author = await _site.OpenAsync(Viewport.Named(viewportName));
        await author.GotoAsync(EditorOf(articleId));
        await author.Page.Locator(SummaryField).FillAsync("The text nobody reviewed.");
        await author.Page.Locator("button.draft").First.ClickAsync();
        await author.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Act: the approver approves on the page they opened before the edit.
        await DecideAsync(page, "Approve");

        // Assert: refused, with the reason and the way on; nothing is published.
        await Expect(page.Page.Locator(".validation-summary-errors")).ToContainTextAsync("The article changed after approval was asked");
        await Expect(page.Page.Locator(".knowledge-article-changed")).ToBeVisibleAsync();
        Assert.Null(await PublishedSummaryAsync(articleId));
        await CheckAsync(page, "knowledge-article-request-refused");

        // Act: they open the article, which says the same, and publish it again.
        await page.Page.Locator(".knowledge-article-changed").GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Open the article" }).ClickAsync();
        await Expect(page.Page.Locator(SummaryField)).ToHaveValueAsync("The text nobody reviewed.");
        await Expect(page.Page.Locator(".knowledge-article-changed")).ToBeVisibleAsync();
        await CheckEditorAsync(page, "knowledge-article-editor-changed");
        await page.Page.Locator("button.publish").First.ClickAsync();
        await Expect(page.Page.Locator(".toast-body")).ToContainTextAsync("Approval was asked");
        Assert.Null(await PublishedSummaryAsync(articleId));

        // Act: the new request is about the text as it is now.
        await OpenRequestAsync(page, title);
        await Expect(page.Page.Locator(".knowledge-article-changed")).ToHaveCountAsync(0);
        await DecideAsync(page, "Approve");

        // Assert
        await Expect(page.Page.GetByText("Approved. The request has the approvals it needs.")).ToBeVisibleAsync();
        Assert.Equal("The text nobody reviewed.", await PublishedSummaryAsync(articleId));
    }

    private static string EditorOf(string articleId)
        => $"Admin/Contents/ContentItems/{articleId}/Edit";

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static async Task PublishFromTheEditorAsync(SitePage page, string articleId, string summary)
    {
        await page.GotoAsync(EditorOf(articleId));
        await page.Page.Locator(SummaryField).FillAsync(summary);
        await page.Page.Locator("button.publish").First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    // The list starts with the oldest requests, ten to a page, and other journeys leave theirs on the shared site, so only the
    // articles' are listed.
    private static async Task OpenRequestAsync(SitePage page, string title)
    {
        await page.GotoAsync($"Admin/approvals?Type={KnowledgeLifecycleConstants.ApprovalType}");
        await page.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = title }).First.ClickAsync();
        await page.Page.WaitForURLAsync(url => url.Contains("/approvals/decide/", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task DecideAsync(SitePage page, string decision)
    {
        await page.Page.Locator($"button[name='decision'][value='{decision}']").ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    // Orchard Core's Markdown editor (OrchardCore.Markdown, CodeMirror) reads the keys in a hidden text area it writes with
    // "outline: none" and no id, and shows the focus as a caret. It is the only text area without an id on the page, so the
    // finding left out can't be about one of ours.
    private static async Task CheckEditorAsync(SitePage page, string name)
    {
        await Expect(page.Page.Locator(".CodeMirror textarea:not([id])")).ToHaveCountAsync(1);
        await Expect(page.Page.Locator("textarea:not([id])")).ToHaveCountAsync(1);
        await CheckAsync(page, name, ["focus-visible: textarea: "]);
    }

    private static async Task CheckAsync(SitePage page, string name, IEnumerable<string> upstreamFindings = null)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), upstreamFindings);
    }

    private Task<string> PublishedSummaryAsync(string articleId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            (await services.GetRequiredService<IContentManager>().GetAsync(articleId, VersionOptions.Published))?.GetOrCreate<KnowledgeArticlePart>().Summary);

    // A draft in a governed category, and the policy that lets the administrator, who is both the author and the approver
    // here, decide.
    private async Task<string> AddDraftAsync(string title)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey adds its category, policy and article on the hosted site.");
        }

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            await AddPolicyAsync(services);

            var (taxonomyId, termId) = await AddGovernedCategoryAsync(services);
            var contentManager = services.GetRequiredService<IContentManager>();
            var article = await contentManager.NewAsync(KnowledgeBaseConstants.ArticleType);

            article.DisplayText = title;
            article.Alter<TitlePart>(part => part.Title = title);
            article.Alter<MarkdownBodyPart>(part => part.Markdown = "Open **Settings** and follow the steps.");
            ((JsonObject)article.Content)[KnowledgeBaseConstants.ArticleType] = new JsonObject
            {
                [KnowledgeBaseConstants.CategoryField] = new JsonObject
                {
                    ["TaxonomyContentItemId"] = taxonomyId,
                    ["TermContentItemIds"] = new JsonArray(termId),
                },
            };
            await contentManager.CreateAsync(article, VersionOptions.Draft);
            await services.GetRequiredService<ISession>().SaveChangesAsync();

            return article.ContentItemId;
        });
    }

    private static async Task AddPolicyAsync(IServiceProvider services)
    {
        const string name = "KnowledgeArticleJourney";
        var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();

        if (await policies.FindByNameAsync(name) is not null)
        {
            return;
        }

        var administrator = (User)await services.GetRequiredService<IUserService>().GetUserAsync(TestSiteLogin.UserName);
        var policy = await policies.NewAsync();

        policy.Name = name;
        policy.Title = "Knowledge articles";
        policy.Type = KnowledgeLifecycleConstants.ApprovalType;
        policy.AllowRequesterToApprove = true;
        policy.AllowSubjectToDecide = true;
        policy.Stages = [new ApprovalStage { Title = "Review", Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Users, Value = administrator.UserId }] }];
        await policies.CreateAsync(policy);
    }

    private static async Task<(string TaxonomyId, string TermId)> AddGovernedCategoryAsync(IServiceProvider services)
    {
        const string termId = "journey-governed-category";
        var session = services.GetRequiredService<ISession>();
        var taxonomies = await session.Query<ContentItem, ContentItemIndex>(index => index.ContentType == "Taxonomy" && index.Latest).ListAsync();
        var taxonomy = taxonomies.Single(item => ((JsonObject)item.Content)["TaxonomyPart"]?["TermContentType"]?.GetValue<string>() == KnowledgeBaseConstants.CategoryTermType);
        var part = (JsonObject)((JsonObject)taxonomy.Content)["TaxonomyPart"];

        if (part["Terms"] is not JsonArray terms)
        {
            part["Terms"] = terms = [];
        }

        if (!terms.Any(term => term["ContentItemId"]?.GetValue<string>() == termId))
        {
            terms.Add(new JsonObject
            {
                ["ContentItemId"] = termId,
                ["ContentType"] = KnowledgeBaseConstants.CategoryTermType,
                ["DisplayText"] = "Reviewed articles",
                ["TitlePart"] = new JsonObject { ["Title"] = "Reviewed articles" },
                [KnowledgeLifecycleConstants.GovernancePartName] = new JsonObject { [nameof(KnowledgeCategoryGovernancePart.RequiresApproval)] = true },
            });
            await session.SaveAsync(taxonomy);
        }

        return (taxonomy.ContentItemId, termId);
    }
}
