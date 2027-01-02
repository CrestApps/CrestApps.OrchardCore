using System.Globalization;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// What the data sets of the people of yearly filings and the file formats that write them share.
/// </summary>
internal static class PayrollFilingRecords
{
    /// <summary>
    /// Gets the current filing of a form of each employer and year, so nobody is listed twice: the one filed, or the
    /// draft (a first one being prepared, or an amendment when the Draft parameter asks for it); never both.
    /// </summary>
    /// <param name="manager">The filings.</param>
    /// <param name="employerIds">The employers, or <see langword="null"/> for all.</param>
    /// <param name="form">The form.</param>
    /// <param name="query">The query, for its parameters.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The filings, the earliest year first.</returns>
    public static async Task<IReadOnlyList<PayrollFiling>> CurrentAsync(IPayrollFilingManager manager, IReadOnlyList<string> employerIds, string form, DataSourceQuery query, CancellationToken cancellationToken)
    {
        var draft = query?.Parameters is { } parameters
            && parameters.TryGetValue(WageRecordsDataSet.DraftParameter, out var value)
            && bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var wanted)
            && wanted;

        return [.. (await manager.ListByEmployersAsync(employerIds is null ? null : [.. employerIds], cancellationToken))
            .Where(filing => filing.Form == form && filing.Status != PayrollFilingStatus.Amended)
            .GroupBy(filing => (filing.EmployerId, filing.Year))
            .Select(group =>
            {
                var filed = group.Where(filing => filing.Status == PayrollFilingStatus.Filed).OrderBy(filing => filing.FiledOn).ThenBy(filing => filing.CreatedUtc).LastOrDefault();
                var prepared = group.Where(filing => filing.Status == PayrollFilingStatus.Draft).OrderBy(filing => filing.CreatedUtc).LastOrDefault();

                return draft ? prepared ?? filed : filed ?? prepared;
            })
            .Where(filing => filing is not null)
            .OrderBy(filing => filing.Year)];
    }

    /// <summary>
    /// Reads the rows a file format is given, by field name, and keeps those of the latest year among them: a file holds
    /// one tax year.
    /// </summary>
    /// <param name="batches">The batches.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows and their year.</returns>
    public static async Task<(List<Dictionary<string, object>> Rows, int Year)> LatestYearAsync(IAsyncEnumerable<DataBatch> batches, CancellationToken cancellationToken)
    {
        var rows = new List<Dictionary<string, object>>();

        await foreach (var batch in batches.WithCancellation(cancellationToken))
        {
            foreach (var row in batch.Rows)
            {
                var values = new Dictionary<string, object>(StringComparer.Ordinal);

                for (var i = 0; i < batch.Fields.Count && i < row.Length; i++)
                {
                    values[batch.Fields[i].Name] = row[i];
                }

                rows.Add(values);
            }
        }

        if (rows.Count == 0)
        {
            return (rows, 0);
        }

        static int YearOf(Dictionary<string, object> row)
            => int.TryParse(Text(row, "Year"), out var value) ? value : 0;

        var year = rows.Max(YearOf);

        return ([.. rows.Where(row => YearOf(row) == year)], year);
    }

    /// <summary>
    /// Says that an agency's file has no one to report. An empty file would look like one that is ready to send.
    /// </summary>
    /// <returns>The error to throw.</returns>
    public static InvalidOperationException NoRows()
        => new("No rows match, so there is no file to send: check the employer, the form and the period the rows are filtered by.");

    /// <summary>Gets a value of a row as a text.</summary>
    /// <param name="row">The row.</param>
    /// <param name="name">The field.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public static string Text(Dictionary<string, object> row, string name)
        => row.TryGetValue(name, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;

    /// <summary>Gets a value of a row as an amount.</summary>
    /// <param name="row">The row.</param>
    /// <param name="name">The field.</param>
    /// <returns>The amount, or zero.</returns>
    public static decimal Money(Dictionary<string, object> row, string name)
        => row.TryGetValue(name, out var value) && value is not null ? Convert.ToDecimal(value, CultureInfo.InvariantCulture) : 0;
}
