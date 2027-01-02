using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.RegularExpressions;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stamps the layouts of the agencies' files and checks them: one of a file for any year, that can be read.
/// </summary>
public sealed class PayrollFileLayoutHandler : CatalogEntryHandlerBase<PayrollFileLayout>
{
    private readonly PayrollFileLayoutStore _store;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollFileLayoutHandler"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollFileLayoutHandler(PayrollFileLayoutStore store, IClock clock, IStringLocalizer<PayrollFileLayoutHandler> stringLocalizer)
    {
        _store = store;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<PayrollFileLayout> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<PayrollFileLayout> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<PayrollFileLayout> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<PayrollFileLayout> context, CancellationToken cancellationToken = default)
    {
        var record = context.Model;

        record.File = record.File?.Trim().ToUpperInvariant();
        record.Name = record.Name?.Trim();

        if (string.IsNullOrEmpty(record.File))
        {
            context.Result.Fail(new ValidationResult(S["Enter whose file it is, such as US-OH."], [nameof(PayrollFileLayout.File)]));
        }

        if (string.IsNullOrEmpty(record.Name))
        {
            context.Result.Fail(new ValidationResult(S["Enter the name of the state or the agency."], [nameof(PayrollFileLayout.Name)]));
        }

        if (!string.IsNullOrEmpty(record.SourceUrl) && !(Uri.TryCreate(record.SourceUrl, UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)))
        {
            context.Result.Fail(new ValidationResult(S["Enter the whole web address of the document."], [nameof(PayrollFileLayout.SourceUrl)]));
        }

        if (ProblemOf(record) is { } problem)
        {
            context.Result.Fail(new ValidationResult(problem, [nameof(PayrollFileLayout.Layout)]));
        }

        if (record.LastYear < record.FirstYear)
        {
            context.Result.Fail(new ValidationResult(S["The last year is before the first year."], [nameof(PayrollFileLayout.LastYear)]));
        }
        else if ((await _store.GetAllAsync(cancellationToken)).Any(other => other.ItemId != record.ItemId
            && other.Format == record.Format
            && string.Equals(other.File, record.File, StringComparison.OrdinalIgnoreCase)
            && (other.LastYear is null || record.FirstYear is null || other.LastYear >= record.FirstYear)
            && (record.LastYear is null || other.FirstYear is null || record.LastYear >= other.FirstYear)))
        {
            context.Result.Fail(new ValidationResult(S["Another layout of this file is for some of these years. Give it a last year first."], [nameof(PayrollFileLayout.FirstYear)]));
        }
    }

    // What a layout needs for its file to be written, or null.
    private string ProblemOf(PayrollFileLayout record)
    {
        if (record.Layout is null)
        {
            return S["Enter the layout as a JSON object. What was entered is empty or isn't valid JSON."];
        }

        try
        {
            return record.Format switch
            {
                PayrollFileLayoutFormat.StateW2 => ProblemOf(PayrollFileLayoutReader.StateW2(record)),
                PayrollFileLayoutFormat.StateWages => ProblemOf(PayrollFileLayoutReader.StateWages(record)),
                _ => ProblemOf(PayrollFileLayoutReader.ContractorForms(record)),
            };
        }
        catch (JsonException exception)
        {
            return S["The layout can't be read at {0}. Check the name and the kind of value there.", exception.Path];
        }
        catch (RegexParseException)
        {
            return S["The Pattern of the Account isn't a regular expression."];
        }
    }

    private string ProblemOf(StateW2Layout layout)
    {
        if (layout.Status != StateW2FileStatus.Supported)
        {
            return string.IsNullOrWhiteSpace(layout.Reason) ? S["Say in Reason why there is no file."] : null;
        }

        if (!string.IsNullOrEmpty(layout.Account?.Pattern))
        {
            _ = new Regex(layout.Account.Pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }

        return string.IsNullOrEmpty(layout.Code) || layout.Records is not { Count: > 0 } || layout.Account is null
            ? S["The layout needs the state's numeric Code and its Records."]
            : new[] { layout.Fields, layout.ReturnFields, layout.TotalFields, layout.FinalFields }.Any(fields => fields is null || fields.Any(field => field.Start < 1 || field.Length < 1))
                ? S["Each field needs its Start and its Length."]
                : null;
    }

    private string ProblemOf(StateWageFileLayout layout)
        => layout.Kind is not (StateWageFileLayout.Csv or StateWageFileLayout.FixedWidth) ? S["The Kind is csv or fixedWidth."]
            : layout.Records is not { Count: > 0 } || layout.Records.Any(record => record.Fields is not { Count: > 0 } || record.Level is not (StateWageFileRecord.File or StateWageFileRecord.Employer or StateWageFileRecord.Person)) ? S["Each record needs its Fields, and the Level File, Employer or Person."]
            : layout.Records.SelectMany(record => record.Fields).Any(field => field.Start < 1 || (layout.Kind == StateWageFileLayout.FixedWidth && field.Length < 1)) ? S["Each field needs its Start and its Length."]
            : null;

    private string ProblemOf(IrisContractorLayout layout)
        => layout.Columns is not { Count: > 0 } || layout.Columns.Any(column => string.IsNullOrEmpty(column.Name)) ? S["The layout needs its Columns, each with a Name."]
            : layout.Columns.SelectMany(column => new[] { column.Key, column.When }).FirstOrDefault(key => !string.IsNullOrEmpty(key) && !IrisContractorCsv.IsKnown(key)) is { } unknown ? S["A column asks for {0}, which isn't known.", unknown]
            : new[] { layout.MaximumForms, layout.NameLength, layout.PersonNameLength, layout.AddressLength, layout.CityLength }.Any(limit => limit < 1) ? S["The layout needs MaximumForms, NameLength, PersonNameLength, AddressLength and CityLength."]
            : null;
}
