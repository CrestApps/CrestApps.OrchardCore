using System.Security.Claims;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Reports;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Reports;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Billing;
using CrestApps.OrchardCore.Invoicing.Reports;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Reports;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Reports;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Changes.Reports;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Approvals.Reports;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Architecture.Isolation;

/// <summary>
/// The professional services data sets (WP15-T01), one probe per data set. A data set whose record family is scoped
/// inside the account (desk, own, managed people, project) is an <see cref="IIsolationProbe"/>: each side's users see
/// only their side's rows; the agreements and invoices data sets are scoped to the accounts a member of staff looks
/// after. A data set of a family that only a tenant-wide permission opens (rates,
/// agreement types, billing review, everyone's expenses: finance, plan 16.2) is an
/// <see cref="IPermissionScopedProbe"/>: a user without the permission sees nothing, whatever account they belong to.
/// </summary>
internal static class ProfessionalServicesDataSetProbes
{
    /// <summary>
    /// The probes of the data sets scoped inside an account.
    /// </summary>
    public static IEnumerable<IIsolationProbe> Scoped()
    {
        yield return new DataSetProbe("Changes: changes data set", ChangesDataSet.DataSetName, ChangesDataSet.TicketIdField, Staff(TicketsChangesPermissions.ViewChanges), services =>
            new ChangesDataSet(Session(services), Authorization(services), new DefaultTicketAccessService(Authorization(services), IsolationProbesDesks.Create(), services), RecipeRoundTrip.Localizer<ChangesDataSet>()));

        yield return new DataSetProbe("Time approval: time entries data set", TimeEntriesDataSet.DataSetName, TimeEntriesDataSet.EntryIdField, Staff(TimeTrackerPermissions.TrackOwnTime), services =>
            new TimeEntriesDataSet(Session(services), Authorization(services), TimeApprovalAccess(services), Mock.Of<IStaffMemberManager>(), RecipeRoundTrip.Localizer<TimeEntriesDataSet>()));

        yield return new DataSetProbe("Time approval: compliance data set", TimeApprovalComplianceDataSet.DataSetName, TimeApprovalComplianceDataSet.ApprovalIdField, Staff(TimeTrackerPermissions.TrackOwnTime), services =>
            new TimeApprovalComplianceDataSet(Session(services), Authorization(services), TimeApprovalAccess(services), RecipeRoundTrip.Localizer<TimeApprovalComplianceDataSet>()));

        yield return new DataSetProbe("Expenses: expense reports data set", ExpenseReportsDataSet.DataSetName, ExpenseReportsDataSet.ReportIdField, Staff(ExpensesPermissions.SubmitExpenses), services =>
            new ExpenseReportsDataSet(Session(services), Authorization(services), new DefaultExpenseAccessService(Authorization(services)), RecipeRoundTrip.Localizer<ExpenseReportsDataSet>()));

        yield return new DataSetProbe("Projects: budget lines data set", ProjectBudgetLinesDataSet.DataSetName, "LineId", Staff(ProjectsPermissions.ViewProjectFinancials), services =>
            new ProjectBudgetLinesDataSet(Session(services), Authorization(services), ProjectAccess(services), RecipeRoundTrip.Localizer<ProjectBudgetLinesDataSet>()));

        yield return new DataSetProbe("Projects: budgets against actuals data set", ProjectBudgetsDataSet.DataSetName, ProjectsDataSet.ProjectIdField, Staff(ProjectsPermissions.ViewProjectFinancials), services =>
            new ProjectBudgetsDataSet(Session(services), Authorization(services), ProjectAccess(services), Mock.Of<IProjectBudgetService>(), RecipeRoundTrip.Localizer<ProjectBudgetsDataSet>()));

        // The agreements and invoices of the accounts a member of staff looks after (plan
        // 16.2). They moved here from the tenant-wide probes: the Professional Services Account Manager role now holds the narrow
        // permissions, so each side's account manager must see only their accounts' rows.
        yield return new DataSetProbe("Agreements: register data set", AgreementRegisterDataSet.DataSetName, AgreementRegisterDataSet.AgreementIdField, Staff(AgreementsPermissions.ViewAccountAgreements), services =>
            new AgreementRegisterDataSet(Session(services), Authorization(services), IsolationProbes.AgreementAccess(services), RecipeRoundTrip.Localizer<AgreementRegisterDataSet>()));

        yield return new DataSetProbe("Agreements: recurring lines data set", AgreementRecurringLinesDataSet.DataSetName, "LineId", Staff(AgreementsPermissions.ViewAccountAgreements, AgreementsPermissions.ViewAgreementFinancials), services =>
            new AgreementRecurringLinesDataSet(Session(services), Authorization(services), IsolationProbes.AgreementAccess(services), [], services.GetRequiredService<IClock>(), RecipeRoundTrip.Localizer<AgreementRecurringLinesDataSet>()));

        yield return new DataSetProbe("Agreements: milestones data set", AgreementMilestonesDataSet.DataSetName, "MilestoneId", Staff(AgreementsPermissions.ViewAccountAgreements, AgreementsPermissions.ViewAgreementFinancials), services =>
            new AgreementMilestonesDataSet(Session(services), Authorization(services), IsolationProbes.AgreementAccess(services), RecipeRoundTrip.Localizer<AgreementMilestonesDataSet>()));

        yield return new DataSetProbe("Agreements: amendments data set", AgreementAmendmentsDataSet.DataSetName, "AmendmentId", Staff(AgreementsPermissions.ViewAccountAgreements), services =>
            new AgreementAmendmentsDataSet(Session(services), Authorization(services), IsolationProbes.AgreementAccess(services), Moq.Mock.Of<IAgreementAmendmentService>(), RecipeRoundTrip.Localizer<AgreementAmendmentsDataSet>()));

        yield return new DataSetProbe("Agreements: balances data set", AgreementBalancesDataSet.DataSetName, "EntitlementId", Staff(AgreementsPermissions.ViewAccountAgreements), services =>
            new AgreementBalancesDataSet(Session(services), Authorization(services), Balances(), services.GetRequiredService<IClock>(), IsolationProbes.AgreementAccess(services), RecipeRoundTrip.Localizer<AgreementBalancesDataSet>()));

        yield return new DataSetProbe("Invoicing: invoices data set", CommerceReportDataSets.InvoicingSource.Invoices, CommerceReportDataSets.ItemIdField, Staff(InvoicingPermissions.ViewAccountInvoices), services =>
            new InvoicesReportDataSet(Session(services), Authorization(services), IsolationProbes.InvoiceAccess(services), RecipeRoundTrip.Localizer<InvoicesReportDataSet>()));

        yield return new DataSetProbe("Invoicing: invoice lines data set", CommerceReportDataSets.InvoicingSource.InvoiceLines, "InvoiceId", Staff(InvoicingPermissions.ViewAccountInvoices), services =>
            new InvoiceLinesReportDataSet(Session(services), Authorization(services), IsolationProbes.InvoiceAccess(services), RecipeRoundTrip.Localizer<InvoiceLinesReportDataSet>()));

        yield return new DataSetProbe("Invoicing: invoice taxes data set", CommerceReportDataSets.InvoicingSource.InvoiceTaxes, "InvoiceId", Staff(InvoicingPermissions.ViewAccountInvoices), services =>
            new InvoiceTaxesReportDataSet(Session(services), Authorization(services), IsolationProbes.InvoiceAccess(services), RecipeRoundTrip.Localizer<InvoiceTaxesReportDataSet>()));

        yield return new DataSetProbe("Invoicing: invoice payments data set", InvoicePaymentsReportDataSet.DataSetName, "InvoiceId", Staff(InvoicingPermissions.ViewAccountInvoices), services =>
            new InvoicePaymentsReportDataSet(Session(services), Authorization(services), IsolationProbes.InvoiceAccess(services), RecipeRoundTrip.Localizer<InvoicePaymentsReportDataSet>()));

        yield return new DataSetProbe("Projects: change orders data set", ChangeOrdersDataSet.DataSetName, "ChangeOrderId", Staff(), services =>
            new ChangeOrdersDataSet(Session(services), Authorization(services), ProjectAccess(services), RecipeRoundTrip.Localizer<ChangeOrdersDataSet>()));
    }

    /// <summary>
    /// The probes of the data sets a tenant-wide permission opens.
    /// </summary>
    public static IEnumerable<IPermissionScopedProbe> PermissionScoped()
    {
        yield return new PermissionDataSetProbe("Rates: rate card register data set", RateCardRegisterDataSet.DataSetName, RateCardRegisterDataSet.RateCardIdField, [RatesPermissions.ViewBillRates], services =>
            new RateCardRegisterDataSet(Session(services), Authorization(services), RecipeRoundTrip.Localizer<RateCardRegisterDataSet>()));

        yield return new PermissionDataSetProbe("Rates: work roles data set", WorkRolesDataSet.DataSetName, WorkRolesDataSet.WorkRoleIdField, [RatesPermissions.ViewBillRates], services =>
            new WorkRolesDataSet(Session(services), Authorization(services), RecipeRoundTrip.Localizer<WorkRolesDataSet>()));

        yield return new PermissionDataSetProbe("Agreements: types data set", AgreementTypesDataSet.DataSetName, AgreementTypesDataSet.TypeIdField, [AgreementsPermissions.ViewAgreements], services =>
            new AgreementTypesDataSet(Session(services), Authorization(services), RecipeRoundTrip.Localizer<AgreementTypesDataSet>()));

        yield return new PermissionDataSetProbe("Invoicing: billing review items data set", BillingReviewItemsReportDataSet.DataSetName, "ItemId", [InvoicingPermissions.ReviewBilling], services =>
            new BillingReviewItemsReportDataSet(Session(services), Authorization(services), RecipeRoundTrip.Localizer<BillingReviewItemsReportDataSet>()));

        yield return new PermissionDataSetProbe("Expenses: expenses data set", ExpenseItemsDataSet.DataSetName, "ExpenseId", [ExpensesPermissions.ViewAllExpenses], services =>
            new ExpenseItemsDataSet(Session(services), Authorization(services), RecipeRoundTrip.Localizer<ExpenseItemsDataSet>()));
    }

    /// <summary>
    /// Reads one field of every row of a data set as a person, the way a data source does.
    /// </summary>
    public static async Task<IReadOnlyList<string>> ReadAsync(IRecordDataSet dataSet, string dataSetName, string field, ClaimsPrincipal user)
    {
        var table = await new ProbeDataSource(dataSet).ReadRowsAsync(new DataSourceQuery
        {
            DataSet = dataSetName,
            Fields = new HashSet<string>(StringComparer.Ordinal),
            MaxRows = 100,
            Context = new DataSourceContext { User = user },
        }, 100, TestContext.Current.CancellationToken);
        var index = table.Fields.Select((candidate, position) => (candidate.Name, position)).FirstOrDefault(candidate => candidate.Name == field, (null, -1)).position;

        Assert.True(index >= 0 || table.Fields.Count == 0, $"The data set {dataSetName} has no field {field}.");

        return index < 0 ? [] : [.. table.Rows.Select(row => row[index]?.ToString()).Where(value => value is not null).Distinct(StringComparer.Ordinal)];
    }

    // A member of staff with their side's desk, the world's permissions and the ones the data set needs; a portal user as
    // they are.
    private static Func<IsolationUser, ClaimsPrincipal> Staff(params Permission[] permissions)
        => user =>
        {
            if (user.Kind != IsolationUserKind.Staff)
            {
                return user.Principal;
            }

            var claims = user.Principal.Claims.Where(claim => claim.Type == Permission.ClaimType).Select(claim => claim.Value).Concat(permissions.Select(permission => permission.Name));

            return CalendarTestHarness.User(user.UserId, [.. claims]);
        };

    private static ISession Session(IServiceProvider services)
        => services.GetRequiredService<ISession>();

    private static IAuthorizationService Authorization(IServiceProvider services)
        => services.GetRequiredService<IAuthorizationService>();

    // The production rule: one's own time, no one managed.
    private static TimeApprovalAccessService TimeApprovalAccess(IServiceProvider services)
        => new(Authorization(services), Mock.Of<IStaffMemberManager>(), Mock.Of<IStaffHierarchy>());

    private static DefaultProjectAccessService ProjectAccess(IServiceProvider services)
        => new(Authorization(services), new ProjectStore(Session(services)));

    // One hours entitlement per agreement, named after the agreement's side.
    private static IAgreementBalanceService Balances()
    {
        var balances = new Mock<IAgreementBalanceService>();

        balances.Setup(value => value.GetEntitlementBalancesAsync(It.IsAny<Agreement>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Agreement agreement, DateOnly? _, CancellationToken _) =>
            [
                new EntitlementBalance
                {
                    Entitlement = new AgreementEntitlement { Id = agreement.ItemId, Name = "Hours", Kind = EntitlementKind.Hours, Amount = 600 },
                    Current = new EntitlementPeriodBalance { Start = new DateOnly(2026, 11, 1), Allowance = 600, Used = 120, Left = 480 },
                },
            ]);

        return balances.Object;
    }

    /// <summary>
    /// A data set scoped inside an account, read as each user.
    /// </summary>
    private sealed class DataSetProbe : IIsolationProbe
    {
        private readonly string _dataSetName;
        private readonly string _field;
        private readonly Func<IsolationUser, ClaimsPrincipal> _principal;
        private readonly Func<IServiceProvider, IRecordDataSet> _create;

        public DataSetProbe(string name, string dataSetName, string field, Func<IsolationUser, ClaimsPrincipal> principal, Func<IServiceProvider, IRecordDataSet> create)
        {
            Name = name;
            _dataSetName = dataSetName;
            _field = field;
            _principal = principal;
            _create = create;
        }

        public string Name { get; }

        public Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
            => ReadAsync(_create(services), _dataSetName, _field, _principal(user));
    }

    /// <summary>
    /// A data set a tenant-wide permission opens.
    /// </summary>
    private sealed class PermissionDataSetProbe : IPermissionScopedProbe
    {
        private readonly string _dataSetName;
        private readonly string _field;
        private readonly Func<IServiceProvider, IRecordDataSet> _create;

        public PermissionDataSetProbe(string name, string dataSetName, string field, Permission[] permissions, Func<IServiceProvider, IRecordDataSet> create)
        {
            Name = name;
            _dataSetName = dataSetName;
            _field = field;
            Permissions = permissions;
            _create = create;
        }

        public string Name { get; }

        public IReadOnlyList<Permission> Permissions { get; }

        public Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, ClaimsPrincipal user, IServiceProvider services)
            => ReadAsync(_create(services), _dataSetName, _field, user);
    }

    // Reads one data set as a data source does.
    private sealed class ProbeDataSource : RecordDataSource, IDataSource
    {
        private readonly IRecordDataSet[] _dataSets;

        public ProbeDataSource(params IRecordDataSet[] dataSets)
        {
            _dataSets = dataSets;
        }

        public static string Name => "ProfessionalServicesIsolationProbe";

        public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ProbeDataSource>("Professional services isolation probe");

        public static LocalizationSource Description { get; } = LocalizationSource.Create<ProbeDataSource>("Professional services isolation probe");

        protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
    }
}

/// <summary>
/// Lists the records a person gets from a data set that a tenant-wide permission opens.
/// </summary>
internal interface IPermissionScopedProbe
{
    /// <summary>
    /// Gets the probe's name, shown when it fails.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the permissions that open the data set.
    /// </summary>
    IReadOnlyList<Permission> Permissions { get; }

    /// <summary>
    /// Lists the ids of the records the person gets.
    /// </summary>
    Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, ClaimsPrincipal user, IServiceProvider services);
}
