namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// A slot of a Moodle quiz: a question of the bank, or a random question from a category.
/// </summary>
public sealed class MoodleQuizSlot
{
    /// <summary>Gets or sets the slot number.</summary>
    public int Slot { get; set; }

    /// <summary>Gets or sets the page the slot is on.</summary>
    public int Page { get; set; }

    /// <summary>Gets or sets the most points of the slot.</summary>
    public decimal MaxMark { get; set; } = 1;

    /// <summary>Gets or sets the question bank entry of a fixed question.</summary>
    public string BankEntryId { get; set; }

    /// <summary>Gets or sets the category a random question is drawn from.</summary>
    public string RandomCategoryId { get; set; }

    /// <summary>Gets or sets whether a random question may come from the category's sub-categories too.</summary>
    public bool RandomIncludesSubcategories { get; set; }
}
