using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;

/// <summary>
/// Moves the debits of a bank file along when the file is sent. ACH Origination calls it under the lock of the file and
/// saves the unit of work.
/// </summary>
public sealed class BankDebitFileObserver : IAchOriginationObserver
{
    private readonly BankDebitTransmissions _transmissions;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitFileObserver"/> class.
    /// </summary>
    /// <param name="transmissions">Moves the debits.</param>
    public BankDebitFileObserver(BankDebitTransmissions transmissions)
    {
        _transmissions = transmissions;
    }

    /// <inheritdoc />
    public async Task OnFileChangedAsync(AchFileChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (change.Kind == AchFileChangeKind.Transmitted && change.File?.OwnerKind == BankDebitsConstants.AchOwnerKind)
        {
            await _transmissions.ApplyAsync(change.File, cancellationToken);
        }
    }
}
