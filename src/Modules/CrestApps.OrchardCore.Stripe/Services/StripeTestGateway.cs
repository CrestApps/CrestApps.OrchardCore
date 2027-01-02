using CrestApps.OrchardCore.Stripe.Core;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Stripe's test mode on a site that charges in live mode: the test keys, and the providers built on them. Nothing in it ever
/// reads the live keys, so a test payment can't reach the live account.
/// </summary>
/// <remarks>
/// Everything is built the first time it is used, once per scope, so a checkout nobody tests pays nothing for it.
/// </remarks>
public sealed class StripeTestGateway
{
    private readonly IOptionsMonitor<StripeOptions> _siteOptions;
    private readonly Lazy<StripeOptions> _options;
    private readonly Lazy<StripeTestProviders> _providers;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripeTestGateway"/> class.
    /// </summary>
    /// <param name="siteOptions">The options of the mode the site charges in.</param>
    /// <param name="optionsConfiguration">Reads the keys of a mode.</param>
    /// <param name="createProviders">Builds the providers that use the given keys.</param>
    public StripeTestGateway(
        IOptionsMonitor<StripeOptions> siteOptions,
        StripeOptionsConfiguration optionsConfiguration,
        Func<StripeOptions, StripeTestProviders> createProviders)
    {
        _siteOptions = siteOptions;
        _options = new Lazy<StripeOptions>(() =>
        {
            var options = new StripeOptions();

            optionsConfiguration.Configure(options, isLive: false);

            return options;
        });
        _providers = new Lazy<StripeTestProviders>(() => createProviders(_options.Value));
    }

    /// <summary>
    /// Gets the test keys.
    /// </summary>
    public StripeOptions Options
        => _options.Value;

    /// <summary>
    /// Gets a value indicating whether the test mode is offered beside the live one: the site charges in live mode, and has
    /// the test keys too. A site in test mode already has every payment in it.
    /// </summary>
    public bool IsOffered
        => _siteOptions.CurrentValue.IsLive &&
            Options.IsConfigured &&
            !string.IsNullOrEmpty(Options.PublishableKey);

    /// <summary>
    /// Gets the providers that use the test keys.
    /// </summary>
    public StripeTestProviders Providers
        => _providers.Value;
}
