namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// The kinds of records that work running as a role trusts, besides its profile.
/// </summary>
public enum AIServiceIdentityRecordKind
{
    /// <summary>
    /// A deployment: the model that answers.
    /// </summary>
    Deployment,

    /// <summary>
    /// A provider connection: where a deployment's prompts go, and with which key.
    /// </summary>
    Connection,

    /// <summary>
    /// A tool instance the model may call.
    /// </summary>
    ToolInstance,
}
