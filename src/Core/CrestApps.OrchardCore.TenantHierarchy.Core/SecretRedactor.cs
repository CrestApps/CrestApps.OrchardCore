using System.Data.Common;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace CrestApps.OrchardCore.TenantHierarchy.Core;

/// <summary>
/// Takes the secrets of a tenant out of a message, such as a database error that repeats its connection string.
/// </summary>
internal static partial class SecretRedactor
{
    private const string Replacement = "***";

    // A shorter value, such as an empty password or a port, would remove ordinary words from the message. It is still
    // removed where it follows its key.
    private const int MinSecretLength = 4;

    private static readonly string[] _secretKeys =
    [
        "Password",
        "Pwd",
        "User ID",
        "UserID",
        "UID",
        "User",
        "Username",
        "User Name",
        "AccessToken",
        "Access Token",
        "AccountKey",
        "SharedAccessKey",
    ];

    /// <summary>
    /// Replaces the connection string, its user name and password, and the other secrets wherever the message has them,
    /// however they are quoted or encoded. The value of a key such as <c>Password=</c> and the credentials of an address
    /// are replaced even when they are not known.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="connectionString">The connection string of the tenant, or <see langword="null"/>.</param>
    /// <param name="secrets">More secrets.</param>
    /// <returns>The message without the secrets.</returns>
    public static string Redact(string message, string connectionString, params string[] secrets)
    {
        if (string.IsNullOrEmpty(message))
        {
            return message;
        }

        // The longest first, so a password inside the connection string does not leave the rest of it behind.
        var values = secrets
            .Append(connectionString)
            .Concat(ReadCredentials(connectionString))
            .Where(value => value?.Length >= MinSecretLength)
            .SelectMany(GetSpellings)
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(value => value.Length);

        foreach (var value in values)
        {
            message = message.Replace(value, Replacement, StringComparison.OrdinalIgnoreCase);
        }

        message = AddressCredentials().Replace(message, Replacement + "@");

        return KeyedSecret().Replace(message, match => $"{match.Groups["key"].Value}={Replacement}");
    }

    /// <summary>
    /// Describes an exception for the log: the type and the message of it and of those that caused it, without secrets.
    /// The exception itself is not logged, because its text is out of reach once it is.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="connectionString">The connection string of the tenant, or <see langword="null"/>.</param>
    /// <param name="secrets">More secrets.</param>
    public static string Describe(Exception exception, string connectionString = null, params string[] secrets)
    {
        var description = new StringBuilder();

        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (description.Length > 0)
            {
                description.Append(" ---> ");
            }

            description.Append(current.GetType().FullName).Append(": ").Append(Redact(current.Message, connectionString, secrets));
        }

        return description.ToString();
    }

    private static IEnumerable<string> GetSpellings(string value)
        =>
        [
            value,
            value.Replace("\"", "\"\"", StringComparison.Ordinal),
            value.Replace("'", "''", StringComparison.Ordinal),
            Uri.EscapeDataString(value),
            WebUtility.UrlEncode(value),
            WebUtility.HtmlEncode(value),
        ];

    private static IEnumerable<string> ReadCredentials(string connectionString)
    {
        if (string.IsNullOrEmpty(connectionString))
        {
            return [];
        }

        if (Uri.TryCreate(connectionString, UriKind.Absolute, out var address) && connectionString.Contains("://", StringComparison.Ordinal))
        {
            return ReadAddress(address);
        }

        var builder = new DbConnectionStringBuilder();

        try
        {
            builder.ConnectionString = connectionString;
        }
        catch (ArgumentException)
        {
            // Not in the key=value form, so only the whole string can be replaced.
            return [];
        }

        return [.. _secretKeys.Select(key => builder.TryGetValue(key, out var value) ? value?.ToString() : null)];
    }

    private static IEnumerable<string> ReadAddress(Uri address)
    {
        foreach (var part in address.UserInfo.Split(':', 2))
        {
            yield return Uri.UnescapeDataString(part);
        }

        foreach (var parameter in QueryHelpers.ParseQuery(address.Query))
        {
            if (_secretKeys.Contains(parameter.Key, StringComparer.OrdinalIgnoreCase))
            {
                yield return parameter.Value.ToString();
            }
        }
    }

    // postgres://user:password@host
    [GeneratedRegex("""(?<=://)[^\s"'<>]+@""", RegexOptions.CultureInvariant)]
    private static partial Regex AddressCredentials();

    // Password=value; Password="a ""quoted"" value"; ?password=value&
    [GeneratedRegex("""\b(?<key>password|pwd|passphrase|user\s?id|uid|user\s?name|user|access\s?token|account\s?key|shared\s?access\s?key|api\s?key|token|secret|sig)\s*=\s*(?:"(?:[^"]|"")*"|'(?:[^']|'')*'|[^;&"'\r\n]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyedSecret();
}
