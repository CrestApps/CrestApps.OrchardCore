using OrchardCore.Users.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Users.Core.LegacyPasswords;

/// <summary>
/// Indexes the users whose password is still the one of another system. The row goes with the hash.
/// </summary>
public sealed class LegacyPasswordIndexProvider : IndexProvider<User>
{
    /// <inheritdoc/>
    public override void Describe(DescribeContext<User> context)
        => context.For<LegacyPasswordIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(user => LegacyPasswordHash.TryRead(user.PasswordHash, out var expiresUtc, out _) ? new LegacyPasswordIndex { ExpiresUtc = expiresUtc } : null);
}
