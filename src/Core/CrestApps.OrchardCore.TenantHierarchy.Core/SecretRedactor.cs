using System.Data.Common;

namespace CrestApps.OrchardCore.TenantHierarchy.Core;

/// <summary>
/// Takes the secrets of a tenant out of a message, such as a database error that repeats its connection string.
/// </summary>
internal static class SecretRedactor
{
    private const string Replacement = "***";

    // Shorter values, such as an empty password or a port, would remove ordinary words from the message.
    private const int MinSecretLength = 4;

    private static readonly string[] _secretKeys = ["Password", "Pwd", "User ID", "UID", "User", "Username", "AccessToken", "Access Token"];

    /// <summary>
    /// Replaces the connection string, its user name and password, and the other secrets wherever the message has them.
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
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(value => value.Length);

        foreach (var value in values)
        {
            message = message.Replace(value, Replacement, StringComparison.OrdinalIgnoreCase);
        }

        return message;
    }

    private static IEnumerable<string> ReadCredentials(string connectionString)
    {
        if (string.IsNullOrEmpty(connectionString))
        {
            return [];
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
}
