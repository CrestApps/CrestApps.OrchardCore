using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Fills and checks the "Who may use it" editor (<see cref="AIToolAccessRuleViewModel"/>) of every tool configured as
/// data, so tool instances, remote connections, agents, prompts and resources pick and validate a rule the same way,
/// with the rules CrestApps.Core's catalog validation applies.
/// </summary>
public sealed class AIToolAccessRuleEditor
{
    private static readonly AIToolKind[] _kinds =
    [
        AIToolKind.Read,
        AIToolKind.Write,
        AIToolKind.External,
        AIToolKind.Destructive,
        AIToolKind.Security,
    ];

    /// <summary>
    /// Gets the name of the card every "Who may use it" editor is placed in.
    /// </summary>
    public static readonly LocalizationSource CardName = LocalizationSource.Create<AIToolAccessRuleEditor>("Who may use it");

    private readonly IPermissionService _permissionService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolAccessRuleEditor"/> class.
    /// </summary>
    /// <param name="permissionService">The service that lists the permissions of the enabled features.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the person who saves the rule.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolAccessRuleEditor(
        IPermissionService permissionService,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AIToolAccessRuleEditor> stringLocalizer)
    {
        _permissionService = permissionService;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the kinds a record may have, from the lowest its source allows, in the order of how much they can do.
    /// </summary>
    /// <param name="minimumKind">The lowest kind, or <see cref="AIToolKind.Unspecified"/> for any.</param>
    /// <returns>The kinds.</returns>
    public static IList<AIToolKind> GetKindOptions(AIToolKind minimumKind)
        => [.. _kinds.Where(kind => kind.GetRank() >= minimumKind.GetRank())];

    /// <summary>
    /// Fills the editor from a stored rule.
    /// </summary>
    /// <param name="model">The editor.</param>
    /// <param name="settings">The stored rule, or <see langword="null"/> for a record saved without one.</param>
    /// <param name="resource">The record, for its default permission.</param>
    /// <returns>A task that completes when the editor is filled.</returns>
    public async Task PopulateAsync(AIToolAccessRuleViewModel model, AIToolCallerSettings settings, AIToolAccessResource resource)
    {
        ArgumentNullException.ThrowIfNull(model);

        settings ??= new AIToolCallerSettings();

        model.Callers = Enum.IsDefined(settings.Callers) ? settings.Callers : AIToolCallers.Default;
        model.Permissions = [.. settings.GetPermissionNames()];

        var defaultPermission = resource is null ? null : AIToolAccessPermissions.CreateDefaultPermission(resource);

        model.DefaultPermissionName = defaultPermission?.Name;
        model.DefaultPermissionDescription = defaultPermission?.Description?.Value;

        await PopulateOptionsAsync(model);
    }

    /// <summary>
    /// Fills the permissions to pick from, keeping the chosen ones that are not known any more so they can be removed.
    /// </summary>
    /// <param name="model">The editor.</param>
    /// <returns>A task that completes when the options are filled.</returns>
    public async Task PopulateOptionsAsync(AIToolAccessRuleViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var selected = new HashSet<string>(model.Permissions ?? [], StringComparer.OrdinalIgnoreCase);
        var options = new List<SelectListItem>();

        foreach (var permission in (await _permissionService.GetPermissionsAsync())
            .DistinctBy(permission => permission.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(permission => permission.Description?.Value ?? permission.Name, StringComparer.OrdinalIgnoreCase))
        {
            var description = permission.Description?.Value;

            options.Add(new SelectListItem(
                string.IsNullOrWhiteSpace(description) ? permission.Name : $"{description} ({permission.Name})",
                permission.Name,
                selected.Remove(permission.Name)));
        }

        // A permission whose feature is disabled is kept, so saving the editor does not drop it without anyone noticing.
        foreach (var name in selected.Order(StringComparer.OrdinalIgnoreCase))
        {
            options.Add(new SelectListItem(S["{0} (not available)", name], name, true));
        }

        model.PermissionOptions = options;
    }

    /// <summary>
    /// Checks a posted rule and adds an error to the model state for each problem: who may call it must be set, a
    /// permission rule needs known permissions the person saving it holds (unless it was saved with them before), and
    /// anyone is refused where the kind or the source does not allow it.
    /// </summary>
    /// <param name="model">The posted editor.</param>
    /// <param name="previous">The stored rule, or <see langword="null"/>.</param>
    /// <param name="anyoneAllowed">Whether anyone may call the record, from its effective kind and its source.</param>
    /// <param name="modelState">The model state.</param>
    /// <param name="prefix">The prefix of the editor's fields.</param>
    /// <returns><see langword="true"/> when the rule is valid.</returns>
    public async Task<bool> ValidateAsync(
        AIToolAccessRuleViewModel model,
        AIToolCallerSettings previous,
        bool anyoneAllowed,
        ModelStateDictionary modelState,
        string prefix)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(modelState);

        var valid = true;

        if (!Enum.IsDefined(model.Callers))
        {
            modelState.AddModelError(prefix, nameof(model.Callers), S["Choose who may call the tool."]);

            return false;
        }

        if (model.Callers == AIToolCallers.Anyone && !anyoneAllowed)
        {
            modelState.AddModelError(prefix, nameof(model.Callers), S["Anyone may not call this tool: it destroys data, changes security settings, or comes from a source that does not let anyone call its tools. Choose signed-in users or a permission."]);
            valid = false;
        }

        if (model.Callers != AIToolCallers.Permissions)
        {
            return valid;
        }

        var names = GetPermissionNames(model);

        if (names.Count == 0)
        {
            modelState.AddModelError(prefix, nameof(model.Permissions), S["Choose at least one permission that lets a caller call the tool."]);

            return false;
        }

        var stored = new HashSet<string>(previous?.Callers == AIToolCallers.Permissions ? previous.GetPermissionNames() : [], StringComparer.OrdinalIgnoreCase);
        var user = _httpContextAccessor.HttpContext?.User;

        foreach (var name in names)
        {
            var permission = await _permissionService.FindByNameAsync(name);

            if (permission is null)
            {
                // A name saved before, whose feature is now disabled, may stay; nobody gets in by it until it is back.
                if (!stored.Contains(name))
                {
                    modelState.AddModelError(prefix, nameof(model.Permissions), S["'{0}' is not the name of a permission.", name]);
                    valid = false;
                }

                continue;
            }

            // Choosing a permission hands the tool to every role that holds it, so only someone who holds it may add it.
            if (!stored.Contains(name) && (user is null || !await _authorizationService.AuthorizeAsync(user, permission)))
            {
                modelState.AddModelError(prefix, nameof(model.Permissions), S["You can only choose permissions you hold. You don't hold '{0}'.", name]);
                valid = false;
            }
        }

        return valid;
    }

    /// <summary>
    /// Fills the editor of a remote connection's rule (an MCP or A2A connection): who may call its tools, what they do
    /// (External when not set) and whether each call needs an approval.
    /// </summary>
    /// <param name="model">The editor.</param>
    /// <param name="settings">The stored rule, or <see langword="null"/> for a connection saved without one.</param>
    /// <param name="resource">The connection, for its default permission.</param>
    /// <returns>A task that completes when the editor is filled.</returns>
    public async Task PopulateConnectionAsync(AIToolAccessRuleViewModel model, AIToolConnectionAccessSettings settings, AIToolAccessResource resource)
    {
        ArgumentNullException.ThrowIfNull(model);

        await PopulateAsync(model, settings, resource);

        model.ShowKind = true;
        model.ShowApproval = true;
        model.MinimumKind = AIToolKind.Unspecified;
        model.DefaultKind = AIToolKind.External;
        model.Kind = GetConnectionKind(settings?.Kind ?? AIToolKind.Unspecified);
        model.KindOptions = GetKindOptions(AIToolKind.Unspecified);
        model.RequiresApproval = settings?.RequiresApproval ?? false;
        model.AllowsAnyone = IsAnyoneAllowed(model.Kind);
    }

    /// <summary>
    /// Checks a posted connection rule and, when it is valid, copies it to the stored one.
    /// </summary>
    /// <param name="model">The posted editor.</param>
    /// <param name="settings">The stored rule to change; it holds the permissions saved before.</param>
    /// <param name="modelState">The model state.</param>
    /// <param name="prefix">The prefix of the editor's fields.</param>
    /// <returns><see langword="true"/> when the rule is valid.</returns>
    public async Task<bool> UpdateConnectionAsync(AIToolAccessRuleViewModel model, AIToolConnectionAccessSettings settings, ModelStateDictionary modelState, string prefix)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(modelState);

        var valid = true;

        if (!Enum.IsDefined(model.Kind))
        {
            modelState.AddModelError(prefix, nameof(model.Kind), S["Choose what the tool does."]);
            valid = false;
        }

        var kind = GetConnectionKind(model.Kind);

        valid &= await ValidateAsync(model, settings, IsAnyoneAllowed(kind), modelState, prefix);

        Apply(model, settings);
        settings.Kind = kind;
        settings.RequiresApproval = model.RequiresApproval;

        return valid;
    }

    /// <summary>
    /// Determines whether anyone may call a tool of a kind: never one that deletes data or changes security settings.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when anyone may call it.</returns>
    public static bool IsAnyoneAllowed(AIToolKind kind)
        => kind is not (AIToolKind.Destructive or AIToolKind.Security);

    private static AIToolKind GetConnectionKind(AIToolKind kind)
        => kind == AIToolKind.Unspecified || !Enum.IsDefined(kind) ? AIToolKind.External : kind;

    /// <summary>
    /// Copies who may call the tool from a posted editor to a stored rule.
    /// </summary>
    /// <param name="model">The posted editor.</param>
    /// <param name="settings">The stored rule to change.</param>
    public static void Apply(AIToolAccessRuleViewModel model, AIToolCallerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(settings);

        settings.Callers = Enum.IsDefined(model.Callers) ? model.Callers : AIToolCallers.Default;
        settings.Permissions = settings.Callers == AIToolCallers.Permissions
            ? [.. GetPermissionNames(model)]
            : [];
    }

    private static List<string> GetPermissionNames(AIToolAccessRuleViewModel model)
        => [.. (model.Permissions ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)];
}
