using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Consent.Core;
using CrestApps.OrchardCore.Consent.Unsubscribe;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Consent.AI;

/// <summary>
/// Changes the signed-in person's own e-mail preferences, as the switches and the <b>Stop All Marketing E-mail</b> button of
/// the e-mail preferences page do, through <see cref="EmailPreferences"/>: a choice switched off stops at once, and a choice
/// switched on starts through its own rules. The person's confirmed account e-mail is the proof the address is theirs, so a
/// list that lets proven accounts skip the confirmation subscribes them at once; another sends a confirmation e-mail. It
/// never opts the address back into all marketing e-mail and never takes an address.
/// </summary>
internal sealed class UpdateMyEmailPreferencesTool : MyEmailPreferencesToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateMyEmailPreferences";

    /// <summary>
    /// Where a change made through this tool is said to come from, kept with it.
    /// </summary>
    public const string ConsentSource = "assistant";

    /// <summary>
    /// Where the person made the change, kept as consent evidence.
    /// </summary>
    public const string ConsentForm = "AI assistant (signed-in account)";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "changes": {
          "type": "array",
          "description": "The choices to switch, each by the key listMyEmailPreferences gave.",
          "items": {
            "type": "object",
            "properties": {
              "key": { "type": "string", "description": "The choice's key, such as MailingList:4kd8a..." },
              "on": { "type": "boolean", "description": "True to get it, false to stop it." }
            },
            "required": ["key", "on"]
          }
        },
        "stopAllMarketing": {
          "type": "boolean",
          "description": "True to stop all marketing e-mail to the person's address, as they asked. It is never undone from here."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes the signed-in person's own e-mail preferences for their confirmed account e-mail: switches newsletters or mailing lists on or off by the keys from listMyEmailPreferences, or stops all marketing e-mail. Switching a list on may send a confirmation e-mail. It takes no address and works only for the person asking.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, string address, CancellationToken cancellationToken)
    {
        if (!TryReadChanges(arguments, out var changes, out var problem))
        {
            return problem;
        }

        var stopAll = ReadJson(arguments, "stopAllMarketing") is { ValueKind: JsonValueKind.True };

        if (changes.Count == 0 && !stopAll)
        {
            return "Nothing was changed: give the choices to switch, by the keys listMyEmailPreferences gave, or stopAllMarketing.";
        }

        var sources = services.GetServices<IEmailPreferenceSource>().ToArray();

        if (changes.Count > 0)
        {
            var known = (await EmailPreferences.ListAsync(sources, address, cancellationToken))
                .Select(choice => EmailPreferences.Key(choice.Scope))
                .ToHashSet(StringComparer.Ordinal);

            if (changes.Keys.FirstOrDefault(key => !known.Contains(key)) is { } unknown)
            {
                return $"Nothing was changed: '{unknown}' is not one of your choices. Use listMyEmailPreferences for their keys.";
            }
        }

        var context = new EmailPreferenceContext
        {
            Origin = EmailPreferenceOrigins.Assistant,
            Form = ConsentForm,
            UserId = caller.FindFirstValue(ClaimTypes.NameIdentifier),
            AddressProvenByAccount = true,
        };

        IReadOnlyList<EmailPreferenceResult> results = changes.Count == 0
            ? []
            : await EmailPreferences.ApplyAsync(
                sources,
                address,
                choice => changes.TryGetValue(EmailPreferences.Key(choice.Scope), out var on) ? on : null,
                context,
                cancellationToken);

        if (stopAll)
        {
            await EmailPreferences.StopAllMarketingAsync(services.GetRequiredService<IConsentService>(), address, ConsentSource, cancellationToken);
        }

        return Json(new
        {
            email = address,
            changes = results.Select(result => new
            {
                key = EmailPreferences.Key(result.Choice.Scope),
                title = result.Choice.Title,
                on = result.WantedOn,
                result = Describe(result),
            }).ToArray(),
            allMarketingStopped = stopAll ? true : (bool?)null,
            message = Summarize(results, stopAll),
        });
    }

    private static bool TryReadChanges(AIFunctionArguments arguments, out Dictionary<string, bool> changes, out string problem)
    {
        changes = new Dictionary<string, bool>(StringComparer.Ordinal);
        problem = null;

        if (ReadJson(arguments, "changes") is not { } element)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            problem = "Nothing was changed: changes must be a list of { key, on }.";

            return false;
        }

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("key", out var key) || key.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(key.GetString())
                || !item.TryGetProperty("on", out var on) || on.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                problem = "Nothing was changed: each change needs the choice's key and on as true or false.";

                return false;
            }

            changes[key.GetString().Trim()] = on.GetBoolean();
        }

        return true;
    }

    private static string Describe(EmailPreferenceResult result)
        => result.Change switch
        {
            EmailPreferenceChange.Changed => result.WantedOn ? "on" : "off",
            EmailPreferenceChange.ConfirmationSent => "confirmationSent",
            EmailPreferenceChange.Refused => "refused",
            _ => "unchanged",
        };

    private static string Summarize(IReadOnlyList<EmailPreferenceResult> results, bool stopAll)
    {
        var parts = new List<string>();
        var on = results.Where(result => result.Change == EmailPreferenceChange.Changed && result.WantedOn).Select(result => result.Choice.Title).ToList();
        var off = results.Where(result => result.Change == EmailPreferenceChange.Changed && !result.WantedOn).Select(result => result.Choice.Title).ToList();
        var confirm = results.Where(result => result.Change == EmailPreferenceChange.ConfirmationSent).Select(result => result.Choice.Title).ToList();
        var refused = results.Where(result => result.Change == EmailPreferenceChange.Refused).Select(result => result.Choice.Title).ToList();

        if (on.Count > 0)
        {
            parts.Add($"You now get {string.Join(", ", on)}.");
        }

        if (off.Count > 0)
        {
            parts.Add($"You no longer get {string.Join(", ", off)}.");
        }

        if (confirm.Count > 0)
        {
            parts.Add($"To get {string.Join(", ", confirm)}, click the link in the confirmation e-mail just sent to you.");
        }

        if (refused.Count > 0)
        {
            parts.Add($"{string.Join(", ", refused)} could not be switched on for your address.");
        }

        if (stopAll)
        {
            parts.Add("All marketing e-mail to your address is stopped.");
        }

        return parts.Count == 0
            ? "Nothing changed: your choices already were as asked."
            : string.Join(" ", parts);
    }
}
