using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.RateLimiting;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.RateLimits.Core;
using OrchardCore.RateLimits.Models;

namespace CrestApps.OrchardCore.AI.Agent.RateLimits;

/// <summary>
/// Creates, changes or copies a rate-limit policy and its limiters with the policy store the Rate Limits admin page
/// uses, with the checks the page and its recipe step make (scope, path, group, limiter values). Saving a policy that
/// no longer protects sign-in, or a new global policy, needs <c>confirm</c>; the tenant reloads so it applies.
/// </summary>
public sealed class SaveRateLimitPolicyTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveRateLimitPolicy";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "policyId": { "type": "string", "description": "The policy to change, from listRateLimitPolicies. Leave it out to create one." },
        "copyFromPolicyId": { "type": "string", "description": "Creates a new policy as a copy of this one; the other values change the copy." },
        "name": { "type": "string", "description": "The policy's name. Required for a new policy." },
        "description": { "type": "string" },
        "scope": { "type": "string", "enum": ["global", "endpoint", "group"], "description": "global (every request), endpoint (requests under path) or group (the endpoints a module puts in a rate-limit group)." },
        "path": { "type": "string", "description": "For endpoint: the request path, starting with '/'." },
        "group": { "type": "string", "description": "For group: the rate-limit group name." },
        "enabled": { "type": "boolean", "description": "Whether the policy applies. A new policy starts disabled unless this is true." },
        "limiters": {
          "type": "array",
          "description": "The limiters; replaces them all. Each has type (fixedWindow, slidingWindow, concurrency or tokenBucket) and its numbers: permitLimit, windowSeconds, segmentsPerWindow, queueLimit, tokenLimit, tokensPerPeriod, replenishmentPeriodSeconds, queueProcessingOrder (oldestFirst or newestFirst).",
          "items": { "type": "object" }
        },
        "confirm": { "type": "boolean", "description": "true once the person agreed to a change the tool warned about." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates, changes or copies a rate-limit policy: scope (global, endpoint or group), path or group, enabled state and its limiters (fixed window, sliding window, concurrency, token bucket). Limiters given replace them all.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, RateLimitsPermissions.ManageRateLimits))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("policyId", out var policyId);
        arguments.TryGetFirstString("copyFromPolicyId", out var copyFromPolicyId);

        var store = services.GetRequiredService<IRateLimitPolicyStore>();
        var all = await store.GetAllAsync(PolicyVersion.Current);
        RateLimitPolicy existing = null;
        RateLimitPolicy policy;

        if (!string.IsNullOrWhiteSpace(policyId))
        {
            existing = all.FirstOrDefault(candidate => string.Equals(candidate.PolicyId, policyId.Trim(), StringComparison.Ordinal));

            if (existing is null)
            {
                return $"Nothing was saved: there is no rate-limit policy with the id '{policyId.Trim()}'. Use listRateLimitPolicies to find it.";
            }

            policy = Copy(existing);
        }
        else if (!string.IsNullOrWhiteSpace(copyFromPolicyId))
        {
            var source = all.FirstOrDefault(candidate => string.Equals(candidate.PolicyId, copyFromPolicyId.Trim(), StringComparison.Ordinal));

            if (source is null)
            {
                return $"Nothing was saved: there is no rate-limit policy with the id '{copyFromPolicyId.Trim()}' to copy.";
            }

            policy = Copy(source);
            policy.PolicyId = IdGenerator.GenerateId();
            policy.Name = $"{source.Name} (copy)";
            policy.IsEnabled = false;
            policy.EnabledUtc = null;
        }
        else
        {
            policy = new RateLimitPolicy { PolicyId = IdGenerator.GenerateId(), Scope = RateLimitPolicyScope.Global };
        }

        var problems = new List<string>();

        if (arguments.TryGetFirstString("name", out var name) && !string.IsNullOrWhiteSpace(name))
        {
            policy.Name = name.Trim();
        }

        if (arguments.TryGetFirstString("description", true, out var description))
        {
            policy.Description = description?.Trim();
        }

        if (arguments.TryGetFirstString("scope", out var scope) && !string.IsNullOrWhiteSpace(scope))
        {
            switch (scope.Trim().ToLowerInvariant())
            {
                case "global": policy.Scope = RateLimitPolicyScope.Global; break;
                case "endpoint": policy.Scope = RateLimitPolicyScope.Endpoint; break;
                case "group": policy.Scope = RateLimitPolicyScope.Group; break;
                default: problems.Add("scope must be global, endpoint or group."); break;
            }
        }

        if (arguments.TryGetFirstString("path", out var path))
        {
            policy.Path = path?.Trim();
        }

        if (arguments.TryGetFirstString("group", out var group))
        {
            policy.GroupName = group?.Trim();
        }

        if (arguments.TryGetFirst<bool>("enabled", out var enabled))
        {
            policy.IsEnabled = enabled;
        }

        if (string.IsNullOrWhiteSpace(policy.Name))
        {
            problems.Add("a policy needs a name.");
        }
        else if (all.Any(candidate => candidate.PolicyId != policy.PolicyId && string.Equals(candidate.Name, policy.Name, StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add($"another policy is named '{policy.Name}'.");
        }

        // The checks of the Rate Limits recipe step, which the admin editor makes too.
        if (policy.Scope == RateLimitPolicyScope.Endpoint && (string.IsNullOrWhiteSpace(policy.Path) || !policy.Path.StartsWith('/')))
        {
            problems.Add("an endpoint policy needs a path that starts with '/'.");
        }

        if (policy.Scope == RateLimitPolicyScope.Group && string.IsNullOrWhiteSpace(policy.GroupName))
        {
            problems.Add("a group policy needs the rate-limit group.");
        }

        if (AgentToolArguments.TryReadJsonArray(arguments, "limiters", out var limiters) && limiters is not null)
        {
            policy.Limiters.Clear();

            for (var i = 0; i < limiters.Count; i++)
            {
                if (ReadLimiter(services, limiters[i] as JsonObject, $"limiters[{i}]", problems) is { } limiter)
                {
                    policy.Limiters.Add(limiter);
                }
            }
        }

        if (policy.IsEnabled && policy.Limiters.Count == 0)
        {
            problems.Add("an enabled policy needs at least one limiter.");
        }

        if (problems.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", problems)}";
        }

        var confirmed = arguments.GetFirstValueOrDefault("confirm", false);
        var lostProtection = existing is null ? null : RateLimitToolSupport.GetSignInProtection(services, existing);

        if (!confirmed && lostProtection is not null && RateLimitToolSupport.GetSignInProtection(services, policy) is null)
        {
            return $"Nothing was saved: '{existing.Name}' {lostProtection}, and the change takes that protection against password guessing away. Tell the person, and call again with confirm set to true when they still want it.";
        }

        if (!confirmed && policy.IsEnabled && policy.Scope == RateLimitPolicyScope.Global && existing?.Scope != RateLimitPolicyScope.Global)
        {
            return "Nothing was saved: an enabled global policy limits every request to the site, the admin and the chat included. Tell the person, and call again with confirm set to true when they still want it.";
        }

        policy.EnabledUtc = policy.IsEnabled ? existing?.EnabledUtc ?? services.GetRequiredService<IClock>().UtcNow : null;

        if (existing is null)
        {
            var caller = AgentToolAuthorization.GetCaller(services);
            policy.OwnerId = caller?.FindFirstValue(ClaimTypes.NameIdentifier);
            policy.Author = caller?.Identity?.Name;

            await store.CreateAsync(policy);
        }
        else
        {
            await store.UpdateAsync(policy);
        }

        // As the admin page does: a policy applies once the tenant reloads, at the end of this request.
        services.GetRequiredService<IShellReleaseManager>().RequestRelease();

        return AgentToolResults.Json(new
        {
            saved = true,
            created = existing is null,
            policy = await RateLimitToolSupport.DescribeAsync(services, policy),
            note = "The policy applies once the site reloads at the end of this request.",
        });
    }

    private static RateLimitPolicy Copy(RateLimitPolicy policy)
        => JsonSerializer.Deserialize<RateLimitPolicy>(JsonSerializer.Serialize(policy));

    private static RateLimitLimiter ReadLimiter(IServiceProvider services, JsonObject node, string path, List<string> problems)
    {
        if (node is null)
        {
            problems.Add($"{path} must be an object.");

            return null;
        }

        var type = Text(node, "type");
        var sourceName = RateLimitToolSupport.GetSourceName(type);

        if (sourceName is null || RateLimitToolSupport.GetSource(services, sourceName) is null)
        {
            problems.Add($"{path} has the type '{type}', which is not a limiter this site has; the types are {string.Join(", ", RateLimitToolSupport.LimiterTypes)}.");

            return null;
        }

        var limiter = new RateLimitLimiter { Id = IdGenerator.GenerateId(), Source = sourceName };
        var order = Text(node, "queueProcessingOrder") is { } orderText && string.Equals(orderText, "newestFirst", StringComparison.OrdinalIgnoreCase)
            ? QueueProcessingOrder.NewestFirst
            : QueueProcessingOrder.OldestFirst;

        switch (type.Trim().ToLowerInvariant())
        {
            case "fixedwindow":
                limiter.Put(new FixedWindowRateLimiterData
                {
                    PermitLimit = Number(node, "permitLimit", path, problems, 1),
                    WindowSeconds = Number(node, "windowSeconds", path, problems, 1),
                    QueueLimit = Number(node, "queueLimit", path, problems, 0, 0),
                });
                break;

            case "slidingwindow":
                limiter.Put(new SlidingWindowRateLimiterData
                {
                    PermitLimit = Number(node, "permitLimit", path, problems, 1),
                    WindowSeconds = Number(node, "windowSeconds", path, problems, 1),
                    SegmentsPerWindow = Number(node, "segmentsPerWindow", path, problems, 1),
                    QueueLimit = Number(node, "queueLimit", path, problems, 0, 0),
                });
                break;

            case "concurrency":
                limiter.Put(new ConcurrencyRateLimiterData
                {
                    PermitLimit = Number(node, "permitLimit", path, problems, 1),
                    QueueLimit = Number(node, "queueLimit", path, problems, 0, 0),
                    QueueProcessingOrder = order,
                });
                break;

            default:
                limiter.Put(new TokenBucketRateLimiterData
                {
                    TokenLimit = Number(node, "tokenLimit", path, problems, 1),
                    TokensPerPeriod = Number(node, "tokensPerPeriod", path, problems, 1),
                    ReplenishmentPeriodSeconds = Number(node, "replenishmentPeriodSeconds", path, problems, 1),
                    QueueLimit = Number(node, "queueLimit", path, problems, 0, 0),
                    QueueProcessingOrder = order,
                });
                break;
        }

        return limiter;
    }

    private static string Text(JsonObject node, string name)
        => node.FirstOrDefault(member => string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase)).Value is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;

    // A whole number of at least the minimum; a missing value takes the fallback when there is one.
    private static int Number(JsonObject node, string name, string path, List<string> problems, int minimum, int? fallback = null)
    {
        var value = node.FirstOrDefault(member => string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase)).Value as JsonValue;

        if (value is null && fallback is not null)
        {
            return fallback.Value;
        }

        if (value is not null && (value.TryGetValue<int>(out var number) || (value.TryGetValue<string>(out var text) && int.TryParse(text, out number))) && number >= minimum)
        {
            return number;
        }

        problems.Add($"{path}.{name} must be a whole number of at least {minimum}.");

        return minimum;
    }
}

/// <summary>
/// Deletes a rate-limit policy with the policy store the Rate Limits admin page uses. Deleting a policy that protects
/// sign-in needs <c>confirm</c>; the tenant reloads so it stops applying.
/// </summary>
public sealed class DeleteRateLimitPolicyTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteRateLimitPolicy";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "policyId": { "type": "string", "description": "The policy, from listRateLimitPolicies." },
        "confirmRemovesSignInProtection": { "type": "boolean", "description": "true once the person agreed to delete a policy that protects sign-in." }
      },
      "required": ["policyId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a rate-limit policy. It cannot be undone; deleting one that protects sign-in needs confirmRemovesSignInProtection.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, RateLimitsPermissions.ManageRateLimits))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("policyId", out var policyId) || string.IsNullOrWhiteSpace(policyId))
        {
            return "Nothing was deleted: give the policyId. Use listRateLimitPolicies to find it.";
        }

        var store = services.GetRequiredService<IRateLimitPolicyStore>();
        var policy = await store.FindByIdAsync(policyId.Trim(), PolicyVersion.Current);

        if (policy is null)
        {
            return $"Nothing was deleted: there is no rate-limit policy with the id '{policyId.Trim()}'.";
        }

        var protection = RateLimitToolSupport.GetSignInProtection(services, policy);

        if (protection is not null && !arguments.GetFirstValueOrDefault("confirmRemovesSignInProtection", false))
        {
            return $"Nothing was deleted: '{policy.Name}' {protection}. Deleting it takes that protection against password guessing away. Tell the person, and call again with confirmRemovesSignInProtection set to true when they still want it.";
        }

        if (!await store.DeleteAsync(policy))
        {
            return "Nothing was deleted: the policy store refused. Delete it on the Rate Limits page.";
        }

        services.GetRequiredService<IShellReleaseManager>().RequestRelease();

        return AgentToolResults.Json(new { deleted = true, id = policy.PolicyId, name = policy.Name });
    }
}
