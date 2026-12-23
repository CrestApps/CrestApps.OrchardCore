using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Core.Models;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Has every <see cref="IAgreementObserver"/> told when an agreement is added or saved with changes, whether by the
/// editor, a recipe or a service. A feature that extends agreements, such as a billing feature, listens there instead of
/// adding a handler of its own, so the rules of an agreement stay with the feature that imports agreements.
/// </summary>
internal sealed class AgreementObserversHandler : CatalogEntryHandlerBase<Agreement>
{
    private readonly IServiceProvider _serviceProvider;

    // The notices are resolved when an agreement is saved rather than injected: they use the agreement manager, which is
    // what builds this handler.
    public AgreementObserversHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc/>
    public override Task CreatedAsync(CreatedContext<Agreement> context, CancellationToken cancellationToken = default)
        => AddAsync(AgreementNoticeKind.Created, context.Model, cancellationToken);

    /// <inheritdoc/>
    public override Task UpdatedAsync(UpdatedContext<Agreement> context, CancellationToken cancellationToken = default)
        => AddAsync(AgreementNoticeKind.Updated, context.Model, cancellationToken);

    private Task AddAsync(AgreementNoticeKind kind, Agreement agreement, CancellationToken cancellationToken)
        => _serviceProvider.GetRequiredService<AgreementNotices>().AddAsync(new AgreementNotice { Kind = kind, AgreementId = agreement.ItemId }, cancellationToken);
}
