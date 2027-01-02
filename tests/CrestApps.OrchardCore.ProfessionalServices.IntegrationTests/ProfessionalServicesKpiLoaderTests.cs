using System.Security.Claims;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ExchangeRates.Models;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The professional services KPIs from records stored through the blocks' own services on a tenant set up from the Professional Services recipe, read by the
/// real <see cref="ProfessionalServicesKpiDataLoader"/> through the published data sets: agreements in every status, a renewal, a line
/// whose quantity comes from the account's contacts, invoices and work in two currencies, a payment after the period,
/// items that are not billable, and capacity over a past period.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ProfessionalServicesKpiLoaderTests
{
    private const decimal EuroRate = 1.10m;

    private readonly ProfessionalServicesTestHost _host;

    public ProfessionalServicesKpiLoaderTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Kpis_FromStoredRecords_CountWhatBillsInOneCurrency()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var records = await SeedAsync(tenant);
        var today = records.Today;
        var period = new KpiPeriod(today.AddDays(-20), today);
        var pastPeriod = new KpiPeriod(today.AddDays(-20), today.AddDays(-1));

        // Act
        var data = await _host.InTenantAsync(tenant, async services =>
            await services.GetRequiredService<ProfessionalServicesKpiDataLoader>().LoadAsync(await AdminAsync(services), period, TimeZoneInfo.Utc, "USD", new KpiLoadOptions(period, Projects: true), TestContext.Current.CancellationToken));
        var calculator = new ProfessionalServicesKpiCalculator(data, TimeZoneInfo.Utc);
        var recurring = calculator.RecurringRevenue(period);
        var unbilled = calculator.UnbilledWip(today);
        var pastDso = calculator.Dso(pastPeriod, pastPeriod.End);
        var dsoToday = calculator.Dso(period, today);
        var utilization = calculator.Utilization(period);
        var billedToday = await OwedOnInvoicesOfAsync(tenant, today);

        // Assert: recurring revenue at the end is what bills today, in dollars: 10 x 75 + 3 contacts x 20, the renewal's
        // 200, and 100 euros at 1.10. The draft, the agreement waiting for a signature, the cancelled one and the version
        // the renewal replaced are not counted, and the renewal is neither new revenue nor churn.
        Assert.Equal(1120m, recurring.MrrAtEnd);
        Assert.Equal(1420m, recurring.MrrAtStart);
        Assert.Equal(0m, recurring.NewMrr);
        Assert.Equal(300m, recurring.ChurnedMrr);

        // Unbilled work is the approved items, the euro one at 1.10; the item waiting for review, the non-billable one
        // and the pound one with no rate are left out, and the pounds are reported.
        Assert.Equal(210m, unbilled.Total);
        Assert.Equal(2, unbilled.Items);
        Assert.Contains(calculator.Issues, issue => issue.Kind == KpiDataIssueKind.NoExchangeRate && issue.Currency == "GBP" && issue.DataSet == "BillingReviewItems");

        // The 1,000 euro invoice issued 15 days ago was still owed at the end of yesterday: it was paid today. What is owed
        // today is what Agreement Billing invoiced today, when A1 was activated.
        Assert.Equal(1100m, pastDso.Receivables);
        Assert.Equal(1100m, pastDso.CreditSales);
        Assert.True(billedToday >= 810m, $"Agreement Billing invoiced {billedToday} today.");
        Assert.Equal(billedToday, dsoToday.Receivables);

        // Every line Agreement Billing invoiced is counted, though it makes no billable item.
        var invoicedToday = data.Invoices.Where(invoice => invoice.IssueDate == today).SelectMany(invoice => invoice.Lines).ToList();
        Assert.NotEmpty(invoicedToday);
        Assert.Equal(billedToday, invoicedToday.Sum(line => line.Amount));

        // The profitability is the agreement's own, in dollars: the 1,000 euro item invoiced for it is revenue, beside
        // what Agreement Billing charged for the period.
        var managed = Assert.Single(data.AgreementEconomics, row => row.Agreement == records.ManagedServicesId);
        Assert.True(managed.Revenue >= 1100m, $"The agreement's revenue was {managed.Revenue}.");
        Assert.DoesNotContain(calculator.Issues, issue => issue.Kind is KpiDataIssueKind.NotPermitted or KpiDataIssueKind.NoProfitability);

        // Capacity covers the whole period, not the four weeks from today.
        var person = Assert.Single(utilization.Staff, row => row.Staff == records.TechnicianUserId);
        Assert.True(person.CapacityMinutes >= 10 * 480, $"Capacity over the period was {person.CapacityMinutes} minutes.");
    }

    [Fact]
    public async Task ServiceDeskKpis_CountAgentReplies_AndEverySurveySent()
    {
        // Arrange: two tickets solved with one agent reply (the requester's first message is a reply too) and one closed
        // without any; two requesters were asked for a rating and one answered.
        var tenant = await _host.CreateTenantAsync();
        await SolvedTicketAsync(tenant, "Password reset", agentReplies: 1, asked: true, score: 5);
        await SolvedTicketAsync(tenant, "Printer jam", agentReplies: 1, asked: false, score: null);
        await SolvedTicketAsync(tenant, "Closed as spam", agentReplies: 0, asked: true, score: null);
        var today = await _host.InTenantAsync(tenant, services => Task.FromResult(DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow)));
        var period = new KpiPeriod(today.AddDays(-20), today);

        // Act
        var data = await _host.InTenantAsync(tenant, async services =>
            await services.GetRequiredService<ProfessionalServicesKpiDataLoader>().LoadAsync(await AdminAsync(services), period, TimeZoneInfo.Utc, "USD", new KpiLoadOptions(period, Projects: false), TestContext.Current.CancellationToken));
        var calculator = new ProfessionalServicesKpiCalculator(data, TimeZoneInfo.Utc);
        var firstContact = calculator.FirstContactResolution(period);
        var csat = calculator.Csat(period);

        // Assert: two of three on first contact; one answer to two surveys.
        Assert.Equal((2, 3), ((int)firstContact.Numerator, (int)firstContact.Denominator));
        Assert.Equal((2, 1, 50m), (csat.SurveysSent, csat.Responses, csat.ResponseRatePercent));
    }

    // A ticket solved an hour ago, with the counts the ticket service would have kept.
    private Task SolvedTicketAsync(TestTenant tenant, string subject, int agentReplies, bool asked, int? score)
        => _host.InTenantAsync(tenant, async services =>
        {
            var tickets = services.GetRequiredService<ITicketService>();
            var created = await tickets.CreateAsync(new TicketCreateRequest { Subject = subject, Body = "It doesn't work." }, TestContext.Current.CancellationToken);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var now = services.GetRequiredService<IClock>().UtcNow;
            var edited = await tickets.EditAsync(created.Ticket.ContentItemId, ticket =>
            {
                ticket.Alter<TicketPart>(TicketsConstants.PartName, part =>
                {
                    part.StatusCategory = TicketStatusCategory.Solved;
                    part.SolvedUtc = now;
                    part.ReplyCount = 1 + agentReplies;
                    part.AgentReplyCount = agentReplies;
                    part.RatingRequestedUtc = asked ? now : null;
                    part.Satisfaction = score is { } given ? new TicketSatisfaction { Score = given, RatedUtc = now } : null;
                });

                return Task.FromResult(true);
            }, null, TestContext.Current.CancellationToken);

            Assert.True(edited.Succeeded, string.Join(" ", edited.Errors));
        });

    [Fact]
    public async Task Reports_NamePeopleAndAgreements_AndSayWhatIsLeftOut()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var records = await SeedAsync(tenant);

        // Act
        var (kpis, financial) = await _host.InTenantAsync(tenant, async services =>
        {
            var admin = await AdminAsync(services);
            var reports = services.GetRequiredService<IReportManager>();

            async Task<ReportDocument> RunAsync(string name)
            {
                var filter = new ReportFilter { ReportName = name };
                filter.SetDateRange(new ReportDateRange
                {
                    FromUtc = records.Today.AddDays(-20).ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc),
                    ToUtc = records.Today.AddDays(1).ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc),
                });

                return await reports.GetReport(name).RunAsync(new ReportContext(filter) { User = admin }, TestContext.Current.CancellationToken);
            }

            return (await RunAsync("professional-services-kpis"), await RunAsync("professional-services-financial-kpis"));
        });

        // Assert: people by name, agreements by name, not by ID.
        var people = Assert.Single(kpis.Sections, section => section.Title == "Utilization");
        var cells = people.Rows.Select(row => row.Cells[0]).ToList();
        Assert.DoesNotContain(records.TechnicianUserId, cells);
        Assert.Contains("kpi-tech", cells);

        var agreements = Assert.Single(financial.Sections, section => section.Title == "Agreement profitability");
        Assert.Single(agreements.Rows, row => row.Cells[0].Contains("Managed services A1", StringComparison.Ordinal));
        Assert.DoesNotContain(agreements.Rows, row => row.Cells[0].Contains(records.ManagedServicesId, StringComparison.Ordinal));

        // The entitlement balance is the agreement's own, in hours, with nothing used so far.
        var entitlements = Assert.Single(kpis.Sections, section => section.Title == "Entitlement consumption");
        var balance = Assert.Single(entitlements.Rows, row => row.Cells[0].Contains("Managed services A1", StringComparison.Ordinal));
        Assert.Equal(["Support hours", "10 hours", "0 hours"], balance.Cells.Skip(1).Take(3));

        // The pounds with no rate are said, first, on the financial report only.
        var issues = financial.Sections[0];
        Assert.Equal("Incomplete data", issues.Title);
        Assert.Contains(issues.Rows, row => row.Cells[1].Contains("GBP", StringComparison.Ordinal));
        Assert.DoesNotContain(kpis.Sections, section => section.Title == "Incomplete data");
    }

    private sealed record Seeded(DateOnly Today, string ManagedServicesId, string TechnicianUserId);

    private async Task<Seeded> SeedAsync(TestTenant tenant)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var today = await _host.InTenantAsync(tenant, services => Task.FromResult(DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow)));

        // Dollars are the base currency; a euro was 1.10 dollars from two months ago. Pounds have no rate.
        await _host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.Put(new ExchangeRateSettings { BaseCurrency = "USD", Currencies = ["EUR"] });

            // Agreement Billing dates its invoices by the site's day, and the KPIs here are read by UTC days.
            site.TimeZoneId = "UTC";
            await siteService.UpdateSiteSettingsAsync(site);

            var rates = services.GetRequiredService<IExchangeRateManager>();
            var rate = await rates.NewAsync(cancellationToken: cancellationToken);
            rate.Currency = "EUR";
            rate.BaseCurrency = "USD";
            rate.Rate = EuroRate;
            rate.Date = today.AddDays(-60);
            await rates.CreateAsync(rate, cancellationToken);
        });

        var technicianUserId = await UserAsync(tenant, "kpi-tech");
        var contacts = new List<string>();

        foreach (var name in new[] { "kpi-contact-1", "kpi-contact-2", "kpi-contact-3" })
        {
            contacts.Add(await UserAsync(tenant, name));
        }

        var accountId = await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);
            account.DisplayText = "Contoso";
            account.Alter<AccountMembersPart>(part => part.Members = [.. contacts.Select((userId, index) => new AccountMember { UserId = userId, UserName = $"kpi-contact-{index + 1}", Role = AccountMemberRole.Member })]);
            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

        // A technician contracted for 40 hours a week.
        await _host.InTenantAsync(tenant, async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var member = await staff.NewAsync(cancellationToken: cancellationToken);
            member.DisplayName = "KPI Technician";
            member.UserId = technicianUserId;
            member.TimeZoneId = "UTC";
            member.ContractedHoursPerWeek = 40;
            member.Status = StaffStatus.Active;
            await staff.CreateAsync(member, cancellationToken);
        });

        // A1: active, 10 workstations at 75 and a line per contact of the account at 20 (3 contacts). It began recently
        // enough for Agreement Billing to invoice it from its start; the others began longer ago, and are billed from today.
        var managed = await AgreementAsync(tenant, "Managed services A1", accountId, "USD", today.AddDays(-25), null,
            new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m },
            new AgreementAddition { Id = "users", Description = "Users", Quantity = 0, QuantitySource = "AccountContacts", UnitPrice = 20m });
        await ApplyAsync(tenant, managed, AgreementAction.Activate);

        // A2: a draft, and A3: waiting for a signature. Neither bills.
        await AgreementAsync(tenant, "Draft A2", accountId, "USD", today.AddDays(-60), null, new AgreementAddition { Id = "a", Description = "Seats", Quantity = 5, UnitPrice = 100m });
        var pending = await AgreementAsync(tenant, "Pending A3", accountId, "USD", today.AddDays(-60), null, new AgreementAddition { Id = "a", Description = "Seats", Quantity = 4, UnitPrice = 100m });
        await ApplyAsync(tenant, pending, AgreementAction.SendForSignature);

        // A4: active, cancelled today.
        var cancelled = await AgreementAsync(tenant, "Cancelled A4", accountId, "USD", today.AddDays(-60), null, new AgreementAddition { Id = "a", Description = "Backup", Quantity = 1, UnitPrice = 300m });
        await ApplyAsync(tenant, cancelled, AgreementAction.Activate);
        await ApplyAsync(tenant, cancelled, AgreementAction.Cancel);

        // A5: ended ten days ago and was renewed, at the same price.
        var renewed = await AgreementAsync(tenant, "Renewed A5", accountId, "USD", today.AddDays(-200), today.AddDays(-10), new AgreementAddition { Id = "a", Description = "Firewall", Quantity = 1, UnitPrice = 200m });
        await ApplyAsync(tenant, renewed, AgreementAction.Activate);
        var renewal = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(renewed, 0, cancellationToken));
        Assert.True(renewal.Succeeded, string.Join(" ", renewal.Errors));

        // A6: active, in euros.
        var euros = await AgreementAsync(tenant, "Euro A6", accountId, "EUR", today.AddDays(-60), null, new AgreementAddition { Id = "a", Description = "Hosting", Quantity = 1, UnitPrice = 100m });
        await ApplyAsync(tenant, euros, AgreementAction.Activate);

        // A 1,000 euro item of A1, invoiced 15 days ago and paid today.
        var party = new PartyRef(PartyKinds.Account, accountId);
        var invoiced = await ItemAsync(tenant, party, "EUR", 1000m, today.AddDays(-16), managed);
        await ReviewAsync(tenant, approve: [invoiced]);
        await InvoiceAndPayAsync(tenant, invoiced, today.AddDays(-15), 1000m);

        // Work not yet invoiced: approved in dollars, euros and pounds (no rate), one waiting for review and one not billable.
        var approvedDollars = await ItemAsync(tenant, party, "USD", 100m, today.AddDays(-5), null);
        var approvedEuros = await ItemAsync(tenant, party, "EUR", 100m, today.AddDays(-5), null);
        var approvedPounds = await ItemAsync(tenant, party, "GBP", 50m, today.AddDays(-5), null);
        await ItemAsync(tenant, party, "USD", 300m, today.AddDays(-5), null);
        var notBillable = await ItemAsync(tenant, party, "USD", 500m, today.AddDays(-5), null);
        await ReviewAsync(tenant, approve: [approvedDollars, approvedEuros, approvedPounds], nonBillable: [notBillable]);

        return new Seeded(today, managed, technicianUserId);
    }

    // What is still owed on the invoices issued on a day, in dollars.
    private Task<decimal> OwedOnInvoicesOfAsync(TestTenant tenant, DateOnly day)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IInvoiceManager>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(invoice => invoice.Status == InvoiceStatus.Open && invoice.IssueDate == day)
            .Sum(invoice => invoice.AmountDue * (invoice.Currency == "EUR" ? EuroRate : 1m)));

    private Task<string> UserAsync(TestTenant tenant, string userName)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = userName, Email = $"{userName}@example.com", EmailConfirmed = true }, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            return ((User)await users.FindByNameAsync(userName)).UserId;
        });

    private Task<string> AgreementAsync(TestTenant tenant, string name, string accountId, string currency, DateOnly start, DateOnly? end, params AgreementAddition[] lines)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            agreement.Name = name;
            agreement.AccountId = accountId;
            agreement.Kind = AgreementKinds.RecurringService;
            agreement.Currency = currency;
            agreement.TimeZoneId = "UTC";
            agreement.StartDate = start;
            agreement.EndDate = end;
            agreement.Additions = [.. lines];
            agreement.Entitlements = [new AgreementEntitlement { Id = "hours", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

    private async Task ApplyAsync(TestTenant tenant, string agreementId, AgreementAction action)
    {
        var result = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreementId, action, TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded, $"{action}: {string.Join(" ", result.Errors)}");
    }

    private Task<string> ItemAsync(TestTenant tenant, PartyRef party, string currency, decimal amount, DateOnly date, string agreementId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IBillableItemManager>();
            var item = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            item.Party = party;
            item.PartyName = "Contoso";
            item.Kind = DocumentLineKind.Service;
            item.Date = date;
            item.Description = $"Work in {currency}";
            item.Quantity = 1;
            item.UnitCost = amount;
            item.Currency = currency;
            item.AgreementId = agreementId;
            await manager.CreateAsync(item, TestContext.Current.CancellationToken);

            return item.ItemId;
        });

    private async Task ReviewAsync(TestTenant tenant, IEnumerable<string> approve, IEnumerable<string> nonBillable = null)
    {
        var reviewer = new BillingReviewer("reviewer", "Reviewer");
        var approved = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IBillingReviewService>().ApproveAsync(approve, reviewer, TestContext.Current.CancellationToken));

        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));

        if (nonBillable is not null)
        {
            var marked = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IBillingReviewService>().MarkNonBillableAsync(nonBillable, "Warranty work", reviewer, TestContext.Current.CancellationToken));

            Assert.True(marked.Succeeded, string.Join(" ", marked.Errors));
        }
    }

    // Posts the item to a draft invoice, issues it on the day given (at that day's rate) and records a payment today.
    private async Task InvoiceAndPayAsync(TestTenant tenant, string itemId, DateOnly issueDate, decimal paid)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var posted = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IBillingReviewService>().PostAsync(new BillingPostRequest { CutOffDate = issueDate, ItemIds = [itemId] }, cancellationToken));
        var invoiceId = Assert.Single(posted.Invoices).InvoiceId;

        await _host.InTenantAsync(tenant, async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var invoice = await invoices.FindByIdAsync(invoiceId, cancellationToken);
            invoice.IssueDate = issueDate;
            await invoices.UpdateAsync(invoice, null, cancellationToken);
        });

        var issued = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IInvoiceCommandService>().IssueAsync(invoiceId, cancellationToken));
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        Assert.Equal(EuroRate, issued.Invoice.ExchangeRate);

        var payment = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITransactionCommandService>().RecordPaymentAsync(issued.Invoice.TransactionId, new TransactionPaymentRequest { Amount = paid }, cancellationToken));
        Assert.True(payment.Succeeded, string.Join(" ", payment.Errors));
    }

    private static async Task<ClaimsPrincipal> AdminAsync(IServiceProvider services)
    {
        var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(TestSiteLogin.UserName);

        return await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
    }
}
