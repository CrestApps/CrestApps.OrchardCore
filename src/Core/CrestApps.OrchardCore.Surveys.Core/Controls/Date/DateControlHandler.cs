using System.Globalization;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Surveys.Core.Controls.Date;

/// <summary>
/// A date, a time or both. The answer keeps the wall-clock value the respondent entered, as a pure date does, so it is
/// never shifted to another time zone.
/// </summary>
public sealed class DateControlHandler : SurveyControlHandlerBase<DateSettings>
{
    private static readonly string[] _dateFormats = ["yyyy-MM-dd"];
    private static readonly string[] _timeFormats = ["HH:mm", "HH:mm:ss"];
    private static readonly string[] _dateTimeFormats = ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "o"];

    /// <summary>
    /// Initializes a new instance of the <see cref="DateControlHandler"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public DateControlHandler(IStringLocalizer<DateControlHandler> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string ControlType => SurveyControlNames.Date;

    /// <inheritdoc />
    public override Task ReadAnswerAsync(SurveyAnswerReadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var text = ReadValue(context, context.Prefix);
        var mode = context.Question.GetSettings<DateSettings>().Mode;

        if (text is null)
        {
            context.Answer = null;
        }
        else if (TryParse(text, mode, out var value))
        {
            context.Answer = new SurveyAnswer { Date = value };
        }
        else
        {
            context.Answer = null;
            context.Errors.Add(mode == DateMode.Time ? S["Enter a valid time."] : S["Enter a valid date."]);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidateAnswerAsync(SurveyAnswerValidationContext context)
    {
        await base.ValidateAnswerAsync(context);

        if (context.Answer?.Date is not { } value)
        {
            return;
        }

        var settings = context.Question.GetSettings<DateSettings>();

        // Only the part the mode asks for counts: Earliest and Latest may carry a date in Time mode or a time in Date
        // mode, as an older editor or a recipe saved them.
        var answer = Normalize(value, settings.Mode);

        if (settings.Min is { } min && answer < Normalize(min, settings.Mode))
        {
            context.Errors.Add(S["Enter a value on or after {0}.", Format(min, settings.Mode, CultureInfo.CurrentCulture)]);
        }

        if (settings.Max is { } max && answer > Normalize(max, settings.Mode))
        {
            context.Errors.Add(S["Enter a value on or before {0}.", Format(max, settings.Mode, CultureInfo.CurrentCulture)]);
        }
    }

    /// <inheritdoc />
    public override DataFieldType GetFormulaType(SurveyQuestion question, string rowId)
        => question.GetSettings<DateSettings>().Mode == DateMode.Date ? DataFieldType.Date : DataFieldType.DateTime;

    /// <summary>
    /// Describes the export column: a date for a date-only question, and text for a time or a date and a time. A data
    /// set's <see cref="DataFieldType.DateTime"/> field is a moment in UTC that a report shows in the viewer's time zone,
    /// so the time the respondent typed is exported as text (sortable ISO, as an input holds it) and never shifted.
    /// Formulas still read a date and time (<see cref="GetFormulaType"/>).
    /// </summary>
    /// <param name="question">The question.</param>
    /// <returns>The column.</returns>
    public override IEnumerable<SurveyExportColumn> DescribeColumns(SurveyQuestion question)
    {
        foreach (var column in base.DescribeColumns(question))
        {
            column.Type = ColumnType(question);

            yield return column;
        }
    }

    /// <inheritdoc />
    public override void WriteColumns(SurveyQuestion question, SurveyAnswer answer, IDictionary<string, object> row, SurveyFormatContext context)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(row);

        if (ColumnType(question) == DataFieldType.Text)
        {
            row[question.Name] = FormatAnswer(question, answer, context);

            return;
        }

        base.WriteColumns(question, answer, row, context);
    }

    /// <inheritdoc />
    public override string FormatAnswer(SurveyQuestion question, SurveyAnswer answer, SurveyFormatContext context)
    {
        if (answer?.Date is not { } value)
        {
            return string.Empty;
        }

        var mode = question.GetSettings<DateSettings>().Mode;

        if (context?.UseValues == true)
        {
            return InputValue(value, mode);
        }

        return Format(value, mode, context?.Culture ?? CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Keeps only the part of a value a mode asks for: the time of day on 1 January 2000 for a time, the day for a date,
    /// the whole value for a date and a time. Answers, Earliest and Latest are compared this way.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="mode">The mode.</param>
    /// <returns>The value, with no time zone.</returns>
    public static DateTime Normalize(DateTime value, DateMode mode)
        => DateTime.SpecifyKind(
            mode switch
            {
                DateMode.Time => new DateTime(2000, 1, 1, value.Hour, value.Minute, value.Second),
                DateMode.Date => value.Date,
                _ => value,
            },
            DateTimeKind.Unspecified);

    /// <summary>
    /// Formats a value as an HTML input expects it.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="mode">The mode.</param>
    /// <returns>The text.</returns>
    public static string InputValue(DateTime value, DateMode mode)
        => mode switch
        {
            DateMode.Time => value.ToString("HH:mm", CultureInfo.InvariantCulture),
            DateMode.DateTime => value.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            _ => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };

    private static string Format(DateTime value, DateMode mode, CultureInfo culture)
        => mode switch
        {
            DateMode.Time => value.ToString("t", culture),
            DateMode.DateTime => value.ToString("g", culture),
            _ => value.ToString("d", culture),
        };

    private static DataFieldType ColumnType(SurveyQuestion question)
        => question.GetSettings<DateSettings>().Mode == DateMode.Date ? DataFieldType.Date : DataFieldType.Text;

    private static bool TryParse(string text, DateMode mode, out DateTime value)
    {
        var formats = mode switch
        {
            DateMode.Time => _timeFormats,
            DateMode.DateTime => _dateTimeFormats,
            _ => _dateFormats,
        };

        // A round-trip value with an offset or a "Z" (an API client) keeps the clock time as written: the offset is
        // dropped, never applied, so the answer isn't moved to the server's time zone.
        if (mode == DateMode.DateTime
            && DateTimeOffset.TryParseExact(text.Trim(), "o", CultureInfo.InvariantCulture, DateTimeStyles.None, out var written))
        {
            value = DateTime.SpecifyKind(written.DateTime, DateTimeKind.Unspecified);

            return true;
        }

        if (DateTime.TryParseExact(text.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value))
        {
            if (mode == DateMode.Time)
            {
                value = new DateTime(2000, 1, 1, value.Hour, value.Minute, value.Second, DateTimeKind.Unspecified);
            }

            value = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

            return true;
        }

        return false;
    }
}
