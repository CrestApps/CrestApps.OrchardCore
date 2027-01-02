using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;

/// <summary>
/// Answers from the site's copy of a national registry. An answer carries the day the copy was downloaded, and a number
/// the copy can't know about gets no answer instead of a clean one.
/// </summary>
public abstract class RegistryFilesRegistry : INationalDoNotCallRegistry
{
    /// <summary>
    /// The most days a copy may be used after its download, in the United States and in Canada.
    /// </summary>
    public const int MaximumCopyDays = 31;

    private const int NumberLength = 12;
    private const int AreaCodeStart = 2;
    private const int AreaCodeLength = 3;

    private readonly IRegistryFileManager _files;
    private readonly RegistryNumberTable _numbers;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistryFilesRegistry"/> class.
    /// </summary>
    /// <param name="files">The registry files.</param>
    /// <param name="numbers">The table of the copies' numbers.</param>
    /// <param name="phoneNumbers">Says which country a number is from.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected RegistryFilesRegistry(
        IRegistryFileManager files,
        RegistryNumberTable numbers,
        IPhoneNumberService phoneNumbers,
        IClock clock,
        IStringLocalizer<RegistryFilesRegistry> stringLocalizer)
    {
        _files = files;
        _numbers = numbers;
        _phoneNumbers = phoneNumbers;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public abstract string Key { get; }

    /// <inheritdoc/>
    public abstract string DisplayName { get; }

    /// <inheritdoc/>
    public string Description => S["Checks phone numbers against the files you download from the registry and upload here."];

    /// <inheritdoc/>
    public abstract string CountryCode { get; }

    /// <inheritdoc/>
    public async Task<HashSet<PhoneNumber>> GetRegisteredNumbersAsync(IEnumerable<PhoneNumber> phoneNumbers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(phoneNumbers);

        var listed = new HashSet<PhoneNumber>();

        foreach (var number in phoneNumbers.Where(number => number.HasValue && IsOfCountry(number)))
        {
            var answer = await CheckAsync(number, cancellationToken);

            if (answer.State == DoNotCallListState.Listed)
            {
                listed.Add(number);
            }
            else if (answer.State == DoNotCallListState.NotCovered)
            {
                throw new DoNotCallScreeningException(Key, "The site's copy of the do-not-call registry doesn't cover the number's area code, so it can't say whether the number is listed.");
            }
            else if (answer.State == DoNotCallListState.NotListed && answer.AsOfUtc < _clock.UtcNow.Date.AddDays(-MaximumCopyDays))
            {
                throw new DoNotCallScreeningException(Key, "The site's copy of the do-not-call registry is too old, so it can't say whether the number is listed.");
            }
        }

        return listed;
    }

    /// <inheritdoc/>
    public async Task<DoNotCallListAnswer> CheckAsync(PhoneNumber phoneNumber, CancellationToken cancellationToken = default)
    {
        var answer = new DoNotCallListAnswer
        {
            Name = Key,
            Country = CountryCode,
            State = DoNotCallListState.NotSetUp,
        };
        var copy = await _files.GetCopyAsync(CountryCode, cancellationToken);

        if (copy is null)
        {
            return answer;
        }

        answer.AsOfUtc = copy.DownloadedOn.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        if (phoneNumber.Value.Length != NumberLength ||
            !copy.AreaCodes.Contains(phoneNumber.Value.Substring(AreaCodeStart, AreaCodeLength), StringComparer.Ordinal))
        {
            answer.State = DoNotCallListState.NotCovered;

            return answer;
        }

        answer.State = await _numbers.ContainsAsync(copy.CopyNumber, phoneNumber.Value, cancellationToken)
            ? DoNotCallListState.Listed
            : DoNotCallListState.NotListed;

        return answer;
    }

    private bool IsOfCountry(PhoneNumber number)
        => string.Equals(_phoneNumbers.GetRegionCode(number.Value), CountryCode, StringComparison.OrdinalIgnoreCase);
}
