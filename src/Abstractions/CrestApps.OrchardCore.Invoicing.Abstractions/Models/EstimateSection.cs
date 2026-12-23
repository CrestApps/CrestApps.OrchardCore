namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// A section of an estimate: a <see cref="DocumentLineKind.Section"/> heading and the lines after it, up to the next
/// heading. The lines before the first heading form the main section. A section is what a conversion target turns into
/// a record, such as an agreement made from the recurring services section.
/// </summary>
public sealed class EstimateSection
{
    /// <summary>
    /// Gets or sets the section's id: its heading line's id, or <see cref="EstimateSections.MainSectionId"/>.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the heading's text, or <see langword="null"/> for the main section.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the heading line, or <see langword="null"/> for the main section.
    /// </summary>
    public DocumentLine Heading { get; set; }

    /// <summary>
    /// Gets or sets the lines of the section, in order, without the heading.
    /// </summary>
    public IReadOnlyList<DocumentLine> Lines { get; set; } = [];

    /// <summary>
    /// Gets whether the customer may leave the whole section out.
    /// </summary>
    public bool Optional
        => Heading?.EstimateOptions?.Optional == true;

    /// <summary>
    /// Gets whether the section is in the offer: it is not optional, or it is chosen.
    /// </summary>
    public bool IsIncluded
        => EstimateSections.IsLineChosen(Heading);

    /// <summary>
    /// Gets the name of the conversion target accepting turns the section into, or <see langword="null"/>.
    /// </summary>
    public string ConversionTarget
        => string.IsNullOrWhiteSpace(Heading?.EstimateOptions?.ConversionTarget) ? null : Heading.EstimateOptions.ConversionTarget;

    /// <summary>
    /// Gets the lines of the section that are in the offer: none when the section is left out, else every line but the
    /// optional lines not chosen.
    /// </summary>
    public IEnumerable<DocumentLine> IncludedLines
        => IsIncluded ? Lines.Where(EstimateSections.IsLineChosen) : [];
}

/// <summary>
/// Reads the sections, optional lines and recurring lines of an estimate, the one way the totals, the
/// conversions and the pages read them.
/// </summary>
public static class EstimateSections
{
    /// <summary>
    /// The id of the main section: the lines before the first heading.
    /// </summary>
    public const string MainSectionId = "main";

    /// <summary>
    /// Splits the lines of an estimate into its sections, in order. The main section comes first when it has lines.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>The sections.</returns>
    public static IReadOnlyList<EstimateSection> Of(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        var sections = new List<EstimateSection>();
        var current = new EstimateSection { Id = MainSectionId };
        var lines = new List<DocumentLine>();

        foreach (var line in estimate.Lines ?? [])
        {
            if (line is null)
            {
                continue;
            }

            if (line.Kind == DocumentLineKind.Section)
            {
                Close(current, lines, sections);

                current = new EstimateSection { Id = line.Id, Title = line.Name, Heading = line };
                lines = [];

                continue;
            }

            lines.Add(line);
        }

        Close(current, lines, sections);

        return sections;
    }

    /// <summary>
    /// Finds a section by its id.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="sectionId">The section's id.</param>
    /// <returns>The section, or <see langword="null"/>.</returns>
    public static EstimateSection Find(Estimate estimate, string sectionId)
        => string.IsNullOrEmpty(sectionId) ? null : Of(estimate).FirstOrDefault(section => string.Equals(section.Id, sectionId, StringComparison.Ordinal));

    /// <summary>
    /// Tells whether a line is chosen within its section: it is not optional, or it is chosen.
    /// </summary>
    /// <param name="line">The line, or a section's heading.</param>
    public static bool IsLineChosen(DocumentLine line)
        => line?.EstimateOptions is not { Optional: true, Selected: false };

    /// <summary>
    /// Tells whether a line bills again each period.
    /// </summary>
    /// <param name="line">The line.</param>
    public static bool IsRecurring(DocumentLine line)
        => line?.Kind == DocumentLineKind.Recurring;

    /// <summary>
    /// Gets every line in the offer, in order, with the headings of the sections in it: what the customer is asked to
    /// accept. The heading of a section whose lines are all left out is left out too.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    public static IEnumerable<DocumentLine> IncludedLines(Estimate estimate)
    {
        foreach (var section in Of(estimate))
        {
            if (!section.IsIncluded || section.Lines.Count > 0 && !section.IncludedLines.Any())
            {
                continue;
            }

            if (section.Heading is not null)
            {
                yield return section.Heading;
            }

            foreach (var line in section.IncludedLines)
            {
                yield return line;
            }
        }
    }

    /// <summary>
    /// Gets the lines that carry an amount but are not in the offer: optional lines and the lines of optional sections
    /// that are not chosen.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    public static IEnumerable<DocumentLine> LeftOutLines(Estimate estimate)
    {
        var included = IncludedLines(estimate).ToHashSet();

        return (estimate.Lines ?? []).Where(line => line is not null && line.HasAmount && !included.Contains(line));
    }

    /// <summary>
    /// Gets the lines in the offer that bill once: what the one-time totals and an invoice made from the estimate
    /// hold, with the headings and text lines. The heading of a section whose lines in the offer are all recurring, or
    /// all left out, is left out too, so an invoice never prints a heading with nothing under it.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    public static IEnumerable<DocumentLine> OneTimeLines(Estimate estimate)
    {
        var emptyHeadings = Of(estimate)
            .Where(section => section.Heading is not null && section.Lines.Count > 0 && section.IncludedLines.All(IsRecurring))
            .Select(section => section.Heading)
            .ToHashSet();

        return IncludedLines(estimate).Where(line => !IsRecurring(line) && !emptyHeadings.Contains(line));
    }

    /// <summary>
    /// Gets the recurring lines in the offer.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    public static IEnumerable<DocumentLine> RecurringLines(Estimate estimate)
        => IncludedLines(estimate).Where(IsRecurring);

    /// <summary>
    /// Gets how many months one period of a frequency is.
    /// </summary>
    /// <param name="frequency">The frequency.</param>
    public static int MonthsOf(EstimateRecurringFrequency frequency)
        => frequency switch
        {
            EstimateRecurringFrequency.Quarter => 3,
            EstimateRecurringFrequency.Year => 12,
            _ => 1,
        };

    private static void Close(EstimateSection section, List<DocumentLine> lines, List<EstimateSection> sections)
    {
        section.Lines = lines;

        if (section.Heading is not null || lines.Count > 0)
        {
            sections.Add(section);
        }
    }
}
