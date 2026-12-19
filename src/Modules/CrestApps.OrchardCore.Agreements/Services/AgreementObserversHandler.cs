using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Tells every <see cref="IAgreementObserver"/> when an agreement is saved with changes, whether by the editor, a
/// recipe or a service. A feature that extends agreements, such as Agreements Billing, listens here instead of adding a
/// handler of its own, so the rules of an agreement stay with the feature that imports agreements.
/// </summary>
internal sealed class AgreementObserversHandler : CatalogEntryHandlerBase<Agreement>
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    // The observers are resolved when an agreement is saved rather than injected: some of them use the agreement
    // manager, which is what builds this handler.
    public AgreementObserversHandler(IServiceProvider serviceProvider, ILogger<AgreementObserversHandler> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override async Task UpdatedAsync(UpdatedContext<Agreement> context, CancellationToken cancellationToken = default)
    {
        foreach (var observer in _serviceProvider.GetServices<IAgreementObserver>())
        {
            try
            {
                await observer.OnUpdatedAsync(context.Model, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "An agreement observer failed after the agreement {AgreementId} was saved.", context.Model.ItemId);
            }
        }
    }
}
