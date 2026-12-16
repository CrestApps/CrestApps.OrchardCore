using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Payroll.Drivers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Payroll.AI;

internal sealed class ReleaseGarnishmentTool : PayrollAIToolBase
{
    public const string ToolName = "releaseGarnishment";

    public override string Name => ToolName;

    public override string Description => "Releases a garnishment order to stop further withholding.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"orderId": {"type": "string"}}, "required": ["orderId"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (arguments.Keys.Any(key => !JsonSchema.GetProperty("properties").TryGetProperty(key, out _)))
        {
            return "Use only the listed fields. Enter private identifiers and payment details on the payroll page.";
        }

        var manager = services.GetRequiredService<IGarnishmentOrderManager>();
        if (Read(arguments, "orderId") is not { } id || await manager.FindByIdAsync(id, cancellationToken) is not { } order ||
            string.IsNullOrEmpty(order.EmployerId) ||
            !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ManageGarnishments, order.EmployerId) ||
            !await services.GetRequiredService<IPayProfileService>().MayChangePayOfAsync(user, order.StaffMemberId, cancellationToken))
        {
            return "Order unavailable.";
        }

        order.Status = GarnishmentStatus.Released;
        order.EndDate ??= DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);
        var validation = await manager.ValidateAsync(order, cancellationToken);
        if (!validation.Succeeded)
        {
            // Forgotten, so a later change in the same chat message doesn't save the release.
            services.GetService<YesSqlSession>()?.Detach(order, PayrollConstants.CollectionName);

            return "The order cannot be released. Review the order on its payroll page.";
        }

        await manager.UpdateAsync(order, cancellationToken: cancellationToken);
        return "Garnishment released.";
    }
}

internal sealed class RetryGarnishmentPaymentTool : PayrollAIToolBase
{
    public const string ToolName = "retryGarnishmentPayment";

    public override string Name => ToolName;

    public override string Description => "Retries the actual payment to the payee for a statement and order.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"orderId": {"type": "string"}, "statementId": {"type": "string"}}, "required": ["orderId", "statementId"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (arguments.Keys.Any(key => !JsonSchema.GetProperty("properties").TryGetProperty(key, out _)))
        {
            return "Use only the listed fields. Enter private identifiers and payment details on the payroll page.";
        }

        var manager = services.GetRequiredService<IGarnishmentOrderManager>();
        if (Read(arguments, "orderId") is not { } id || await manager.FindByIdAsync(id, cancellationToken) is not { } order ||
            string.IsNullOrEmpty(order.EmployerId) ||
            !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ManageGarnishments, order.EmployerId) ||
            !await services.GetRequiredService<IPayProfileService>().MayChangePayOfAsync(user, order.StaffMemberId, cancellationToken))
        {
            return "Order unavailable.";
        }

        if (Read(arguments, "statementId") is not { } statementId ||
            await services.GetRequiredService<PayStatementStore>().FindByIdAsync(statementId, cancellationToken) is not { } statement ||
            statement.EmployerId != order.EmployerId || statement.StaffMemberId != order.StaffMemberId)
        {
            return "Statement unavailable.";
        }

        var problem = await services.GetRequiredService<GarnishmentStatementObserver>().RetryAsync(id, statementId, cancellationToken);
        return problem is null ? "Payment sent." : "Payment was not confirmed. Check the order before retrying.";
    }
}

internal sealed class DeletePayProfileTool : PayrollAIToolBase
{
    public const string ToolName = "deletePayProfile";

    public override string Name => ToolName;

    public override string Description => "Deletes an unused pay profile. Profiles with statements must be retained.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"profileId": {"type": "string"}}, "required": ["profileId"], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (arguments.Keys.Any(key => !JsonSchema.GetProperty("properties").TryGetProperty(key, out _)))
        {
            return "Use only the listed fields. Enter private identifiers and payment details on the payroll page.";
        }

        var manager = services.GetRequiredService<IPayProfileManager>();
        if (Read(arguments, "profileId") is not { } id || await manager.FindByIdAsync(id, cancellationToken) is not { } profile ||
            !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ManagePayProfiles, profile.EmployerId) ||
            !await services.GetRequiredService<IPayProfileService>().MayChangePayOfAsync(user, profile.StaffMemberId, cancellationToken))
        {
            return "Profile unavailable.";
        }

        var statements = await services.GetRequiredService<PayStatementStore>().ListAsync(
            row => row.StaffMemberId == profile.StaffMemberId && row.EmployerId == profile.EmployerId, cancellationToken);
        if (statements.Any(statement => statement.ProfileId == id))
        {
            return "This profile has pay statements. End the profile instead.";
        }

        try
        {
            return await manager.DeleteAsync(profile, cancellationToken) ? "Profile removed." : "Profile unavailable.";
        }
        catch (InvalidOperationException)
        {
            return "The profile is still in use. Review its pay items before removal.";
        }
    }
}

internal sealed class SavePayProfileTool : PayrollAIToolBase
{
    public const string ToolName = "savePayProfile";

    public override string Name => ToolName;

    public override string Description => "Creates a profile for a staff member and employer or edits by profileId. Omitted settings stay unchanged. Supply a complete home address or append one dated election. Enter tax identifiers and deposit instructions only on the payroll page.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type": "object", "properties": {"profileId": {"type": "string"}, "staffMemberId": {"type": "string"}, "employerId": {"type": "string"}, "payScheduleId": {"type": "string"}, "workerType": {"type": "string"}, "overtimeStatus": {"type": "string"}, "status": {"type": "string"}, "tipped": {"type": "boolean"}, "backupWithholding": {"type": "boolean"}, "legalName": {"type": "string"}, "workSiteTeamId": {"type": "string"},
        "homeAddress":{"type":"object","description":"Complete replacement home address.","properties":{
          "addressLine1":{"type":"string"},"addressLine2":{"type":"string"},"dependentLocality":{"type":"string"},
          "city":{"type":"string"},"region":{"type":"string"},"postalCode":{"type":"string"},"sortingCode":{"type":"string"},"country":{"type":"string"}
        },"required":["country"],"additionalProperties":false},
        "election":{"type":"object","description":"Append one dated tax election using the configured fields. Never supply identifiers.","properties":{
          "jurisdiction":{"type":"string"},"effectiveFrom":{"type":"string","format":"date"},"values":{"type":"object","additionalProperties":{"type":"string"}}
        },"required":["jurisdiction","effectiveFrom","values"],"additionalProperties":false}
        }, "required": [], "additionalProperties": false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (arguments.Keys.Any(key => !JsonSchema.GetProperty("properties").TryGetProperty(key, out _)))
        {
            return "Use only the listed fields. Enter private identifiers and payment details on the payroll page.";
        }

        var manager = services.GetRequiredService<IPayProfileManager>();
        var id = Read(arguments, "profileId");
        var existing = id is null ? null : await manager.FindByIdAsync(id, cancellationToken);
        var employer = Read(arguments, "employerId") ?? existing?.EmployerId;
        var worker = Read(arguments, "staffMemberId") ?? existing?.StaffMemberId;
        if (arguments.ContainsKey("profileId") && existing is null || string.IsNullOrEmpty(employer) || string.IsNullOrEmpty(worker) ||
            existing is not null && (existing.StaffMemberId != worker || existing.EmployerId != employer) ||
            !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ManagePayProfiles, employer) ||
            !await services.GetRequiredService<IPayProfileService>().MayChangePayOfAsync(user, worker, cancellationToken))
        {
            return "Choose an available profile or supply an employer and staff member you can manage.";
        }

        var profile = existing is null ? await manager.NewAsync(cancellationToken: cancellationToken)
            : JsonSerializer.SerializeToElement(existing).Deserialize<EmployeePayProfile>();
        profile.EmployerId = employer;
        profile.StaffMemberId = worker;
        if (arguments.ContainsKey("payScheduleId"))
        {
            profile.PayScheduleId = Read(arguments, "payScheduleId");
        }

        if (arguments.ContainsKey("legalName"))
        {
            profile.LegalName = Read(arguments, "legalName");
        }

        if (arguments.ContainsKey("workSiteTeamId"))
        {
            profile.WorkSiteTeamId = Read(arguments, "workSiteTeamId");
        }

        if (arguments.ContainsKey("workerType"))
        {
            if (!Enum.TryParse<PayWorkerType>(Read(arguments, "workerType"), true, out var value) || !Enum.IsDefined(value))
            {
                return "Choose workerType from " + string.Join(", ", Enum.GetNames<PayWorkerType>());
            }

            profile.WorkerType = value;
        }

        if (arguments.ContainsKey("overtimeStatus"))
        {
            if (!Enum.TryParse<OvertimeStatus>(Read(arguments, "overtimeStatus"), true, out var value) || !Enum.IsDefined(value))
            {
                return "Choose overtimeStatus from " + string.Join(", ", Enum.GetNames<OvertimeStatus>());
            }

            profile.OvertimeStatus = value;
        }

        if (arguments.ContainsKey("status"))
        {
            if (!Enum.TryParse<PayProfileStatus>(Read(arguments, "status"), true, out var value) || !Enum.IsDefined(value))
            {
                return "Choose status from " + string.Join(", ", Enum.GetNames<PayProfileStatus>());
            }

            profile.Status = value;
        }

        if (arguments.ContainsKey("tipped"))
        {
            if (!bool.TryParse(Read(arguments, "tipped"), out var value))
            {
                return "Supply true or false for tipped.";
            }

            profile.Tipped = value;
        }

        if (arguments.ContainsKey("backupWithholding"))
        {
            if (!bool.TryParse(Read(arguments, "backupWithholding"), out var value))
            {
                return "Supply true or false for backupWithholding.";
            }

            profile.BackupWithholding = value;
        }

        if (arguments.TryGetValue("homeAddress", out var rawAddress))
        {
            var address = JsonSerializer.SerializeToElement(rawAddress);
            var allowed = JsonSchema.GetProperty("properties").GetProperty("homeAddress").GetProperty("properties");
            if (address.ValueKind != JsonValueKind.Object || address.EnumerateObject().Any(field =>
                !allowed.TryGetProperty(field.Name, out _) || field.Value.ValueKind != JsonValueKind.String) ||
                !address.TryGetProperty("country", out var country) || string.IsNullOrWhiteSpace(country.GetString()))
            {
                return "Supply a complete address with a country and only the listed address fields.";
            }

            var model = address.Deserialize<AddressEditorViewModel>(JsonOptions);
            var result = await services.GetRequiredService<IAddressEditorService>().ValidateAsync(model, new ModelStateDictionary(),
                "homeAddress", PayProfileDisplayDriver.AddressOptions(model.Country));
            if (!result.IsValid)
            {
                return "Check the home address against the address rules for its country.";
            }

            profile.HomeAddress = result.Address;
        }

        var addedElection = arguments.TryGetValue("election", out var rawElection);
        if (addedElection)
        {
            var row = JsonSerializer.SerializeToElement(rawElection);
            if (row.ValueKind != JsonValueKind.Object || row.EnumerateObject().Any(field => field.Name is not ("jurisdiction" or "effectiveFrom" or "values")) ||
                !row.TryGetProperty("jurisdiction", out var jurisdiction) || jurisdiction.ValueKind != JsonValueKind.String ||
                !row.TryGetProperty("effectiveFrom", out var date) || date.ValueKind != JsonValueKind.String ||
                !DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) ||
                !row.TryGetProperty("values", out var values))
            {
                return "Supply an election jurisdiction, effective date and values.";
            }

            if (UpdateMyTaxElectionTool.ReadElection(services, user, jurisdiction.GetString().Trim().ToUpperInvariant(), from, values, out var election) is { } error)
            {
                return error;
            }

            profile.Elections.Add(election);
        }

        var validation = await manager.ValidateAsync(profile, cancellationToken);
        if (!validation.Succeeded)
        {
            return "The profile failed validation. Check the staff member, employer and schedule on the payroll page.";
        }

        if (existing is null)
        {
            await manager.CreateAsync(profile, cancellationToken);
        }
        else
        {
            existing.PayScheduleId = profile.PayScheduleId;
            existing.WorkerType = profile.WorkerType;
            existing.OvertimeStatus = profile.OvertimeStatus;
            existing.Status = profile.Status;
            existing.Tipped = profile.Tipped;
            existing.BackupWithholding = profile.BackupWithholding;
            existing.LegalName = profile.LegalName;
            existing.WorkSiteTeamId = profile.WorkSiteTeamId;
            if (arguments.ContainsKey("homeAddress"))
            {
                existing.HomeAddress = profile.HomeAddress;
            }

            if (addedElection)
            {
                existing.Elections = profile.Elections;
            }

            await manager.UpdateAsync(existing, cancellationToken: cancellationToken);
        }

        await services.GetRequiredService<DefaultPayProfileService>().TellAsync(existing ?? profile,
            addedElection ? PayProfileChangeKind.ElectionAdded : PayProfileChangeKind.Changed, "Saved through the pay profile tool", cancellationToken);
        return JsonSerializer.Serialize(new { profileId = profile.ItemId, created = existing is null }, JsonOptions);
    }
}

internal sealed class SetEmployerTaxRateTool : PayrollAIToolBase
{
    public const string ToolName = "setEmployerTaxRate";

    public override string Name => ToolName;

    public override string Description => "Sets one assigned employer tax rate or multiplier from a date. Replaces only the value starting on that date. Give percentages as 5 for 5 percent.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {
          "type": "object",
          "properties": {
            "employerId": { "type": "string" },
            "taxCode": { "type": "string" },
            "effectiveFrom": { "type": "string", "format": "date" },
            "rate": { "type": "number" }
          },
          "required": ["employerId", "taxCode", "effectiveFrom", "rate"],
          "additionalProperties": false
        }
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (arguments.Keys.Any(key => !JsonSchema.GetProperty("properties").TryGetProperty(key, out _)))
        {
            return "Use only the listed fields. Enter private identifiers and payment details on the payroll page.";
        }

        if (Read(arguments, "employerId") is not { } id || Read(arguments, "taxCode") is not { } code ||
            !DateOnly.TryParseExact(Read(arguments, "effectiveFrom"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            !decimal.TryParse(Read(arguments, "rate"), NumberStyles.Float, CultureInfo.InvariantCulture, out var rate))
        {
            return "Supply the employer, tax code, effective date (YYYY-MM-DD) and numeric rate.";
        }

        var manager = services.GetRequiredService<IEmployerManager>();
        if (!await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ManagePayrollSettings, id) ||
            await manager.FindByIdAsync(id, cancellationToken) is not { } employer)
        {
            return "Choose an employer you can manage.";
        }

        var rules = (await services.GetRequiredService<IIncomeTaxRuleManager>().ListAsync(cancellationToken)).ToList();
        code = code.Trim().ToUpperInvariant();
        if (EmployerTaxValues.KindOf(rules, code) is not { } kind ||
            !rules.Any(rule => rule.Enabled && string.Equals(rule.TaxCode, code, StringComparison.OrdinalIgnoreCase) &&
                (employer.Registrations ?? []).Any(r => string.Equals(r.Jurisdiction, rule.CollectedBy ?? rule.Jurisdiction, StringComparison.OrdinalIgnoreCase))))
        {
            return "Choose an assigned tax for a registered jurisdiction of this employer.";
        }

        var candidate = JsonSerializer.SerializeToElement(employer).Deserialize<Employer>();
        EmployerTaxValues.MoveLegacyRates(candidate, rules);
        SetRate(candidate, code, start, rate);
        if (!(await manager.ValidateAsync(candidate, cancellationToken)).Succeeded)
        {
            return "The employer or rate failed validation. Check the assigned rates on the employer page.";
        }

        EmployerTaxValues.MoveLegacyRates(employer, rules);
        employer.TaxValues = candidate.TaxValues;
        await manager.UpdateAsync(employer, cancellationToken: cancellationToken);
        return JsonSerializer.Serialize(new { employerId = id, taxCode = code, kind, effectiveFrom = start, rate }, JsonOptions);
    }

    internal static void SetRate(Employer employer, string code, DateOnly start, decimal rate)
    {
        employer.TaxValues ??= [];
        var value = employer.TaxValues.FirstOrDefault(v => string.Equals(v.TaxCode, code, StringComparison.OrdinalIgnoreCase));
        if (value == null)
        {
            value = new EmployerTaxValue { TaxCode = code };
            employer.TaxValues.Add(value);
        }

        value.Rates ??= [];
        var current = value.Rates.FirstOrDefault(r => r.EffectiveFrom == start);
        if (current == null)
        {
            value.Rates.Add(new DatedRate { EffectiveFrom = start, Rate = rate });
        }
        else
        {
            current.Rate = rate;
        }
    }
}
