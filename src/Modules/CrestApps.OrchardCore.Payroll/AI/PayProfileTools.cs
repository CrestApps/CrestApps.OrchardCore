using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.AI;

internal abstract class PayProfileTool : PayrollAIToolBase
{
    protected static async Task<EmployeePayProfile> FindAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "profileId") is not { } id
            || await services.GetRequiredService<IPayProfileManager>().FindByIdAsync(id, cancellationToken) is not { } profile
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ViewPayProfiles, profile.EmployerId))
        {
            return null;
        }

        return profile;
    }

    protected static async Task<object> SummaryAsync(EmployeePayProfile profile, IServiceProvider services, CancellationToken cancellationToken)
        => new
        {
            id = profile.ItemId,
            profile.EmployerId,
            profile.StaffMemberId,
            profile.PayScheduleId,
            status = profile.Status.ToString(),
            blockers = await services.GetRequiredService<IPayProfileService>().GetBlockersAsync(profile, cancellationToken),
        };

    internal static async Task<string> LastFourAsync(IServiceProvider services, string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(id) || services.GetService<IBankAccountManager>() is not { } accounts)
        {
            return null;
        }

        var digits = (await accounts.FindByIdAsync(id, cancellationToken))?.AccountNumberLastFour;

        return digits is { Length: 4 } && digits.All(char.IsAsciiDigit) ? digits : null;
    }
}

internal sealed class ListPayProfilesTool : PayProfileTool
{
    public const string ToolName = "listPayProfiles";
    public override string Name => ToolName;
    public override string Description => "Lists pay profiles, schedules, status and blockers for employers you may view. Filter by employer or staff id.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"staffMemberId":{"type":"string"},"page":{"type":"integer","minimum":1}},"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var scope = await services.GetRequiredService<IPayrollScopeService>().GetScopeAsync(user, PayrollPermissions.ViewPayProfiles, cancellationToken);
        var employer = Read(arguments, "employerId");
        var staff = Read(arguments, "staffMemberId");

        if (scope.IsEmpty || (employer is not null && !scope.Allows(employer)))
        {
            return "You may not view these pay profiles.";
        }

        if (!int.TryParse(Read(arguments, "page") ?? "1", out var page) || page < 1 || page > int.MaxValue / 25)
        {
            return "Give a positive page number.";
        }

        var profiles = await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync(
            employer is not null ? [employer] : scope.All ? null : [.. scope.EmployerIds], cancellationToken);
        var matches = profiles.Where(item => scope.Allows(item.EmployerId)
                && (employer is null || item.EmployerId == employer) && (staff is null || item.StaffMemberId == staff))
            .OrderBy(item => item.ItemId, StringComparer.Ordinal).ToList();
        var rows = new List<object>();

        foreach (var profile in matches.Skip((page - 1) * 25).Take(25))
        {
            rows.Add(await SummaryAsync(profile, services, cancellationToken));
        }

        return JsonSerializer.Serialize(new { page, total = matches.Count, profiles = rows }, JsonOptions);
    }
}

internal sealed class GetPayProfileTool : PayProfileTool
{
    public const string ToolName = "getPayProfile";
    public override string Name => ToolName;
    public override string Description => "Reads a pay profile, election dates, payment split, pay items and, for someone who may manage garnishments, its garnishment orders. Pay type and rate belong to Staff.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"profileId":{"type":"string"}},"required":["profileId"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindAsync(arguments, services, user, cancellationToken) is not { } profile)
        {
            return "No accessible pay profile matches that id.";
        }

        var split = new List<object>();

        foreach (var row in profile.Distribution)
        {
            split.Add(new
            {
                method = row.Method.ToString(),
                split = row.Split.ToString(),
                row.Amount,
                row.Percent,
                lastFour = await LastFourAsync(services, row.BankAccountId, cancellationToken),
            });
        }

        var items = await services.GetRequiredService<IPayItemManager>().ListByProfileAsync(profile.ItemId, cancellationToken);

        // Garnishment orders have their own permission, as on their pages.
        var garnishments = await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ManageGarnishments, profile.EmployerId)
            ? await services.GetRequiredService<IGarnishmentOrderManager>().ListByProfileAsync(profile.ItemId, cancellationToken)
            : null;

        return JsonSerializer.Serialize(new
        {
            profile = await SummaryAsync(profile, services, cancellationToken),
            elections = profile.Elections.Select(item => new { item.Jurisdiction, item.EffectiveFrom }),
            split,
            items = items.Select(item => new { id = item.ItemId, item.PayCodeId, item.StartDate, item.EndDate, item.Amount, item.Percent }),
            garnishments = garnishments?.Select(item => new { id = item.ItemId, type = item.Type.ToString(), status = item.Status.ToString(), item.Amount, item.Percent }),
            garnishmentsNote = garnishments is null ? $"The user may not see garnishment orders. It needs the '{PayrollPermissions.ManageGarnishments.Name}' permission." : null,
        }, JsonOptions);
    }
}

internal sealed class PreviewPayTool : PayProfileTool
{
    public const string ToolName = "previewPay";
    public override string Name => ToolName;
    public override string Description => "Calculates a pay preview for the period containing the chosen day, or today. Saves nothing.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"profileId":{"type":"string"},"on":{"type":"string","format":"date"}},"required":["profileId"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindAsync(arguments, services, user, cancellationToken) is not { } profile)
        {
            return "No accessible pay profile matches that id.";
        }

        if (string.IsNullOrEmpty(profile.PayScheduleId)
            || await services.GetRequiredService<IPayScheduleManager>().FindByIdAsync(profile.PayScheduleId, cancellationToken) is not { } schedule)
        {
            return "This profile needs a pay schedule before pay can be previewed.";
        }

        if (!CreatePayRunTool.TryDay(arguments, "on", out var day))
        {
            return "Give the day as yyyy-MM-dd.";
        }

        day ??= DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);
        var preview = await PayPreview.CalculateAsync(profile, schedule, day.Value, services.GetRequiredService<PayCalculationContextFactory>(),
            services.GetRequiredService<IPayCalculator>(), cancellationToken);

        return JsonSerializer.Serialize(new
        {
            preview.PeriodStart,
            preview.PeriodEnd,
            preview.PayDate,
            preview.Currency,
            preview.Gross,
            net = preview.Round(preview.Net),
            lines = preview.Lines.Select(line => new { type = line.Type.ToString(), payer = line.Payer.ToString(), line.Description, line.Amount }),
            payments = preview.Payments.Select(payment => new { method = payment.Method.ToString(), payment.Amount }),
            preview.Warnings,
        }, JsonOptions);
    }
}
