using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Workflows;

/// <summary>
/// Starts and resumes workflows when an authorization is granted or revoked. The payment method isn't part of the input.
/// </summary>
internal sealed class PaymentAuthorizationWorkflowObserver : IPaymentAuthorizationObserver
{
    private readonly IWorkflowManager _workflows;

    public PaymentAuthorizationWorkflowObserver(IWorkflowManager workflows)
    {
        _workflows = workflows;
    }

    /// <inheritdoc/>
    public Task GrantedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(PaymentAuthorizationGrantedEvent), authorization);

    /// <inheritdoc/>
    public Task RevokedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(PaymentAuthorizationRevokedEvent), authorization);

    private async Task TriggerAsync(string name, PaymentAuthorization authorization)
        => await _workflows.TriggerEventAsync(name, new Dictionary<string, object>
        {
            ["PaymentAuthorizationId"] = authorization.ItemId,
            ["PayerKind"] = authorization.Payer.Kind,
            ["PayerId"] = authorization.Payer.Id,
            ["PayerName"] = authorization.PayerName,
            ["Rail"] = authorization.Rail,
            ["SourceKind"] = authorization.Scope.Source.IsEmpty ? authorization.Scope.SourceKind : authorization.Scope.Source.Kind,
            ["SourceId"] = authorization.Scope.Source.Id,
            ["MaxAmount"] = authorization.Scope.MaxAmount,
            ["Currency"] = authorization.Scope.Currency,
            ["Frequency"] = authorization.Scope.Frequency.ToString(),
            ["Status"] = authorization.Status.ToString(),
        }, authorization.ItemId);
}
