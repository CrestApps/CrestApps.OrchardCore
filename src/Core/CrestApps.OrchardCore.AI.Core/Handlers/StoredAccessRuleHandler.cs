using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using System.ComponentModel.DataAnnotations;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Keeps an access rule that can't be read, such as one imported with a mistyped value, from opening its record or
/// breaking what reads it. A record saved or loaded with such a rule gets the closed one: the record's own permission,
/// which an administrator grants. Validation refuses the record and names the rule.
/// </summary>
/// <typeparam name="TRecord">The record, such as an AI profile or a tool instance.</typeparam>
/// <typeparam name="TRule">The access rule it keeps in its properties.</typeparam>
public sealed class StoredAccessRuleHandler<TRecord, TRule> : CatalogEntryHandlerBase<TRecord>
    where TRecord : CatalogItem
    where TRule : AIToolCallerSettings, new()
{
    // The records an update brought an unreadable rule to. They were closed before they were saved, so validation, which
    // a recipe runs after the update, would find nothing to report.
    private readonly HashSet<TRecord> _refused = new(ReferenceEqualityComparer.Instance);
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StoredAccessRuleHandler{TRecord, TRule}"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StoredAccessRuleHandler(
        ILogger<StoredAccessRuleHandler<TRecord, TRule>> logger,
        IStringLocalizer<StoredAccessRuleHandler<TRecord, TRule>> stringLocalizer)
    {
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task LoadedAsync(LoadedContext<TRecord> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        CloseUnreadable(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<TRecord> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (CloseUnreadable(context.Model))
        {
            _refused.Add(context.Model);
        }
        else
        {
            _refused.Remove(context.Model);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task CreatingAsync(CreatingContext<TRecord> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        CloseUnreadable(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task ValidatingAsync(ValidatingContext<TRecord> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (_refused.Contains(context.Model) || !context.Model.CanRead<TRule>())
        {
            context.Result.Fail(new ValidationResult(S["The access rule '{0}' can't be read. Check the names of its values, such as its callers.", typeof(TRule).Name], [typeof(TRule).Name]));
        }

        return Task.CompletedTask;
    }

    private bool CloseUnreadable(TRecord record)
    {
        if (record is null || record.CanRead<TRule>())
        {
            return false;
        }

        _logger.LogError(
            "The access rule '{Rule}' of the {RecordType} '{ItemId}' can't be read, so only its own permission gives access to it. Open the record and save who may use it.",
            typeof(TRule).Name,
            typeof(TRecord).Name,
            record.ItemId.SanitizeLogValue());

        record.Put(CreateClosed());

        return true;
    }

    private static TRule CreateClosed()
    {
        var rule = new TRule();

        // What the tool does was in the rule too, so it counts as the most dangerous kind until someone says otherwise.
        switch (rule)
        {
            case AIToolInstanceAccessMetadata instance:
                instance.Kind = AIToolKind.Security;
                instance.RequiresApproval = true;
                break;
            case AIToolConnectionAccessSettings connection:
                connection.Kind = AIToolKind.Security;
                connection.RequiresApproval = true;
                break;
        }

        return rule;
    }
}
