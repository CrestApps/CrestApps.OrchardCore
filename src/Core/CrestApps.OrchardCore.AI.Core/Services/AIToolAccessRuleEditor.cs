using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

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
    private readonly IServiceProvider _serviceProvider;

    private Claim[] _visitorClaims;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolAccessRuleEditor"/> class.
    /// </summary>
    /// <param name="permissionService">The service that lists the permissions of the enabled features.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the person who saves the rule.</param>
    /// <param name="serviceProvider">
    /// The services, for the role service (when the Roles feature is on) and the permission granting service, which tell
    /// what the Anonymous role grants to visitors.
    /// </param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolAccessRuleEditor(
        IPermissionService permissionService,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IServiceProvider serviceProvider,
        IStringLocalizer<AIToolAccessRuleEditor> stringLocalizer)
    {
        _permissionService = permissionService;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _serviceProvider = serviceProvider;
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
    public Task<bool> ValidateAsync(
        AIToolAccessRuleViewModel model,
        AIToolCallerSettings previous,
        bool anyoneAllowed,
        ModelStateDictionary modelState,
        string prefix)
        => ValidateAsync(model, previous, anyoneAllowed, modelState, prefix, _httpContextAccessor.HttpContext?.User);

    /// <summary>
    /// Checks a rule saved by <paramref name="user"/> instead of the person of the request, such as a rule an AI tool or
    /// the profiles API saves; see the other overload.
    /// </summary>
    /// <param name="model">The posted editor.</param>
    /// <param name="previous">The stored rule, or <see langword="null"/>.</param>
    /// <param name="anyoneAllowed">Whether anyone may call the record, from its effective kind and its source.</param>
    /// <param name="modelState">The model state.</param>
    /// <param name="prefix">The prefix of the editor's fields.</param>
    /// <param name="user">The person saving the rule, or <see langword="null"/> for nobody, who holds no permission.</param>
    /// <returns><see langword="true"/> when the rule is valid.</returns>
    public async Task<bool> ValidateAsync(
        AIToolAccessRuleViewModel model,
        AIToolCallerSettings previous,
        bool anyoneAllowed,
        ModelStateDictionary modelState,
        string prefix,
        ClaimsPrincipal user)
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

            // A permission the Anonymous role holds lets every visitor in, which is what anyone means. A name saved before
            // may stay, like an unknown one, so a role granted to visitors later does not block every edit of the record;
            // the access gate still keeps visitors from a destructive or security tool whatever permission they hold.
            if (!anyoneAllowed && !stored.Contains(name) && await IsGrantedToVisitorsAsync(permission))
            {
                modelState.AddModelError(prefix, nameof(model.Permissions), S["Visitors hold '{0}', so choosing it would let anyone call this tool, which it may not allow. Choose a permission visitors don't hold.", permission.Description?.Value ?? name]);
                valid = false;
            }
        }

        return valid;
    }

    /// <summary>
    /// Finds how a posted rule loosens a stored one: more callers (signed-in users over a permission, anyone over
    /// signed-in users, or a permission the stored rule did not let in), a kind that does less, or an approval turned
    /// off.
    /// </summary>
    /// <param name="stored">The effective stored rule.</param>
    /// <param name="posted">The effective posted rule.</param>
    /// <returns>What is loosened.</returns>
    public static AIToolAccessLoosening GetLoosening(AIToolAccessLevel stored, AIToolAccessLevel posted)
    {
        var loosening = AIToolAccessLoosening.None;

        var storedRank = GetCallersRank(stored.Callers);
        var postedRank = GetCallersRank(posted.Callers);

        // Both rules admit callers by permission (the record's own when left on the default): another permission hands
        // the record to every role that holds it, so only a set within the stored one is not a loosening.
        if (postedRank > storedRank ||
            (postedRank == 0 && storedRank == 0 && !IsSubsetOf(posted.Permissions, stored.Permissions)))
        {
            loosening |= AIToolAccessLoosening.Callers;
        }

        if (stored.Kind != AIToolKind.Unspecified && posted.Kind != AIToolKind.Unspecified && posted.Kind.GetRank() < stored.Kind.GetRank())
        {
            loosening |= AIToolAccessLoosening.Kind;
        }

        if (stored.RequiresApproval && !posted.RequiresApproval)
        {
            loosening |= AIToolAccessLoosening.Approval;
        }

        return loosening;
    }

    /// <summary>
    /// Refuses a posted rule that loosens the stored one unless the person saving it holds the permission that grants
    /// every record of the type (such as <c>AccessAnyAITool</c> for tool instances): holding the permission to manage
    /// records is not enough to open one to more callers, lower what it does or turn its approval off.
    /// </summary>
    /// <param name="type">The type of record.</param>
    /// <param name="stored">The effective stored rule.</param>
    /// <param name="posted">The effective posted rule.</param>
    /// <param name="modelState">The model state, which receives an error for each refused change.</param>
    /// <param name="prefix">The prefix of the editor's fields.</param>
    /// <param name="ignore">Changes already checked, such as the connection's own when checking one of its tools.</param>
    /// <returns>The changes refused; <see cref="AIToolAccessLoosening.None"/> when the rule may be saved as posted.</returns>
    public Task<AIToolAccessLoosening> ValidateLooseningAsync(
        AIToolAccessResourceType type,
        AIToolAccessLevel stored,
        AIToolAccessLevel posted,
        ModelStateDictionary modelState,
        string prefix,
        AIToolAccessLoosening ignore = AIToolAccessLoosening.None)
        => ValidateLooseningAsync(type, stored, posted, modelState, prefix, _httpContextAccessor.HttpContext?.User, ignore);

    /// <summary>
    /// Refuses a rule saved by <paramref name="user"/> instead of the person of the request, such as a rule an AI tool or
    /// the profiles API saves, when it loosens the stored one; see the other overload.
    /// </summary>
    /// <param name="type">The type of record.</param>
    /// <param name="stored">The effective stored rule.</param>
    /// <param name="posted">The effective posted rule.</param>
    /// <param name="modelState">The model state, which receives an error for each refused change.</param>
    /// <param name="prefix">The prefix of the editor's fields.</param>
    /// <param name="user">The person saving the rule, or <see langword="null"/> for nobody, who holds no permission.</param>
    /// <param name="ignore">Changes already checked.</param>
    /// <returns>The changes refused; <see cref="AIToolAccessLoosening.None"/> when the rule may be saved as posted.</returns>
    public async Task<AIToolAccessLoosening> ValidateLooseningAsync(
        AIToolAccessResourceType type,
        AIToolAccessLevel stored,
        AIToolAccessLevel posted,
        ModelStateDictionary modelState,
        string prefix,
        ClaimsPrincipal user,
        AIToolAccessLoosening ignore = AIToolAccessLoosening.None)
    {
        ArgumentNullException.ThrowIfNull(modelState);

        var loosening = GetLoosening(stored, posted);

        // A permission the Anonymous role holds lets every visitor in: moving to one from a rule that kept visitors out
        // lets more callers in, even from signed-in users, which rank above a permission.
        if (!loosening.HasFlag(AIToolAccessLoosening.Callers) &&
            await AdmitsVisitorsAsync(posted) &&
            !await AdmitsVisitorsAsync(stored))
        {
            loosening |= AIToolAccessLoosening.Callers;
        }

        loosening &= ~ignore;

        if (loosening == AIToolAccessLoosening.None)
        {
            return AIToolAccessLoosening.None;
        }

        var anyPermission = AIToolAccessPermissions.GetAnyPermission(type);

        if (anyPermission is not null && user is not null && await _authorizationService.AuthorizeAsync(user, anyPermission))
        {
            return AIToolAccessLoosening.None;
        }

        var name = anyPermission?.Description?.Value ?? anyPermission?.Name ?? string.Empty;

        if (loosening.HasFlag(AIToolAccessLoosening.Callers))
        {
            modelState.AddModelError(prefix, nameof(AIToolAccessRuleViewModel.Callers), S["Only someone who holds '{0}' can let more callers in.", name]);
        }

        if (loosening.HasFlag(AIToolAccessLoosening.Kind))
        {
            modelState.AddModelError(prefix, nameof(AIToolAccessRuleViewModel.Kind), S["Only someone who holds '{0}' can say it does less than before.", name]);
        }

        if (loosening.HasFlag(AIToolAccessLoosening.Approval))
        {
            modelState.AddModelError(prefix, nameof(AIToolAccessRuleViewModel.RequiresApproval), S["Only someone who holds '{0}' can turn the approval off.", name]);
        }

        return loosening;
    }

    /// <summary>
    /// Puts the stored values back on a posted editor for each change <see cref="ValidateLooseningAsync"/> refused.
    /// </summary>
    /// <param name="model">The posted editor.</param>
    /// <param name="refused">The refused changes.</param>
    /// <param name="storedSettings">The stored rule, for its callers and permissions.</param>
    /// <param name="storedKind">The stored kind.</param>
    /// <param name="storedApproval">Whether the stored rule requires an approval.</param>
    public static void KeepStored(AIToolAccessRuleViewModel model, AIToolAccessLoosening refused, AIToolCallerSettings storedSettings, AIToolKind storedKind, bool storedApproval)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (refused.HasFlag(AIToolAccessLoosening.Callers))
        {
            model.Callers = storedSettings is not null && Enum.IsDefined(storedSettings.Callers) ? storedSettings.Callers : AIToolCallers.Default;
            model.Permissions = storedSettings is null ? [] : [.. storedSettings.GetPermissionNames()];
        }

        if (refused.HasFlag(AIToolAccessLoosening.Kind))
        {
            model.Kind = storedKind;
        }

        if (refused.HasFlag(AIToolAccessLoosening.Approval))
        {
            model.RequiresApproval = storedApproval;
        }
    }

    /// <summary>
    /// Tells whether a rule lets visitors in: anyone, or a permission the Anonymous role holds.
    /// </summary>
    /// <param name="level">The rule.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal async Task<bool> AdmitsVisitorsAsync(AIToolAccessLevel level)
    {
        if (level.Callers == AIToolCallers.Anyone)
        {
            return true;
        }

        if (level.Callers == AIToolCallers.SignedInUsers)
        {
            return false;
        }

        foreach (var name in level.Permissions ?? [])
        {
            var permission = await _permissionService.FindByNameAsync(name);

            if (permission is not null && await IsGrantedToVisitorsAsync(permission))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Tells whether the Anonymous role grants a permission, which Orchard Core then gives every visitor.
    /// </summary>
    private async Task<bool> IsGrantedToVisitorsAsync(Permission permission)
    {
        if (_visitorClaims is null)
        {
            var roleService = _serviceProvider.GetService<IRoleService>();

            _visitorClaims = roleService is null
                ? []
                : [.. await roleService.GetRoleClaimsAsync(OrchardCoreConstants.Roles.Anonymous)];
        }

        if (_visitorClaims.Length == 0)
        {
            return false;
        }

        var grantingService = _serviceProvider.GetService<IPermissionGrantingService>();

        return grantingService is not null && grantingService.IsGranted(new PermissionRequirement(permission), _visitorClaims);
    }

    private static int GetCallersRank(AIToolCallers callers)
        => callers switch
        {
            AIToolCallers.Anyone => 2,
            AIToolCallers.SignedInUsers => 1,
            _ => 0,
        };

    /// <summary>
    /// Gets the names of the permissions that let a caller in by a rule: the chosen ones for
    /// <see cref="AIToolCallers.Permissions"/>, and the record's own permission for <see cref="AIToolCallers.Default"/>
    /// or a permission rule that names none, as the access evaluator falls back to it.
    /// </summary>
    /// <param name="callers">Who may call the record.</param>
    /// <param name="permissions">The chosen permission names.</param>
    /// <param name="resource">The record, for its own permission; <see langword="null"/> when it has none.</param>
    /// <returns>The names; empty for a rule that does not admit callers by permission.</returns>
    public static IReadOnlyCollection<string> GetCallerPermissions(AIToolCallers callers, IEnumerable<string> permissions, AIToolAccessResource resource)
    {
        if (callers is AIToolCallers.Anyone or AIToolCallers.SignedInUsers)
        {
            return [];
        }

        if (callers == AIToolCallers.Permissions)
        {
            var names = (permissions ?? [])
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (names.Length > 0)
            {
                return names;
            }
        }

        var defaultPermission = resource is null ? null : AIToolAccessPermissions.CreateDefaultPermission(resource);

        return defaultPermission is null ? [] : [defaultPermission.Name];
    }

    /// <summary>
    /// Gets the names of the permissions that let a caller in by a stored rule.
    /// </summary>
    /// <param name="settings">The stored rule, or <see langword="null"/> for a record saved without one.</param>
    /// <param name="resource">The record, for its own permission.</param>
    /// <returns>The names.</returns>
    public static IReadOnlyCollection<string> GetCallerPermissions(AIToolCallerSettings settings, AIToolAccessResource resource)
        => GetCallerPermissions(settings?.Callers ?? AIToolCallers.Default, settings?.GetPermissionNames(), resource);

    /// <summary>
    /// Gets the names of the permissions that let a caller in by a posted rule.
    /// </summary>
    /// <param name="model">The posted editor.</param>
    /// <param name="resource">The record, for its own permission.</param>
    /// <returns>The names.</returns>
    public static IReadOnlyCollection<string> GetCallerPermissions(AIToolAccessRuleViewModel model, AIToolAccessResource resource)
    {
        ArgumentNullException.ThrowIfNull(model);

        return GetCallerPermissions(model.Callers, model.Permissions, resource);
    }

    private static bool IsSubsetOf(IReadOnlyCollection<string> posted, IReadOnlyCollection<string> stored)
    {
        if (posted is null || posted.Count == 0)
        {
            return true;
        }

        var storedNames = new HashSet<string>(stored ?? [], StringComparer.OrdinalIgnoreCase);

        return posted.All(storedNames.Contains);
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
    /// <param name="resource">
    /// The connection, for its own permission and its type, which names the permission that lets an editor loosen its
    /// rule.
    /// </param>
    /// <returns><see langword="true"/> when the rule is valid.</returns>
    public async Task<bool> UpdateConnectionAsync(AIToolAccessRuleViewModel model, AIToolConnectionAccessSettings settings, ModelStateDictionary modelState, string prefix, AIToolAccessResource resource)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(modelState);
        ArgumentNullException.ThrowIfNull(resource);

        var valid = true;

        if (!Enum.IsDefined(model.Kind))
        {
            modelState.AddModelError(prefix, nameof(model.Kind), S["Choose what the tool does."]);
            valid = false;
        }

        var kind = GetConnectionKind(model.Kind);
        var storedKind = GetConnectionKind(settings.Kind);

        var refused = await ValidateLooseningAsync(
            resource.Type,
            GetConnectionLevel(settings, resource),
            new AIToolAccessLevel(model.Callers, kind, model.RequiresApproval || kind.RequiresApproval(), GetCallerPermissions(model, resource)),
            modelState,
            prefix);

        if (refused != AIToolAccessLoosening.None)
        {
            KeepStored(model, refused, settings, storedKind, settings.RequiresApproval);
            kind = GetConnectionKind(model.Kind);
            valid = false;
        }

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

    /// <summary>
    /// Gets how open a stored connection rule is, with a kind that is not set taken as reaching outside the site.
    /// </summary>
    /// <param name="settings">The stored rule, or <see langword="null"/>.</param>
    /// <param name="resource">The connection, for its own permission.</param>
    /// <returns>The level.</returns>
    public static AIToolAccessLevel GetConnectionLevel(AIToolConnectionAccessSettings settings, AIToolAccessResource resource)
    {
        var kind = GetConnectionKind(settings?.Kind ?? AIToolKind.Unspecified);

        return new AIToolAccessLevel(
            settings?.Callers ?? AIToolCallers.Default,
            kind,
            (settings?.RequiresApproval ?? false) || kind.RequiresApproval(),
            GetCallerPermissions(settings, resource));
    }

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
