using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// Says in words what a comparison found.
/// </summary>
public sealed class MoodleComparisonText : IImportLedgerText
{
    private readonly MoodleLedgerText _text;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleComparisonText"/> class.
    /// </summary>
    /// <param name="text">Says what the runs did.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleComparisonText(
        MoodleLedgerText text,
        IStringLocalizer<MoodleComparisonText> stringLocalizer)
    {
        _text = text;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Importer
        => MoodleConstants.ComparisonImporter;

    /// <inheritdoc/>
    public LocalizedString DescribeKind(string sourceKind)
        => _text.DescribeKind(sourceKind);

    /// <inheritdoc/>
    public LocalizedString DescribeReason(ImportReason reason)
    {
        ArgumentNullException.ThrowIfNull(reason);

        return reason.Code switch
        {
            MoodleComparisonReasons.Same => S["It is the same here."],
            MoodleComparisonReasons.Missing => S["It is not on this site."],
            MoodleComparisonReasons.NotMoved => S["No run has brought it. It may be newer than the last run."],
            MoodleComparisonReasons.Different when !Read(reason).Any(value => !value.IsSame) => S["It is different here."],
            MoodleComparisonReasons.Different => new LocalizedString(reason.Code, string.Join(' ', Read(reason).Where(value => !value.IsSame).Select(value => S["{0}: {1} in Moodle, {2} here.", value.Field, value.InMoodle, value.Here].Value))),
            MoodleComparisonReasons.Accepted when reason.Values is [{ Length: > 0 } code, .. var values] => DescribeReason(new ImportReason(code, values)),
            MoodleComparisonReasons.Accepted => S["It is different here."],
            MoodleComparisonReasons.OtherAccount => S["The person has several accounts in Moodle. The record of another one of them is here."],
            MoodleComparisonReasons.FileNotMoved => S["It belongs to something that stays in Moodle, or to no text that came over."],
            _ => _text.DescribeReason(reason),
        };
    }

    /// <summary>
    /// Reads the values that were compared.
    /// </summary>
    /// <param name="reason">What was found.</param>
    /// <returns>The values, or none when the record is not here.</returns>
    public IReadOnlyList<MoodleComparedValue> Read(ImportReason reason)
    {
        if (reason is null)
        {
            return [];
        }

        if (reason is { Code: MoodleComparisonReasons.Accepted, Values: [var code, .. var accepted] })
        {
            return Read(new ImportReason(code, accepted));
        }

        return reason.Code is MoodleComparisonReasons.Same or MoodleComparisonReasons.Different
            ? [.. reason.Values.Chunk(3).Where(value => value is [{ Length: > 0 }, _, _]).Select(value => new MoodleComparedValue(DescribeField(value[0]), DescribeValue(value[0], value[1]), DescribeValue(value[0], value[2]), IsSame(value[0], value[1], value[2])))]
            : [];
    }

    /// <summary>
    /// Says why a comparison can't be signed off.
    /// </summary>
    /// <param name="error">One of <see cref="MoodleSignOffErrors"/>.</param>
    /// <returns>The sentence.</returns>
    public LocalizedString DescribeSignOffError(string error)
        => error switch
        {
            MoodleSignOffErrors.NotFinished => S["The comparison is not finished."],
            MoodleSignOffErrors.Outdated => S["There was a run or a comparison after this one. Compare again, then sign that one off."],
            MoodleSignOffErrors.OpenDifferences => S["Some differences are still open. Correct them and compare again, or accept them with a reason."],
            MoodleSignOffErrors.AlreadySigned => S["This comparison is signed off already."],
            _ => S["Somebody else changes this comparison at the moment. Try again."],
        };

    // Percentages and emails may be written differently and still be the same.
    private static bool IsSame(string field, string inMoodle, string here)
        => field switch
        {
            MoodleComparedFields.Grade or MoodleComparedFields.Score when TryReadPercent(inMoodle, out var first) && TryReadPercent(here, out var second) => Math.Abs(first - second) < MoodleComparison.Tolerance,
            MoodleComparedFields.Email => string.Equals(inMoodle, here, StringComparison.OrdinalIgnoreCase),
            _ => string.Equals(inMoodle, here, StringComparison.Ordinal),
        };

    private static bool TryReadPercent(string value, out decimal percent)
        => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out percent);

    private string DescribeField(string field)
        => field switch
        {
            MoodleComparedFields.Email => S["Email"],
            MoodleComparedFields.FirstName => S["First name"],
            MoodleComparedFields.LastName => S["Last name"],
            MoodleComparedFields.SignIn => S["May sign in"],
            MoodleComparedFields.Title => S["Title"],
            MoodleComparedFields.Member => S["Member"],
            MoodleComparedFields.Access => S["Access"],
            MoodleComparedFields.AccessEnds => S["Access ends"],
            MoodleComparedFields.State => S["State"],
            MoodleComparedFields.CompletedOn => S["Completed on"],
            MoodleComparedFields.Grade => S["Course grade"],
            MoodleComparedFields.Score => S["Score"],
            MoodleComparedFields.File => S["Content of the file"],
            MoodleComparedFields.Answers => S["Answers"],
            MoodleComparedFields.Count => S["Number of anonymous answers"],
            MoodleComparedFields.Totals => S["Number of each answer"],
            MoodleComparedFields.Attempts => S["Attempts"],
            MoodleComparedFields.LastActive => S["Last active"],
            MoodleComparedFields.HandedInOn => S["Handed in on"],
            MoodleComparedFields.Text => S["Text"],
            MoodleComparedFields.Feedback => S["Feedback"],
            MoodleComparedFields.Code => S["Found by its code"],
            MoodleComparedFields.IssuedOn => S["Issued on"],
            MoodleComparedFields.ExpiresOn => S["Valid until"],
            MoodleComparedFields.Withdrawn => S["Withdrawn"],
            MoodleComparedFields.Proficient => S["Has the skill"],
            _ => field,
        };

    private string DescribeValue(string field, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return S["nothing"];
        }

        return field switch
        {
            MoodleComparedFields.CompletedOn or MoodleComparedFields.AccessEnds or MoodleComparedFields.LastActive or MoodleComparedFields.HandedInOn when DateTime.TryParseExact(value, MoodleComparison.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) => date.ToString("G", CultureInfo.CurrentCulture),
            MoodleComparedFields.IssuedOn or MoodleComparedFields.ExpiresOn when DateOnly.TryParseExact(value, MoodleComparison.DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) => day.ToString("D", CultureInfo.CurrentCulture),
            MoodleComparedFields.Grade or MoodleComparedFields.Score when TryReadPercent(value, out var percent) => S["{0}%", percent.ToString("0.#####", CultureInfo.CurrentCulture)],
            MoodleComparedFields.Member or MoodleComparedFields.Withdrawn or MoodleComparedFields.Proficient or MoodleComparedFields.SignIn or MoodleComparedFields.Access or MoodleComparedFields.State => value switch
            {
                MoodleComparedValues.Yes => S["yes"],
                MoodleComparedValues.No => S["no"],
                MoodleComparedValues.Completed => S["completed"],
                MoodleComparedValues.Failed => S["failed"],
                MoodleComparedValues.InProgress => S["in progress"],
                MoodleComparedValues.NotFinished => S["not finished"],
                _ => value,
            },
            _ => value,
        };
    }
}
