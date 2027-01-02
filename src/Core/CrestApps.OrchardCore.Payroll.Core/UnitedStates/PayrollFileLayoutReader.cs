using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Reads the layouts of the agencies' files from their records.
/// </summary>
public static class PayrollFileLayoutReader
{
    // A member with a name that isn't known is a mistake in a layout, never something to leave out of a file.
    private static readonly JsonSerializerOptions _options = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Finds the layout of a file for a year among some: the one of the latest first year.
    /// </summary>
    /// <param name="layouts">The layouts.</param>
    /// <param name="format">The kind of file.</param>
    /// <param name="file">Whose file it is, such as US-OH.</param>
    /// <param name="year">The year.</param>
    /// <returns>The layout, or <see langword="null"/>.</returns>
    public static PayrollFileLayout Find(IEnumerable<PayrollFileLayout> layouts, PayrollFileLayoutFormat format, string file, int year)
    {
        ArgumentNullException.ThrowIfNull(layouts);

        return layouts
            .Where(layout => layout.Format == format && string.Equals(layout.File, file, StringComparison.OrdinalIgnoreCase) && layout.AppliesTo(year))
            .MaxBy(layout => layout.FirstYear ?? int.MinValue);
    }

    /// <summary>
    /// Reads a state's W-2 file.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="JsonException">The layout can't be read.</exception>
    public static StateW2Layout StateW2(PayrollFileLayout record)
    {
        var layout = Read<StateW2Layout>(record);

        layout.Jurisdiction = record.File;
        layout.Name = record.Name;

        return layout;
    }

    /// <summary>
    /// Reads a state's W-2 file that can be written.
    /// </summary>
    /// <param name="record">The record, or <see langword="null"/> when the site has none.</param>
    /// <param name="jurisdiction">The state, such as US-OH.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="InvalidOperationException">When the state has no file, or this site can't write it.</exception>
    public static StateW2Layout RequireStateW2(PayrollFileLayout record, string jurisdiction)
    {
        if (record is null)
        {
            throw new InvalidOperationException($"This site has no W-2 file for {(string.IsNullOrEmpty(jurisdiction) ? "a state that isn't given" : jurisdiction)}.");
        }

        var layout = StateW2(record);

        return layout.Status switch
        {
            StateW2FileStatus.NotFiled => throw new InvalidOperationException($"There is no file to make: {layout.Reason}"),
            StateW2FileStatus.Refused => throw new InvalidOperationException($"The W-2 file of {layout.Name} can't be made here: {layout.Reason}"),
            _ => layout,
        };
    }

    /// <summary>
    /// Reads a state's quarterly wage file.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="JsonException">The layout can't be read.</exception>
    public static StateWageFileLayout StateWages(PayrollFileLayout record)
    {
        var layout = Read<StateWageFileLayout>(record);

        layout.Id = record.File;
        layout.State = string.Join('-', (record.File ?? string.Empty).Split('-').Take(2));

        return layout;
    }

    /// <summary>
    /// Reads the file of Forms 1099-NEC.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="JsonException">The layout can't be read.</exception>
    public static IrisContractorLayout ContractorForms(PayrollFileLayout record)
        => Read<IrisContractorLayout>(record);

    private static T Read<T>(PayrollFileLayout record)
    {
        ArgumentNullException.ThrowIfNull(record);

        return record.Layout is null ? throw new JsonException("The layout is empty.") : record.Layout.Deserialize<T>(_options);
    }
}
