using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.DncRegistry;

/// <summary>
/// Represents a national do-not-call registry provider.
/// Implementations are registered as named providers that can be selected
/// individually during import or enforced globally through site settings.
/// </summary>
public interface INationalDoNotCallRegistry
{
    /// <summary>
    /// Gets the unique key identifying this registry implementation.
    /// </summary>
    string Key { get; }

    /// <summary>
    /// Gets the localized display name of this registry.
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// Gets the localized description of this registry.
    /// </summary>
    string Description { get; }

    /// <summary>
    /// Gets the country whose national registry this is, such as <c>US</c>; <see langword="null"/> for a list the site
    /// keeps itself.
    /// </summary>
    string CountryCode => null;

    /// <summary>
    /// Checks whether the given phone numbers are listed on this registry.
    /// </summary>
    /// <param name="phoneNumbers">The canonical phone numbers to check.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>
    /// A set of phone numbers from the input that are listed on the registry.
    /// </returns>
    /// <remarks>
    /// The numbers are canonical by type. A registry can only answer for a number it can compare, and a
    /// caller that hands over something it could not canonicalize would previously have been told the number
    /// is not listed — which is the one answer a compliance check must never give by accident.
    /// </remarks>
    Task<HashSet<PhoneNumber>> GetRegisteredNumbersAsync(
        IEnumerable<PhoneNumber> phoneNumbers,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the given phone numbers are listed on this registry,
    /// applying additional filtering criteria from the search context.
    /// </summary>
    /// <param name="phoneNumbers">The canonical phone numbers to check.</param>
    /// <param name="context">The search context containing additional filters such as country.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>
    /// A set of phone numbers from the input that are listed on the registry.
    /// </returns>
    Task<HashSet<PhoneNumber>> GetRegisteredNumbersAsync(
        IEnumerable<PhoneNumber> phoneNumbers,
        NumberSearchContext context,
        CancellationToken cancellationToken = default)
        => GetRegisteredNumbersAsync(phoneNumbers, cancellationToken);

    /// <summary>
    /// Asks the registry about one number, and says what it can and cannot answer: whether the number is listed, how old
    /// the answer is, and why there is none.
    /// </summary>
    /// <param name="phoneNumber">The canonical phone number.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The registry's answer. It has no time of its own when the registry was asked just now.</returns>
    async Task<DoNotCallListAnswer> CheckAsync(PhoneNumber phoneNumber, CancellationToken cancellationToken = default)
    {
        var listed = await GetRegisteredNumbersAsync([phoneNumber], cancellationToken);

        return new DoNotCallListAnswer
        {
            Name = Key,
            Country = CountryCode,
            State = listed.Count > 0 ? DoNotCallListState.Listed : DoNotCallListState.NotListed,
        };
    }
}
