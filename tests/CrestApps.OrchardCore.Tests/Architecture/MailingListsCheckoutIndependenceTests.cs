using System.IO;
using System.Reflection;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Mailing Lists works without commerce: none of its projects, nor the Mailchimp provider's, references Checkout or
/// knows what a coupon is. The welcome coupon lives in the Checkout bridge (<c>CrestApps.OrchardCore.Checkout.MailingLists</c>),
/// which plugs into the neutral seams of mailing lists. Both the project files and the compiled assemblies are checked:
/// the compiler drops a reference that nothing uses, so an unused project reference shows only in the project file.
/// </summary>
public sealed class MailingListsCheckoutIndependenceTests
{
    private const string CheckoutPrefix = "CrestApps.OrchardCore.Checkout";

    public static TheoryData<string> MailingListsProjects => new()
    {
        "src/Abstractions/CrestApps.OrchardCore.MailingLists.Abstractions/CrestApps.OrchardCore.MailingLists.Abstractions.csproj",
        "src/Core/CrestApps.OrchardCore.MailingLists.Core/CrestApps.OrchardCore.MailingLists.Core.csproj",
        "src/Modules/CrestApps.OrchardCore.MailingLists/CrestApps.OrchardCore.MailingLists.csproj",
        "src/Core/CrestApps.OrchardCore.MailingLists.Mailchimp.Core/CrestApps.OrchardCore.MailingLists.Mailchimp.Core.csproj",
        "src/Modules/CrestApps.OrchardCore.MailingLists.Mailchimp/CrestApps.OrchardCore.MailingLists.Mailchimp.csproj",
    };

    public static TheoryData<string> MailingListsAssemblies => new()
    {
        "CrestApps.OrchardCore.MailingLists.Abstractions",
        "CrestApps.OrchardCore.MailingLists.Core",
        "CrestApps.OrchardCore.MailingLists",
        "CrestApps.OrchardCore.MailingLists.Mailchimp.Core",
        "CrestApps.OrchardCore.MailingLists.Mailchimp",
    };

    [Theory]
    [MemberData(nameof(MailingListsProjects))]
    public void MailingListsProject_HasNoCheckoutProjectReference(string relativePath)
    {
        // Arrange
        var project = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar));

        // Act
        var checkout = ProjectReferenceRulesTests.ReadProjectReferenceNames(project)
            .Where(reference => reference.StartsWith(CheckoutPrefix, StringComparison.Ordinal))
            .ToList();

        // Assert
        Assert.True(File.Exists(project), $"The project '{relativePath}' was not found.");
        Assert.True(checkout.Count == 0, $"'{Path.GetFileName(project)}' references {string.Join(", ", checkout)}. Coupon features of mailing lists belong to the Checkout bridge (CrestApps.OrchardCore.Checkout.MailingLists).");
    }

    [Theory]
    [MemberData(nameof(MailingListsAssemblies))]
    public void MailingListsAssembly_NeitherReferencesCheckout_NorHasACouponType(string assemblyName)
    {
        // Arrange
        var assembly = Assembly.Load(assemblyName);

        // Act
        var checkout = assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .Where(name => name.StartsWith(CheckoutPrefix, StringComparison.Ordinal))
            .ToList();
        var couponTypes = assembly.GetTypes()
            .Select(type => type.FullName)
            .Where(name => name.Contains("Coupon", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Assert
        Assert.True(checkout.Count == 0, $"{assemblyName} references {string.Join(", ", checkout)}.");
        Assert.True(couponTypes.Count == 0, $"{assemblyName} has coupon types: {string.Join(", ", couponTypes)}. Mailing lists know welcome offers, not coupons.");
    }
}
