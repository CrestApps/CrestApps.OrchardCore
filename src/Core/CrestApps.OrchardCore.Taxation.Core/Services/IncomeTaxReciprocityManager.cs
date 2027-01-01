using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// The default <see cref="IIncomeTaxReciprocityManager"/>.
/// </summary>
public sealed class IncomeTaxReciprocityManager : CatalogManager<IncomeTaxReciprocity>, IIncomeTaxReciprocityManager
{
    private readonly IncomeTaxReciprocityStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxReciprocityManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public IncomeTaxReciprocityManager(IncomeTaxReciprocityStore store, IEnumerable<ICatalogEntryHandler<IncomeTaxReciprocity>> handlers, ILogger<CatalogManager<IncomeTaxReciprocity>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IncomeTaxReciprocity>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];
}

/// <summary>
/// Stamps the agreements between states and checks them: two different states of one country, days in order, and no two
/// agreements of the same two states on the same day.
/// </summary>
public sealed partial class IncomeTaxReciprocityHandler : CatalogEntryHandlerBase<IncomeTaxReciprocity>
{
    private readonly IClock _clock;
    private readonly IncomeTaxReciprocityStore _store;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxReciprocityHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="store">The store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public IncomeTaxReciprocityHandler(IClock clock, IncomeTaxReciprocityStore store, IStringLocalizer<IncomeTaxReciprocityHandler> stringLocalizer)
    {
        _clock = clock;
        _store = store;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<IncomeTaxReciprocity> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Normalize(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<IncomeTaxReciprocity> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<IncomeTaxReciprocity> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Normalize(context.Model);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<IncomeTaxReciprocity> context, CancellationToken cancellationToken = default)
    {
        var agreement = context.Model;

        Normalize(agreement);

        if (!State().IsMatch(agreement.Work ?? string.Empty))
        {
            context.Result.Fail(new ValidationResult(S["Enter the state the person works in, such as US-NJ."], [nameof(IncomeTaxReciprocity.Work)]));
        }

        if (!State().IsMatch(agreement.Home ?? string.Empty))
        {
            context.Result.Fail(new ValidationResult(S["Enter the state the person lives in, such as US-PA."], [nameof(IncomeTaxReciprocity.Home)]));
        }

        if (!context.Result.Succeeded)
        {
            return;
        }

        if (agreement.Home == agreement.Work)
        {
            context.Result.Fail(new ValidationResult(S["An agreement is between two different states."], [nameof(IncomeTaxReciprocity.Home)]));
        }

        if (agreement.EffectiveTo < agreement.EffectiveFrom)
        {
            context.Result.Fail(new ValidationResult(S["The last day can't be before the first day."], [nameof(IncomeTaxReciprocity.EffectiveTo)]));
        }

        if ((await _store.GetAllAsync(cancellationToken)).Any(other => other.ItemId != agreement.ItemId
            && other.Home == agreement.Home
            && other.Work == agreement.Work
            && (other.EffectiveFrom ?? DateOnly.MinValue) <= (agreement.EffectiveTo ?? DateOnly.MaxValue)
            && (agreement.EffectiveFrom ?? DateOnly.MinValue) <= (other.EffectiveTo ?? DateOnly.MaxValue)))
        {
            context.Result.Fail(new ValidationResult(S["There is already an agreement of these two states on some of these days."], [nameof(IncomeTaxReciprocity.EffectiveFrom)]));
        }
    }

    private static void Normalize(IncomeTaxReciprocity agreement)
    {
        agreement.Home = agreement.Home?.Trim().ToUpperInvariant();
        agreement.Work = agreement.Work?.Trim().ToUpperInvariant();
        agreement.Certificate = string.IsNullOrWhiteSpace(agreement.Certificate) ? null : agreement.Certificate.Trim();
    }

    [GeneratedRegex("^[A-Z]{2}-[A-Z0-9]{1,3}$", RegexOptions.CultureInvariant)]
    private static partial Regex State();
}
