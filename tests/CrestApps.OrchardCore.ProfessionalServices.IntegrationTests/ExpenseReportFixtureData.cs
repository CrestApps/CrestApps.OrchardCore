using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The people, reports and approval requests the expense decision and reference tests start from, on a tenant set up
/// from the Professional Services recipe.
/// </summary>
internal static class ExpenseReportFixtureData
{
    /// <summary>
    /// Creates a user in a role of the Professional Services recipe.
    /// </summary>
    public static Task<User> UserAsync(this ProfessionalServicesTestHost host, TestTenant tenant, string name, string role)
        => host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = name, Email = $"{name}@example.com", EmailConfirmed = true, RoleNames = [role] }, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            return (User)await users.FindByNameAsync(name);
        });

    /// <summary>
    /// Returns a user signed in, with the claims the site gives them.
    /// </summary>
    public static async Task<ClaimsPrincipal> PrincipalAsync(IServiceProvider services, User user)
        => await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync(user.UserId));

    /// <summary>
    /// Creates a draft report with one expense within policy.
    /// </summary>
    /// <returns>The report's id.</returns>
    public static Task<string> DraftReportAsync(this ProfessionalServicesTestHost host, TestTenant tenant, User employee)
        => host.InTenantAsync(tenant, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var travel = await TravelAsync(services);
            var reports = services.GetRequiredService<IExpenseReportService>();
            var created = await reports.CreateAsync(employee.UserId, employee.UserName, "Customer visit", cancellationToken);
            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var saved = await reports.SaveItemAsync(created.Report.ItemId, new ExpenseItem { Id = "taxi", Date = new DateOnly(2026, 11, 16), CategoryId = travel.ItemId, Description = "Taxi to site", Merchant = "City Cabs", Amount = 20m, Currency = "USD" }, cancellationToken);
            Assert.True(saved.Succeeded, string.Join(" ", saved.Errors));

            return created.Report.ItemId;
        });

    /// <summary>
    /// Submits a report as its person.
    /// </summary>
    public static Task SubmitReportAsync(this ProfessionalServicesTestHost host, TestTenant tenant, string reportId, User employee)
        => host.InTenantAsync(tenant, async services =>
        {
            var submitted = await services.GetRequiredService<IExpenseReportService>().SubmitAsync(reportId, await PrincipalAsync(services, employee), TestContext.Current.CancellationToken);

            Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        });

    /// <summary>
    /// Reads a report as the database holds it.
    /// </summary>
    public static Task<ExpenseReport> ReportAsync(this ProfessionalServicesTestHost host, TestTenant tenant, string reportId)
        => host.InTenantAsync(tenant, services => services.GetRequiredService<IExpenseReportService>().FindAsync(reportId, TestContext.Current.CancellationToken));

    /// <summary>
    /// Reads the request that waits for a decision about a report, or <see langword="null"/>.
    /// </summary>
    public static Task<ApprovalRequest> PendingRequestAsync(this ProfessionalServicesTestHost host, TestTenant tenant, string reportId)
        => host.InTenantAsync(tenant, services => services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(ExpensesConstants.ApprovalTypes.ExpenseReport, reportId, cancellationToken: TestContext.Current.CancellationToken));

    /// <summary>
    /// Turns the Professional Services recipe's approval policy for expense reports off, so reports are decided on their own page.
    /// </summary>
    public static Task DecideOnThePageAsync(this ProfessionalServicesTestHost host, TestTenant tenant)
        => host.InTenantAsync(tenant, async services =>
        {
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var policy = await policies.FindByNameAsync("ExpenseReportApproval", TestContext.Current.CancellationToken);

            policy.Enabled = false;
            await policies.UpdateAsync(policy, cancellationToken: TestContext.Current.CancellationToken);
        });

    /// <summary>
    /// Turns the session policy off, for tests that ask for pages with a password-only cookie.
    /// </summary>
    public static Task AllowPasswordOnlyAsync(this ProfessionalServicesTestHost host, TestTenant tenant)
        => host.InTenantAsync(tenant, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            var sessionPolicy = (await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == UsersConstants.Feature.SessionPolicy).ToList();

            if (sessionPolicy.Count > 0)
            {
                await features.DisableFeaturesAsync(sessionPolicy, force: true);
            }
        });

    /// <summary>
    /// Returns the Professional Services recipe's Travel category.
    /// </summary>
    public static async Task<ExpenseCategory> TravelAsync(IServiceProvider services)
        => (await services.GetRequiredService<ICatalogManager<ExpenseCategory>>().GetAllAsync(TestContext.Current.CancellationToken)).Single(category => category.Name == "Travel");
}
