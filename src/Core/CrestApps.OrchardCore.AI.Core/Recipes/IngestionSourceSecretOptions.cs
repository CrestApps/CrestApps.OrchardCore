namespace CrestApps.OrchardCore.AI.Core.Recipes;

/// <summary>
/// Which server each credential of an ingestion source, such as a file source, was entered for. A feature whose connector
/// stores credentials describes them here, so a recipe or an API call that changes only other settings keeps them. The
/// credentials of a metadata object that is not described are kept only while none of its settings change.
/// </summary>
public sealed class IngestionSourceSecretOptions : RemoteConnectionCredentialOptions
{
}
