using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.Recipes;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Consent.Deployments;

/// <summary>
/// Exports the consents as a <c>ConsentGrants</c> recipe step.
/// </summary>
internal sealed class ConsentGrantsDeploymentSource : DeploymentSourceBase<ConsentGrantsDeploymentStep>
{
    private const int PageSize = 500;

    private readonly IConsentGrantService _grants;

    public ConsentGrantsDeploymentSource(IConsentGrantService grants)
    {
        _grants = grants;
    }

    protected override async Task ProcessAsync(ConsentGrantsDeploymentStep step, DeploymentPlanResult result)
    {
        var entries = new JsonArray();

        for (var skip = 0; ; skip += PageSize)
        {
            var page = await _grants.ListAsync(new ConsentGrantQuery { Skip = skip, Take = PageSize });

            foreach (var grant in page.Grants)
            {
                entries.Add(JsonSerializer.SerializeToNode(new ConsentGrantEntry
                {
                    Channel = grant.Channel,
                    Address = grant.Address,
                    ContactKind = grant.ContactKind,
                    ContactId = grant.ContactId,
                    Kind = grant.Kind,
                    Basis = grant.Basis,
                    Purposes = grant.Purposes,
                    Technologies = grant.Technologies,
                    Seller = grant.Seller,
                    Method = grant.Method,
                    Wording = grant.Evidence?.Text,
                    Form = grant.Evidence?.Form,
                    EvidenceLocation = grant.EvidenceLocation,
                    GivenUtc = DateTime.SpecifyKind(grant.GivenUtc, DateTimeKind.Utc),
                    EndsUtc = grant.EndsUtc is null ? null : DateTime.SpecifyKind(grant.EndsUtc.Value, DateTimeKind.Utc),
                    RevokedUtc = grant.RevokedUtc is null ? null : DateTime.SpecifyKind(grant.RevokedUtc.Value, DateTimeKind.Utc),
                    RevocationReason = grant.RevocationReason,
                }, ConsentGrantEntry.Options));
            }

            if (page.Grants.Count < PageSize)
            {
                break;
            }
        }

        result.Steps.Add(new JsonObject
        {
            ["name"] = ConsentGrantsStep.StepKey,
            [ConsentGrantsStep.EntriesName] = entries,
        });
    }
}
