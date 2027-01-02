using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Vouches for the numbers the contact center knows as its own, from every module that names some.
/// </summary>
public sealed class OwnNumberCallerIdSource : IOutboundCallerIdSource
{
    private readonly IEnumerable<IContactCenterOwnNumberSource> _sources;

    /// <summary>
    /// Initializes a new instance of the <see cref="OwnNumberCallerIdSource"/> class.
    /// </summary>
    /// <param name="sources">The sources of the contact center's own numbers.</param>
    public OwnNumberCallerIdSource(IEnumerable<IContactCenterOwnNumberSource> sources)
    {
        _sources = sources;
    }

    /// <inheritdoc/>
    public async Task<CallerIdAnswer> FindAsync(PhoneNumber number, CancellationToken cancellationToken = default)
    {
        var hasNumbers = false;

        foreach (var source in _sources)
        {
            foreach (var own in await source.GetOwnNumbersAsync(cancellationToken))
            {
                if (PhoneNumber.TryFromE164(own?.Trim(), out var ownNumber))
                {
                    if (ownNumber == number)
                    {
                        return new CallerIdAnswer(CallerIdOwnership.Owned, CanBeCalledBack: true);
                    }

                    hasNumbers = true;
                }
            }
        }

        return hasNumbers ? new CallerIdAnswer(CallerIdOwnership.NotOwned, CanBeCalledBack: false) : null;
    }
}
