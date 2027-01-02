using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Stamps posting rules and checks they have a name and a source.
/// </summary>
public sealed class BillingPostingRuleHandler : CatalogEntryHandlerBase<BillingPostingRule>
{
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public BillingPostingRuleHandler(IClock clock, IStringLocalizer<BillingPostingRuleHandler> stringLocalizer)
    {
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task InitializedAsync(InitializedContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
    {
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task ValidatingAsync(ValidatingContext<BillingPostingRule> context, CancellationToken cancellationToken = default)
    {
        var rule = context.Model;

        rule.Name = rule.Name?.Trim();
        rule.SourceType = rule.SourceType?.Trim();

        if (string.IsNullOrEmpty(rule.Name))
        {
            context.Result.Fail(new ValidationResult(S["Enter a name."], [nameof(BillingPostingRule.Name)]));
        }

        if (string.IsNullOrEmpty(rule.SourceType))
        {
            context.Result.Fail(new ValidationResult(S["Choose the source whose items the rule approves."], [nameof(BillingPostingRule.SourceType)]));
        }

        if (rule.MaximumAmount is < 0m)
        {
            context.Result.Fail(new ValidationResult(S["The largest amount can't be negative."], [nameof(BillingPostingRule.MaximumAmount)]));
        }

        if (rule.CreatedUtc == default)
        {
            rule.CreatedUtc = _clock.UtcNow;
        }

        return Task.CompletedTask;
    }
}
