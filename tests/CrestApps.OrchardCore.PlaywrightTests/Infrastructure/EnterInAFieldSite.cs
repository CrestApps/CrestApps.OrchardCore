using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.MailingLists.Mailchimp;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Plaid;
using CrestApps.OrchardCore.Plaid.Models;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Services;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Secrets;
using OrchardCore.Settings;
using OrchardCore.Themes.Services;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// A tenant with one page of each kind whose first submit button was not Save: editors with a button of their own in a
/// card, and decisions with a note. Mailchimp and Plaid are answered by the test, so nothing leaves it.
/// </summary>
public sealed class EnterInAFieldSite : IAsyncLifetime
{
    private const string FrontTheme = "CrestApps.OrchardCore.CrestAppsTheme";
    private const string PreparerId = "journey-preparer";

    private readonly SiteFixture _site;

    private TestTenant _tenant;

    /// <summary>
    /// Initializes a new instance of the <see cref="EnterInAFieldSite"/> class.
    /// </summary>
    /// <param name="site">The shared fixture, for its host and its browser.</param>
    public EnterInAFieldSite(SiteFixture site)
    {
        _site = site;
    }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        if (_site.Host is null)
        {
            return;
        }

        _tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            WebhooksConstants.Feature.Webhooks,
            PayrollConstants.Features.Garnishments,
            "CrestApps.OrchardCore.Banking.Checks",
            WorkforceConstants.Features.TimeOff,
            "CrestApps.OrchardCore.Accounts.B2B",
            MailchimpConstants.Features.Mailchimp,
            PlaidConstants.Features.Plaid,
            FrontTheme);

        await InTenantAsync(async services =>
        {
            await services.GetRequiredService<ISiteThemeService>().SetSiteThemeAsync(FrontTheme);

            var secrets = services.GetRequiredService<ISecretManager>();
            await secrets.SaveSecretAsync(MailchimpConstants.DefaultSecretName, new TextSecret { Text = "journey-secret" });
            await secrets.SaveSecretAsync(PlaidConstants.DefaultSecretName, new TextSecret { Text = "journey-secret" });
        });
        await SaveProviderSettingsAsync();
    }

    /// <summary>
    /// Opens a page of the tenant, signed in. Skips the calling test when there is no browser or no hosted site.
    /// </summary>
    /// <param name="viewportName">The name of the viewport.</param>
    /// <param name="userName">The user, by default the administrator.</param>
    /// <returns>The page.</returns>
    public async Task<SitePage> OpenAsync(string viewportName, string userName = TestSiteLogin.UserName)
    {
        if (_tenant is null)
        {
            Assert.Skip(_site.SkipReason ?? "The test sets up a tenant on the hosted site.");
        }

        var page = await _site.OpenAsync(_tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(userName, TestSiteLogin.Password);

        return page;
    }

    /// <summary>
    /// Runs something with the services of the tenant.
    /// </summary>
    /// <param name="operation">What to run.</param>
    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => _site.Host.InTenantAsync(_tenant.Name, operation);

    /// <summary>
    /// Runs something with the services of the tenant.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="operation">What to run.</param>
    /// <returns>The result.</returns>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _site.Host.InTenantAsync(_tenant.Name, operation);

    /// <summary>
    /// Puts back the Mailchimp and Plaid settings the journeys start from.
    /// </summary>
    public Task SaveProviderSettingsAsync()
        => InTenantAsync(async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var settings = await siteService.LoadSiteSettingsAsync();

            settings.Put(new MailchimpSettings { SecretName = MailchimpConstants.DefaultSecretName, ServerPrefix = "us21" });
            settings.Put(new PlaidSettings { ClientId = "contoso", SecretName = PlaidConstants.DefaultSecretName });
            await siteService.UpdateSiteSettingsAsync(settings);
        });

    /// <summary>
    /// Adds a webhook.
    /// </summary>
    /// <returns>Its id.</returns>
    public Task<string> AddWebhookAsync()
        => InTenantAsync(async services => (await services.GetRequiredService<WebhookSubscriptionCommands>().CreateAsync(new WebhookSubscriptionInput
        {
            Name = "Warehouse",
            Url = "https://hooks.example.com/orders",
            AllEvents = true,
        })).ItemId);

    /// <summary>
    /// Adds a mailing list whose members are kept in a Mailchimp audience.
    /// </summary>
    /// <param name="name">The technical name.</param>
    /// <returns>Its id.</returns>
    public Task<string> AddMailchimpListAsync(string name)
        => InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<IMailingListManager>();
            var list = await manager.NewAsync();

            list.Name = name;
            list.DisplayText = "Newsletter";
            list.ProviderName = MailchimpConstants.ProviderName;
            list.Put(new MailchimpListSettings { AudienceId = JourneyProviders.AudienceId });
            await manager.CreateAsync(list);

            return list.ItemId;
        });

    /// <summary>
    /// Adds an employee with a pay profile, a pay run that waits for approval, and a garnishment whose last payment failed.
    /// </summary>
    /// <returns>The ids of the pay profile, the pay run and the garnishment.</returns>
    public Task<(string ProfileId, string RunId, string GarnishmentId)> AddPayrollAsync()
        => InTenantAsync(async services =>
        {
            var account = new BankAccount { ItemId = NewId(), Name = "Operating account", HolderName = "Contoso", Kind = BankAccountKind.Checking, Country = "US", Currency = "USD", RoutingNumber = "021000021", AccountNumberLastFour = "6789", Status = BankAccountStatus.Verified };
            await services.GetRequiredService<IBankAccountManager>().CreateAsync(account);

            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.NewAsync();
            employer.Name = "Contoso";
            employer.Currency = "USD";
            employer.FundingBankAccountId = account.ItemId;
            await employers.CreateAsync(employer);

            var schedules = services.GetRequiredService<IPayScheduleManager>();
            var schedule = await schedules.NewAsync();
            schedule.Name = "Every two weeks";
            await schedules.CreateAsync(schedule);

            var staff = services.GetRequiredService<IStaffMemberManager>();
            var employee = await staff.NewAsync();
            employee.DisplayName = "Lee Park";
            await staff.CreateAsync(employee);

            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = await profiles.NewAsync();
            profile.StaffMemberId = employee.ItemId;
            profile.EmployerId = employer.ItemId;
            profile.PayScheduleId = schedule.ItemId;
            profile.LegalName = "Lee Park";
            await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, "900-12-3456");
            await profiles.CreateAsync(profile);

            var runId = await AddPayRunAsync(services, employer, schedule);
            var statement = new PayStatement { ItemId = NewId(), Number = "S-1", RunId = runId, ProfileId = profile.ItemId, StaffMemberId = employee.ItemId, EmployerId = employer.ItemId, PayDate = new DateOnly(2026, 11, 6), Currency = "USD", Gross = 1600m, Net = 1500m, Status = PayStatementStatus.Final };
            await services.GetRequiredService<PayStatementStore>().CreateAsync(statement);

            var garnishments = services.GetRequiredService<IGarnishmentOrderManager>();
            var garnishment = await garnishments.NewAsync();
            garnishment.EmployerId = employer.ItemId;
            garnishment.ProfileId = profile.ItemId;
            garnishment.StaffMemberId = employee.ItemId;
            garnishment.Type = GarnishmentType.Support;
            garnishment.CaseNumber = "CS-118";
            garnishment.PayCodeId = (await services.GetRequiredService<IPayCodeManager>().GetAllAsync()).First(code => code.Code == "GARN").ItemId;
            garnishment.Amount = 150m;
            garnishment.Withheld = 150m;
            garnishment.ReceivedDate = new DateOnly(2026, 10, 1);
            garnishment.StartDate = new DateOnly(2026, 10, 15);
            garnishment.PayeeName = "State disbursement unit";
            garnishment.PayeeAddress = new Address { AddressLine1 = "100 Main Street", City = "Austin", Region = "TX", PostalCode = "78701", Country = "US" };
            garnishment.PaymentMethod = GarnishmentPaymentMethod.Check;
            garnishment.Remittances = [new GarnishmentRemittance { StatementId = statement.ItemId, StatementNumber = "S-1", PayDate = statement.PayDate, Amount = 150m, Method = GarnishmentPaymentMethod.Check, Problem = "The payment could not be made." }];
            await garnishments.CreateAsync(garnishment);

            return (profile.ItemId, runId, garnishment.ItemId);
        });

    /// <summary>
    /// Adds time off that waits for a decision.
    /// </summary>
    /// <returns>The id of the request.</returns>
    public async Task<string> AddTimeOffRequestAsync()
    {
        var name = $"Reception {NewId()[..6]}";
        var (workerId, typeId, policyId) = await InTenantAsync(async services =>
        {
            var teams = services.GetRequiredService<ITeamManager>();
            var team = await teams.NewAsync();
            team.Name = name;
            team.TimeZoneId = "America/New_York";
            await teams.CreateAsync(team);

            var staff = services.GetRequiredService<IStaffMemberManager>();
            var worker = await staff.NewAsync();
            worker.DisplayName = "Sam Ortiz";
            worker.PrimaryTeamId = team.ItemId;
            worker.TeamMemberships.Add(new TeamMembership { TeamId = team.ItemId, EffectiveFrom = new DateOnly(2026, 1, 1) });
            await staff.CreateAsync(worker);

            var types = services.GetRequiredService<ITimeOffTypeManager>();
            var type = await types.NewAsync();
            type.Name = $"Vacation {name}";
            await types.CreateAsync(type);

            var policies = services.GetRequiredService<ITimeOffPolicyManager>();
            var policy = await policies.NewAsync();
            policy.Name = type.Name;
            policy.TypeId = type.ItemId;
            policy.AccrualMethod = TimeOffAccrualMethod.None;
            policy.Assignments.Add(new TimeOffPolicyAssignment { TeamId = team.ItemId });
            await policies.CreateAsync(policy);

            return (worker.ItemId, type.ItemId, policy.ItemId);
        });

        await InTenantAsync(async services =>
        {
            var opened = await services.GetRequiredService<ITimeOffBalanceService>().AdjustAsync(new TimeOffAdjustment { WorkerId = workerId, PolicyId = policyId, Kind = TimeOffLedgerKind.Opening, Amount = 80m, EffectiveDate = new DateOnly(2026, 1, 1) }, "journey");

            Assert.True(opened.Succeeded, string.Join(" ", opened.Errors));
        });

        return await InTenantAsync(async services =>
        {
            var submitted = await services.GetRequiredService<ITimeOffRequestService>().SubmitAsync(new TimeOffRequestInput { WorkerId = workerId, TypeId = typeId, StartDate = new DateOnly(2027, 2, 1), EndDate = new DateOnly(2027, 2, 3) }, "journey");

            Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

            return submitted.Value.ItemId;
        });
    }

    /// <summary>
    /// Adds a business account whose administrator has an order to approve.
    /// </summary>
    /// <param name="userName">The name of the administrator of the account, a new user.</param>
    /// <returns>The id of the order.</returns>
    public Task<string> AddOrderToApproveAsync(string userName)
        => InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var userId = await OrchardTestHost.CreateUserAsync(services, userName);
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);

            account.DisplayText = "Contoso Ltd";
            account.Alter<B2BAccountPart>(part => part.Enabled = true);
            account.Alter<AccountMembersPart>(part => part.Members = [new AccountMember { UserId = userId, UserName = userName, Email = $"{userName}@example.com", Role = AccountMemberRole.Admin }]);
            await contentManager.CreateAsync(account, VersionOptions.Published);

            var order = new Order
            {
                ItemId = NewId(),
                OrderNumber = "SO-10042",
                Currency = "USD",
                UserId = "journey-buyer",
                AccountId = account.ContentItemId,
                Status = OrderStatus.AwaitingPayment,
                CustomerName = "Alex Rivera",
                Subtotal = 2400m,
                Total = 2400m,
                CreatedUtc = new DateTime(2026, 12, 1, 17, 0, 0, DateTimeKind.Utc),
                ModifiedUtc = new DateTime(2026, 12, 1, 17, 0, 0, DateTimeKind.Utc),
                Lines = [new OrderLine { LineId = "1", Title = "Standing desk", Quantity = 4, UnitPrice = 600m }],
                Approval = new OrderApproval { Status = OrderApprovalStatus.Pending, RequestedBy = "Alex Rivera", RequestedUtc = new DateTime(2026, 12, 1, 17, 0, 0, DateTimeKind.Utc), Reason = "Over the order limit", Amount = 2400m, Currency = "USD" },
            };
            await services.GetRequiredService<IOrderStore>().CreateAsync(order);

            return order.ItemId;
        });

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    private static async Task<string> AddPayRunAsync(IServiceProvider services, Employer employer, PaySchedule schedule)
    {
        var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
        var policy = await policies.FindByNameAsync(PayrollConstants.PayRunApprovalPolicy);

        if (policy is null)
        {
            policy = await policies.NewAsync();
            policy.Name = PayrollConstants.PayRunApprovalPolicy;
            policy.Title = "Pay run approval";
            policy.Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = PayrollPermissions.ApprovePayRuns.Name }];
            policy.RequiredApprovals = 1;
            await policies.CreateAsync(policy);
        }

        var runs = services.GetRequiredService<IPayRunManager>();
        var run = await runs.NewAsync();
        run.EmployerId = employer.ItemId;
        run.PayScheduleId = schedule.ItemId;
        run.Number = "1001";
        run.PeriodStart = new DateOnly(2026, 12, 7);
        run.PeriodEnd = new DateOnly(2026, 12, 20);
        run.PayDate = new DateOnly(2026, 12, 24);
        run.Status = PayRunStatus.PendingApproval;
        run.PreparedBy = "jordan";
        run.PreparedById = PreparerId;
        run.Version = "v1";

        var requests = services.GetRequiredService<IApprovalRequestManager>();
        var request = await requests.NewAsync();
        request.SubjectKind = PayrollConstants.PayRunSubjectKind;
        request.SubjectId = run.ItemId;
        request.SubjectVersion = run.Version;
        request.Title = "Pay run 1001";
        request.PolicyId = policy.ItemId;
        request.PolicyTitle = policy.Title;
        request.RequiredApprovals = 1;
        request.RequesterUserId = PreparerId;
        request.RequesterName = "jordan";
        request.Approvers = [.. policy.Approvers.Select(rule => rule.Clone())];
        await requests.CreateAsync(request);

        run.ApprovalRequestId = request.ItemId;
        await runs.CreateAsync(run);

        return run.ItemId;
    }

    private static string NewId()
        => Guid.NewGuid().ToString("n")[..26];
}
