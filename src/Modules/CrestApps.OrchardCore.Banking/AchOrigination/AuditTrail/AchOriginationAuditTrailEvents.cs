using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.AuditTrail;

/// <summary>
/// The Audit Trail events of ACH Origination.
/// </summary>
internal sealed class AchOriginationAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "AchOrigination";
    public const string FileCreated = "AchFileCreated";
    public const string FileDownloaded = "AchFileDownloaded";
    public const string FileTransmitted = "AchFileTransmitted";
    public const string FileAcknowledged = "AchFileAcknowledged";
    public const string FileRejected = "AchFileRejected";
    public const string FileReopened = "AchFileReopened";
    public const string FileNotUploaded = "AchFileNotUploaded";
    public const string ReturnReceived = "AchReturnReceived";
    public const string ReturnSettled = "AchReturnSettled";

    public void Configure(AuditTrailOptions options)
    {
        options.For<AchOriginationAuditTrailEvents>(CategoryName, S => S["ACH origination"])
            .WithEvent(FileCreated, S => S["ACH file created"], S => S["A bank file was made."], enableByDefault: true)
            .WithEvent(FileDownloaded, S => S["ACH file downloaded"], S => S["A bank file, which holds full account numbers, was downloaded."], enableByDefault: true)
            .WithEvent(FileTransmitted, S => S["ACH file sent"], S => S["A bank file was sent to the bank, by the site or by a person who recorded it."], enableByDefault: true)
            .WithEvent(FileAcknowledged, S => S["ACH file accepted"], S => S["A person recorded that the bank accepted a file."], enableByDefault: true)
            .WithEvent(FileRejected, S => S["ACH file rejected"], S => S["A person recorded that the bank refused a file, or that it was never sent."], enableByDefault: true)
            .WithEvent(FileReopened, S => S["ACH file to send again"], S => S["A person recorded that a send that stopped half way did not reach the bank, so the file may be sent again."], enableByDefault: true)
            .WithEvent(FileNotUploaded, S => S["ACH file not uploaded"], S => S["A person recorded that a downloaded bank file was not uploaded, so the site may send it."], enableByDefault: true)
            .WithEvent(ReturnReceived, S => S["ACH return or change received"], S => S["The bank returned a payment, or sent a notice of change for an account."], enableByDefault: true)
            .WithEvent(ReturnSettled, S => S["ACH return or change settled"], S => S["A person applied a notice of change or recorded a return as reviewed."], enableByDefault: true);
    }
}
