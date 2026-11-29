using System.Globalization;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Surveys.Core.Controls.Calculated;

/// <summary>
/// A value calculated by a formula. The runtime evaluates the formula (<see cref="ISurveyCalculatedControl"/>) and keeps
/// the result in the response's variables under the question name; the handler records it as the answer, and the runtime
/// keeps that answer equal to the value each time it computes again (<see cref="AnswerOf(string)"/>), so a rule or a
/// branch on the same page reads the value of the post being made.
/// </summary>
public sealed class CalculatedControlHandler : SurveyControlHandlerBase<CalculatedSettings>, ISurveyCalculatedControl
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CalculatedControlHandler"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public CalculatedControlHandler(IStringLocalizer<CalculatedControlHandler> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string ControlType => SurveyControlNames.Calculated;

    /// <inheritdoc />
    public string GetFormula(SurveyQuestion question)
        => question?.GetSettings<CalculatedSettings>().Formula;

    /// <inheritdoc />
    public override async Task ValidateDefinitionAsync(SurveyQuestion question, SurveyDefinitionValidationContext context)
    {
        await base.ValidateDefinitionAsync(question, context);

        if (string.IsNullOrWhiteSpace(GetFormula(question)))
        {
            context.AddError("formula-required", S["Question {0} needs a formula.", question.Name], question.Id);
        }
    }

    /// <summary>
    /// Gets the answer a calculated value is stored as: its number when it is one (written in the invariant culture, with
    /// a decimal point and no group separators), else its text.
    /// </summary>
    /// <param name="value">The value, as the runtime keeps it in the response's variables.</param>
    /// <returns>The answer, or <see langword="null"/> when the value is empty.</returns>
    public static SurveyAnswer AnswerOf(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? new SurveyAnswer { Number = number }
            : new SurveyAnswer { Values = [Cut(value, 4000)] };
    }

    /// <inheritdoc />
    public override Task ReadAnswerAsync(SurveyAnswerReadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Answer = context.Response?.Variables is not null && context.Response.Variables.TryGetValue(context.Question.Name, out var value)
            ? AnswerOf(value)
            : null;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task ValidateAnswerAsync(SurveyAnswerValidationContext context)
        => Task.CompletedTask;

    /// <inheritdoc />
    /// <remarks>
    /// A formula can copy a value that names the person (the e-mail address of a hidden field, say), and once the
    /// variables are cleared it can't be calculated again, so the answer is dropped.
    /// </remarks>
    public override SurveyAnswer RemovePersonalData(SurveyQuestion question, SurveyAnswer answer)
        => null;

    /// <inheritdoc />
    public override DataFieldType GetFormulaType(SurveyQuestion question, string rowId)
        => DataFieldType.Decimal;

    /// <inheritdoc />
    public override string FormatAnswer(SurveyQuestion question, SurveyAnswer answer, SurveyFormatContext context)
    {
        var format = question.GetSettings<CalculatedSettings>().Format;

        if (answer?.Number is { } number && context?.UseValues != true && !string.IsNullOrWhiteSpace(format))
        {
            try
            {
                return number.ToString(format, context?.Culture ?? CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
                // An author's format that .NET cannot read falls back to the plain value below.
            }
        }

        return base.FormatAnswer(question, answer, context);
    }
}
