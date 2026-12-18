using CrestApps.OrchardCore.Reports;

namespace CrestApps.OrchardCore.Tests.Modules.Reports;

/// <summary>
/// The report categories are the second level of the admin Reports menu. They are shown as they are written, so each one
/// is in sentence case, as every other UI text, and says "and" instead of an ampersand.
/// </summary>
public sealed class ReportCategoriesTests
{
    public static TheoryData<string> Categories()
        => new(AllCategories());

    [Fact]
    public void Categories_Always_ListTheKnownCategories()
    {
        Assert.Contains("Billing and usage", AllCategories());
    }

    [Theory]
    [MemberData(nameof(Categories))]
    public void Category_Always_UsesSentenceCaseAndNoAmpersand(string category)
    {
        Assert.DoesNotContain('&', category);

        var words = category.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        Assert.True(char.IsUpper(words[0][0]));

        foreach (var word in words.Skip(1))
        {
            // A word after the first one is lowercase, unless it is an acronym such as CRM or IT.
            Assert.True(char.IsLower(word[0]) || word.All(char.IsUpper), $"'{word}' in '{category}' must be lowercase.");
        }
    }

    [Fact]
    public void GetOrder_ForEachCategory_IsNotTheDefault()
    {
        foreach (var category in AllCategories().Where(category => category != ReportsConstants.Categories.General))
        {
            Assert.NotEqual(100, ReportsConstants.Categories.GetOrder(category));
        }
    }

    private static IEnumerable<string> AllCategories()
        => typeof(ReportsConstants.Categories)
            .GetFields()
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue());
}
