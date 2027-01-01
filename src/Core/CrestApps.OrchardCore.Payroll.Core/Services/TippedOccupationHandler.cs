using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stamps the tipped occupations and checks them: three digits, each once, with a name.
/// </summary>
public sealed class TippedOccupationHandler : CatalogEntryHandlerBase<TippedOccupation>
{
    private readonly TippedOccupationStore _store;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TippedOccupationHandler"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TippedOccupationHandler(TippedOccupationStore store, IClock clock, IStringLocalizer<TippedOccupationHandler> stringLocalizer)
    {
        _store = store;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<TippedOccupation> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<TippedOccupation> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<TippedOccupation> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<TippedOccupation> context, CancellationToken cancellationToken = default)
    {
        var occupation = context.Model;

        occupation.Code = occupation.Code?.Trim();
        occupation.Title = occupation.Title?.Trim();

        if (!TippedOccupationCodes.IsCode(occupation.Code))
        {
            context.Result.Fail(new ValidationResult(S["A tipped occupation code has three digits, such as 102."], [nameof(TippedOccupation.Code)]));
        }
        else if ((await _store.GetAllAsync(cancellationToken)).Any(other => other.ItemId != occupation.ItemId && other.Code == occupation.Code))
        {
            context.Result.Fail(new ValidationResult(S["Another occupation has this code."], [nameof(TippedOccupation.Code)]));
        }

        if (string.IsNullOrEmpty(occupation.Title))
        {
            context.Result.Fail(new ValidationResult(S["Enter the name of the occupation."], [nameof(TippedOccupation.Title)]));
        }
    }
}
