using System.Net.Http.Json;
using System.Security.Cryptography;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.DncRegistry.Models;
using CrestApps.OrchardCore.DncRegistry.Telemetry;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.DncRegistry.Services;

/// <summary>
/// Checks phone numbers against the USA FTC Do Not Call (DNC) registry.
/// Uses the telemarketing.donotcall.gov API.
/// </summary>
/// <see href="https://telemarketing.donotcall.gov"/>
public sealed class UsaFtcDncRegistry : INationalDoNotCallRegistry
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ISiteService _siteService;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Gets the unique key identifying this registry.
    /// </summary>
    public string Key => "usa-ftc-dnc";

    /// <summary>
    /// Gets the localized display name of this registry.
    /// </summary>
    public string DisplayName { get; }

    /// <summary>
    /// Gets the localized description of this registry.
    /// </summary>
    public string Description { get; }

    /// <inheritdoc/>
    public string CountryCode => "US";

    /// <summary>
    /// Initializes a new instance of the <see cref="UsaFtcDncRegistry"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="siteService">The site service for reading settings.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="logger">The logger.</param>
    public UsaFtcDncRegistry(
        IHttpClientFactory httpClientFactory,
        ISiteService siteService,
        IServiceProvider serviceProvider,
        IStringLocalizer<UsaFtcDncRegistry> stringLocalizer,
        ILogger<UsaFtcDncRegistry> logger)
    {
        _httpClientFactory = httpClientFactory;
        _siteService = siteService;
        _serviceProvider = serviceProvider;
        _logger = logger;

        DisplayName = stringLocalizer["USA FTC do not call registry"];
        Description = stringLocalizer["Checks phone numbers against the United States Federal Trade Commission (FTC) National Do Not Call Registry."];
    }

    /// <inheritdoc/>
    public async Task<HashSet<PhoneNumber>> GetRegisteredNumbersAsync(
        IEnumerable<PhoneNumber> phoneNumbers,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(phoneNumbers);

        using var screening = DncRegistryTelemetry.StartScreening(DncRegistryTelemetry.RegistryUsaFtc);

        try
        {
            return await ScreenAsync(phoneNumbers, screening, cancellationToken);
        }
        catch (Exception ex)
        {
            screening.Fail(ex);

            throw;
        }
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
        var site = await _siteService.GetSiteSettingsAsync();

        if (site.GetOrCreate<UsaFtcDncRegistrySettings>()?.StoredApiKey.IsSet != true)
        {
            return answer;
        }

        if (ConvertToApiFormat(phoneNumber.Value) is null)
        {
            answer.State = DoNotCallListState.NotCovered;

            return answer;
        }

        var listed = await GetRegisteredNumbersAsync([phoneNumber], cancellationToken);
        answer.State = listed.Count > 0 ? DoNotCallListState.Listed : DoNotCallListState.NotListed;

        return answer;
    }

    private async Task<HashSet<PhoneNumber>> ScreenAsync(
        IEnumerable<PhoneNumber> phoneNumbers,
        TelemetryScope screening,
        CancellationToken cancellationToken)
    {
        var dncNumbers = new HashSet<PhoneNumber>();
        var site = await _siteService.GetSiteSettingsAsync();
        var settings = site.GetOrCreate<UsaFtcDncRegistrySettings>();

        if (settings?.StoredApiKey.IsSet != true)
        {
            _logger.LogWarning("USA FTC DNC Registry API key is not configured. Skipping registry check.");

            screening.SetOutcome(CrestAppsOrchardCoreTelemetry.OutcomeSkipped);
            screening.AddMetricTag(CrestAppsOrchardCoreTelemetry.ReasonTag, DncRegistryTelemetry.ReasonNotConfigured);

            return dncNumbers;
        }

        string apiKey = null;
        var checkedCount = 0;

        var client = _httpClientFactory.CreateClient(nameof(UsaFtcDncRegistry));
        var baseUrl = string.IsNullOrWhiteSpace(settings.BaseUrl)
            ? "https://telemarketing.donotcall.gov/api/"
            : settings.BaseUrl.TrimEnd('/') + "/";

        foreach (var phoneNumber in phoneNumbers)
        {
            if (!phoneNumber.HasValue)
            {
                continue;
            }

            var apiNumber = ConvertToApiFormat(phoneNumber.Value);

            if (apiNumber is null)
            {
                continue;
            }

            // The key is only read once a number this registry can answer for is actually being checked, so
            // a batch with no United States numbers never depends on the saved key being readable.
            apiKey ??= await ReadApiKeyAsync(settings);
            checkedCount++;

            try
            {
                var requestUrl = $"{baseUrl}Check?PhoneNumber={apiNumber}&OrganizationId={settings.OrganizationId}&api_key={apiKey}";

                var response = await client.GetAsync(requestUrl, cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    // The registry did not say the number is unlisted; it did not say anything. Continuing
                    // here would turn that silence into a clean answer and let the number be called.
                    throw new DoNotCallScreeningException(
                        Key,
                        $"The United States FTC do-not-call registry returned status {response.StatusCode}, so it could not report whether the number is listed.");
                }

                var result = await response.Content.ReadFromJsonAsync<FtcDncResponse>(cancellationToken);

                if (result?.IsOnDnc == true)
                {
                    dncNumbers.Add(phoneNumber);
                }
            }
            catch (Exception ex) when (ex is not DoNotCallScreeningException && ex is not OperationCanceledException)
            {
                _logger.LogError(
                    ex,
                    "Error checking phone number against the FTC DNC registry.");

                throw new DoNotCallScreeningException(
                    Key,
                    "The United States FTC do-not-call registry could not be reached, so it could not report whether the number is listed.",
                    ex);
            }
        }

        DncRegistryTelemetry.RecordScreened(screening, DncRegistryTelemetry.RegistryUsaFtc, checkedCount, dncNumbers.Count);
        screening.Succeed();

        return dncNumbers;
    }

    /// <summary>
    /// Reads the saved API key. A key that cannot be read (saved under different data-protection keys, for example after
    /// the tenant's key ring was replaced, or kept in a secret that no longer exists) leaves the registry unable to
    /// answer. That is reported as a screening failure, the same as an unreachable registry, so callers treat the numbers
    /// as unscreened instead of crashing or treating them as cleared.
    /// </summary>
    /// <param name="settings">The registry's site settings.</param>
    /// <returns>The API key in clear text.</returns>
    private async Task<string> ReadApiKeyAsync(UsaFtcDncRegistrySettings settings)
    {
        try
        {
            return await _serviceProvider.ReadRequiredSecretAsync(DncRegistryConstants.DataProtectionPurposes.UsaFtcApiKey, settings.StoredApiKey, _logger);
        }
        catch (CryptographicException ex)
        {
            _logger.LogWarning(
                ex,
                "The saved API key for do-not-call registry {RegistryKey} could not be read, so the registry is unavailable for this check. Re-enter the API key in the USA FTC DNC Registry settings.",
                Key);

            throw new DoNotCallScreeningException(
                Key,
                "The saved API key for the United States FTC do-not-call registry could not be read, so it could not report whether the number is listed. Re-enter the API key in the registry settings.",
                ex);
        }
    }

    /// <summary>
    /// Converts an E.164 number to the 10-digit format expected by the FTC API, or returns
    /// <see langword="null"/> when the number is outside the North American numbering plan. The registry
    /// covers United States numbers only, so a number it cannot address is skipped rather than sent with its
    /// country code stripped, which would ask the registry about a different number entirely.
    /// </summary>
    /// <param name="e164Number">The canonical number.</param>
    /// <returns>The ten-digit national number, or <see langword="null"/> when the number is not addressable.</returns>
    private static string ConvertToApiFormat(string e164Number)
    {
        if (e164Number.StartsWith("+1", StringComparison.Ordinal) && e164Number.Length == 12)
        {
            return e164Number.Substring(2);
        }

        return null;
    }

    private sealed class FtcDncResponse
    {
        public bool IsOnDnc { get; set; }
    }
}
