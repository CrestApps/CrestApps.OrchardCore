using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;

namespace CrestApps.OrchardCore.Banking.DirectDeposit;

/// <summary>
/// Reads a bank's return file into what the disbursement service applies.
/// </summary>
public static class AchReturnFileReaderExtensions
{
    /// <summary>
    /// Reads a bank's return file: each return addenda (type 99) gives the trace number and the return code of a
    /// returned disbursement, each notification of change addenda (type 98) the trace number, the change code and the
    /// corrected data.
    /// </summary>
    /// <param name="reader">The ACH file reader.</param>
    /// <param name="text">The file.</param>
    /// <returns>The returns, the notices of change, and the lines that could not be read.</returns>
    public static (IReadOnlyList<DisbursementReturn> Returns, IReadOnlyList<DisbursementChangeNotice> Notices, IReadOnlyList<string> Problems) ReadDisbursementReturns(this IAchFileReader reader, string text)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var file = reader.ReadReturns(text);

        return (
            file.Returns.Select(entry => new DisbursementReturn(entry.OriginalTraceNumber, entry.ReturnCode, null)).ToList(),
            file.Notices.Select(notice => new DisbursementChangeNotice(notice.OriginalTraceNumber, notice.ChangeCode, notice.CorrectedData)).ToList(),
            file.Problems.ToList());
    }
}
