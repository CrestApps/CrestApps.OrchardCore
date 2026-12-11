using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Approvals.AI;

/// <summary>
/// Creates or changes an approval policy, as Approvals › Policies does, with <see cref="ApprovalsPermissions.ManageApprovalPolicies"/>.
/// This is an exception to "no dedicated CRUD tools for setup records": the <c>approvalPolicy</c> record kind can't be
/// written through the editor replay, because a new policy's approval type comes from the page's address
/// (<c>?type=</c>) and its stages are a list of objects with lists of approver rules. The tool applies the editor's own
/// rules (<see cref="ApprovalPolicyEditorRules"/>: the conditions the type opts into, the stages) and saves through the
/// policy manager, whose handler checks the policy as it checks the editor's post and a recipe. A stage fewer people can
/// decide today than it needs is saved with a warning, as on the page. Who may approve money is a security setting, so
/// the tool asks for approval.
/// </summary>
internal sealed class SaveApprovalPolicyTool : ApprovalsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveApprovalPolicy";

    /// <summary>
    /// The answer to a caller who may not manage approval policies.
    /// </summary>
    public const string NotPermitted = "Nothing was saved: the user may not manage approval policies.";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The ID or technical name of the policy to change, from listRecords with the kind approvalPolicy. Leave it out to create one." },
        "type": { "type": "string", "description": "The approval type the new policy serves, such as PayRun (listRecords with the kind approvalPolicy shows the types in use). Required when creating, unless the site has one type; fixed afterwards." },
        "name": { "type": "string", "description": "The technical name, used by modules and workflows. Required when creating." },
        "title": { "type": "string", "description": "The title people see, such as Pay run approval." },
        "description": { "type": "string", "description": "What the policy is for." },
        "enabled": { "type": "boolean", "description": "Whether the policy is chosen for requests that name no policy." },
        "order": { "type": "integer", "description": "Where the policy comes when one is chosen for a request; lower first." },
        "minimumAmount": { "type": ["number", "null"], "description": "The least amount a request must have for the policy to be chosen; null clears it. Only for types chosen by amount." },
        "maximumAmount": { "type": ["number", "null"], "description": "The most amount a request may have for the policy to be chosen; null clears it. Only for types chosen by amount." },
        "currency": { "type": ["string", "null"], "description": "The currency code the request's amount must be in, such as USD; null for any. Only for types chosen by amount." },
        "accessScope": { "type": ["string", "null"], "description": "The scope a request must have, such as one employer's id; null for any. Only for types chosen by scope." },
        "stages": {
          "type": "array",
          "description": "Every stage, decided one after the other; replaces all the stages. One to ten stages.",
          "items": {
            "type": "object",
            "properties": {
              "title": { "type": "string", "description": "What people see, such as Manager or Finance." },
              "requiredApprovals": { "type": "integer", "description": "How many different approvers must approve the stage, 1 to 10. Defaults to 1." },
              "approvers": {
                "type": "array",
                "description": "Who may approve the stage; anyone any rule names may. One to ten rules.",
                "items": {
                  "type": "object",
                  "properties": {
                    "kind": { "type": "string", "description": "Permission, Role, Users, Manager, Staff, or another rule a module adds." },
                    "value": { "type": "string", "description": "Permission: the permission's name. Role: the role's name. Users: user IDs separated by commas. Staff: staff member IDs separated by commas. Manager: none." }
                  },
                  "required": ["kind"],
                  "additionalProperties": false
                }
              }
            },
            "required": ["approvers"],
            "additionalProperties": false
          }
        },
        "allowRequesterToApprove": { "type": "boolean", "description": "Whether the person who asked may also approve." },
        "allowSubjectToDecide": { "type": "boolean", "description": "Whether a person may decide a request about their own record." },
        "allowSamePersonAcrossStages": { "type": "boolean", "description": "Whether one person may decide more than one stage of a request." },
        "dueAfterHours": { "type": ["integer", "null"], "description": "How many hours after it is made a request is due, 1 or more; null for no due time." }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes an approval policy, as Approvals › Policies does: the approval type it serves (fixed once created), its name, title and order, the amount, currency and scope conditions its type is chosen by, its stages with who may approve each (a permission, a role, named users, the manager or named staff) and how many must, the built-in rules and the hours until a request is due. Only the fields given change; stages, when given, replace them all. Requests already made keep the approvals they needed. It changes who may approve money, so change it only when the user asks.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!await IsAuthorizedAsync(services, caller, ApprovalsPermissions.ManageApprovalPolicies))
        {
            return NotPermitted;
        }

        var manager = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
        var types = services.GetRequiredService<IApprovalTypeCatalog>();
        var key = ReadString(arguments, "id");
        var existing = key is null ? null : await FindAsync(manager, key, cancellationToken);

        if (key is not null && existing is null)
        {
            return $"Nothing was saved: no approval policy has the ID or name '{key}'. Use listRecords with the kind approvalPolicy to find it.";
        }

        var errors = new List<string>();
        ApprovalPolicy policy;

        if (existing is null)
        {
            // As "Add approval policy": the type is chosen once, and with one type on offer it is that one.
            var offered = types.List();
            var requested = ReadString(arguments, "type") ?? (offered.Count == 1 ? offered[0].Name : null);

            if (offered.FirstOrDefault(type => string.Equals(type.Name, requested, StringComparison.OrdinalIgnoreCase)) is not { } chosen)
            {
                return $"Nothing was saved: give the approval type of the new policy, one of: {string.Join(", ", offered.Select(type => type.Name))}.";
            }

            policy = await manager.NewAsync(new JsonObject(), cancellationToken);
            policy.Type = chosen.Name;
        }
        else
        {
            // The policy as it would be after the change; the stored one is changed only once this copy passes.
            policy = await manager.NewAsync(CatalogDeploymentSerializer.Export(existing), cancellationToken);
            policy.ItemId = existing.ItemId;

            if (ReadString(arguments, "type") is { } type && !string.Equals(type, existing.Type, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"A policy's type is fixed once it is created; this one serves {(string.IsNullOrEmpty(existing.Type) ? "any type (a general policy)" : existing.Type)}. Create a new policy for {type}.");
            }
        }

        ApplyTexts(arguments, policy);
        ApplyFlags(arguments, policy, errors);
        await ApplyConditionsAsync(arguments, types, policy, errors, cancellationToken);
        ApplyStages(arguments, services, policy, errors);

        if (policy.Name is { } name && await manager.FindByNameAsync(name, cancellationToken) is { } named && named.ItemId != policy.ItemId)
        {
            errors.Add($"Another policy already has the name '{name}'.");
        }

        if (errors.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", errors);
        }

        var validation = await manager.ValidateAsync(policy, cancellationToken);

        if (!validation.Succeeded)
        {
            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
        }

        ApprovalPolicy saved;

        if (existing is null)
        {
            await manager.CreateAsync(policy, cancellationToken);
            saved = policy;
        }
        else
        {
            // The validated copy's settings, never its Properties (an approval type's own conditions live there), are
            // what the policy is updated with.
            var body = CatalogDeploymentSerializer.Export(policy);
            body.Remove(nameof(ApprovalPolicy.Properties));
            body.Remove(nameof(ApprovalPolicy.ItemId));

            await manager.UpdateAsync(existing, body, cancellationToken);
            saved = existing;
        }

        var warnings = (await ApprovalPolicyEditorRules.FindShortStagesAsync(services.GetRequiredService<IApproverDirectory>(), saved, cancellationToken))
            .Select(stage => $"Stage {stage.Number} needs {stage.RequiredApprovals} approvals, but only {stage.People} can decide under its rules today. Requests can't pass it until more people can.")
            .ToList();

        return Json(new
        {
            saved = existing is null ? "created" : "updated",
            policy = AIToolsStartup.ProjectPolicy(saved),
            warnings = warnings.Count > 0 ? warnings : null,
            message = existing is null
                ? "The approval policy has been added."
                : "The approval policy has been updated. Requests already made keep the number of approvals they needed.",
        });
    }

    private static async Task<ApprovalPolicy> FindAsync(INamedCatalogManager<ApprovalPolicy> manager, string key, CancellationToken cancellationToken)
        => await manager.FindByIdAsync(key, cancellationToken) ?? await manager.FindByNameAsync(key, cancellationToken);

    private static void ApplyTexts(AIFunctionArguments arguments, ApprovalPolicy policy)
    {
        if (arguments.ContainsKey("name"))
        {
            policy.Name = ReadString(arguments, "name");
        }

        if (arguments.ContainsKey("title"))
        {
            policy.Title = ReadString(arguments, "title");
        }

        if (arguments.ContainsKey("description"))
        {
            policy.Description = ReadString(arguments, "description");
        }
    }

    private static void ApplyFlags(AIFunctionArguments arguments, ApprovalPolicy policy, List<string> errors)
    {
        if (ReadBool(arguments, "enabled", errors) is { } enabled)
        {
            policy.Enabled = enabled;
        }

        if (ReadBool(arguments, "allowRequesterToApprove", errors) is { } requester)
        {
            policy.AllowRequesterToApprove = requester;
        }

        if (ReadBool(arguments, "allowSubjectToDecide", errors) is { } subject)
        {
            policy.AllowSubjectToDecide = subject;
        }

        if (ReadBool(arguments, "allowSamePersonAcrossStages", errors) is { } samePerson)
        {
            policy.AllowSamePersonAcrossStages = samePerson;
        }

        if (arguments.ContainsKey("order"))
        {
            policy.Order = ReadWhole(arguments, "order", errors) ?? 0;
        }

        // Fewer than one hour is the handler's to refuse, as on the page.
        if (arguments.ContainsKey("dueAfterHours"))
        {
            policy.DueAfterHours = ReadWhole(arguments, "dueAfterHours", errors);
        }
    }

    // The conditions of the policy's type, as the Conditions card shows them: a condition the type doesn't use is
    // refused rather than dropped, and a scope must be one the type offers.
    private static async Task ApplyConditionsAsync(AIFunctionArguments arguments, IApprovalTypeCatalog types, ApprovalPolicy policy, List<string> errors, CancellationToken cancellationToken)
    {
        var conditions = ApprovalPolicyEditorRules.ConditionsOf(types, policy);
        var typeName = string.IsNullOrEmpty(policy.Type) ? "this type" : policy.Type;
        var amountKeys = new[] { "minimumAmount", "maximumAmount", "currency" }.Where(arguments.ContainsKey).ToList();

        if (amountKeys.Count > 0 && !conditions.HasFlag(ApprovalConditions.Amount))
        {
            errors.Add($"Policies of {typeName} aren't chosen by amount; leave out {string.Join(", ", amountKeys)}.");

            return;
        }

        if (arguments.ContainsKey("accessScope") && !conditions.HasFlag(ApprovalConditions.Scope))
        {
            errors.Add($"Policies of {typeName} aren't chosen by scope; leave out accessScope.");

            return;
        }

        var minimum = arguments.ContainsKey("minimumAmount") ? ReadAmount(arguments, "minimumAmount", errors) : policy.MinimumAmount;
        var maximum = arguments.ContainsKey("maximumAmount") ? ReadAmount(arguments, "maximumAmount", errors) : policy.MaximumAmount;
        var currency = arguments.ContainsKey("currency") ? ReadString(arguments, "currency") : policy.Currency;
        var scope = arguments.ContainsKey("accessScope") ? ReadString(arguments, "accessScope") : policy.AccessScope;

        if (arguments.ContainsKey("accessScope") && scope is not null && !string.IsNullOrEmpty(policy.Type))
        {
            var scopes = await types.GetHandler(policy.Type).GetScopesAsync(cancellationToken);

            if (scopes.Count > 0 && !scopes.Any(option => string.Equals(option.Value, scope, StringComparison.Ordinal)))
            {
                errors.Add($"'{scope}' is not a scope of {policy.Type}. The scopes are: {string.Join(", ", scopes.Select(option => $"{option.Value} ({option.DisplayText})"))}.");

                return;
            }
        }

        ApprovalPolicyEditorRules.ApplyConditions(policy, conditions, minimum, maximum, currency, scope);
    }

    // The stages replace them all, through the editor's rules. A rule's kind must be one the site offers, as the
    // editor's list of kinds is.
    private static void ApplyStages(AIFunctionArguments arguments, IServiceProvider services, ApprovalPolicy policy, List<string> errors)
    {
        if (!arguments.TryGetValue("stages", out var value) || value is null)
        {
            return;
        }

        var element = value is JsonElement json ? json : JsonSerializer.SerializeToElement(value);

        if (element.ValueKind != JsonValueKind.Array)
        {
            errors.Add("stages must be a list of stages.");

            return;
        }

        var providers = services.GetServices<IApproverRuleProvider>().ToList();
        var stages = new List<ApprovalStage>();
        var number = 0;

        foreach (var item in element.EnumerateArray())
        {
            number++;

            if (item.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"Stage {number} must be an object with title, requiredApprovals and approvers.");

                continue;
            }

            var stage = new ApprovalStage
            {
                Title = Text(item, "title"),
                RequiredApprovals = item.TryGetProperty("requiredApprovals", out var required) && required.ValueKind != JsonValueKind.Null
                    ? (required.TryGetInt32(out var count) ? count : 0)
                    : 1,
            };

            if (!item.TryGetProperty("approvers", out var rules) || rules.ValueKind != JsonValueKind.Array || rules.GetArrayLength() == 0)
            {
                errors.Add($"Say who may approve at stage {number}: give approvers.");

                continue;
            }

            foreach (var rule in rules.EnumerateArray())
            {
                var kind = rule.ValueKind == JsonValueKind.Object ? Text(rule, "kind") : null;
                var provider = providers.FirstOrDefault(candidate => string.Equals(candidate.Name, kind, StringComparison.OrdinalIgnoreCase));

                if (provider is null)
                {
                    errors.Add($"'{kind}' at stage {number} is not a kind of approver rule. The kinds are: {string.Join(", ", providers.Select(candidate => candidate.Name).Order(StringComparer.Ordinal))}.");

                    continue;
                }

                stage.Approvers.Add(new ApproverRule
                {
                    Kind = provider.Name,
                    Value = provider.NeedsValue ? Text(rule, "value") : null,
                });
            }

            stages.Add(stage);
        }

        ApprovalPolicyEditorRules.ApplyStages(policy, stages);
    }

    private static string Text(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? ApprovalPolicyEditorRules.Clean(value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString())
            : null;

    private static bool? ReadBool(AIFunctionArguments arguments, string name, List<string> errors)
    {
        if (ReadString(arguments, name) is not { } text)
        {
            return null;
        }

        if (bool.TryParse(text, out var value))
        {
            return value;
        }

        errors.Add($"{name} must be true or false.");

        return null;
    }

    private static int? ReadWhole(AIFunctionArguments arguments, string name, List<string> errors)
    {
        if (ReadString(arguments, name) is not { } text)
        {
            return null;
        }

        if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        errors.Add($"{name} must be a whole number.");

        return null;
    }

    private static decimal? ReadAmount(AIFunctionArguments arguments, string name, List<string> errors)
    {
        if (ReadString(arguments, name) is not { } text)
        {
            return null;
        }

        if (decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        errors.Add($"{name} must be an amount with a dot for decimals.");

        return null;
    }
}
