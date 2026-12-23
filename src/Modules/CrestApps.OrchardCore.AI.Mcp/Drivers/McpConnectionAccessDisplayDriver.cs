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

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpConnectionAccessDisplayDriver"/> class.
    /// </summary>
    /// <param name="ruleEditor">The access rule editor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpConnectionAccessDisplayDriver(
        AIToolAccessRuleEditor ruleEditor,
        IStringLocalizer<McpConnectionAccessDisplayDriver> stringLocalizer)
    {
        _ruleEditor = ruleEditor;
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
                var storedRules = GetRules(connection, access);

                model.Tools = GetToolNames(connection, access)
                    .Select(name => ToRow(name, storedRules.GetValueOrDefault(name)))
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

        // Tool names are matched ignoring case, as the tools are, so a rule stays on its tool when the server changes only
        // the case of its name.
        var storedTools = GetRules(connection, access);

        // What was stored, before the posted values are copied over it, to find what a save loosens.
        var storedConnection = Snapshot(access);
        var storedRows = storedTools.ToDictionary(pair => pair.Key, pair => Snapshot(pair.Value), StringComparer.OrdinalIgnoreCase);

        // A rule can be set only for an accepted tool, which is the only kind ever offered, or kept for a tool that has
        // one: a rule for a name the server never listed would only make the connection look usable.
        var ruleNames = new HashSet<string>(GetToolNames(connection, access), StringComparer.OrdinalIgnoreCase);

        var resource = GetResource(connection);

        await _ruleEditor.UpdateConnectionAsync(model, access, context.Updater.ModelState, Prefix, resource);

        // A tool that inherits the connection's choice is loosened by the connection's own change, checked above.
        var connectionLoosening = AIToolAccessRuleEditor.GetLoosening(
            AIToolAccessRuleEditor.GetConnectionLevel(storedConnection, resource),
            AIToolAccessRuleEditor.GetConnectionLevel(access, resource));

        var tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.OrdinalIgnoreCase);
        var posted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < (toolsModel.Tools?.Count ?? 0); i++)
        {
            var row = toolsModel.Tools[i];
            var name = row?.Name?.Trim();

            if (string.IsNullOrEmpty(name) || name.Length > _maxToolNameLength || !ruleNames.Contains(name) || !posted.Add(name))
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
                GetToolLevel(storedConnection, storedRow, resource),
                GetToolLevel(access, new AIToolConnectionAccessSettings { Callers = rule.Callers, Permissions = [.. rule.Permissions], Kind = rule.Kind, RequiresApproval = rule.RequiresApproval }, resource),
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

        // A stored override whose row was not posted stays as it is: removing one is done by choosing "Same as the
        // connection" on its row, which is checked above like any other change, so a post that leaves a row out cannot
        // drop a stricter rule and let the tool fall back to the connection's.
        foreach (var (name, settings) in storedTools)
        {
            if (!posted.Contains(name))
            {
                tools.TryAdd(name, settings);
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

    internal static AIToolAccessLevel GetToolLevel(AIToolConnectionAccessSettings connection, AIToolConnectionAccessSettings tool, AIToolAccessResource resource)
    {
        var level = AIToolAccessRuleEditor.GetConnectionLevel(connection, resource);

        if (tool is null)
        {
            return level;
        }

        var kind = tool.Kind != AIToolKind.Unspecified && Enum.IsDefined(tool.Kind) ? tool.Kind : level.Kind;

        // A tool left on the default takes the connection's callers, and with them the connection's permissions.
        return new AIToolAccessLevel(
            tool.Callers != AIToolCallers.Default ? tool.Callers : level.Callers,
            kind,
            level.RequiresApproval || tool.RequiresApproval || kind.RequiresApproval(),
            tool.Callers != AIToolCallers.Default ? AIToolAccessRuleEditor.GetCallerPermissions(tool, resource) : level.Permissions);
    }

    // The stored rules by tool name, ignoring case, each the one the gate enforces for the tool: for an accepted tool, the
    // rule Core's GetToolSettings finds for its name (stored under that exact name, or else the strictest of the other
    // casings); for any other name, the first casing in ordinal order. The editor shows and changes the rule that is
    // enforced, never another casing's, and saves one rule per tool, as CrestApps.Core requires.
    internal static Dictionary<string, AIToolConnectionAccessSettings> GetRules(McpConnection connection, McpConnectionAccessMetadata access)
    {
        var rules = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, settings) in (access?.Tools ?? []).OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!string.IsNullOrEmpty(name) && settings is not null)
            {
                rules.TryAdd(name, settings);
            }
        }

        if (connection is not null && connection.TryGet<McpConnectionToolPins>(out var pins) && pins.Tools is not null)
        {
            foreach (var name in pins.Tools.Keys)
            {
                if (access?.GetToolSettings(name) is { } enforced)
                {
                    rules[name] = enforced;
                }
            }
        }

        return rules;
    }

    private static IEnumerable<string> GetToolNames(McpConnection connection, McpConnectionAccessMetadata access)
    {
        // The accepted tools' names come first, so a rule saved under another case shows on its tool's row.
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Only accepted tools are ever offered, so they and the tools that already have an override are the ones a rule
        // can be set for.
        if (connection.TryGet<McpConnectionToolPins>(out var pins) && pins.Tools is not null)
        {
            names.UnionWith(pins.Tools.Keys);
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
