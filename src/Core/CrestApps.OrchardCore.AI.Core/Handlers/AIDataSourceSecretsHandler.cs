using CrestApps.Core.AI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Protects the credentials of an AI data source before it is stored, for the purpose its readers read them with. The
/// editors protect what they post; this covers what a recipe or the API gives in clear text.
/// </summary>
/// <remarks>
/// It changes the data source itself, so it is registered after the handlers that copy the given data into it. A
/// credential that is protected already is left as it is.
/// </remarks>
public sealed class AIDataSourceSecretsHandler : CatalogEntryHandlerBase<AIDataSource>
{
    private readonly IDataProtectionProvider _dataProtectionProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIDataSourceSecretsHandler"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    public AIDataSourceSecretsHandler(IDataProtectionProvider dataProtectionProvider)
    {
        _dataProtectionProvider = dataProtectionProvider;
    }

    /// <inheritdoc/>
    public override Task InitializedAsync(InitializedContext<AIDataSource> context, CancellationToken cancellationToken = default)
        => ProtectAsync(context.Model);

    /// <inheritdoc/>
    public override Task CreatingAsync(CreatingContext<AIDataSource> context, CancellationToken cancellationToken = default)
        => ProtectAsync(context.Model);

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<AIDataSource> context, CancellationToken cancellationToken = default)
        => ProtectAsync(context.Model);

    private Task ProtectAsync(AIDataSource dataSource)
    {
        AIDataSourceSecrets.Change(dataSource, value => _dataProtectionProvider.ProtectSettingOnce(AIDataSourceProtectionConstants.SourceSecretPurpose, value));

        return Task.CompletedTask;
    }
}
