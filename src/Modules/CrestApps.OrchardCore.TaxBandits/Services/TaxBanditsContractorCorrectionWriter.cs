using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes the corrections of filed Forms 1099-NEC, for the Internal Revenue Service or for one state. TaxBandits knows each
/// filed form by its number, which the channel adds as it sends them, so what was filed isn't repeated.
/// </summary>
internal sealed class TaxBanditsContractorCorrectionWriter : TaxBanditsContractorWriter
{
    private readonly TaxBanditsContractorCorrections _corrections;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsContractorCorrectionWriter"/> class.
    /// </summary>
    /// <param name="filing">The amended filing.</param>
    /// <param name="corrections">What it corrects.</param>
    /// <param name="problems">Gets what is missing.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsContractorCorrectionWriter(PayrollFiling filing, TaxBanditsContractorCorrections corrections, IList<string> problems, IStringLocalizer stringLocalizer)
        : base(filing, corrections.Subjects, corrections.State, problems, stringLocalizer)
    {
        _corrections = corrections;
    }

    // Someone whose state amount goes away has none left, and is corrected all the same.
    protected override IEnumerable<PayrollFilingPerson> People
        => _corrections.Subjects;

    protected override void Write(JsonObject record, PayrollFilingPerson person, TaxBanditsRecipient recipient)
    {
        var correction = _corrections.Changed.First(candidate => ReferenceEquals(candidate.Subject, person));
        var isVoid = Box(correction.Now, "1") == 0 && Box(correction.Now, "4") == 0;
        var isRecipient = !isVoid && (correction.IsNameChanged || correction.IsTaxIdChanged);
        var isAmount = State is null ? correction.ListBoxes(_corrections.Form).Count > 0 : _corrections.WagesOf(correction.Before) != _corrections.WagesOf(correction.Now);
        var amounts = Amounts(correction.Now);

        if (State is not null)
        {
            amounts["States"][0]["TypeOfCorrection"] = _corrections.WagesOf(correction.Now) == 0 ? "VOID" : "CORRECTION";
        }

        record["Manifest"] = new JsonObject
        {
            ["SequenceId"] = person.ProfileId,
            ["PrevReportedRecordId"] = null,
            ["CorrectionType"] = isVoid ? "VOID" : !isRecipient ? "AMOUNT" : isAmount ? "RECIPIENT_AMOUNT" : "RECIPIENT",
            ["IsPostal"] = false,
            ["IsOnlineAccess"] = false,
        };
        record["CorrectedRecipientData"] = isRecipient ? Recipient(person, correction.Now, recipient) : null;
        record["NECFormData"] = amounts;
    }
}
