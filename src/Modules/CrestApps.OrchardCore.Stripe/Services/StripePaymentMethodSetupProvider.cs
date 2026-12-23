using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Lets a person add a card from a payment methods page, such as an account's admin adding one for the account's automatic
/// payments. The person types the card on Stripe's own page, so it never reaches this site, and Stripe has the bank approve
/// it for charges made without them. What is kept is what a checkout that keeps the card keeps, so
/// <see cref="StripeCheckoutPaymentProvider"/> charges it the same way.
/// </summary>
/// <remarks>
/// The setup's identifier comes back through the browser, so it is only trusted after Stripe says it was begun for the same
/// owner by the same user: an identifier taken from someone else's setup keeps nothing.
/// </remarks>
public sealed class StripePaymentMethodSetupProvider : ICheckoutPaymentMethodSetupProvider
{
    /// <summary>
    /// The name of the value Stripe adds to the return address with the identifier of the setup.
    /// </summary>
    public const string SetupIdDataKey = "session_id";

    /// <summary>
    /// The metadata key that holds the kind of party a card or a customer is kept for.
    /// </summary>
    public const string OwnerKindMetadataKey = "owner_kind";

    /// <summary>
    /// The metadata key that holds the id of the party a card or a customer is kept for.
    /// </summary>
    public const string OwnerIdMetadataKey = "owner_id";

    /// <summary>
    /// The metadata key that holds the id of the user who began a setup.
    /// </summary>
    public const string UserIdMetadataKey = "user_id";

    private readonly IStripePaymentMethodSetupService _setupService;
    private readonly IStripePaymentMethodService _paymentMethodService;
    private readonly IStripeCustomerService _customerService;
    private readonly IStripeWalletService _walletService;
    private readonly ISavedPaymentMethodStore _savedPaymentMethodStore;
    private readonly IStripePartyCustomerStore _partyCustomerStore;
    private readonly IOptionsMonitor<StripeOptions> _options;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripePaymentMethodSetupProvider"/> class.
    /// </summary>
    /// <param name="setupService">The service that begins and reads setups at Stripe.</param>
    /// <param name="paymentMethodService">The service that describes a card.</param>
    /// <param name="customerService">The Stripe customer service.</param>
    /// <param name="walletService">The signed-in buyer's saved cards, whose customer a user's own cards are kept on.</param>
    /// <param name="savedPaymentMethodStore">The saved payment methods, which name the customer an owner already has.</param>
    /// <param name="partyCustomerStore">The Stripe customers of the parties that are not users.</param>
    /// <param name="options">The Stripe options, which say whether Stripe is configured.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StripePaymentMethodSetupProvider(
        IStripePaymentMethodSetupService setupService,
        IStripePaymentMethodService paymentMethodService,
        IStripeCustomerService customerService,
        IStripeWalletService walletService,
        ISavedPaymentMethodStore savedPaymentMethodStore,
        IStripePartyCustomerStore partyCustomerStore,
        IOptionsMonitor<StripeOptions> options,
        ILogger<StripePaymentMethodSetupProvider> logger,
        IStringLocalizer<StripePaymentMethodSetupProvider> stringLocalizer)
    {
        _setupService = setupService;
        _paymentMethodService = paymentMethodService;
        _customerService = customerService;
        _walletService = walletService;
        _savedPaymentMethodStore = savedPaymentMethodStore;
        _partyCustomerStore = partyCustomerStore;
        _options = options;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Key => StripeConstants.ProcessorKey;

    /// <inheritdoc/>
    public async Task<PaymentMethodSetupResult> BeginSetupAsync(PaymentMethodSetupContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Owner.IsEmpty || string.IsNullOrEmpty(context.UserId) || string.IsNullOrEmpty(context.ReturnUrl))
        {
            return PaymentMethodSetupResult.Failure(S["There is no one to keep the card for."]);
        }

        if (!_options.CurrentValue.IsConfigured)
        {
            return PaymentMethodSetupResult.Failure(S["Card payments are not set up on this site yet."]);
        }

        try
        {
            var customerId = await GetCustomerAsync(context, cancellationToken);

            if (string.IsNullOrEmpty(customerId))
            {
                return PaymentMethodSetupResult.Failure(S["Stripe did not answer. Try again in a moment."]);
            }

            var setup = await _setupService.CreateAsync(new CreatePaymentMethodSetupRequest
            {
                CustomerId = customerId,

                // Stripe replaces the placeholder, which must reach it with its braces as they are.
                SuccessUrl = context.ReturnUrl + (context.ReturnUrl.Contains('?', StringComparison.Ordinal) ? '&' : '?') + SetupIdDataKey + "={CHECKOUT_SESSION_ID}",
                CancelUrl = context.CancelUrl,
                Metadata = new Dictionary<string, string>
                {
                    [OwnerKindMetadataKey] = context.Owner.Kind,
                    [OwnerIdMetadataKey] = context.Owner.Id,
                    [UserIdMetadataKey] = context.UserId,
                },
            });

            return string.IsNullOrEmpty(setup?.Url)
                ? PaymentMethodSetupResult.Failure(S["Stripe did not answer. Try again in a moment."])
                : PaymentMethodSetupResult.Redirect(setup.Url);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Stripe could not begin keeping a card without a payment.");

            return PaymentMethodSetupResult.Failure(S["Stripe did not answer. Try again in a moment."]);
        }
    }

    /// <inheritdoc/>
    public async Task<PaymentMethodSetupResult> CompleteSetupAsync(PaymentMethodSetupContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Owner.IsEmpty || string.IsNullOrEmpty(context.UserId) ||
            !context.ProviderData.TryGetValue(SetupIdDataKey, out var setupId) || string.IsNullOrEmpty(setupId))
        {
            return PaymentMethodSetupResult.Failure(S["Stripe kept no card. Add it again."]);
        }

        try
        {
            var setup = await _setupService.RetrieveAsync(setupId);

            if (setup is null || !IsBegunFor(setup, context))
            {
                _logger.LogWarning("A return from Stripe named a setup that was not begun for this owner by this user, so no card was kept.");

                return PaymentMethodSetupResult.Failure(S["Stripe kept no card. Add it again."]);
            }

            if (!setup.IsComplete || string.IsNullOrEmpty(setup.CustomerId) || string.IsNullOrEmpty(setup.PaymentMethodId))
            {
                return PaymentMethodSetupResult.Failure(S["Stripe kept no card. Add it again."]);
            }

            return PaymentMethodSetupResult.Kept(await StripeSavedPaymentMethods.DescribeAsync(_paymentMethodService, setup.CustomerId, setup.PaymentMethodId, setup.LiveMode));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The card a person kept at Stripe's page could not be read.");

            return PaymentMethodSetupResult.Failure(S["Stripe did not answer. Try again in a moment."]);
        }
    }

    private static bool IsBegunFor(PaymentMethodSetupDetails setup, PaymentMethodSetupContext context)
        => Matches(setup.Metadata, OwnerKindMetadataKey, context.Owner.Kind) &&
            Matches(setup.Metadata, OwnerIdMetadataKey, context.Owner.Id) &&
            Matches(setup.Metadata, UserIdMetadataKey, context.UserId);

    private static bool Matches(Dictionary<string, string> metadata, string key, string expected)
        => metadata is not null && metadata.TryGetValue(key, out var value) && string.Equals(value, expected, StringComparison.Ordinal);

    // One Stripe customer per owner and Stripe mode, kept also when the owner removed every card. A user's is the one their
    // wallet uses, which a personal data request already finds.
    private async Task<string> GetCustomerAsync(PaymentMethodSetupContext context, CancellationToken cancellationToken)
    {
        if (context.Owner.Kind == PartyKinds.User)
        {
            return await _walletService.EnsureCustomerAsync(context.Owner.Id, context.OwnerName, context.OwnerEmail);
        }

        var isLive = _options.CurrentValue.IsLive;
        var known = await _partyCustomerStore.FindAsync(context.Owner, isLive, cancellationToken);

        // Stripe may not know it anymore: it was deleted there, or the site moved to another Stripe account.
        if (!string.IsNullOrEmpty(known) && await _customerService.GetAsync(known) is not null)
        {
            return known;
        }

        // Cards kept before the customer was remembered name it. One kept in Stripe's other mode never does.
        var mode = isLive ? GatewayMode.Live : GatewayMode.Testing;
        var fromCard = (await _savedPaymentMethodStore.ListAsync(context.Owner, cancellationToken))
            .Select(method => method.PaymentMethod)
            .FirstOrDefault(method => string.Equals(method?.ProviderKey, Key, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(method.CustomerReference) &&
                (method.GatewayMode ?? mode) == mode)
            ?.CustomerReference;

        if (!string.IsNullOrEmpty(fromCard) && fromCard != known && await _customerService.GetAsync(fromCard) is not null)
        {
            await _partyCustomerStore.SaveAsync(context.Owner, isLive, fromCard, cancellationToken);

            return fromCard;
        }

        var customer = await _customerService.CreateAsync(new CreateCustomerRequest
        {
            Name = context.OwnerName,
            Email = context.OwnerEmail,
            Metadata = new Dictionary<string, string>
            {
                [OwnerKindMetadataKey] = context.Owner.Kind,
                [OwnerIdMetadataKey] = context.Owner.Id,
            },

            // Two admins who begin at the same moment get the same customer. The contact is part of the key because Stripe
            // refuses a key used again with another request, and so is a customer Stripe no longer knows, because the same
            // key would only return it again.
            IdempotencyKey = "owner_customer_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
                string.Join('\n', context.Owner.Kind, context.Owner.Id, context.OwnerName, context.OwnerEmail, known ?? fromCard)))),
        });

        if (string.IsNullOrEmpty(customer?.CustomerId))
        {
            return null;
        }

        await _partyCustomerStore.SaveAsync(context.Owner, isLive, customer.CustomerId, cancellationToken);

        return customer.CustomerId;
    }
}
