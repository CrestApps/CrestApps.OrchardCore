using CrestApps.OrchardCore.Banking.BankDebits.Models;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.AuditTrail;

/// <summary>
/// The Audit Trail events of bank debits.
/// </summary>
internal sealed class BankDebitsAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "BankDebits";

    /// <summary>
    /// Returns the name of the event of a change.
    /// </summary>
    /// <param name="kind">The change.</param>
    public static string NameOf(BankDebitChangeKind kind)
        => "BankDebit" + kind;

    /// <inheritdoc />
    public void Configure(AuditTrailOptions options)
    {
        options.For<BankDebitsAuditTrailEvents>(CategoryName, S => S["Bank debits"])
            .WithEvent(NameOf(BankDebitChangeKind.Created), S => S["Bank debit created"], S => S["A debit of a bank account was asked for."], enableByDefault: true)
            .WithEvent(NameOf(BankDebitChangeKind.Batched), S => S["Bank debit put in a file"], S => S["A debit was put in a bank file."], enableByDefault: true)
            .WithEvent(NameOf(BankDebitChangeKind.Unbatched), S => S["Bank debit taken out of a file"], S => S["The bank file of a debit was rejected or not sent, so the debit waits for another one."], enableByDefault: true)
            .WithEvent(NameOf(BankDebitChangeKind.Transmitted), S => S["Bank debit sent"], S => S["The bank file of a debit was sent."], enableByDefault: true)
            .WithEvent(NameOf(BankDebitChangeKind.Cleared), S => S["Bank debit cleared"], S => S["The clearing time of a debit ended without a return."], enableByDefault: true)
            .WithEvent(NameOf(BankDebitChangeKind.Represented), S => S["Bank debit to present again"], S => S["The bank returned a debit because the money was not there, and it is presented again."], enableByDefault: true)
            .WithEvent(NameOf(BankDebitChangeKind.Returned), S => S["Bank debit returned"], S => S["A debit ended without the money."], enableByDefault: true)
            .WithEvent(NameOf(BankDebitChangeKind.Canceled), S => S["Bank debit canceled"], S => S["A debit ended before it went to the bank."], enableByDefault: true)
            .WithEvent(NameOf(BankDebitChangeKind.Reviewed), S => S["Bank debit reviewed"], S => S["A person looked at a debit that waited for one."], enableByDefault: true);
    }
}
