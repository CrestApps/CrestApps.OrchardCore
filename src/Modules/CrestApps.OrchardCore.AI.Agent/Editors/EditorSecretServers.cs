using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Security;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AI.Agent.Editors;

/// <summary>
/// Finds the changes that would send a stored secret of an editor to another server. The tools never see or take a secret,
/// and an editor keeps a stored one that is left blank, so changing the server beside it would hand it to that server.
/// </summary>
internal static class EditorSecretServers
{
    // A field whose name ends with one of these names a server. "Address" alone is not one of them: it is most often an
    // e-mail address.
    private static readonly string[] _addressSuffixes =
    [
        "Host",
        "Server",
        "Servers",
        "Url",
        "Urls",
        "Uri",
        "Uris",
        "Endpoint",
        "Domain",
        "CloudId",
        "HostAddress",
        "ServerAddress",
    ];

    // The addresses other servers call or send people back to. No secret is sent there.
    private static readonly string[] _inboundNames =
    [
        "Callback",
        "Webhook",
        "Redirect",
    ];

    /// <summary>
    /// Gets the changed fields that name the server a stored secret of the section is sent to.
    /// </summary>
    /// <param name="section">The section, with its current values.</param>
    /// <param name="changes">The validated changes of the section.</param>
    /// <returns>The paths of the fields, such as <c>Host</c>, empty when no stored secret would move.</returns>
    public static IReadOnlyList<string> FindMoved(EditorSection section, JsonObject changes)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(changes);

        if (!HasStoredSecret(section.Fields, section.Values))
        {
            return [];
        }

        var moved = new List<string>();

        Collect(section.Fields, section.Values, changes, path: string.Empty, moved);

        return moved;
    }

    private static void Collect(List<EditorField> fields, JsonObject values, JsonObject changes, string path, List<string> moved)
    {
        foreach (var field in fields)
        {
            if (!changes.TryGetPropertyValue(field.Name, out var next))
            {
                continue;
            }

            var current = values?[field.Name];

            if (field.Kind == EditorFieldKind.Object)
            {
                Collect(field.Children, current as JsonObject, next as JsonObject ?? [], $"{path}{field.Name}.", moved);
            }
            else if (field.Kind is EditorFieldKind.Value or EditorFieldKind.List && IsAddress(field, fields) && !IsSameAddress(current, next))
            {
                moved.Add(path + field.Name);
            }
        }
    }

    private static bool HasStoredSecret(List<EditorField> fields, JsonObject values)
        => fields.Any(field => field.Kind switch
        {
            EditorFieldKind.Object => HasStoredSecret(field.Children, values?[field.Name] as JsonObject),
            EditorFieldKind.SecretReference => values?[field.Name] is JsonObject secret &&
                (IsTrue(secret[nameof(SecretInputViewModel.HasValue)]) || !IsBlank(secret[nameof(SecretInputViewModel.SecretName)])),
            EditorFieldKind.Secret => IsStored(field, fields, values),
            _ => false,
        });

    // An editor doesn't fill the box of a stored secret. Most say beside it whether one is stored, as HasApiKey does for
    // ApiKey, or HasSecret for ClientSecret. Without that it isn't known, and the secret counts as stored.
    private static bool IsStored(EditorField secret, List<EditorField> fields, JsonObject values)
    {
        if (!IsBlank(values?[secret.Name]))
        {
            return true;
        }

        var flag = fields.FirstOrDefault(field =>
            field.Metadata?.UnderlyingOrModelType == typeof(bool) &&
            field.Name.Length > 3 &&
            field.Name.StartsWith("Has", StringComparison.Ordinal) &&
            secret.Name.EndsWith(field.Name[3..], StringComparison.OrdinalIgnoreCase));

        return flag is null || IsTrue(values?[flag.Name]);
    }

    private static bool IsAddress(EditorField field, List<EditorField> fields)
    {
        if (_inboundNames.Any(name => field.Name.Contains(name, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (_addressSuffixes.Any(suffix => field.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        // The port of a host, such as SmtpPort beside SmtpHost.
        return field.Name.EndsWith("Port", StringComparison.OrdinalIgnoreCase) &&
            fields.Any(other => string.Equals(other.Name, field.Name[..^4] + "Host", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSameAddress(JsonNode current, JsonNode next)
    {
        if (IsBlank(current) && IsBlank(next))
        {
            return true;
        }

        if (current is not JsonValue || next is not JsonValue)
        {
            return JsonNode.DeepEquals(current, next);
        }

        var before = current.ToString().Trim();
        var after = next.ToString().Trim();

        // Only a URL is compared by its server: a path can change without moving the secret.
        return before.Contains(Uri.SchemeDelimiter, StringComparison.Ordinal)
            ? CredentialDestination.IsSameServer(before, after)
            : string.Equals(before, after, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsTrue(JsonNode value)
        => value is JsonValue && value.GetValueKind() == JsonValueKind.True;

    private static bool IsBlank(JsonNode value)
        => value switch
        {
            null => true,
            JsonArray array => array.Count == 0,
            _ => string.IsNullOrWhiteSpace(value.ToString()),
        };
}
