using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Proposals.Workflows;

internal sealed class ProposalConvertedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(ProposalConvertedEvent);

    protected override string DisplayText => "Proposal Converted";

    protected override string Category => "Invoicing";

    protected override string Description => "Starts when a signed proposal became its agreement and its first invoice. Input: EstimateId, Number, Client, SignerName, SignerEmail, SignedUtc, AgreementId, InvoiceId and RenewsAgreementId.";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
