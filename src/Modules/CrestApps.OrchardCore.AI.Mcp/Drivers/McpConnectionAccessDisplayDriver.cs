using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

/// <summary>
/// Edits who may call the remote tools of an MCP connection, what they do and whether each call needs an approval,
/// with an override per remote tool (<see cref="McpConnectionAccessMetadata"/>). A connection saved without a rule
/// needs its own permission and is External.
/// </summary>
internal sealed class McpConnectionAccessDisplayDriver : DisplayDriver<McpConnection>
{
    private const int _maxToolNameLength = 256;

    private static readonly LocalizationSource _toolRulesCard = LocalizationSource.Create<McpConnectionAccessDisplayDriver>("Rules of single tools");

    private readonly AIToolAccessRuleEditor _ruleEditor;
    private readonly IMcpToolPinService _pinService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpConnectionAccessDisplayDriver"/> class.
    /// </summary>
    /// <param name="ruleEditor">The access rule editor.</param>
    /// <param name="pinService">The pin service, for the tools the connection offers.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpConnectionAccessDisplayDriver(
        AIToolAccessRuleEditor ruleEditor,
        IMcpToolPinService pinService,
        IStringLocalizer<McpConnectionAccessDisplayDriver> stringLocalizer)
    {
        _ruleEditor = ruleEditor;
        _pinService = pinService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(McpConnection connection, BuildEditorContext context)
    {
        connection.TryGet<McpConnectionAccessMetadata>(out var access);

        return Combine(
            Initialize<AIToolAccessRuleViewModel>("AIToolAccessRule_Edit", async model =>
            {
                await _ruleEditor.PopulateConnectionAsync(model, access, GetResource(connection));

                model.Hint = S["The rule decides who is offered the remote tools of this connection and who may call them, on every path. A tool's own rule below overrides it."];
            }).Location(l => l.Zone("Content", "5").Card(AIToolAccessRuleEditor.CardName, "50")),
            Initialize<McpConnectionToolAccessViewModel>("McpConnectionToolAccess_Edit", async model =>
            {
                model.ConnectionId = context is { IsNew: true } ? null : connection.ItemId;
                model.Tools = GetToolNames(connection, access, _pinService)
                    .Select(name => ToRow(name, access?.Tools?.GetValueOrDefault(name)))
                    .ToList();

                // Each row lists the site's permissions plus its own saved ones that are not known any more, so saving
                // the editor does not drop them without anyone noticing.
                foreach (var row in model.Tools)
                {
                    var rules = new AIToolAccessRuleViewModel { Permissions = row.Permissions };

                    await _ruleEditor.PopulateOptionsAsync(rules);

                    row.PermissionOptions = rules.PermissionOptions;
                }
            }).Location(l => l.Zone("Content", "5").Card(_toolRulesCard, "55")));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(McpConnection connection, UpdateEditorContext context)
    {
        var model = new AIToolAccessRuleViewModel();
        var toolsModel = new McpConnectionToolAccessViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        await context.Updater.TryUpdateModelAsync(toolsModel, Prefix);

        var access = connection.TryGet<McpConnectionAccessMetadata>(out var stored)
            ? stored
            : new McpConnectionAccessMetadata();

        var storedTools = access.Tools ?? new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal);

        // What was stored, before the posted values are copied over it, to find what a save loosens.
        var storedConnection = Snapshot(access);
        var storedRows = storedTools.ToDictionary(pair => pair.Key, pair => Snapshot(pair.Value), StringComparer.Ordinal);

        await _ruleEditor.UpdateConnectionAsync(model, access, context.Updater.ModelState, Prefix, AIToolAccessResourceType.McpConnection);

        // A tool that inherits the connection's choice is loosened by the connection's own change, checked above.
        var connectionLoosening = AIToolAccessRuleEditor.GetLoosening(
            AIToolAccessRuleEditor.GetConnectionLevel(storedConnection),
            AIToolAccessRuleEditor.GetConnectionLevel(access));

        var tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal);

        for (var i = 0; i < toolsModel.Tools.Count; i++)
        {
            var row = toolsModel.Tools[i];
            var name = row?.Name?.Trim();

            if (string.IsNullOrEmpty(name) || name.Length > _maxToolNameLength || tools.ContainsKey(name))
            {
                continue;
            }

            var prefix = $"{Prefix}.{nameof(McpConnectionToolAccessViewModel.Tools)}[{i}]";

            if (!Enum.IsDefined(row.Kind))
            {
                context.Updater.ModelState.AddModelError(prefix + "." + nameof(row.Kind), S["Choose what the tool does."]);

                continue;
            }

            var settings = storedTools.TryGetValue(name, out var storedTool)
                ? storedTool
                : new AIToolConnectionAccessSettings();

            var rule = new AIToolAccessRuleViewModel
            {
                Callers = row.Callers,
                Permissions = row.Permissions ?? [],
                Kind = row.Kind,
                RequiresApproval = row.RequiresApproval,
            };

            var storedRow = storedRows.GetValueOrDefault(name);

            var refused = await _ruleEditor.ValidateLooseningAsync(
                AIToolAccessResourceType.McpConnection,
                GetToolLevel(storedConnection, storedRow),
                GetToolLevel(access, new AIToolConnectionAccessSettings { Callers = rule.Callers, Kind = rule.Kind, RequiresApproval = rule.RequiresApproval }),
                context.Updater.ModelState,
                prefix,
                connectionLoosening);

            AIToolAccessRuleEditor.KeepStored(rule, refused, storedRow, storedRow?.Kind ?? AIToolKind.Unspecified, storedRow?.RequiresApproval ?? false);

            var kind = rule.Kind == AIToolKind.Unspecified ? access.Kind : rule.Kind;

            await _ruleEditor.ValidateAsync(rule, settings, AIToolAccessRuleEditor.IsAnyoneAllowed(kind), context.Updater.ModelState, prefix);

            AIToolAccessRuleEditor.Apply(rule, settings);
            settings.Kind = rule.Kind;
            settings.RequiresApproval = rule.RequiresApproval;

            // A row that keeps every choice of the connection is not stored.
            if (settings.Callers != AIToolCallers.Default || settings.Kind != AIToolKind.Unspecified || settings.RequiresApproval)
            {
                tools[name] = settings;
            }
        }

        access.Tools = tools;
        connection.Put(access);

        return Edit(connection, context);
    }

    private static AIToolConnectionAccessSettings Snapshot(AIToolConnectionAccessSettings settings)
        => new()
        {
            Callers = settings.Callers,
            Permissions = [.. settings.GetPermissionNames()],
            Kind = settings.Kind,
            RequiresApproval = settings.RequiresApproval,
        };

    private static AIToolAccessLevel GetToolLevel(AIToolConnectionAccessSettings connection, AIToolConnectionAccessSettings tool)
    {
        var level = AIToolAccessRuleEditor.GetConnectionLevel(connection);

        if (tool is null)
        {
            return level;
        }

        var kind = tool.Kind != AIToolKind.Unspecified && Enum.IsDefined(tool.Kind) ? tool.Kind : level.Kind;

        return new AIToolAccessLevel(
            tool.Callers != AIToolCallers.Default ? tool.Callers : level.Callers,
            kind,
            level.RequiresApproval || tool.RequiresApproval || kind.RequiresApproval());
    }

    private static IEnumerable<string> GetToolNames(McpConnection connection, McpConnectionAccessMetadata access, IMcpToolPinService pinService)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        if (connection.TryGet<McpConnectionToolPins>(out var pins) && pins.Tools is not null)
        {
            names.UnionWith(pins.Tools.Keys);
        }
        else if (!string.IsNullOrEmpty(connection.ItemId) && pinService?.GetChanges(connection, null) is { } changes)
        {
            // A connection without stored pins offers the first listing kept in memory until its tools are accepted:
            // compared with no listing, each of its tools shows as removed.
            names.UnionWith(changes.Where(change => change.State != McpToolPinState.New).Select(change => change.Name));
        }

        if (access?.Tools is not null)
        {
            names.UnionWith(access.Tools.Keys);
        }

        return names.Order(StringComparer.OrdinalIgnoreCase);
    }

    private static McpToolAccessRowViewModel ToRow(string name, AIToolConnectionAccessSettings settings)
        => new()
        {
            Name = name,
            Callers = settings is not null && Enum.IsDefined(settings.Callers) ? settings.Callers : AIToolCallers.Default,
            Permissions = settings is null ? [] : [.. settings.GetPermissionNames()],
            Kind = settings is not null && Enum.IsDefined(settings.Kind) ? settings.Kind : AIToolKind.Unspecified,
            RequiresApproval = settings?.RequiresApproval ?? false,
        };

    private static AIToolAccessResource GetResource(McpConnection connection)
        => new(AIToolAccessResourceType.McpConnection, connection.ItemId, connection.DisplayText);
}
