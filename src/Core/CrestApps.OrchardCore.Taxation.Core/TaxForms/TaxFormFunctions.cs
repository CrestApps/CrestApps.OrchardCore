using System.Collections.Concurrent;
using System.Globalization;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Expressions;

namespace CrestApps.OrchardCore.Taxation.Core.TaxForms;

/// <summary>
/// The functions every tax form's formulas can call, whatever its source, on top of the formula language's own (IF,
/// ROUND, GREATEST...): yearly values, recipient totals, account shapes and the filing's period.
/// </summary>
public sealed class TaxFormFunctions : ITaxFormFunctionProvider
{
    /// <summary>The category the functions are listed under.</summary>
    public const string Category = "Tax form";

    /// <inheritdoc />
    public string Source => null;

    /// <inheritdoc />
    public IEnumerable<ExpressionFunction> GetFunctions()
    {
        yield return new ExpressionFunction
        {
            Name = "VALUE",
            Category = Category,
            Signature = "VALUE(name, [fallback])",
            Description = "A yearly value of the form for the filing's year, such as VALUE('Threshold'); the fallback, or nothing, when it has none.",
            MinArguments = 1,
            MaxArguments = 2,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (args, expression) => TaxFormFormulaContext.Current(expression) is { } context
                ? context.Value(Text(args[0])) ?? (args.Length > 1 ? Decimal(args[1]) : null)
                : null,
        };
        yield return new ExpressionFunction
        {
            Name = "RECIPIENTS",
            Category = Category,
            Signature = "RECIPIENTS()",
            Description = "The number of recipients reported (statements, for a form with a statement per jurisdiction).",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (_, expression) => TaxFormFormulaContext.Current(expression) is { } context ? (decimal)context.Recipients.Count : null,
        };
        yield return new ExpressionFunction
        {
            Name = "TOTAL",
            Category = Category,
            Signature = "TOTAL(number)",
            Description = "The total of a recipient field over the recipients reported, such as TOTAL('1').",
            MinArguments = 1,
            MaxArguments = 1,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (args, expression) => TaxFormFormulaContext.Current(expression) is { } context
                ? context.Recipients.Sum(recipient => recipient.GetValueOrDefault(Text(args[0]) ?? string.Empty))
                : null,
        };
        yield return ExpressionFunction.CreateScalar(
            "ISACCOUNT",
            Category,
            "ISACCOUNT(number, shape)",
            "True when a number has a shape: # a digit, @ a letter, any other character itself; spaces and dashes are left out of both. ISACCOUNT('123456789RP0001', '#########RP####').",
            2,
            2,
            _ => DataFieldType.Boolean,
            args => HasShape(Text(args[0]), Text(args[1])));
        yield return new ExpressionFunction
        {
            Name = "FILINGYEAR",
            Category = Category,
            Signature = "FILINGYEAR()",
            Description = "The year of the filing.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Integer,
            Invoke = (_, expression) => TaxFormFormulaContext.Current(expression) is { } context ? (long)context.Year : null,
        };
        yield return new ExpressionFunction
        {
            Name = "FILINGQUARTER",
            Category = Category,
            Signature = "FILINGQUARTER()",
            Description = "The quarter of the filing, 1 to 4, or 0 for a yearly form.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Integer,
            Invoke = (_, expression) => TaxFormFormulaContext.Current(expression) is { } context ? (long)context.Quarter : null,
        };
    }

    /// <summary>Gets an argument as text.</summary>
    /// <param name="value">The argument.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public static string Text(object value)
        => value switch
        {
            null => null,
            string text => text,
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };

    /// <summary>Gets an argument as a number.</summary>
    /// <param name="value">The argument.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    public static decimal? Decimal(object value)
        => value switch
        {
            decimal number => number,
            long number => number,
            int number => number,
            // By its shortest text: a cast keeps the digits a double can't hold exactly (0.1 as 0.1000000000000000055).
            double number => decimal.Parse(number.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture),
            bool flag => flag ? 1 : 0,
            string text when decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) => number,
            _ => null,
        };

    /// <summary>
    /// Gets whether an account number has a shape: # is a digit, @ a letter, any other character itself (ignoring case);
    /// spaces and dashes are left out of both first. 123456789RP0001 has the shape #########RP####, and 12-3456789 the
    /// shape ##-#######.
    /// </summary>
    /// <param name="account">The account number.</param>
    /// <param name="mask">The shape.</param>
    /// <returns>Whether it has.</returns>
    public static bool HasShape(string account, string mask)
    {
        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrEmpty(mask))
        {
            return false;
        }

        static string Squeeze(string text)
            => new([.. text.Where(character => !char.IsWhiteSpace(character) && character != '-')]);

        var value = Squeeze(account);

        mask = Squeeze(mask);

        if (value.Length != mask.Length)
        {
            return false;
        }

        for (var i = 0; i < mask.Length; i++)
        {
            var ok = mask[i] switch
            {
                '#' => char.IsAsciiDigit(value[i]),
                '@' => char.IsAsciiLetter(value[i]),
                _ => char.ToUpperInvariant(value[i]) == char.ToUpperInvariant(mask[i]),
            };

            if (!ok)
            {
                return false;
            }
        }

        return true;
    }
}
