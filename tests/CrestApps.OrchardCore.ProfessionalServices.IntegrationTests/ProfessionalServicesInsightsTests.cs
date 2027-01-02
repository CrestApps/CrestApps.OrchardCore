using System.Net;
using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.BackgroundTasks;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The insight cards on a tenant set up from the Professional Services recipe: the nightly detection finds an active agreement that ends
/// soon with no renewal and keeps its card; a dismissed card stays dismissed until its signal changes; the Insights
/// page and the dashboard widget show the cards with no AI model set up, each to the people who may see it, financial
/// reasons only to those who may see the professional services money, and only a person who manages insights and sees every reason of a
/// card changes it.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ProfessionalServicesInsightsTests
{
    private const string AgreementName = "Insight ending soon";

    private readonly ProfessionalServicesTestHost _host;

    public ProfessionalServicesInsightsTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task NightlyDetection_KeepsTheCard_AndADismissalLastsUntilTheSignalChanges()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var (today, agreementId) = await SeedAsync(tenant);

        // Act: the night's detection, as the background task runs it.
        await _host.InTenantAsync(tenant, services => new ProfessionalServicesInsightBackgroundTask().DoWorkAsync(services, TestContext.Current.CancellationToken));
        await RunAsync(tenant, today);
        var found = await CardAsync(tenant, agreementId);

        // Assert
        Assert.NotNull(found);
        Assert.Equal(ProfessionalServicesInsightKind.AtRiskAgreement, found.Kind);
        Assert.Equal(ProfessionalServicesInsightStatus.Open, found.Status);
        Assert.Equal(ProfessionalServicesInsightSeverity.Medium, found.Severity);
        Assert.Contains(AgreementName, found.SubjectName, StringComparison.Ordinal);
        var ending = Assert.Single(found.Reasons, reason => reason.Code == ProfessionalServicesInsightReasons.EndingWithoutRenewal);
        Assert.Equal(20, ending.Days);
        Assert.Equal(today.AddDays(20), ending.Date);

        // Act: dismissed, then found again the next night with the same signal.
        await _host.InTenantAsync(tenant, async services =>
        {
            var insights = services.GetRequiredService<ProfessionalServicesInsightService>();

            Assert.True(await insights.SetStatusAsync(await insights.FindAsync(found.ItemId), ProfessionalServicesInsightStatus.Dismissed, "someone"));
        });
        await RunAsync(tenant, today.AddDays(1));

        // Assert: still dismissed, with the latest figures.
        var dismissed = await CardAsync(tenant, agreementId);
        Assert.Equal(found.ItemId, dismissed.ItemId);
        Assert.Equal(ProfessionalServicesInsightStatus.Dismissed, dismissed.Status);
        Assert.Equal(19, dismissed.Reasons.Single().Days);

        // Act: a week before its end the agreement is high, a new signal.
        await RunAsync(tenant, today.AddDays(13));

        // Assert: the card is open again.
        var reopened = await CardAsync(tenant, agreementId);
        Assert.Equal(found.ItemId, reopened.ItemId);
        Assert.Equal(ProfessionalServicesInsightStatus.Open, reopened.Status);
        Assert.Equal(ProfessionalServicesInsightSeverity.High, reopened.Severity);

        // Act: past its end there is nothing left to say.
        await RunAsync(tenant, today.AddDays(30));

        // Assert
        Assert.Equal(ProfessionalServicesInsightStatus.Cleared, (await CardAsync(tenant, agreementId)).Status);
    }

    [Fact]
    public async Task ADataSetThatCannotBeRead_LeavesItsCardsAsTheyAre()
    {
        // Arrange: a dismissed card with two reasons: the agreement ends soon, and it lost money.
        var tenant = await _host.CreateTenantAsync();
        var (today, agreementId) = await SeedAsync(tenant);
        var noProfitability = new KpiDataIssue("Agreements", "AgreementProfitability", KpiDataIssueKind.NoProfitability, Count: 1);

        await RunAsync(tenant, today);
        await _host.InTenantAsync(tenant, async services =>
        {
            var insights = services.GetRequiredService<ProfessionalServicesInsightService>();
            var insight = await insights.FindAsync((await CardAsync(services, agreementId)).ItemId);

            insight.Reasons.Add(new ProfessionalServicesInsightReason { Code = ProfessionalServicesInsightReasons.NegativeMargin, Severity = ProfessionalServicesInsightSeverity.High, Financial = true, Amount = -250m, Currency = "USD", Days = 90 });
            insight.Severity = ProfessionalServicesInsightSeverity.High;
            insight.Fingerprint = ProfessionalServicesInsightDetector.Fingerprint(insight);

            Assert.True(await insights.SetStatusAsync(insight, ProfessionalServicesInsightStatus.Dismissed, "someone"));
        });
        var dismissed = await CardAsync(tenant, agreementId);

        // Act: the agreements can't be read one night, and what they earned can't be worked out the next.
        await RunAsync(tenant, today.AddDays(1), "AgreementRegister");
        var withoutAgreements = await CardAsync(tenant, agreementId);
        await _host.InTenantAsync(tenant, async services =>
        {
            Assert.Equal(1, await services.GetRequiredService<ProfessionalServicesInsightService>().KeepAsync([], [noProfitability], TestContext.Current.CancellationToken));
            await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        var withoutProfitability = await CardAsync(tenant, agreementId);

        // Assert: neither cleared nor opened again, with the reasons it had.
        Assert.All([withoutAgreements, withoutProfitability], card =>
        {
            Assert.Equal((dismissed.ItemId, ProfessionalServicesInsightStatus.Dismissed, dismissed.Fingerprint, dismissed.AsOf), (card.ItemId, card.Status, card.Fingerprint, card.AsOf));
            Assert.Equal([ProfessionalServicesInsightReasons.EndingWithoutRenewal, ProfessionalServicesInsightReasons.NegativeMargin], card.Reasons.Select(reason => reason.Code));
        });

        // Act: every data set reads again, and the agreement no longer loses money.
        await RunAsync(tenant, today.AddDays(3));
        var changed = await CardAsync(tenant, agreementId);

        // Act: dismissed again, and a loss found while what the agreement earned couldn't be worked out.
        await _host.InTenantAsync(tenant, async services =>
        {
            var insights = services.GetRequiredService<ProfessionalServicesInsightService>();
            var insight = await insights.FindAsync(changed.ItemId);
            var found = new ProfessionalServicesInsight { Kind = insight.Kind, SubjectKind = insight.SubjectKind, SubjectId = insight.SubjectId, Severity = ProfessionalServicesInsightSeverity.High, Reasons = dismissed.Reasons, Fingerprint = dismissed.Fingerprint };

            Assert.True(await insights.SetStatusAsync(insight, ProfessionalServicesInsightStatus.Dismissed, "someone"));
            Assert.Equal(1, await insights.KeepAsync([found], [noProfitability], TestContext.Current.CancellationToken));
            await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        var falseLoss = await CardAsync(tenant, agreementId);

        // Act: past its end, on a night the expenses, which its reason doesn't use, can't be read.
        await RunAsync(tenant, today.AddDays(30), "ExpenseItems");
        var ended = await CardAsync(tenant, agreementId);

        // Assert: the card changes and clears as usual, and the false loss doesn't open it.
        Assert.Equal((dismissed.ItemId, ProfessionalServicesInsightStatus.Open, today.AddDays(3)), (changed.ItemId, changed.Status, changed.AsOf));
        Assert.Equal((ProfessionalServicesInsightStatus.Dismissed, changed.Fingerprint), (falseLoss.Status, falseLoss.Fingerprint));
        Assert.Equal(ProfessionalServicesInsightStatus.Cleared, ended.Status);
    }

    [Fact]
    public async Task InsightsPage_ShowsTheCardsWithNoAIModel_EachToThePeopleWhoMaySeeIt()
    {
        // Arrange: the card has a reason about money and an accepted explanation.
        var tenant = await _host.CreateTenantAsync();
        var (today, agreementId) = await SeedAsync(tenant);

        await RunAsync(tenant, today);
        await _host.InTenantAsync(tenant, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var insight = await services.GetRequiredService<ProfessionalServicesInsightService>().FindAsync((await CardAsync(services, agreementId)).ItemId);

            insight.Reasons.Add(new ProfessionalServicesInsightReason { Code = ProfessionalServicesInsightReasons.NegativeMargin, Severity = ProfessionalServicesInsightSeverity.High, Financial = true, Amount = -250m, Currency = "USD", Days = 90 });
            insight.Severity = ProfessionalServicesInsightSeverity.High;
            insight.Explanation = "The agreement ends soon and loses money.";
            insight.NextStep = "Talk to the account about the renewal price.";
            await session.SaveAsync(insight, collection: ProfessionalServicesAnalyticsConstants.CollectionName);
            await session.SaveChangesAsync();
        });

        await UserAsync(tenant, "insight-viewer", new Role
        {
            RoleName = "Insight viewer",
            RoleClaims = [RoleClaim.Create("AccessAdminPanel"), RoleClaim.Create(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics.Name), RoleClaim.Create(AgreementsPermissions.ViewAgreements.Name)],
        });
        await UserAsync(tenant, "insight-planner", new Role
        {
            RoleName = "Insight planner",
            RoleClaims = [RoleClaim.Create("AccessAdminPanel"), RoleClaim.Create(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics.Name)],
        });
        await UserAsync(tenant, "insight-nobody", null);
        await UserAsync(tenant, "insight-part-manager", new Role
        {
            RoleName = "Insight part manager",
            RoleClaims = [RoleClaim.Create("AccessAdminPanel"), RoleClaim.Create(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics.Name), RoleClaim.Create(ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights.Name), RoleClaim.Create(AgreementsPermissions.ViewAgreements.Name)],
        });
        await UserAsync(tenant, "insight-manager", new Role
        {
            RoleName = "Insight manager",
            RoleClaims = [RoleClaim.Create("AccessAdminPanel"), RoleClaim.Create(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials.Name), RoleClaim.Create(ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights.Name), RoleClaim.Create(AgreementsPermissions.ViewAgreements.Name)],
        });

        // Act
        using var admin = await _host.CreateClientAsync(tenant);
        using var viewer = await _host.CreateClientAsync(tenant, "insight-viewer");
        using var planner = await _host.CreateClientAsync(tenant, "insight-planner");
        using var nobody = await _host.CreateClientAsync(tenant, "insight-nobody");
        var adminPage = await GetAsync(admin, "Admin/professional-services/insights");
        var viewerPage = await GetAsync(viewer, "Admin/professional-services/insights");
        var plannerPage = await GetAsync(planner, "Admin/professional-services/insights");
        var nobodyPage = await GetAsync(nobody, "Admin/professional-services/insights");
        var dashboard = await GetAsync(admin, "Admin");

        // Assert: the administrator sees every reason and the explanation, with no AI model set up and so no AI button.
        Assert.Equal(HttpStatusCode.OK, adminPage.Status);
        Assert.Contains(AgreementName, adminPage.Html, StringComparison.Ordinal);
        Assert.Contains("and has no renewal.", adminPage.Html, StringComparison.Ordinal);
        Assert.Contains("It lost", adminPage.Html, StringComparison.Ordinal);
        Assert.Contains("loses money", adminPage.Html, StringComparison.Ordinal);
        Assert.Contains($"agreements/edit/{agreementId}", adminPage.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Explain with AI", adminPage.Html, StringComparison.Ordinal);

        // The widget on the dashboard shows the card too.
        Assert.Equal(HttpStatusCode.OK, dashboard.Status);
        Assert.Contains(AgreementName, dashboard.Html, StringComparison.Ordinal);

        // A person who sees agreements but not the professional services money sees the card without the loss, and without the
        // explanation drafted from it.
        Assert.Equal(HttpStatusCode.OK, viewerPage.Status);
        Assert.Contains(AgreementName, viewerPage.Html, StringComparison.Ordinal);
        Assert.Contains("and has no renewal.", viewerPage.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("It lost", viewerPage.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("loses money", viewerPage.Html, StringComparison.Ordinal);

        // A person who sees the KPIs but no agreement doesn't see the agreement's card; one who sees no KPI, no page.
        Assert.Equal(HttpStatusCode.OK, plannerPage.Status);
        Assert.DoesNotContain(AgreementName, plannerPage.Html, StringComparison.Ordinal);
        Assert.NotEqual(HttpStatusCode.OK, nobodyPage.Status);

        // Act: a manager who doesn't see the loss, and a manager who sees the whole card.
        using var partManager = await _host.CreateClientAsync(tenant, "insight-part-manager");
        using var manager = await _host.CreateClientAsync(tenant, "insight-manager");
        var partManagerPage = await GetAsync(partManager, "Admin/professional-services/insights");
        var managerPage = await GetAsync(manager, "Admin/professional-services/insights");
        var cardId = (await CardAsync(tenant, agreementId)).ItemId;
        var (action, fields) = TestForm.Read(managerPage.Html, $"/professional-services/insights/{cardId}/handle");

        // Assert: only the second has the buttons.
        Assert.Contains(AgreementName, partManagerPage.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Mark handled", viewerPage.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Mark handled", partManagerPage.Html, StringComparison.Ordinal);
        Assert.Contains("Mark handled", managerPage.Html, StringComparison.Ordinal);

        // Act: the other two post the button's form with a valid token of their own.
        foreach (var verb in new[] { "/handle", "/dismiss" })
        {
            foreach (var (session, page) in new[] { (viewer, viewerPage), (partManager, partManagerPage) })
            {
                var (_, token) = TestForm.Read(page.Html, "/professional-services/insights");
                var refused = await PostAsync(session, action.Replace("/handle", verb, StringComparison.Ordinal), token);

                // Assert: refused for the person, not for the form (400); a view permission changes nothing, nor does managing a card seen in part.
                Assert.NotEqual(HttpStatusCode.BadRequest, refused);
                Assert.Equal(ProfessionalServicesInsightStatus.Open, (await CardAsync(tenant, agreementId)).Status);
            }
        }

        // Act: the manager marks the card handled.
        var handled = await PostAsync(manager, action, fields);

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, handled);
        Assert.Equal(ProfessionalServicesInsightStatus.Handled, (await CardAsync(tenant, agreementId)).Status);
        Assert.DoesNotContain(AgreementName, (await GetAsync(admin, "Admin/professional-services/insights")).Html, StringComparison.Ordinal);
        Assert.Contains(AgreementName, (await GetAsync(admin, "Admin/professional-services/insights?Options.Status=Handled")).Html, StringComparison.Ordinal);

        // Act: neither the planner, who may not see the card, nor the viewer opens it again, even with a valid form token
        // of their own.
        foreach (var (session, page) in new[] { (planner, plannerPage), (viewer, viewerPage) })
        {
            var (_, token) = TestForm.Read(page.Html, "/professional-services/insights");
            await PostAsync(session, action.Replace("/handle", "/reopen", StringComparison.Ordinal), token);
        }

        // Assert
        Assert.Equal(ProfessionalServicesInsightStatus.Handled, (await CardAsync(tenant, agreementId)).Status);
    }

    [Fact]
    public async Task AcceptedExplanation_ChangesTheSharedCard_SoItNeedsTheRightToManageIt()
    {
        // Arrange: a card with a reason about money, and a draft that explains it.
        var tenant = await _host.CreateTenantAsync();
        var (today, agreementId) = await SeedAsync(tenant);

        await RunAsync(tenant, today);
        await _host.InTenantAsync(tenant, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var insight = await CardAsync(services, agreementId);

            insight.Reasons.Add(new ProfessionalServicesInsightReason { Code = ProfessionalServicesInsightReasons.NegativeMargin, Severity = ProfessionalServicesInsightSeverity.High, Financial = true, Amount = -250m, Currency = "USD", Days = 90 });
            await session.SaveAsync(insight, collection: ProfessionalServicesAnalyticsConstants.CollectionName);
            await session.SaveChangesAsync();
        });
        var cardId = (await CardAsync(tenant, agreementId)).ItemId;
        var draft = new AISuggestion
        {
            ItemId = "draft-1",
            Subject = new RecordRef(ProfessionalServicesInsightExplanationKind.SubjectKindName, cardId),
            Text = "It ends soon.",
            Result = new JsonObject { ["explanation"] = "It ends soon." },
        };
        string[] sees = [ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials.Name, AgreementsPermissions.ViewAgreements.Name];
        string[] manages = [ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights.Name, AgreementsPermissions.ViewAgreements.Name];

        // Act: AI Suggestions needs a model, which the tenant hasn't, so the kind is asked itself.
        async Task<(bool Asked, bool Accepted, bool Undone, string Explanation)> TryAsync(params string[] permissions)
        {
            var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "someone"), .. permissions.Select(name => new Claim(Permission.ClaimType, name))], "Test"));
            var (asked, accepted) = await _host.InTenantAsync(tenant, async services =>
            {
                var kind = Kind(services);
                var may = await kind.CanSuggestAsync(new AISuggestionContext { SubjectId = cardId, User = user }, TestContext.Current.CancellationToken);
                var result = await kind.AcceptAsync(draft, user, null, TestContext.Current.CancellationToken);

                await services.GetRequiredService<ISession>().SaveChangesAsync();

                return (may, result.Succeeded);
            });
            var explanation = (await CardAsync(tenant, agreementId)).Explanation;
            var undone = await _host.InTenantAsync(tenant, async services => await Kind(services).UndoAsync(draft, user, TestContext.Current.CancellationToken) is null);

            return (asked, accepted, undone, explanation);
        }

        var viewer = await TryAsync(sees);
        var partManager = await TryAsync([ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics.Name, .. manages]);
        var manager = await TryAsync([.. sees, .. manages]);

        // Assert
        Assert.Equal((false, false, false, null), viewer);
        Assert.Equal((false, false, false, null), partManager);
        Assert.Equal((true, true, true, "It ends soon."), manager);
    }

    private static ProfessionalServicesInsightExplanationKind Kind(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<ProfessionalServicesInsightExplanationKind>(services, new NoSuggestions());

    private static async Task<(HttpStatusCode Status, string Html)> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<HttpStatusCode> PostAsync(HttpClient client, string action, IEnumerable<KeyValuePair<string, string>> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        using var response = await client.PostAsync(action, content, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    // Runs the detection on a day, with a data set that can't be read if one is named, and returns how many cards are open.
    private Task<int> RunAsync(TestTenant tenant, DateOnly asOf, string unreadableDataSet = null)
        => _host.InTenantAsync(tenant, async services =>
        {
            var insights = unreadableDataSet is null
                ? services.GetRequiredService<ProfessionalServicesInsightService>()
                : ActivatorUtilities.CreateInstance<ProfessionalServicesInsightService>(services, ActivatorUtilities.CreateInstance<ProfessionalServicesKpiDataLoader>(services, new FailingDataSourceManager(services.GetRequiredService<IDataSourceManager>(), unreadableDataSet)));
            var open = await insights.RunAsync(asOf, TestContext.Current.CancellationToken);

            Assert.NotNull(open);

            return open.Value;
        });

    private Task<ProfessionalServicesInsight> CardAsync(TestTenant tenant, string agreementId)
        => _host.InTenantAsync(tenant, services => CardAsync(services, agreementId));

    private static async Task<ProfessionalServicesInsight> CardAsync(IServiceProvider services, string agreementId)
        => (await services.GetRequiredService<ProfessionalServicesInsightService>().GetLatestAsync(null, ProfessionalServicesInsightKind.AtRiskAgreement, TestContext.Current.CancellationToken))
            .Concat(await services.GetRequiredService<ProfessionalServicesInsightService>().GetLatestAsync(ProfessionalServicesInsightStatus.Cleared, ProfessionalServicesInsightKind.AtRiskAgreement, TestContext.Current.CancellationToken))
            .SingleOrDefault(insight => insight.SubjectId == agreementId);

    // An account with an active agreement whose last day is 20 days from today, and no renewal.
    private async Task<(DateOnly Today, string AgreementId)> SeedAsync(TestTenant tenant)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var today = await _host.InTenantAsync(tenant, services => Task.FromResult(DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow)));
        var agreementId = await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);
            account.DisplayText = "Insight account";
            await contentManager.CreateAsync(account, VersionOptions.Published);

            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: cancellationToken);
            agreement.Name = AgreementName;
            agreement.AccountId = account.ContentItemId;
            agreement.Kind = AgreementKinds.RecurringService;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.StartDate = today.AddDays(-60);
            agreement.EndDate = today.AddDays(20);
            agreement.Additions = [new AgreementAddition { Id = "a", Description = "Seats", Quantity = 5, UnitPrice = 100m }];
            await manager.CreateAsync(agreement, cancellationToken);

            return agreement.ItemId;
        });

        var activated = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreementId, AgreementAction.Activate, cancellationToken));

        Assert.True(activated.Succeeded, string.Join(" ", activated.Errors));

        return (today, agreementId);
    }

    private async Task UserAsync(TestTenant tenant, string userName, Role role)
    {
        // A new role is stored in its own scope first, so the user's scope finds it.
        if (role?.RoleClaims.Count > 0)
        {
            await _host.InTenantAsync(tenant, async services => Assert.True((await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(role)).Succeeded));
        }

        await _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = userName, Email = $"{userName}@example.com", EmailConfirmed = true }, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            if (role is not null)
            {
                Assert.True((await users.AddToRoleAsync(await users.FindByNameAsync(userName), role.RoleName)).Succeeded);
            }
        });
    }

    // AI Suggestions without a model: accepting and undoing a draft ask nothing of it.
    private sealed class NoSuggestions : IAISuggestionService
    {
        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<AISuggestionResult> SuggestAsync(AISuggestionRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<AISuggestion> FindAsync(string suggestionId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<AISuggestionResult> DecideAsync(string suggestionId, AISuggestionDecision decision, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    // The tenant's data sources, with one data set that can't be read.
    private sealed class FailingDataSourceManager : IDataSourceManager
    {
        private readonly IDataSourceManager _inner;
        private readonly string _dataSet;

        public FailingDataSourceManager(IDataSourceManager inner, string dataSet)
        {
            _inner = inner;
            _dataSet = dataSet;
        }

        public IReadOnlyList<DataSourceDescriptor> GetDataSources()
            => _inner.GetDataSources();

        public DataSourceDescriptor GetDescriptor(string name)
            => _inner.GetDescriptor(name);

        public IDataSource GetDataSource(string name)
            => _inner.GetDataSource(name) is { } dataSource ? new FailingDataSource(dataSource, _dataSet) : null;
    }

    private sealed class FailingDataSource : IDataSource
    {
        private readonly IDataSource _inner;
        private readonly string _dataSet;

        public FailingDataSource(IDataSource inner, string dataSet)
        {
            _inner = inner;
            _dataSet = dataSet;
        }

        public static string Name => "Failing";

        public static LocalizationSource DisplayName => LocalizationSource.Create<FailingDataSource>("Failing");

        public static LocalizationSource Description => LocalizationSource.Create<FailingDataSource>("Fails to read one data set.");

        public Task<IReadOnlyList<DataSetDescriptor>> GetDataSetsAsync(DataSourceContext context, CancellationToken cancellationToken = default)
            => _inner.GetDataSetsAsync(context, cancellationToken);

        public Task<DataSetSchema> GetSchemaAsync(string dataSet, DataSourceContext context, CancellationToken cancellationToken = default)
            => _inner.GetSchemaAsync(dataSet, context, cancellationToken);

        public IAsyncEnumerable<DataBatch> ReadAsync(DataSourceQuery query, CancellationToken cancellationToken = default)
            => string.Equals(query.DataSet, _dataSet, StringComparison.Ordinal)
                ? throw new InvalidOperationException("The store is down.")
                : _inner.ReadAsync(query, cancellationToken);
    }
}
