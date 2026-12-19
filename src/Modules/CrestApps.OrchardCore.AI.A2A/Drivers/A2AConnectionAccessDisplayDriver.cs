using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.AI.A2A.Drivers;

/// <summary>
/// Edits who may call the remote agents of an A2A connection, what they do and whether each call needs an approval
/// (<see cref="A2AConnectionAccessMetadata"/>). A connection saved without a rule needs its own permission and is
/// External.
/// </summary>
internal sealed class A2AConnectionAccessDisplayDriver : DisplayDriver<A2AConnection>
{
    private readonly AIToolAccessRuleEditor _ruleEditor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="A2AConnectionAccessDisplayDriver"/> class.
    /// </summary>
    /// <param name="ruleEditor">The access rule editor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public A2AConnectionAccessDisplayDriver(
        AIToolAccessRuleEditor ruleEditor,
        IStringLocalizer<A2AConnectionAccessDisplayDriver> stringLocalizer)
    {
        _ruleEditor = ruleEditor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(A2AConnection connection, BuildEditorContext context)
    {
        return Initialize<AIToolAccessRuleViewModel>("AIToolAccessRule_Edit", async model =>
        {
            connection.TryGet<A2AConnectionAccessMetadata>(out var access);

            await _ruleEditor.PopulateConnectionAsync(model, access, GetResource(connection));

            model.Hint = S["The rule decides who is offered the remote agents of this connection and who may call them, on every path."];
        }).Location(l => l.Zone("Content", "3").Card(AIToolAccessRuleEditor.CardName, "30"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(A2AConnection connection, UpdateEditorContext context)
    {
        var model = new AIToolAccessRuleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var access = connection.TryGet<A2AConnectionAccessMetadata>(out var stored)
            ? stored
            : new A2AConnectionAccessMetadata();

        await _ruleEditor.UpdateConnectionAsync(model, access, context.Updater.ModelState, Prefix, AIToolAccessResourceType.A2AConnection);

        connection.Put(access);

        return Edit(connection, context);
    }

    private static AIToolAccessResource GetResource(A2AConnection connection)
        => new(AIToolAccessResourceType.A2AConnection, connection.ItemId, connection.DisplayText);
}
