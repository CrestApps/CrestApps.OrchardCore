using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.AI;

internal sealed class UpdateMyTaxElectionTool : PayrollAIToolBase
{
    public const string ToolName = "updateMyTaxElection";

    public override string Name => ToolName;

    public override string Description => "Adds a complete dated election to your own pay profile. Omit values to see allowed fields. Never enter a tax identifier or bank details. Omitted checkboxes are false.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{
          "profileId":{"type":"string"},"jurisdiction":{"type":"string"},"effectiveFrom":{"type":"string"},
          "values":{"type":"object","additionalProperties":{"type":"string"}}
        },"required":["profileId","jurisdiction"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var profiles = services.GetRequiredService<IPayProfileManager>();
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, PayrollPermissions.ManageOwnPayDetails) ||
            user.FindFirstValue(ClaimTypes.NameIdentifier) is not { } userId ||
            await services.GetRequiredService<IStaffDirectory>().FindByUserIdAsync(userId, cancellationToken) is not { } worker ||
            Read(arguments, "profileId") is not { } id || await profiles.FindByIdAsync(id, cancellationToken) is not { } profile ||
            profile.StaffMemberId != worker.ItemId)
        {
            return "Your pay profile is unavailable.";
        }

        var jurisdiction = Read(arguments, "jurisdiction")?.ToUpperInvariant();
        if (string.IsNullOrEmpty(jurisdiction) || arguments.Keys.Any(key => !JsonSchema.GetProperty("properties").TryGetProperty(key, out _)) ||
            services.GetRequiredService<IOptions<IncomeTaxElectionOptions>>().Value.For(jurisdiction)?.Fields is not { Count: > 0 } fields)
        {
            return "Use a configured jurisdiction and only the listed election fields.";
        }

        if (!arguments.TryGetValue("values", out var input))
        {
            return JsonSerializer.Serialize(fields.Select(field => new
            {
                field.Name,
                kind = field.Kind.ToString(),
                choices = field.Choices?.Select(choice => choice.Value),
            }), JsonOptions);
        }

        if (!DateOnly.TryParseExact(Read(arguments, "effectiveFrom"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
        {
            return "Supply the effective date as yyyy-MM-dd.";
        }

        if (ReadElection(services, user, jurisdiction, from, input, out var election) is { } error)
        {
            return error;
        }

        profile.Elections.Add(election);
        var validation = await profiles.ValidateAsync(profile, cancellationToken);
        if (!validation.Succeeded)
        {
            profile.Elections.Remove(election);
            return "The election was not saved. Review the profile in My Pay.";
        }

        await profiles.UpdateAsync(profile, cancellationToken: cancellationToken);
        await services.GetRequiredService<DefaultPayProfileService>().TellAsync(profile, PayProfileChangeKind.ElectionAdded, "Changed in My Pay", cancellationToken);
        return "Election saved.";
    }

    internal static string ReadElection(IServiceProvider services, ClaimsPrincipal user, string jurisdiction, DateOnly from,
        object input, out TaxElection election)
    {
        election = null;
        if (string.IsNullOrWhiteSpace(jurisdiction) ||
            services.GetRequiredService<IOptions<IncomeTaxElectionOptions>>().Value.For(jurisdiction)?.Fields is not { Count: > 0 } fields)
        {
            return "Choose a configured election jurisdiction.";
        }

        Dictionary<string, string> typed;
        try
        {
            typed = JsonSerializer.SerializeToElement(input).Deserialize<Dictionary<string, string>>();
        }
        catch (JsonException)
        {
            return "Supply election fields as text values.";
        }

        if (typed is not { Count: > 0 } || typed.Any(pair => !fields.Any(field => field.Name == pair.Key)) ||
            fields.Any(field => field.Kind == ElectionFieldKind.Boolean && typed.TryGetValue(field.Name, out var value) &&
                value is not ("true" or "false")))
        {
            return "Use only the listed fields and true or false for checkboxes.";
        }

        var invalid = false;
        var values = ElectionValues.Read(fields, typed, (_, _) => invalid = true);
        if (invalid)
        {
            return "Check the numbers and choices for this election.";
        }

        election = new TaxElection
        {
            Jurisdiction = jurisdiction,
            EffectiveFrom = from,
            Values = values,
            EnteredBy = user.Identity.Name,
            EnteredUtc = services.GetRequiredService<IClock>().UtcNow,
        };
        return null;
    }
}
