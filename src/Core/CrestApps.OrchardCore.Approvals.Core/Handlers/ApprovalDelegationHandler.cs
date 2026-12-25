using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals.Core.Handlers;

/// <summary>
/// Fills approval delegations from recipes, stamps them and checks them with
/// <see cref="IApprovalDelegationService.Validate"/>.
/// </summary>
public sealed class ApprovalDelegationHandler : CatalogEntryHandlerBase<ApprovalDelegation>
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IClock _clock;
    private readonly IApprovalDelegationService _delegations;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="delegations">The delegation rules.</param>
    public ApprovalDelegationHandler(IClock clock, IApprovalDelegationService delegations)
    {
        _clock = clock;
        _delegations = delegations;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<ApprovalDelegation> context, CancellationToken cancellationToken = default)
    {
        Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<ApprovalDelegation> context, CancellationToken cancellationToken = default)
    {
        Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task CreatingAsync(CreatingContext<ApprovalDelegation> context, CancellationToken cancellationToken = default)
    {
        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task ValidatingAsync(ValidatingContext<ApprovalDelegation> context, CancellationToken cancellationToken = default)
    {
        foreach (var error in _delegations.Validate(context.Model))
        {
            context.Result.Fail(new ValidationResult(error));
        }

        return Task.CompletedTask;
    }

    private static void Populate(ApprovalDelegation delegation, JsonNode data)
    {
        if (data is not JsonObject json || json.Deserialize<ApprovalDelegation>(_jsonOptions) is not { } values)
        {
            return;
        }

        delegation.DelegatorUserId = json.ContainsKey(nameof(ApprovalDelegation.DelegatorUserId)) ? values.DelegatorUserId?.Trim() : delegation.DelegatorUserId;
        delegation.DelegatorName = json.ContainsKey(nameof(ApprovalDelegation.DelegatorName)) ? values.DelegatorName : delegation.DelegatorName;
        delegation.DelegateUserId = json.ContainsKey(nameof(ApprovalDelegation.DelegateUserId)) ? values.DelegateUserId?.Trim() : delegation.DelegateUserId;
        delegation.DelegateName = json.ContainsKey(nameof(ApprovalDelegation.DelegateName)) ? values.DelegateName : delegation.DelegateName;
        delegation.StartsOn = json.ContainsKey(nameof(ApprovalDelegation.StartsOn)) ? values.StartsOn : delegation.StartsOn;
        delegation.EndsOn = json.ContainsKey(nameof(ApprovalDelegation.EndsOn)) ? values.EndsOn : delegation.EndsOn;
        delegation.Types = json.ContainsKey(nameof(ApprovalDelegation.Types)) ? values.Types ?? [] : delegation.Types;
        delegation.Note = json.ContainsKey(nameof(ApprovalDelegation.Note)) ? values.Note : delegation.Note;
    }
}
