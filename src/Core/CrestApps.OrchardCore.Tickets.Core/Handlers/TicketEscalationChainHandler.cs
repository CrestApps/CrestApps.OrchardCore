using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Core.Handlers;

/// <summary>
/// Checks an escalation chain, from the editor and a recipe alike: a desk that exists, one chain per desk, and steps that
/// do something. A step without an id gets one, which the tickets keep once it ran for a timer.
/// </summary>
public sealed class TicketEscalationChainHandler : CatalogEntryHandlerBase<TicketEscalationChain>
{
    /// <summary>
    /// The most steps a chain has.
    /// </summary>
    public const int MaxSteps = 20;

    private readonly ICatalog<TicketDesk> _desks;
    private readonly ICatalog<TicketEscalationChain> _chains;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEscalationChainHandler"/> class.
    /// </summary>
    /// <param name="desks">The desks.</param>
    /// <param name="chains">The chains.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketEscalationChainHandler(ICatalog<TicketDesk> desks, ICatalog<TicketEscalationChain> chains, IStringLocalizer<TicketEscalationChainHandler> stringLocalizer)
    {
        _desks = desks;
        _chains = chains;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task CreatingAsync(CreatingContext<TicketEscalationChain> context, CancellationToken cancellationToken = default)
    {
        GiveIds(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<TicketEscalationChain> context, CancellationToken cancellationToken = default)
    {
        GiveIds(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<TicketEscalationChain> context, CancellationToken cancellationToken = default)
    {
        var chain = context.Model;

        // A chain that runs needs its desk; a copy is kept off, without a desk, until it is reviewed.
        if (string.IsNullOrWhiteSpace(chain.DeskId))
        {
            if (chain.Enabled)
            {
                context.Result.Fail(new ValidationResult(S["Choose the desk the chain escalates."], [nameof(TicketEscalationChain.DeskId)]));
            }
        }
        else if (await _desks.FindByIdAsync(chain.DeskId.Trim(), cancellationToken) is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose the desk the chain escalates."], [nameof(TicketEscalationChain.DeskId)]));
        }
        else if ((await _chains.GetAllAsync(cancellationToken)).Any(other => other.ItemId != chain.ItemId && other.DeskId == chain.DeskId))
        {
            context.Result.Fail(new ValidationResult(S["The desk has an escalation chain already; add the steps to it."], [nameof(TicketEscalationChain.DeskId)]));
        }

        if (chain.Steps?.Count > MaxSteps)
        {
            context.Result.Fail(new ValidationResult(S["A chain has {0} steps at most.", MaxSteps], [nameof(TicketEscalationChain.Steps)]));
        }

        foreach (var step in chain.Steps ?? [])
        {
            if (step is null || !Enum.IsDefined(step.Trigger))
            {
                context.Result.Fail(new ValidationResult(S["Choose what starts each step."], [nameof(TicketEscalationChain.Steps)]));

                break;
            }

            if (!step.NotifyTeamLead && step.NotifyUserIds is not { Count: > 0 } && step.NotifyRoles is not { Count: > 0 } && string.IsNullOrEmpty(step.ReassignTeamId) && !step.RaisePriority && !step.RaiseLevel)
            {
                context.Result.Fail(new ValidationResult(S["The step {0} does nothing; choose at least one action.", step.Name ?? string.Empty], [nameof(TicketEscalationChain.Steps)]));
            }
        }
    }

    private static void GiveIds(TicketEscalationChain chain)
    {
        foreach (var step in chain.Steps ?? [])
        {
            if (step is not null && string.IsNullOrWhiteSpace(step.Id))
            {
                step.Id = UniqueId.GenerateId();
            }
        }
    }
}
