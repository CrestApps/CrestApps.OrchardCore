using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Consent.Grants;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Consent.Recipes;

/// <summary>
/// Imports consents. A consent that is on record already isn't added again, and one that was withdrawn on the other
/// site is withdrawn here too.
/// </summary>
internal sealed class ConsentGrantsStep : NamedRecipeStepHandler
{
    public const string StepKey = "ConsentGrants";

    public const string EntriesName = "Grants";

    private readonly IConsentGrantService _grants;

    public ConsentGrantsStep(IConsentGrantService grants)
        : base(StepKey)
    {
        _grants = grants;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        foreach (var node in (context.Step[EntriesName] as JsonArray ?? []).OfType<JsonObject>())
        {
            ConsentGrantEntry entry;

            try
            {
                entry = node.Deserialize<ConsentGrantEntry>(ConsentGrantEntry.Options);
            }
            catch (JsonException)
            {
                context.Errors.Add($"{StepKey}: a consent could not be read.");

                continue;
            }

            var result = await _grants.RecordAsync(new ConsentGrantRequest
            {
                Channel = entry.Channel,
                Address = entry.Address,
                ContactKind = entry.ContactKind,
                ContactId = entry.ContactId,
                Kind = entry.Kind,
                Basis = entry.Basis,
                Purposes = entry.Purposes,
                Technologies = entry.Technologies,
                Seller = entry.Seller,
                Method = entry.Method,
                Wording = entry.Wording,
                Form = entry.Form,
                EvidenceLocation = entry.EvidenceLocation,
                GivenUtc = AsUtc(entry.GivenUtc),
                EndsUtc = AsUtc(entry.EndsUtc),
                Source = ConsentGrantSources.Recipe,
            });

            if (!result.Succeeded)
            {
                context.Errors.Add($"{StepKey}: a consent is incomplete: {string.Join(", ", result.Problems)}.");
            }
            else if (entry.RevokedUtc is not null)
            {
                await _grants.RevokeAsync(result.Grant.ItemId, entry.RevocationReason);
            }
        }
    }

    // A time written with an offset is read as local time; one written without a zone is taken as UTC, as exported.
    private static DateTime? AsUtc(DateTime? value)
        => value is null
            ? null
            : value.Value.Kind == DateTimeKind.Local
                ? value.Value.ToUniversalTime()
                : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc);
}
