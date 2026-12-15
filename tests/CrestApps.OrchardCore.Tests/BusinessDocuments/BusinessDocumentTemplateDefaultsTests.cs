using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.BusinessDocuments.Services;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.BusinessDocuments;

/// <summary>
/// The Document templates page's "one default per kind" rule, which moved from
/// <c>BusinessDocumentTemplatesController.OnSavedAsync</c> into <see cref="BusinessDocumentTemplateDefaults"/>. These pin
/// what the page did before the move: a template saved as the default takes the default from the others that claim one
/// of its kinds (ignoring case), a template for every kind clashes only with another for every kind, and nothing changes
/// when the saved template isn't a default.
/// </summary>
public sealed class BusinessDocumentTemplateDefaultsTests
{
    private readonly InMemoryBusinessDocumentTemplateStore _store = new();

    /// <summary>
    /// A new default takes over from the defaults that share one of its kinds, ignoring case, and leaves the defaults
    /// of other kinds and of every kind alone.
    /// </summary>
    [Fact]
    public async Task TakeOverDefaultAsync_TakesTheDefaultFromTemplatesThatShareAKind()
    {
        // Arrange
        var saved = Template("new-invoice", isDefault: true, "Invoice", "Credit note");
        var invoice = Template("invoice", isDefault: true, "INVOICE");
        var creditNote = Template("credit-note", isDefault: true, "credit note", "Refund");
        var estimate = Template("estimate", isDefault: true, "Estimate");
        var every = Template("every", isDefault: true);
        var notDefault = Template("wholesale", isDefault: false, "Invoice");
        _store.Entries.AddRange([saved, invoice, creditNote, estimate, every, notDefault]);

        // Act
        var replaced = await BusinessDocumentTemplateDefaults.TakeOverDefaultAsync(_store.CreateManager(), saved, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["invoice", "credit-note"], replaced.Select(template => template.ItemId));
        Assert.False(invoice.IsDefault);
        Assert.False(creditNote.IsDefault);
        Assert.True(saved.IsDefault);
        Assert.True(estimate.IsDefault);
        Assert.True(every.IsDefault);
        Assert.False(notDefault.IsDefault);
        Assert.Equal(2, _store.UpdateCount);
    }

    /// <summary>
    /// A new default for every kind takes over only from another default for every kind, not from the defaults made
    /// for a kind.
    /// </summary>
    [Fact]
    public async Task TakeOverDefaultAsync_ForEveryKind_TakesTheDefaultOnlyFromAnotherForEveryKind()
    {
        // Arrange
        var saved = Template("new-every", isDefault: true);
        var every = Template("every", isDefault: true);
        var invoice = Template("invoice", isDefault: true, "Invoice");
        _store.Entries.AddRange([saved, every, invoice]);

        // Act
        var replaced = await BusinessDocumentTemplateDefaults.TakeOverDefaultAsync(_store.CreateManager(), saved, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["every"], replaced.Select(template => template.ItemId));
        Assert.False(every.IsDefault);
        Assert.True(invoice.IsDefault);
        Assert.True(saved.IsDefault);
    }

    /// <summary>
    /// A template saved without being the default changes no other template.
    /// </summary>
    [Fact]
    public async Task TakeOverDefaultAsync_WhenTheSavedTemplateIsNotTheDefault_ChangesNothing()
    {
        // Arrange
        var saved = Template("wholesale", isDefault: false, "Invoice");
        var invoice = Template("invoice", isDefault: true, "Invoice");
        _store.Entries.AddRange([saved, invoice]);

        // Act
        var replaced = await BusinessDocumentTemplateDefaults.TakeOverDefaultAsync(_store.CreateManager(), saved, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(replaced);
        Assert.True(invoice.IsDefault);
        Assert.Equal(0, _store.UpdateCount);
    }

    private static BusinessDocumentTemplate Template(string id, bool isDefault, params string[] kinds)
        => new()
        {
            ItemId = id,
            Name = id,
            IsDefault = isDefault,
            Kinds = [.. kinds],
        };
}
