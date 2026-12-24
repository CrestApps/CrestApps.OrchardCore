using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.AI.Core.Recipes;

/// <summary>
/// Tells which stored secrets of an ingestion source, such as a file source or a data source, a change would send to
/// another server than the one they were entered for. It applies the rule of the editors, <see cref="CredentialDestination"/>,
/// to a record changed as JSON, where no editor runs.
/// </summary>
/// <remarks>
/// As in <see cref="IngestionSourceSecrets"/>, members are matched by name, ignoring case, so connection metadata added by
/// other modules is covered without listing it: the secrets of an object go to the addresses in the same object, or in the
/// one around it when it has none. When there is no address at all, any other setting may be it, so a change to one counts as
/// a move; a connection string is its own address. Members that start with <c>Proxy</c> go to the proxy. A new host key or
/// proxy, or a less protected FTP connection, counts as another server too, by the rules of
/// <see cref="FileTransferDestination"/>.
/// </remarks>
public static class IngestionSourceCredentials
{
    /// <summary>
    /// What to tell a caller whose change sends a stored secret to another server, or less protected, than it was entered for.
    /// </summary>
    public const string MovedMessage = "This credential would go to another server, through another proxy or over a less protected connection, so enter it again. The saved one is only sent where it was entered for.";

    /// <summary>
    /// What to tell a caller that gives a secret already encrypted.
    /// </summary>
    public const string ProtectedMessage = "This credential is encrypted. Enter it in clear text; it is encrypted when it is saved.";

    private const string ProxyPrefix = "Proxy";

    private const string HostSuffix = "Host";

    // Names the kind of server the other members address, so it is compared but is not an address itself.
    private const string EnvironmentType = "EnvironmentType";

    // The members of a file transfer connection that say which server is accepted and how the connection is protected.
    private const string HostKeyFingerprint = "HostKeyFingerprint";

    private const string EncryptionMode = "EncryptionMode";

    private const string ValidateAnyCertificate = "ValidateAnyCertificate";

    private const string ProxyType = "ProxyType";

    private const string ProxyHost = "ProxyHost";

    private const string ProxyPort = "ProxyPort";

    // Names the server but is not a URL, although it can be parsed as one.
    private const string CloudId = "CloudId";

    private static readonly string[] _addressSuffixes =
    [
        HostSuffix,
        "Server",
        "Url",
        "Uri",
        "Endpoint",
        "Address",
        CloudId,
    ];

    // The ports the connections use when none is given.
    private static readonly Dictionary<string, int> _defaultPorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["FtpConnectionMetadata"] = 21,
        ["SftpConnectionMetadata"] = 22,
    };

    /// <summary>
    /// Gets the stored secrets a change keeps while it moves them to another server. A secret the change replaces or clears
    /// is not one of them.
    /// </summary>
    /// <param name="stored">The extension data of the stored record.</param>
    /// <param name="changed">The extension data as it would be saved, with the stored secrets it keeps.</param>
    /// <returns>The path of each secret, such as <c>SftpConnectionMetadata.Password</c>.</returns>
    public static IReadOnlyList<string> GetMovedSecrets(JsonObject stored, JsonObject changed)
        => FindMoves(stored, changed).Secrets.Select(secret => secret.Path).ToList();

    /// <summary>
    /// Determines whether a change moves the record's connection, or its proxy, to another server. The Orchard Core secrets a
    /// record names are kept apart from its connection, so any of them may go there.
    /// </summary>
    /// <param name="stored">The extension data of the stored record.</param>
    /// <param name="changed">The extension data as it would be saved.</param>
    /// <returns><see langword="true"/> when the server or the proxy changes; otherwise <see langword="false"/>.</returns>
    public static bool Moves(JsonObject stored, JsonObject changed)
    {
        var moves = FindMoves(stored, changed);

        return moves.Server || moves.Proxy;
    }

    /// <summary>
    /// Stops a record from using the secret it names for a credential when a change gives the credential itself: the secret
    /// would win, and the new value would never be used.
    /// </summary>
    /// <param name="changed">The extension data as it would be saved, changed in place.</param>
    /// <param name="given">The extension data the change gives.</param>
    public static void ReplaceSecretNames(JsonObject changed, JsonObject given)
    {
        foreach (var credential in GetSecretNamesNotGiven(changed, given).Where(credential => SecretReferencesExtensions.BringsCredential(given, credential)))
        {
            SecretReferencesExtensions.ClearSecretName(changed, credential);
        }
    }

    /// <summary>
    /// Stops a record from using the Orchard Core secrets it names when a change moves it to another server without naming
    /// them again, for a caller that saves the change anyway, such as a recipe.
    /// </summary>
    /// <param name="stored">The extension data of the stored record.</param>
    /// <param name="changed">The extension data as it would be saved, changed in place.</param>
    /// <param name="given">The extension data the change gives.</param>
    /// <returns>The credentials that no longer have a secret.</returns>
    public static IReadOnlyList<string> ClearMovedSecretNames(JsonObject stored, JsonObject changed, JsonObject given)
    {
        var moves = FindMoves(stored, changed);
        var moved = GetSecretNamesNotGiven(changed, given).Where(credential => IsProxy(credential) ? moves.Proxy : moves.Server).ToArray();

        foreach (var credential in moved)
        {
            SecretReferencesExtensions.ClearSecretName(changed, credential);
        }

        return moved;
    }

    /// <summary>
    /// Stops a record from using the Orchard Core secrets it names, except those a change names again, for a change of its
    /// source. A secret is found by the name of its credential, so the one of an FTP server would be used for the SFTP server
    /// that another connector reads its settings for.
    /// </summary>
    /// <param name="changed">The extension data as it would be saved, changed in place.</param>
    /// <param name="given">The extension data the change gives.</param>
    /// <returns>The credentials that no longer have a secret.</returns>
    public static IReadOnlyList<string> ClearSecretNames(JsonObject changed, JsonObject given)
    {
        var cleared = GetSecretNamesNotGiven(changed, given);

        foreach (var credential in cleared)
        {
            SecretReferencesExtensions.ClearSecretName(changed, credential);
        }

        return cleared;
    }

    /// <summary>
    /// Clears the stored secrets a change keeps while it moves them to another server, for a caller that saves the change
    /// anyway, such as a recipe. They are set to <see langword="null"/>, not left out, because leaving a member out keeps
    /// the stored one when the change is merged into the record.
    /// </summary>
    /// <param name="stored">The extension data of the stored record.</param>
    /// <param name="changed">The extension data as it would be saved, changed in place.</param>
    /// <returns>The path of each secret that was cleared.</returns>
    public static IReadOnlyList<string> ClearMovedSecrets(JsonObject stored, JsonObject changed)
    {
        var moved = FindMoves(stored, changed).Secrets;

        foreach (var secret in moved)
        {
            secret.Connection[secret.Name] = null;
        }

        return moved.Select(secret => secret.Path).ToList();
    }

    /// <summary>
    /// Determines whether a connection's secrets would go to another server.
    /// </summary>
    /// <param name="connectionName">The name of the connection, such as <c>SftpConnectionMetadata</c>, for its default port.</param>
    /// <param name="stored">The stored connection.</param>
    /// <param name="changed">The changed connection.</param>
    /// <param name="proxy">Whether to compare the proxy instead of the server.</param>
    /// <returns>
    /// <see langword="true"/> when the server changes, or when the change names one and the stored connection doesn't, as one
    /// that uses its provider's default address, or when the same server is reached with another host key, through another proxy
    /// or less protected; <see langword="false"/> when it stays.
    /// </returns>
    public static bool HasMoved(string connectionName, JsonObject stored, JsonObject changed, bool proxy = false)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(changed);

        var storedNames = GetAddressNames(stored, proxy);

        var defaultPort = !proxy && connectionName is not null && _defaultPorts.TryGetValue(connectionName, out var port) ? port : 0;

        if (storedNames.Any(name => !IsSameAddress(name, stored, changed, defaultPort)))
        {
            return true;
        }

        // An address given beside the stored one may be the one that is used.
        if (GetAddressNames(changed, proxy).Any(name => GetText(stored, name) is null))
        {
            return true;
        }

        if (proxy)
        {
            return false;
        }

        if (GetText(stored, EnvironmentType) is { } environmentType &&
            !string.Equals(environmentType, GetText(changed, EnvironmentType), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !FileTransferDestination.IsSameHostKey(GetText(stored, HostKeyFingerprint), GetText(changed, HostKeyFingerprint)) ||
            !FileTransferDestination.IsSameProxy(
                GetText(stored, ProxyType),
                GetText(stored, ProxyHost),
                GetPort(stored, ProxyPort),
                GetText(changed, ProxyType),
                GetText(changed, ProxyHost),
                GetPort(changed, ProxyPort)) ||
            FileTransferDestination.IsLessProtected(
                GetText(stored, EncryptionMode),
                IsTrue(stored, ValidateAnyCertificate),
                GetText(changed, EncryptionMode),
                IsTrue(changed, ValidateAnyCertificate));
    }

    private static string[] GetSecretNamesNotGiven(JsonObject changed, JsonObject given)
        => SecretReferencesExtensions.GetCredentialsInSecrets(changed)
            .Where(credential => !SecretReferencesExtensions.NamesSecret(given, credential, SecretReferencesExtensions.GetSecretName(changed, credential)))
            .ToArray();

    private static MoveSummary FindMoves(JsonObject stored, JsonObject changed)
    {
        var moves = new MoveSummary();

        if (stored is not null && changed is not null)
        {
            Collect(stored, changed, name: null, path: string.Empty, serverMoved: false, proxyMoved: false, hasAddress: false, moves);

            // The name of a secret doesn't sit beside the settings it is used with, so all of them count.
            if (!moves.HasAddress && SecretReferencesExtensions.GetCredentialsInSecrets(stored).Any(credential => !IsConnectionString(credential)))
            {
                moves.Server |= !JsonNode.DeepEquals(WithoutSecrets(stored), WithoutSecrets(changed));
            }
        }

        return moves;
    }

    private static void Collect(JsonNode stored, JsonNode changed, string name, string path, bool serverMoved, bool proxyMoved, bool hasAddress, MoveSummary moves)
    {
        if (stored is JsonArray storedArray && changed is JsonArray changedArray)
        {
            for (var index = 0; index < Math.Min(storedArray.Count, changedArray.Count); index++)
            {
                Collect(storedArray[index], changedArray[index], name, $"{path}[{index}]", serverMoved, proxyMoved, hasAddress, moves);
            }

            return;
        }

        if (stored is not JsonObject storedObject || changed is not JsonObject changedObject)
        {
            return;
        }

        if (GetAddressNames(storedObject, proxy: false).Count > 0 || GetAddressNames(changedObject, proxy: false).Count > 0)
        {
            serverMoved = HasMoved(name, storedObject, changedObject);
            hasAddress = true;
            moves.HasAddress = true;
        }
        else if (!hasAddress && storedObject.Any(member => IngestionSourceSecrets.IsSecretValue(member.Key, member.Value) && !IsConnectionString(member.Key)))
        {
            // Nothing says which setting is the address, so any of them may be it.
            serverMoved = !JsonNode.DeepEquals(WithoutSecrets(storedObject), WithoutSecrets(changedObject));
        }

        if (GetAddressNames(storedObject, proxy: true).Count > 0 || GetAddressNames(changedObject, proxy: true).Count > 0)
        {
            proxyMoved = HasMoved(name, storedObject, changedObject, proxy: true);
        }

        moves.Server |= serverMoved;
        moves.Proxy |= proxyMoved;

        // A connection the record didn't have may be the one its secrets are sent to.
        foreach (var (member, value) in changedObject)
        {
            if (GetMember(storedObject, member) is null && value is JsonObject added)
            {
                moves.Server |= GetAddressNames(added, proxy: false).Count > 0;
                moves.Proxy |= GetAddressNames(added, proxy: true).Count > 0;
            }
        }

        foreach (var (member, value) in storedObject)
        {
            var memberPath = path.Length == 0 ? member : $"{path}.{member}";

            if (!IngestionSourceSecrets.IsSecretValue(member, value))
            {
                Collect(value, GetMember(changedObject, member), member, memberPath, serverMoved, proxyMoved, hasAddress, moves);

                continue;
            }

            // The stored text sent back is not the secret entered again: it is the protected secret itself.
            if ((IsProxy(member) ? proxyMoved : serverMoved) &&
                GetText(storedObject, member) is { } secret &&
                string.Equals(secret, GetText(changedObject, member), StringComparison.Ordinal))
            {
                moves.Secrets.Add(new MovedSecret(memberPath, changedObject, FindName(changedObject, member)));
            }
        }
    }

    // A connection string names its own server, so the settings beside it send it nowhere else.
    private static bool IsConnectionString(string name)
        => name.EndsWith("ConnectionString", StringComparison.OrdinalIgnoreCase);

    // The settings of an object by their names in one casing, without its secrets and without members that are not set.
    private static JsonObject WithoutSecrets(JsonObject connection)
        => new(connection
            .Where(member => member.Value is not null &&
                !IngestionSourceSecrets.IsSecretValue(member.Key, member.Value) &&
                !string.Equals(member.Key, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase))
            .OrderBy(member => member.Key, StringComparer.OrdinalIgnoreCase)
            .Select(member => KeyValuePair.Create(member.Key.ToUpperInvariant(), member.Value.DeepClone())));

    private static List<string> GetAddressNames(JsonObject connection, bool proxy)
        => connection
            .Select(member => member.Key)
            .Where(name => IsProxy(name) == proxy && IsAddress(name) && GetText(connection, name) is not null)
            .ToList();

    private static bool IsAddress(string name)
        => _addressSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

    private static bool IsProxy(string name)
        => name.StartsWith(ProxyPrefix, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameAddress(string name, JsonObject stored, JsonObject changed, int defaultPort)
    {
        var current = GetText(stored, name);
        var next = GetText(changed, name);

        if (name.EndsWith(HostSuffix, StringComparison.OrdinalIgnoreCase))
        {
            var portName = string.Concat(name.AsSpan(0, name.Length - HostSuffix.Length), "Port");

            return CredentialDestination.IsSameServer(current, GetPort(stored, portName), next, GetPort(changed, portName), defaultPort);
        }

        // Only a URL is compared by its server. Other text, such as a Cloud ID (name:base64) or host:port, parses as a URL
        // without one, so two different servers would read as the same.
        return current.Contains(Uri.SchemeDelimiter, StringComparison.Ordinal)
            ? CredentialDestination.IsSameServer(current, next)
            : string.Equals(current, next, StringComparison.Ordinal);
    }

    private static int? GetPort(JsonObject connection, string name)
        => GetMember(connection, name) is JsonValue value &&
            int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port)
            ? port
            : null;

    private static bool IsTrue(JsonObject connection, string name)
        => GetMember(connection, name) is JsonValue value &&
            bool.TryParse(value.ToString(), out var isTrue) &&
            isTrue;

    // The trimmed text of a member, or null when it is missing or blank.
    private static string GetText(JsonObject connection, string name)
    {
        var text = GetMember(connection, name) is JsonValue value && value.GetValueKind() == JsonValueKind.String
            ? value.GetValue<string>()?.Trim()
            : null;

        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static JsonNode GetMember(JsonObject json, string name)
        => json
            .FirstOrDefault(member => string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase))
            .Value;

    private static string FindName(JsonObject json, string name)
        => json
            .First(member => string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase))
            .Key;

    private sealed record MovedSecret(string Path, JsonObject Connection, string Name);

    private sealed class MoveSummary
    {
        public List<MovedSecret> Secrets { get; } = [];

        public bool Server { get; set; }

        public bool Proxy { get; set; }

        public bool HasAddress { get; set; }
    }
}
