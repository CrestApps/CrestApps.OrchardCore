using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;

/// <summary>
/// The National Do Not Call List of Canada, from its downloaded files.
/// </summary>
public sealed class CanadaRegistryFilesRegistry : RegistryFilesRegistry
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CanadaRegistryFilesRegistry"/> class.
    /// </summary>
    /// <param name="files">The registry files.</param>
    /// <param name="numbers">The table of the copies' numbers.</param>
    /// <param name="phoneNumbers">Says which country a number is from.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CanadaRegistryFilesRegistry(
        IRegistryFileManager files,
        RegistryNumberTable numbers,
        IPhoneNumberService phoneNumbers,
        IClock clock,
        IStringLocalizer<RegistryFilesRegistry> stringLocalizer)
        : base(files, numbers, phoneNumbers, clock, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Key => "canada-registry-files";

    /// <inheritdoc/>
    public override string DisplayName => S["Canada do not call list files"];

    /// <inheritdoc/>
    public override string CountryCode => "CA";
}
