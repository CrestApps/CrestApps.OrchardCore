namespace CrestApps.OrchardCore.Seo.Services;

/// <summary>
/// The colors of grades and check outcomes in the admin pages.
/// </summary>
public static class SeoGradeCss
{
    /// <summary>
    /// Gets the badge classes of a grade.
    /// </summary>
    /// <param name="grade">The grade letter.</param>
    /// <returns>The classes.</returns>
    public static string Badge(string grade)
        => grade switch
        {
            "A" => "text-bg-success",
            "B" => "text-bg-primary",
            "C" => "text-bg-info",
            "D" => "text-bg-warning",
            "F" => "text-bg-danger",
            _ => "text-bg-secondary",
        };

    /// <summary>
    /// Gets the text color class of a score.
    /// </summary>
    /// <param name="score">The score.</param>
    /// <returns>The class.</returns>
    public static string Text(int? score)
        => score switch
        {
            null => "text-secondary",
            >= 75 => "text-success",
            >= 60 => "text-info",
            >= 40 => "text-warning",
            _ => "text-danger",
        };
}
