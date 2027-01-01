using CrestApps.OrchardCore.AI.FileTransfer.Core;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Products.Core.Feeds;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Documents;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AgenticCommerce.Feeds;

/// <summary>
/// Settings › Commerce › Agent Feeds: the OpenAI feed's addresses and what it leaves out, the daily SFTP push, and the
/// ACP feed APIs the products are pushed to, with how the last pushes went.
/// </summary>
public sealed class AgentFeedSettingsDisplayDriver : SiteDisplayDriver<AgentFeedSettings>
{
    private static readonly LocalizationSource _openAIProductFeedSource = LocalizationSource.Create<AgentFeedSettingsDisplayDriver>("OpenAI product feed");
    private static readonly LocalizationSource _dailySFTPPushSource = LocalizationSource.Create<AgentFeedSettingsDisplayDriver>("Daily SFTP push");
    private static readonly LocalizationSource _aCPFeedAPIsSource = LocalizationSource.Create<AgentFeedSettingsDisplayDriver>("ACP feed APIs");

    /// <summary>
    /// The settings group of the page.
    /// </summary>
    public const string GroupId = "agent-feeds";

    private const int DefaultSftpPort = 22;

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly OpenAIProductFeedService _feeds;
    private readonly IProductFeedService _productFeeds;
    private readonly IDocumentManager<AgentFeedStatusDocument> _statusManager;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IServiceProvider _serviceProvider;
    private readonly IHostEnvironment _hostEnvironment;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentFeedSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="feeds">The OpenAI product feed.</param>
    /// <param name="productFeeds">The store's product feed, for its key.</param>
    /// <param name="statusManager">The document the last pushes are recorded in.</param>
    /// <param name="dataProtectionProvider">The tenant's data protection, for the secrets entered.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="hostEnvironment">The host environment.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgentFeedSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        OpenAIProductFeedService feeds,
        IProductFeedService productFeeds,
        IDocumentManager<AgentFeedStatusDocument> statusManager,
        IDataProtectionProvider dataProtectionProvider,
        IServiceProvider serviceProvider,
        IHostEnvironment hostEnvironment,
        IStringLocalizer<AgentFeedSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _feeds = feeds;
        _productFeeds = productFeeds;
        _statusManager = statusManager;
        _dataProtectionProvider = dataProtectionProvider;
        _serviceProvider = serviceProvider;
        _hostEnvironment = hostEnvironment;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => GroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, AgentFeedSettings settings, BuildEditorContext context)
    {
        return Combine(
            Initialize<AgentFeedSettingsViewModel>("AgentFeedSettings_Edit", model => FillAsync(model, site, settings, includeFeed: true))
                .Location(l => l.Zone("Content", "1").Card(_openAIProductFeedSource, "10"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AgentFeedPermissions.ManageAgentFeeds))
                .OnGroup(SettingsGroupId),
            Initialize<AgentFeedSettingsViewModel>("AgentFeedSettingsSftp_Edit", model => FillAsync(model, site, settings, includeFeed: false))
                .Location(l => l.Zone("Content", "2").Card(_dailySFTPPushSource, "20"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AgentFeedPermissions.ManageAgentFeeds))
                .OnGroup(SettingsGroupId),
            Initialize<AgentFeedSettingsViewModel>("AgentFeedSettingsApis_Edit", model => FillAsync(model, site, settings, includeFeed: false))
                .Location(l => l.Zone("Content", "3").Card(_aCPFeedAPIsSource, "30"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AgentFeedPermissions.ManageAgentFeeds))
                .OnGroup(SettingsGroupId));
    }

    // Every card of the page binds the same view model; only the first one shows the generated feed, so the others skip building it.
    private async ValueTask FillAsync(AgentFeedSettingsViewModel model, ISite site, AgentFeedSettings settings, bool includeFeed)
    {
        var sftp = settings.Sftp ?? new AgentFeedSftpSettings();
        var feedContext = await _feeds.GetContextAsync();

        model.TargetCountries = string.Join(", ", settings.TargetCountries ?? []);
        model.SftpEnabled = sftp.Enabled;
        model.SftpHost = sftp.Host;
        model.SftpPort = sftp.Port;
        model.SftpUsername = sftp.Username;
        model.SftpPassword = sftp.StoredPassword.ToInput();
        model.HasSftpPassword = sftp.StoredPassword.IsSet;
        model.HasSftpPrivateKey = ProtectedSettingExtensions.HasSecret(sftp.PrivateKey);
        model.SftpPrivateKeyPassphrase = sftp.StoredPrivateKeyPassphrase.ToInput();
        model.HasSftpPrivateKeyPassphrase = sftp.StoredPrivateKeyPassphrase.IsSet;
        model.SftpHostKeyFingerprint = sftp.HostKeyFingerprint;
        model.SftpRemoteFolder = sftp.RemoteFolder;
        model.SftpFormat = sftp.Format;
        model.SftpCurrency = sftp.Currency;
        model.FeedApiTargets = (settings.FeedApiTargets ?? [])
            .Select(target => new AcpFeedTargetViewModel
            {
                Id = target.Id,
                Name = target.Name,
                BaseUrl = target.BaseUrl,
                FeedId = target.FeedId,
                TargetCountry = target.TargetCountry,
                Currency = target.Currency,
                Enabled = target.Enabled,
                BearerToken = target.StoredBearerToken.ToInput(),
                HasBearerToken = target.StoredBearerToken.IsSet,
            })
            .ToList();

        // One empty row adds a target.
        model.FeedApiTargets.Add(new AcpFeedTargetViewModel());
        model.HasBaseUrl = !string.IsNullOrWhiteSpace(site.BaseUrl);
        model.StoreCountry = feedContext.StoreCountry;
        model.Status = await _statusManager.GetOrCreateImmutableAsync();

        if (!includeFeed)
        {
            return;
        }

        var request = _httpContextAccessor.HttpContext?.Request;
        var baseUrl = site.BaseUrl?.TrimEnd('/') ?? (request is null ? null : $"{request.Scheme}://{request.Host}{request.PathBase}");
        var key = await _productFeeds.GetKeyAsync();
        var query = string.IsNullOrEmpty(key) ? string.Empty : "?key=" + Uri.EscapeDataString(key);

        model.JsonLinesUrl = $"{baseUrl}/feeds/openai/products.jsonl.gz{query}";
        model.CsvUrl = $"{baseUrl}/feeds/openai/products.csv.gz{query}";
        model.Feed = await _feeds.GetAsync(currency: null, fresh: true);
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, AgentFeedSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AgentFeedPermissions.ManageAgentFeeds))
        {
            return null;
        }

        var model = new AgentFeedSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var countries = (model.TargetCountries ?? string.Empty)
            .Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(country => country.ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (countries.Any(country => country.Length != 2 || !country.All(char.IsAsciiLetter)))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.TargetCountries), S["Enter two-letter country codes, such as US, CA."]);
        }

        settings.TargetCountries = countries;

        var sftp = settings.Sftp ??= new AgentFeedSftpSettings();

        var host = Clean(model.SftpHost);
        var port = model.SftpPort is > 0 and <= 65535 ? model.SftpPort : DefaultSftpPort;
        var username = Clean(model.SftpUsername);
        var fingerprint = Clean(model.SftpHostKeyFingerprint);

        // The stored password and key were given for one account on the server the host key identifies; another host,
        // port, user name or host key drops them, so a user who never saw them can't send them to a server of their own.
        var sameAccount = sftp.Host is null == host is null &&
            CredentialDestination.IsSameServer(sftp.Host, sftp.Port, host, port, DefaultSftpPort) &&
            string.Equals(sftp.Username, username, StringComparison.Ordinal) &&
            FileTransferDestination.IsSameHostKey(sftp.HostKeyFingerprint, fingerprint);

        sftp.Enabled = model.SftpEnabled;
        sftp.Host = host;
        sftp.Port = port;
        sftp.Username = username;
        (sftp.Password, sftp.PasswordSecretName) = await _serviceProvider.ApplySecretAsync(AgentFeedSettings.ProtectionPurpose, sameAccount ? sftp.StoredPassword : default, model.SftpPassword, context.Updater.ModelState, $"{Prefix}.{nameof(model.SftpPassword)}", model.RemoveSftpPassword);
        sftp.PrivateKey = _dataProtectionProvider.ApplySecret(AgentFeedSettings.ProtectionPurpose, sameAccount ? sftp.PrivateKey : null, model.SftpPrivateKey, model.RemoveSftpPrivateKey);

        // The passphrase opens the key, so it goes when the key does.
        var removePassphrase = model.RemoveSftpPrivateKey || model.RemoveSftpPrivateKeyPassphrase;

        (sftp.PrivateKeyPassphrase, sftp.PrivateKeyPassphraseSecretName) = await _serviceProvider.ApplySecretAsync(AgentFeedSettings.ProtectionPurpose, sameAccount ? sftp.StoredPrivateKeyPassphrase : default, model.SftpPrivateKeyPassphrase, context.Updater.ModelState, $"{Prefix}.{nameof(model.SftpPrivateKeyPassphrase)}", removePassphrase);
        sftp.HostKeyFingerprint = fingerprint;
        sftp.RemoteFolder = Clean(model.SftpRemoteFolder) ?? "/";
        sftp.Format = model.SftpFormat is OpenAIProductFeedFormats.CsvGzip ? OpenAIProductFeedFormats.CsvGzip : OpenAIProductFeedFormats.JsonLinesGzip;
        sftp.Currency = CurrencyCodeUtility.IsValid(model.SftpCurrency) ? CurrencyCodeUtility.Normalize(model.SftpCurrency) : null;

        if (sftp.Enabled && (sftp.Host is null || sftp.Username is null || (!sftp.StoredPassword.IsSet && sftp.PrivateKey is null)))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.SftpHost), S["Enter the SFTP host, user name, and a password or private key to push the feed."]);
        }

        // The push never runs without the server's host key, so turning it on without one would save and do nothing.
        if (sftp.Enabled && sftp.HostKeyFingerprint is null)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.SftpHostKeyFingerprint), S["Enter the SFTP server's host key fingerprint to push the feed."]);
        }
        else if (sftp.HostKeyFingerprint is not null && !SftpHostKeyFingerprints.IsValid(sftp.HostKeyFingerprint))
        {
            // A fingerprint the push never matches would save and then fail on every push.
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.SftpHostKeyFingerprint), S["Enter the server's host key fingerprint, as ssh-keygen -lf prints it (SHA256:... or MD5:...). Separate several with commas."]);
        }

        settings.FeedApiTargets = await UpdateTargetsAsync(settings.FeedApiTargets ?? [], model.FeedApiTargets ?? [], context);

        return Edit(site, settings, context);
    }

    private async Task<List<AcpFeedTarget>> UpdateTargetsAsync(List<AcpFeedTarget> existing, List<AcpFeedTargetViewModel> posted, UpdateEditorContext context)
    {
        var targets = new List<AcpFeedTarget>();
        var isDevelopment = _hostEnvironment.IsDevelopment();

        for (var i = 0; i < posted.Count; i++)
        {
            var row = posted[i];
            var current = string.IsNullOrEmpty(row.Id) ? null : existing.FirstOrDefault(target => target.Id == row.Id);

            // A blank new row adds nothing; a row marked for removal goes.
            if (row.Remove || (current is null && string.IsNullOrWhiteSpace(row.BaseUrl)))
            {
                continue;
            }

            var baseUrl = Clean(row.BaseUrl);

            if (!EgressNetwork.IsAllowedUrl(baseUrl, isDevelopment))
            {
                context.Updater.ModelState.AddModelError(Prefix, $"{nameof(AgentFeedSettingsViewModel.FeedApiTargets)}[{i}].{nameof(AcpFeedTargetViewModel.BaseUrl)}", S["Enter the feed API's HTTPS address, such as https://api.example.com/acp."]);
            }

            var target = current ?? new AcpFeedTarget { Id = IdGenerator.GenerateId() };

            // The stored token was given for the target's address; another scheme, host or port drops it, so a user who
            // never saw it can't send it to a host of their own.
            var storedToken = CredentialDestination.IsAnotherServer(target.BaseUrl, baseUrl) ? default : target.StoredBearerToken;

            target.Name = Clean(row.Name) ?? baseUrl;
            target.BaseUrl = baseUrl;
            (target.BearerToken, target.BearerTokenSecretName) = await _serviceProvider.ApplySecretAsync(AgentFeedSettings.ProtectionPurpose, storedToken, row.BearerToken, context.Updater.ModelState, $"{Prefix}.{nameof(AgentFeedSettingsViewModel.FeedApiTargets)}[{i}].{nameof(AcpFeedTargetViewModel.BearerToken)}");
            target.FeedId = Clean(row.FeedId);
            target.TargetCountry = Clean(row.TargetCountry)?.ToUpperInvariant();
            target.Currency = CurrencyCodeUtility.IsValid(row.Currency) ? CurrencyCodeUtility.Normalize(row.Currency) : null;
            target.Enabled = row.Enabled;

            if (target.TargetCountry is { } country && (country.Length != 2 || !country.All(char.IsAsciiLetter)))
            {
                context.Updater.ModelState.AddModelError(Prefix, $"{nameof(AgentFeedSettingsViewModel.FeedApiTargets)}[{i}].{nameof(AcpFeedTargetViewModel.TargetCountry)}", S["Enter a two-letter country code, such as US."]);
            }

            if (target.Enabled && !target.StoredBearerToken.IsSet)
            {
                context.Updater.ModelState.AddModelError(Prefix, $"{nameof(AgentFeedSettingsViewModel.FeedApiTargets)}[{i}].{nameof(AcpFeedTargetViewModel.BearerToken)}", S["Enter the feed API's key."]);
            }

            targets.Add(target);
        }

        return targets;
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
