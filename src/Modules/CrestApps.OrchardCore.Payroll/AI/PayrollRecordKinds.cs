using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI;

[Feature(PayrollConstants.Features.Garnishments)]
[RequireFeatures(PayrollConstants.Features.AI, AIFeatureIds.Agent)]
public sealed class GarnishmentRecordStartup(IStringLocalizer<GarnishmentRecordStartup> S) : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => PayrollRecordKinds.RegisterGarnishments(services, S);
}

internal static class PayrollRecordKinds
{
    internal static void Register(IServiceCollection services, IStringLocalizer S)
    {
        services.AddAIRecordKind<Employer>("payrollEmployer", kind => kind
            .WithTitle(S["Payroll Employer"])
            .WithDescription(S["Employer registrations and assigned rates. Change employers on the payroll page."])
            .WithPermission(PayrollPermissions.ManagePayrollSettings)
            .WithAccessCheck(PayrollRecordAccess.CheckAsync)
            .UseCatalogManager<IEmployerManager>()
            .FindUsing(async (sp, id, ct) => await CanManageEmployerAsync(sp, id)
                ? await sp.GetRequiredService<IEmployerManager>().FindByIdAsync(id, ct) : null)
            .ListUsing(async (sp, query, ct) =>
            {
                var visible = new List<Employer>();
                foreach (var employer in await sp.GetRequiredService<EmployerStore>().ListAsync(ct))
                {
                    if (Matches(query, employer.ItemId, employer.Name) && await CanManageEmployerAsync(sp, employer.ItemId))
                    {
                        visible.Add(employer);
                    }
                }

                return Page(visible, query);
            })
            .WithProjection(e => new
            {
                id = e.ItemId,
                e.Name,
                e.LegalName,
                e.CountryPack,
                e.Currency,
                status = e.Status.ToString(),
                registrations = (e.Registrations ?? []).Select(r => new { r.Jurisdiction, r.Agency, r.DepositFrequency, r.Categories }),
                assignedRates = (e.TaxValues ?? []).Select(v => new { v.TaxCode, v.Rates }),
            })
            .ReadOnly());

        services.AddAIRecordKind<EmployeePayItem>("payItem", kind => kind
            .WithTitle(S["Pay Item"])
            .WithDescription(S["Recurring pay for a profile. Supply profileId when creating an item."])
            .WithPermission(PayrollPermissions.ManagePayProfiles)
            .WithAccessCheck(PayrollRecordAccess.CheckAsync)
            .RequireSaveApproval()
            .UseCatalogManager<IPayItemManager>()
            .FindUsing(async (sp, id, ct) =>
            {
                var item = await sp.GetRequiredService<IPayItemManager>().FindByIdAsync(id, ct);
                return item != null && await CanChangeAsync(sp, item.ProfileId, PayrollPermissions.ManagePayProfiles, ct) ? item : null;
            })
            .ListUsing(async (sp, query, ct) =>
            {
                var items = new List<EmployeePayItem>();
                var scope = await sp.GetRequiredService<IPayrollScopeService>().GetScopeAsync(User(sp), PayrollPermissions.ManagePayProfiles, ct);
                var profiles = await sp.GetRequiredService<IPayProfileManager>().ListByEmployersAsync(scope.All ? null : [.. scope.EmployerIds], ct);
                foreach (var profile in profiles)
                {
                    if (await CanChangeAsync(sp, profile, PayrollPermissions.ManagePayProfiles, ct))
                    {
                        var rows = await sp.GetRequiredService<IPayItemManager>().ListByProfileAsync(profile.ItemId, ct);
                        items.AddRange(rows.Where(i => Matches(query, i.ItemId, i.ProfileId, i.PayCodeId)));
                    }
                }

                return Page(items, query);
            })
            .ValidateUsing(async (sp, item, ct) => await CanChangeAsync(sp, item.ProfileId, PayrollPermissions.ManagePayProfiles, ct)
                ? await sp.GetRequiredService<IPayItemManager>().ValidateAsync(item, ct) : Denied())
            .WithProjection(i => new
            {
                id = i.ItemId,
                i.ProfileId,
                i.PayCodeId,
                i.Amount,
                i.Percent,
                i.StartDate,
                i.EndDate,
                i.EmployerMatchPercent,
                i.EmployerMatchLimitPercent,
                i.Goal,
                i.PaidTowardGoal,
                i.PeriodMaximum,
                i.YearMaximum,
            })
            .UseEditorReplay());
    }

    internal static void RegisterGarnishments(IServiceCollection services, IStringLocalizer S)
    {
        services.AddAIRecordKind<GarnishmentOrder>("garnishmentOrder", kind => kind
            .WithTitle(S["Garnishment Order"])
            .WithDescription(S["Withholding orders for a pay profile. Release orders with payment history instead of deleting them."])
            .WithPermission(PayrollPermissions.ManageGarnishments)
            .WithAccessCheck(PayrollRecordAccess.CheckAsync)
            .RequireSaveApproval()
            .UseCatalogManager<IGarnishmentOrderManager>()
            .FindUsing(async (sp, id, ct) =>
            {
                var order = await sp.GetRequiredService<IGarnishmentOrderManager>().FindByIdAsync(id, ct);
                return order != null && await CanChangeAsync(sp, order.ProfileId, PayrollPermissions.ManageGarnishments, ct) ? order : null;
            })
            .ListUsing(async (sp, query, ct) =>
            {
                var scope = await sp.GetRequiredService<IPayrollScopeService>().GetScopeAsync(User(sp), PayrollPermissions.ManageGarnishments, ct);
                var orders = await sp.GetRequiredService<IGarnishmentOrderManager>().ListByEmployersAsync(scope.All ? null : [.. scope.EmployerIds], ct);
                var visible = new List<GarnishmentOrder>();
                foreach (var order in orders)
                {
                    if (Matches(query, order.ItemId, order.ProfileId, order.Agency, order.PayeeName) &&
                        await CanChangeAsync(sp, order.ProfileId, PayrollPermissions.ManageGarnishments, ct))
                    {
                        visible.Add(order);
                    }
                }

                return Page(visible, query);
            })
            .ValidateUsing(async (sp, order, ct) => await CanChangeAsync(sp, order.ProfileId, PayrollPermissions.ManageGarnishments, ct)
                ? await sp.GetRequiredService<IGarnishmentOrderManager>().ValidateAsync(order, ct) : Denied())
            .WithInUseCheck((_, order, _) => ValueTask.FromResult(order.Remittances.Count > 0 || order.Withheld != 0
                ? "Release this order instead. It has withholding or payment history." : null))
            .WithProjection(o => new
            {
                id = o.ItemId,
                o.ProfileId,
                type = o.Type.ToString(),
                status = o.Status.ToString(),
                o.Agency,
                o.PayeeName,
                o.PayCodeId,
                o.Amount,
                o.Percent,
                o.Priority,
                o.Withheld,
                o.StartDate,
                o.EndDate,
            })
            .UseEditorReplay());
    }

    // The password check verifies that the HTTP identity matches the agent caller.
    private static ClaimsPrincipal User(IServiceProvider services)
        => services.GetRequiredService<IHttpContextAccessor>().HttpContext.User;

    private static async Task<bool> CanManageEmployerAsync(IServiceProvider services, string id)
        => await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(User(services), PayrollPermissions.ManagePayrollSettings, id);

    private static async Task<bool> CanChangeAsync(IServiceProvider services, string id, Permission permission, CancellationToken token)
        => !string.IsNullOrWhiteSpace(id) && await CanChangeAsync(services,
            await services.GetRequiredService<IPayProfileManager>().FindByIdAsync(id, token), permission, token);

    private static async Task<bool> CanChangeAsync(IServiceProvider services, EmployeePayProfile profile, Permission permission, CancellationToken token)
        => profile != null &&
            await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(User(services), permission, profile.EmployerId) &&
            await services.GetRequiredService<IPayProfileService>().MayChangePayOfAsync(User(services), profile.StaffMemberId, token);

    private static ValidationResultDetails Denied()
    {
        var result = new ValidationResultDetails();
        result.Fail(new ValidationResult("Choose a pay profile you can manage."));
        return result;
    }

    private static bool Matches(AIRecordQuery query, params string[] values)
        => string.IsNullOrWhiteSpace(query.Text) || values.Any(v => v?.Contains(query.Text, StringComparison.OrdinalIgnoreCase) == true);

    private static PageResult<T> Page<T>(List<T> rows, AIRecordQuery query)
        => new()
        {
            Count = rows.Count,
            Entries = rows.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList(),
        };
}
