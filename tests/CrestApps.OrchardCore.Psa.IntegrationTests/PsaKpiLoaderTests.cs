using System.Security.Claims;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Billing;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ExchangeRates.Models;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Psa.Analytics.Kpis;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The PSA KPIs from records stored through the blocks' own services on a tenant set up from the Psa recipe, read by the
/// real <see cref="PsaKpiDataLoader"/> through the published data sets: agreements in every status, a renewal, a line
/// whose quantity comes from the account's contacts, invoices and work in two currencies, a payment after the period,
/// items that are not billable, and capacity over a past period.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class PsaKpiLoaderTests
{
    private const decimal EuroRate = 1.10m;

    private readonly PsaTestHost _host;

    public PsaKpiLoaderTests(PsaTestHost host)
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
        var calculator = await _host.InTenantAsync(tenant, async services =>
        {
            var data = await services.GetRequiredService<PsaKpiDataLoader>().LoadAsync(await AdminAsync(services), period, TimeZoneInfo.Utc, "USD", TestContext.Current.CancellationToken);

            return new PsaKpiCalculator(data, TimeZoneInfo.Utc);
        });
        var recurring = calculator.RecurringRevenue(period);
        var unbilled = calculator.UnbilledWip(today);
        var pastDso = calculator.Dso(pastPeriod, pastPeriod.End);
        var dsoToday = calculator.Dso(period, today);
        var utilization = calculator.Utilization(period);
        var renewedBills = await AgreementInvoicesAsync(tenant, records.RenewedId);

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

        // Renewing A5 makes Agreements Billing invoice what A5's plan had due within its term, and nothing before. The plan
        // began with the month A5 was activated in (this month), so this month is billed in advance, on its first day, when
        // it began on or before A5's last day; otherwise A5 bills nothing. That 200 dollar invoice is owed and not paid.
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var lastMonthOfA5 = 0m;

        if (monthStart <= records.RenewedEnd)
        {
            var invoice = Assert.Single(renewedBills);
            Assert.Equal(monthStart, invoice.IssueDate);
            Assert.Equal("USD", invoice.Currency);
            Assert.Equal(200m, invoice.AmountDue);
            lastMonthOfA5 = invoice.AmountDue;
        }
        else
        {
            Assert.Empty(renewedBills);
        }

        // The 1,000 euro invoice issued 15 days ago was still owed at the end of yesterday: it was paid today. A5's last
        // month, when it was billed, is owed on both days, and a sale of the past period when it was issued in it.
        Assert.Equal(1100m + lastMonthOfA5, pastDso.Receivables);
        Assert.Equal(1100m + (monthStart >= pastPeriod.Start ? lastMonthOfA5 : 0m), pastDso.CreditSales);
        Assert.Equal(lastMonthOfA5, dsoToday.Receivables);

        // Capacity covers the whole period, not the four weeks from today.
        var person = Assert.Single(utilization.Staff, row => row.Staff == records.TechnicianUserId);
        Assert.True(person.CapacityMinutes >= 10 * 480, $"Capacity over the period was {person.CapacityMinutes} minutes.");
    }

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

            return (await RunAsync("psa-kpis"), await RunAsync("psa-financial-kpis"));
        });

        // Assert: people by name, agreements by name, not by ID.
        var people = Assert.Single(kpis.Sections, section => section.Title == "Utilization");
        var cells = people.Rows.Select(row => row.Cells[0]).ToList();
        Assert.DoesNotContain(records.TechnicianUserId, cells);
        Assert.Contains("kpi-tech", cells);

        var agreements = Assert.Single(financial.Sections, section => section.Title == "Agreement profitability");
        var agreement = Assert.Single(agreements.Rows);
        Assert.Contains("Managed services A1", agreement.Cells[0], StringComparison.Ordinal);
        Assert.DoesNotContain(records.ManagedServicesId, agreement.Cells[0], StringComparison.Ordinal);

        // The pounds with no rate are said, first, on the financial report only.
        var issues = financial.Sections[0];
        Assert.Equal("Incomplete data", issues.Title);
        Assert.Contains(issues.Rows, row => row.Cells[1].Contains("GBP", StringComparison.Ordinal));
        Assert.DoesNotContain(kpis.Sections, section => section.Title == "Incomplete data");
    }

    private sealed record Seeded(DateOnly Today, string ManagedServicesId, string TechnicianUserId, string RenewedId, DateOnly RenewedEnd);

    private async Task<Seeded> SeedAsync(PsaTenant tenant)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var today = await _host.InTenantAsync(tenant, services => Task.FromResult(DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow)));

        // Dollars are the base currency; a euro was 1.10 dollars from two months ago. Pounds have no rate.
        await _host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.Put(new ExchangeRateSettings { BaseCurrency = "USD", Currencies = ["EUR"] });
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

        // A1: active, 10 workstations at 75 and a line per contact of the account at 20 (3 contacts).
        var managed = await AgreementAsync(tenant, "Managed services A1", accountId, "USD", today.AddDays(-60), null,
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
        var renewedEnd = today.AddDays(-10);
        var renewed = await AgreementAsync(tenant, "Renewed A5", accountId, "USD", today.AddDays(-200), renewedEnd, new AgreementAddition { Id = "a", Description = "Firewall", Quantity = 1, UnitPrice = 200m });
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

        return new Seeded(today, managed, technicianUserId, renewed, renewedEnd);
    }

    // The invoices Agreements Billing made for an agreement's recurring lines.
    private Task<List<Invoice>> AgreementInvoicesAsync(PsaTenant tenant, string agreementId)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IInvoiceManager>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(invoice => invoice.Lines.Any(line => line.SourceType == AgreementBillingService.SourceType && (line.SourceId?.StartsWith(agreementId + ":", StringComparison.Ordinal) ?? false)))
            .ToList());

    private Task<string> UserAsync(PsaTenant tenant, string userName)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = userName, Email = $"{userName}@example.com", EmailConfirmed = true }, PsaTestHost.AdminPassword);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            return ((User)await users.FindByNameAsync(userName)).UserId;
        });

    private Task<string> AgreementAsync(PsaTenant tenant, string name, string accountId, string currency, DateOnly start, DateOnly? end, params AgreementAddition[] lines)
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
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

    private async Task ApplyAsync(PsaTenant tenant, string agreementId, AgreementAction action)
    {
        var result = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreementId, action, TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded, $"{action}: {string.Join(" ", result.Errors)}");
    }

    private Task<string> ItemAsync(PsaTenant tenant, PartyRef party, string currency, decimal amount, DateOnly date, string agreementId)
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

    private async Task ReviewAsync(PsaTenant tenant, IEnumerable<string> approve, IEnumerable<string> nonBillable = null)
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
    private async Task InvoiceAndPayAsync(PsaTenant tenant, string itemId, DateOnly issueDate, decimal paid)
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
        var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(PsaTestHost.AdminUserName);

        return await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
    }
}
