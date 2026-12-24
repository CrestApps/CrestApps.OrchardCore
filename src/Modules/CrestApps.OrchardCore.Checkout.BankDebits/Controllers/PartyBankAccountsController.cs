using System.Globalization;
using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Checkout.BankDebits.Models;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.BankDebits.ViewModels;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.Throttling;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Controllers;

/// <summary>
/// The storefront pages where a person adds, verifies, authorizes and removes the bank accounts they pay from: their own and
/// those of the parties they pay for. Every action finds the party through <see cref="PartyPaymentMethodsAccess"/> and the
/// account through that party, so an account of anyone else is not found.
/// </summary>
[Authorize]
public sealed class PartyBankAccountsController : Controller
{
    private readonly PartyPaymentMethodsAccess _access;
    private readonly IBankAccountManager _manager;
    private readonly IBankAccountService _bankAccountService;
    private readonly IBankAccountCheckService _checks;
    private readonly BankPaymentMethods _methods;
    private readonly BankDebitPayments _payments;
    private readonly IPaymentAuthorizationService _authorizations;
    private readonly PaymentAuthorizationDescriptions _descriptions;
    private readonly ITransactionManager _transactions;
    private readonly IAttemptLimiter _limiter;
    private readonly IPartyDirectory _parties;
    private readonly SiteCalendar _calendar;
    private readonly IShapeFactory _shapeFactory;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PartyBankAccountsController"/> class.
    /// </summary>
    /// <param name="access">Says whose payment methods the person manages.</param>
    /// <param name="manager">Keeps the bank accounts.</param>
    /// <param name="bankAccountService">Changes numbers and status of bank accounts.</param>
    /// <param name="checks">Checks bank accounts with small deposits.</param>
    /// <param name="authorizations">Keeps the authorizations of payments.</param>
    /// <param name="descriptions">Puts what an authorization allows in words.</param>
    /// <param name="transactions">Finds the balance an authorization is for.</param>
    /// <param name="limiter">Slows down repeated requests.</param>
    /// <param name="parties">Names people.</param>
    /// <param name="calendar">The day at the site.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="serviceProvider">Finds the services of this module, which are not public.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public PartyBankAccountsController(
        PartyPaymentMethodsAccess access,
        IBankAccountManager manager,
        IBankAccountService bankAccountService,
        IBankAccountCheckService checks,
        IPaymentAuthorizationService authorizations,
        PaymentAuthorizationDescriptions descriptions,
        ITransactionManager transactions,
        IAttemptLimiter limiter,
        IPartyDirectory parties,
        SiteCalendar calendar,
        IShapeFactory shapeFactory,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        IServiceProvider serviceProvider,
        IHtmlLocalizer<PartyBankAccountsController> htmlLocalizer,
        IStringLocalizer<PartyBankAccountsController> stringLocalizer)
    {
        _access = access;
        _manager = manager;
        _bankAccountService = bankAccountService;
        _checks = checks;
        _authorizations = authorizations;
        _descriptions = descriptions;
        _transactions = transactions;
        _limiter = limiter;
        _parties = parties;
        _calendar = calendar;
        _shapeFactory = shapeFactory;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        _methods = serviceProvider.GetRequiredService<BankPaymentMethods>();
        _payments = serviceProvider.GetRequiredService<BankDebitPayments>();
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    private string UserId
        => User.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>
    /// Lists the party's bank accounts, each with what to do next.
    /// </summary>
    /// <param name="kind">The kind of party.</param>
    /// <param name="id">The ID of the party.</param>
    [HttpGet("account/billing/{kind}/{id}/bank-accounts", Name = CheckoutBankDebitsConstants.RouteNames.BankAccounts)]
    public async Task<IActionResult> Index([FromRoute] string kind, [FromRoute] string id)
    {
        var party = await _access.FindAsync(User, kind, id, HttpContext.RequestAborted);

        if (party.IsEmpty)
        {
            return NotFound();
        }

        KeepPrivate();

        var name = await _access.GetNameAsync(party, HttpContext.RequestAborted);
        var methods = await _methods.ListAsync(party, HttpContext.RequestAborted);
        var authorizations = await _authorizations.ListForPayersAsync([party], HttpContext.RequestAborted);
        var today = await _calendar.GetTodayAsync();
        var rows = new List<PartyBankAccountRow>();

        foreach (var account in (await _manager.ListByOwnersAsync([party], HttpContext.RequestAborted))
            .Where(account => account.Status != BankAccountStatus.Closed)
            .OrderBy(account => account.CreatedUtc))
        {
            var method = methods.FirstOrDefault(candidate => candidate.PaymentMethod.PaymentMethodReference == account.ItemId);

            rows.Add(new PartyBankAccountRow
            {
                Id = account.ItemId,
                Name = account.Name,
                MaskedNumber = BankAccountNumbers.Masked(account),
                BankName = account.BankName,
                Status = account.Status,
                Check = account.Status == BankAccountStatus.VerificationSent ? await _checks.GetStateAsync(account, HttpContext.RequestAborted) : null,
                // Verified while this feature was off, the account's payment method is still suspended: the page offers to pay
                // from it, which frees it.
                PaysFrom = method is not null && !(method.PaymentMethod.IsSuspended && account.Status == BankAccountStatus.Verified),
                CanPay = CanPay(account),
                Authorizations = method is null
                    ? []
                    : [.. authorizations
                        .Where(authorization => authorization.MethodReference == method.ItemId)
                        .Select(authorization => (Authorization: authorization, Status: authorization.GetStatus(today)))
                        .Where(entry => entry.Status is PaymentAuthorizationStatus.Active or PaymentAuthorizationStatus.Pending)
                        .Select(entry => new PartyBankAccountAuthorization(
                            entry.Authorization.ItemId,
                            entry.Status,
                            S["Up to {0} at a time, {1}, for {2}", _descriptions.GetMaxAmount(entry.Authorization.Scope), _descriptions.GetFrequency(entry.Authorization.Scope), _descriptions.GetCoverage(entry.Authorization.Scope)]))],
            });
        }

        // The list is the PartyBankAccounts shape, so a theme can override it.
        return View(await _shapeFactory.CreateAsync<PartyBankAccountsViewModel>("PartyBankAccounts", model =>
        {
            model.Party = party;
            model.PartyName = name;
            model.Accounts = rows;
        }));
    }

    /// <summary>
    /// Shows the form that adds a bank account.
    /// </summary>
    /// <param name="kind">The kind of party.</param>
    /// <param name="id">The ID of the party.</param>
    [HttpGet("account/billing/{kind}/{id}/bank-accounts/add")]
    public async Task<IActionResult> Add([FromRoute] string kind, [FromRoute] string id)
    {
        var party = await _access.FindAsync(User, kind, id, HttpContext.RequestAborted);

        if (party.IsEmpty)
        {
            return NotFound();
        }

        KeepPrivate();

        return View(new AddBankAccountViewModel { Party = party, PartyName = await _access.GetNameAsync(party, HttpContext.RequestAborted) });
    }

    /// <summary>
    /// Adds a bank account and sends the small deposits that check it.
    /// </summary>
    /// <param name="kind">The kind of party.</param>
    /// <param name="id">The ID of the party.</param>
    /// <param name="model">The posted form.</param>
    [HttpPost("account/billing/{kind}/{id}/bank-accounts/add")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Checkout)]
    [ActionName(nameof(Add))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddPost([FromRoute] string kind, [FromRoute] string id, AddBankAccountViewModel model)
    {
        var party = await _access.FindAsync(User, kind, id, HttpContext.RequestAborted);

        if (party.IsEmpty)
        {
            return NotFound();
        }

        KeepPrivate();

        model.Party = party;
        model.PartyName = await _access.GetNameAsync(party, HttpContext.RequestAborted);

        var account = await _manager.NewAsync(cancellationToken: HttpContext.RequestAborted);

        account.Owner = party;
        account.Kind = model.AccountKind;
        account.HolderName = Clean(model.HolderName);

        if (model.AccountKind is not (BankAccountKind.Checking or BankAccountKind.Savings))
        {
            ModelState.AddModelError(nameof(model.AccountKind), S["Choose a checking or savings account."]);
        }

        // A number typed into a name would be shown to everyone who sees the account.
        if (AccountNumberMask.HasDigits(model.Name, inARow: 5, inGroups: 8))
        {
            ModelState.AddModelError(nameof(model.Name), S["Don't put the account number in the name."]);
        }

        if (AccountNumberMask.HasDigits(model.HolderName, inARow: 5, inGroups: 8))
        {
            ModelState.AddModelError(nameof(model.HolderName), S["Enter the name of the account holder as the bank knows it."]);
        }

        if (string.IsNullOrWhiteSpace(model.RoutingNumber))
        {
            ModelState.AddModelError(nameof(model.RoutingNumber), S["Enter the routing number."]);
        }

        if (string.IsNullOrWhiteSpace(model.AccountNumber))
        {
            ModelState.AddModelError(nameof(model.AccountNumber), S["Enter the account number."]);
        }
        else if (!string.Equals(model.AccountNumber.Trim(), model.AccountNumberAgain?.Trim(), StringComparison.Ordinal))
        {
            ModelState.AddModelError(nameof(model.AccountNumberAgain), S["The two account numbers are not the same."]);
        }

        if (ModelState.IsValid)
        {
            foreach (var error in _bankAccountService.ApplyNumbers(account, model.RoutingNumber, model.AccountNumber))
            {
                ModelState.AddModelError(error.Field, error.Message);
            }
        }

        if (ModelState.IsValid &&
            (await _manager.ListByOwnersAsync([party], HttpContext.RequestAborted))
                .Any(other => other.Status != BankAccountStatus.Closed && _bankAccountService.HasNumbers(other, model.RoutingNumber, model.AccountNumber)))
        {
            ModelState.AddModelError(nameof(model.AccountNumber), S["This bank account was already added."]);
        }

        if (ModelState.IsValid)
        {
            account.Name = Clean(model.Name) ?? S["Bank account ending in {0}", BankAccountNumbers.LastDigits(account)].Value;
            account.Put(new BankPaymentAccount { Owner = party, AddedById = UserId, WasAddedToPay = true });
        }

        if (!ModelState.IsValid || !await CatalogEntryValidation.ValidateAsync(_manager, account, _updateModelAccessor.ModelUpdater, prefix: null, HttpContext.RequestAborted))
        {
            return ShowForm(model);
        }

        if (!(await _limiter.AcquireAsync(CheckoutBankDebitsConstants.AttemptPolicies.AddBankAccount, party.ToString(), HttpContext.RequestAborted)).Allowed)
        {
            ModelState.AddModelError(string.Empty, S["Too many bank accounts were added in a short time. Try again later."]);

            return ShowForm(model);
        }

        await _manager.CreateAsync(account, HttpContext.RequestAborted);
        await SendDepositsAsync(account);

        return RedirectToList(party);
    }

    /// <summary>
    /// Sends the small deposits that check a bank account.
    /// </summary>
    /// <param name="kind">The kind of party.</param>
    /// <param name="id">The ID of the party.</param>
    /// <param name="accountId">The ID of the bank account.</param>
    [HttpPost("account/billing/{kind}/{id}/bank-accounts/{accountId}/check")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Checkout)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Check([FromRoute] string kind, [FromRoute] string id, [FromRoute] string accountId)
    {
        var (party, account) = await FindAsync(kind, id, accountId);

        if (account is null)
        {
            return NotFound();
        }

        if (!(await _limiter.AcquireAsync(CheckoutBankDebitsConstants.AttemptPolicies.CheckBankAccount, party.ToString(), HttpContext.RequestAborted)).Allowed)
        {
            await _notifier.ErrorAsync(H["Too many requests in a short time. Try again later."]);
        }
        else if (account.Status is BankAccountStatus.Unverified or BankAccountStatus.VerificationSent)
        {
            if (!account.TryGet<BankPaymentAccount>(out var use) || use.Owner != party)
            {
                account.Put(new BankPaymentAccount { Owner = party, AddedById = UserId, WasAddedToPay = use?.WasAddedToPay == true });
                await _manager.UpdateAsync(account, cancellationToken: HttpContext.RequestAborted);
            }

            await SendDepositsAsync(account);
        }

        return RedirectToList(party);
    }

    /// <summary>
    /// Checks the amounts of the small deposits the person read on their bank statement.
    /// </summary>
    /// <param name="kind">The kind of party.</param>
    /// <param name="id">The ID of the party.</param>
    /// <param name="accountId">The ID of the bank account.</param>
    /// <param name="first">The first amount, in cents.</param>
    /// <param name="second">The second amount, in cents.</param>
    [HttpPost("account/billing/{kind}/{id}/bank-accounts/{accountId}/confirm")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Checkout)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm([FromRoute] string kind, [FromRoute] string id, [FromRoute] string accountId, int? first, int? second)
    {
        var (party, account) = await FindAsync(kind, id, accountId);

        if (account is null)
        {
            return NotFound();
        }

        if (first is not (>= 1 and <= 99) || second is not (>= 1 and <= 99))
        {
            // Not counted as a try: no deposit can have such an amount.
            await _notifier.ErrorAsync(H["Enter both amounts in cents, from 1 to 99."]);

            return RedirectToList(party);
        }

        // An account that was only checked again still has the payment method its owner allowed payments from.
        var wasCheckedAgain = await _methods.FindAsync(party, account.ItemId, HttpContext.RequestAborted) is not null;
        var result = await _checks.ConfirmAsync(account.ItemId, first.Value / 100m, second.Value / 100m, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(wasCheckedAgain
                ? H["The bank account is verified again."]
                : H["The bank account is verified. Allow payments from it to pay with it."]);
        }
        else
        {
            await _notifier.ErrorAsync(result.TriesLeft > 0
                ? H["{0} Tries left: {1}.", result.Message, result.TriesLeft]
                : H["{0}", result.Message]);
        }

        return RedirectToList(party);
    }

    /// <summary>
    /// Pays from a bank account that was verified for something else, or whose payment method was removed.
    /// </summary>
    /// <param name="kind">The kind of party.</param>
    /// <param name="id">The ID of the party.</param>
    /// <param name="accountId">The ID of the bank account.</param>
    [HttpPost("account/billing/{kind}/{id}/bank-accounts/{accountId}/use")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Checkout)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Use([FromRoute] string kind, [FromRoute] string id, [FromRoute] string accountId)
    {
        var (party, account) = await FindAsync(kind, id, accountId);

        if (account is null)
        {
            return NotFound();
        }

        if (account.Status == BankAccountStatus.Verified && CanPay(account))
        {
            account.Put(new BankPaymentAccount
            {
                Owner = party,
                AddedById = UserId,
                WasAddedToPay = account.TryGet<BankPaymentAccount>(out var use) && use.WasAddedToPay,
            });
            await _manager.UpdateAsync(account, cancellationToken: HttpContext.RequestAborted);
            await _methods.KeepAsync(account, party, UserId, HttpContext.RequestAborted);
            await _notifier.SuccessAsync(H["You can pay from this bank account. Allow payments from it if you didn't yet."]);
        }

        return RedirectToList(party);
    }

    /// <summary>
    /// Asks which payments from a bank account its owner allows.
    /// </summary>
    /// <param name="kind">The kind of party.</param>
    /// <param name="id">The ID of the party.</param>
    /// <param name="accountId">The ID of the bank account.</param>
    /// <param name="transactionId">The ID of the balance the person was about to pay, or <see langword="null"/>.</param>
    [HttpGet("account/billing/{kind}/{id}/bank-accounts/{accountId}/authorize", Name = CheckoutBankDebitsConstants.RouteNames.Authorize)]
    public async Task<IActionResult> Authorize([FromRoute] string kind, [FromRoute] string id, [FromRoute] string accountId, string transactionId = null)
    {
        var (party, account) = await FindAsync(kind, id, accountId);

        if (account is null)
        {
            return NotFound();
        }

        if (account.Status != BankAccountStatus.Verified || await _methods.FindAsync(party, account.ItemId, HttpContext.RequestAborted) is null)
        {
            await _notifier.WarningAsync(H["Verify the bank account first."]);

            return RedirectToList(party);
        }

        KeepPrivate();

        var model = new AuthorizeBankPaymentsViewModel
        {
            HolderType = party.Kind == PartyKinds.Account ? BankAccountHolderType.Business : BankAccountHolderType.Consumer,
            TransactionId = transactionId,
        };

        await DescribeAsync(model, party, account);
        model.AllowsAll = model.TransactionId is null;
        model.AsksSignerName = SignerNameOf(await FindSignerAsync()) is null;

        return View(model);
    }

    /// <summary>
    /// Prepares the authorization and opens it to be read and signed.
    /// </summary>
    /// <param name="kind">The kind of party.</param>
    /// <param name="id">The ID of the party.</param>
    /// <param name="accountId">The ID of the bank account.</param>
    /// <param name="model">The posted form.</param>
    [HttpPost("account/billing/{kind}/{id}/bank-accounts/{accountId}/authorize")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Checkout)]
    [ActionName(nameof(Authorize))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AuthorizePost([FromRoute] string kind, [FromRoute] string id, [FromRoute] string accountId, AuthorizeBankPaymentsViewModel model)
    {
        var (party, account) = await FindAsync(kind, id, accountId);

        if (account is null)
        {
            return NotFound();
        }

        if (account.Status != BankAccountStatus.Verified || await _methods.FindAsync(party, account.ItemId, HttpContext.RequestAborted) is not { } method)
        {
            return RedirectToList(party);
        }

        KeepPrivate();

        var balance = await DescribeAsync(model, party, account);
        var signer = await FindSignerAsync();
        var signerName = SignerNameOf(signer);

        if (signerName is null)
        {
            model.AsksSignerName = true;
            signerName = model.SignerName?.Trim();

            if (string.IsNullOrEmpty(signerName))
            {
                ModelState.AddModelError(nameof(model.SignerName), S["Enter your full name."]);
            }
        }

        var scope = new PaymentAuthorizationScope { Currency = BankDebitsConstants.Currency };

        if (model.HolderType is not { } holder || !Enum.IsDefined(holder))
        {
            ModelState.AddModelError(nameof(model.HolderType), S["Say whether a business or a person owns the bank account."]);
        }

        if (model.AllowsAll)
        {
            scope.SourceScope = PaymentAuthorizationSourceScope.Any;
            scope.Frequency = PaymentAuthorizationFrequency.AsNeeded;

            if (decimal.TryParse(model.MaxAmount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var most) && most > 0m)
            {
                scope.MaxAmount = most;
            }
            else
            {
                ModelState.AddModelError(nameof(model.MaxAmount), S["Enter the most one payment may take."]);
            }
        }
        else if (balance is null)
        {
            ModelState.AddModelError(nameof(model.AllowsAll), S["That payment is not waiting any more. Choose which payments to allow."]);
        }
        else
        {
            scope.SourceScope = PaymentAuthorizationSourceScope.Record;
            scope.Source = new RecordRef(TransactionsConstants.RecordKind, balance.ItemId);
            scope.Frequency = PaymentAuthorizationFrequency.Once;
            scope.MaxAmount = balance.OutstandingAmount;
        }

        if (!ModelState.IsValid)
        {
            return View(nameof(Authorize), model);
        }

        // Going back and sending the form again continues the one that waits, instead of leaving two to sign.
        var waiting = (await _authorizations.ListForPayersAsync([party], HttpContext.RequestAborted)).FirstOrDefault(authorization =>
            authorization.Status == PaymentAuthorizationStatus.Pending &&
            authorization.SignerUserId == UserId &&
            authorization.MethodReference == method.ItemId &&
            authorization.Scope.SourceScope == scope.SourceScope &&
            authorization.Scope.Source == scope.Source &&
            authorization.Scope.MaxAmount == scope.MaxAmount &&
            authorization.TryGet<BankDebitAuthorizationDetails>(out var details) && details.HolderType == model.HolderType);

        if (waiting is not null)
        {
            return LocalRedirect(PaymentAuthorizationsConstants.GetMyAuthorizationPath(waiting.ItemId));
        }

        var result = await _authorizations.RequestAsync(new PaymentAuthorizationCreate
        {
            Payer = party,
            PayerName = model.PartyName,
            Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
            MethodReference = method.ItemId,
            MethodLabel = method.PaymentMethod.Brand,
            // From the account itself: the digits kept with the payment method can be older than a corrected number.
            Last4 = BankAccountNumbers.LastDigits(account),
            Scope = scope,
            HolderType = model.HolderType,
            SignerName = signerName,
            SignerEmail = signer?.Email,
            SignerUserId = UserId,
            RequestedByUserId = UserId,
        }, HttpContext.RequestAborted);

        if (!result.Succeeded || string.IsNullOrEmpty(result.SignUrl))
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            if (ModelState.IsValid)
            {
                ModelState.AddModelError(string.Empty, S["The authorization could not be prepared. Try again."]);
            }

            return View(nameof(Authorize), model);
        }

        return Redirect(result.SignUrl);
    }

    /// <summary>
    /// Asks before a bank account is removed.
    /// </summary>
    /// <param name="kind">The kind of party.</param>
    /// <param name="id">The ID of the party.</param>
    /// <param name="accountId">The ID of the bank account.</param>
    [HttpGet("account/billing/{kind}/{id}/bank-accounts/{accountId}/remove")]
    public async Task<IActionResult> Remove([FromRoute] string kind, [FromRoute] string id, [FromRoute] string accountId)
    {
        var (party, account) = await FindAsync(kind, id, accountId);

        if (account is null)
        {
            return NotFound();
        }

        KeepPrivate();

        return View(new RemoveBankAccountViewModel
        {
            AccountId = account.ItemId,
            AccountName = NameOf(account),
            IsClosed = IsClosedOnRemoval(account),
            Party = party,
            PartyName = await _access.GetNameAsync(party, HttpContext.RequestAborted),
        });
    }

    /// <summary>
    /// Stops all payments from a bank account: its authorizations end, and an account that was added to pay is closed.
    /// </summary>
    /// <param name="kind">The kind of party.</param>
    /// <param name="id">The ID of the party.</param>
    /// <param name="accountId">The ID of the bank account.</param>
    [HttpPost("account/billing/{kind}/{id}/bank-accounts/{accountId}/remove")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Checkout)]
    [ActionName(nameof(Remove))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemovePost([FromRoute] string kind, [FromRoute] string id, [FromRoute] string accountId)
    {
        var (party, account) = await FindAsync(kind, id, accountId);

        if (account is null)
        {
            return NotFound();
        }

        if (await _methods.FindAsync(party, account.ItemId, HttpContext.RequestAborted) is { } method)
        {
            var authorizationIds = (await _authorizations.ListForPayersAsync([party], HttpContext.RequestAborted))
                .Where(authorization => authorization.MethodReference == method.ItemId && authorization.Status is PaymentAuthorizationStatus.Active or PaymentAuthorizationStatus.Pending)
                .Select(authorization => authorization.ItemId)
                .ToArray();

            foreach (var authorizationId in authorizationIds)
            {
                await _authorizations.RevokeAsync(new PaymentAuthorizationRevoke
                {
                    AuthorizationId = authorizationId,
                    UserId = UserId,
                    ByPayer = true,
                    Reason = S["The bank account was removed."],
                }, HttpContext.RequestAborted);
            }

            // Ending an authorization saves the session, so what was read before is read again.
            account = await _manager.FindByIdAsync(accountId, HttpContext.RequestAborted);
        }

        if (IsClosedOnRemoval(account))
        {
            await _bankAccountService.ChangeStatusAsync(account, BankAccountStatus.Closed, S["Removed by its owner"], cancellationToken: HttpContext.RequestAborted);
        }
        else
        {
            account.Put(new BankPaymentAccount());
            await _manager.UpdateAsync(account, cancellationToken: HttpContext.RequestAborted);
            await _methods.RemoveAsync(party, account.ItemId, HttpContext.RequestAborted);
        }

        await _notifier.SuccessAsync(H["No new payment is taken from the bank account. A payment that is on its way may still complete."]);

        return RedirectToList(party);
    }

    private async Task SendDepositsAsync(BankAccount account)
    {
        var result = await _bankAccountService.StartVerificationAsync(account, BankDebitsConstants.SmallDepositsVerifier, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["Two small deposits are on their way to your bank account. Enter their amounts here once you see them on your statement, usually after one to three banking days."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["The bank account could not be checked: {0}", result.Message]);
        }
    }

    // The account, only when it is the party's own and still open.
    private async Task<(PartyRef Party, BankAccount Account)> FindAsync(string kind, string id, string accountId)
    {
        var party = await _access.FindAsync(User, kind, id, HttpContext.RequestAborted);

        if (party.IsEmpty || string.IsNullOrEmpty(accountId))
        {
            return default;
        }

        var account = await _manager.FindByIdAsync(accountId, HttpContext.RequestAborted);

        return account is not null && account.Owner == party && account.Status != BankAccountStatus.Closed
            ? (party, account)
            : (party, null);
    }

    private async Task<Transaction> DescribeAsync(AuthorizeBankPaymentsViewModel model, PartyRef party, BankAccount account)
    {
        model.Party = party;
        model.PartyName = await _access.GetNameAsync(party, HttpContext.RequestAborted);
        model.AccountId = account.ItemId;
        model.AccountName = NameOf(account);

        var transaction = string.IsNullOrEmpty(model.TransactionId) ? null : await _transactions.FindByIdAsync(model.TransactionId, HttpContext.RequestAborted);

        // Only a balance this party's payment methods pay. Anything else looks like one that doesn't exist.
        if (transaction is null ||
            !TransactionStateMachine.CanRecordPayment(transaction) ||
            transaction.OutstandingAmount <= 0m ||
            !string.Equals(transaction.Currency, BankDebitsConstants.Currency, StringComparison.OrdinalIgnoreCase) ||
            !(await _payments.GetOwnersAsync(transaction, HttpContext.RequestAborted)).Contains(party))
        {
            model.TransactionId = null;

            return null;
        }

        model.BalanceTitle = string.IsNullOrWhiteSpace(transaction.Title) ? S["This payment"].Value : transaction.Title;
        model.BalanceAmount = CurrencyFormat.WithCode(transaction.OutstandingAmount, transaction.Currency);

        return transaction;
    }

    private Task<ContactInfo> FindSignerAsync()
        => _parties.GetContactInfoAsync(new PartyRef(PartyKinds.User, UserId), HttpContext.RequestAborted);

    // A user without a name of their own is known by the login name, which is not a name anyone signs with.
    private string SignerNameOf(ContactInfo signer)
        => string.IsNullOrWhiteSpace(signer?.Name) || string.Equals(signer.Name.Trim(), User.Identity?.Name, StringComparison.OrdinalIgnoreCase) ? null : signer.Name.Trim();

    private ViewResult ShowForm(AddBankAccountViewModel model)
    {
        // The numbers are typed again rather than sent back to the browser.
        model.AccountNumber = null;
        model.AccountNumberAgain = null;
        ModelState.SetModelValue(nameof(model.AccountNumber), null, null);
        ModelState.SetModelValue(nameof(model.AccountNumberAgain), null, null);

        return View(nameof(Add), model);
    }

    private RedirectToRouteResult RedirectToList(PartyRef party)
        => RedirectToRoute(CheckoutBankDebitsConstants.RouteNames.BankAccounts, new { kind = party.Kind, id = party.Id });

    private void KeepPrivate()
        => Response.Headers.CacheControl = "no-store";

    private static bool CanPay(BankAccount account)
        => BankAccountKinds.IsDeposit(account.Kind) && string.Equals(account.Currency, BankDebitsConstants.Currency, StringComparison.OrdinalIgnoreCase);

    private static bool IsClosedOnRemoval(BankAccount account)
        => account.TryGet<BankPaymentAccount>(out var use) && use.WasAddedToPay;

    // An account nobody named is called by its last digits already.
    private static string NameOf(BankAccount account)
        => BankAccountNumbers.LastDigits(account) is { Length: > 0 } digits && account.Name?.EndsWith(digits, StringComparison.Ordinal) == true
            ? account.Name
            : $"{account.Name} ({BankAccountNumbers.Masked(account)})";

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
