using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.DirectDeposit;

/// <summary>
/// Reads a bank's return file into what the disbursement service applies.
/// </summary>
public static class AchReturnFileReaderExtensions
{
    /// <summary>
    /// Reads a bank's return file: each return addenda (type 99) gives the trace number and the return code of a
    /// returned disbursement, each notification of change addenda (type 98) the trace number, the change code and the
    /// corrected data. A dishonored or contested return (R61 to R79) answers an earlier return and does not say that the
    /// payment came back, so it is a problem for a person to look at and never a returned disbursement.
    /// </summary>
    /// <param name="reader">The ACH file reader.</param>
    /// <param name="text">The file.</param>
    /// <param name="S">The localizer of the problems.</param>
    /// <returns>The returns, the notices of change, and what is wrong with the file or left for a person.</returns>
    public static (IReadOnlyList<DisbursementReturn> Returns, IReadOnlyList<DisbursementChangeNotice> Notices, IReadOnlyList<string> Problems) ReadDisbursementReturns(this IAchFileReader reader, string text, IStringLocalizer S)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var file = reader.ReadReturns(text);
        var problems = file.Problems.Select(problem => problem.Describe(S).Value).ToList();

        foreach (var entry in file.Returns.Where(entry => entry.Kind != AchReturnKind.Return))
        {
            var meaning = (AchReturnCodes.Describe(entry.ReturnCode, S) ?? S["a code without a known meaning"]).Value;

            problems.Add(entry.Kind == AchReturnKind.Contested
                ? S["No disbursement was changed for trace number {0}: {1} is a contested dishonored return ({2}). Ask your bank where the payment stands.", entry.OriginalTraceNumber, entry.ReturnCode, meaning]
                : S["No disbursement was changed for trace number {0}: {1} is a dishonored return ({2}). Ask your bank where the payment stands.", entry.OriginalTraceNumber, entry.ReturnCode, meaning]);
        }

        return (
            file.Returns.Where(entry => entry.Kind == AchReturnKind.Return).Select(entry => new DisbursementReturn(entry.OriginalTraceNumber, entry.ReturnCode, null)).ToList(),
            file.Notices.Select(notice => new DisbursementChangeNotice(notice.OriginalTraceNumber, notice.ChangeCode, notice.CorrectedData)).ToList(),
            problems);
    }
}
