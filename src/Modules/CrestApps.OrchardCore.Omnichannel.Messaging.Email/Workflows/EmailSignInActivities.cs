using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Starts when an email address's OAuth sign-in stops working and its mailbox is no longer read.
/// </summary>
public sealed class EmailSignInStoppedEvent : EmailEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailSignInStoppedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailSignInStoppedEvent(IStringLocalizer<EmailSignInStoppedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(EmailSignInStoppedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Email Sign-In Stopped Working"];
}

/// <summary>
/// Describes <see cref="EmailSignInStoppedEvent"/>.
/// </summary>
internal sealed class EmailSignInStoppedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(EmailSignInStoppedEvent);

    protected override string DisplayText => "Email Sign-In Stopped Working";

    protected override string Description => "Starts when an email address's OAuth sign-in stops working (consent revoked, password changed, token expired) and its mailbox is no longer read. Input: AddressId, ServiceAddress and Reason.";

    protected override string Category => "Email";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
