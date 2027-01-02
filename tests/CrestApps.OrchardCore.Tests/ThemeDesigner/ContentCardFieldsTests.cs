using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using OrchardCore.ContentManagement.Metadata.Builders;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ContentCardFieldsTests
{
    // A site names its types and fields as it likes; the kind of a field and a word in its name say what it is for.
    [Theory]
    [InlineData("NumericField", "Price", "Price")]
    [InlineData("NumericField", "UnitPrice", "Price")]
    [InlineData("NumericField", "unitCost", "Price")]
    [InlineData("TextField", "TicketPrice", "Price")]
    [InlineData("DateTimeField", "Starts", "Date")]
    [InlineData("DateField", "Day", "Date")]
    [InlineData("TextField", "DateTime", "Date")]
    [InlineData("TextField", "EventDate", "Date")]
    [InlineData("TextField", "Venue", "Place")]
    [InlineData("TextField", "Location", "Place")]
    [InlineData("TextField", "Subtitle", "Lead")]
    [InlineData("HtmlField", "Whatever", "Description")]
    [InlineData("TextField", "Description", "Description")]
    [InlineData("LinkField", "Tickets", "Link")]
    public void Read_AField_KnowsWhatItIsFor(string type, string name, string expected)
    {
        var fields = Read((type, name));

        Assert.Equal(name, typeof(ContentCardFields).GetProperty(expected).GetValue(fields) is ContentCardField field ? field.Name : null);
        Assert.Empty(fields.Details);
    }

    [Theory]
    [InlineData("NumericField", "Corporate")]
    [InlineData("NumericField", "Seats")]
    [InlineData("TextField", "Roast")]
    public void Read_AnyOtherField_IsADetail(string type, string name)
    {
        var fields = Read((type, name));

        Assert.Equal(name, Assert.Single(fields.Details).Name);
        Assert.Null(fields.Price);
        Assert.Null(fields.Place);
    }

    [Theory]
    [InlineData("TextField", "Sku")]
    [InlineData("TextField", "IconClass")]
    [InlineData("TextField", "ContactEmail")]
    [InlineData("BooleanField", "Featured")]
    public void Read_AFieldForMachinesOrPeopleInTheOffice_IsNotShownOnACard(string type, string name)
    {
        Assert.Empty(Read((type, name)).Details);
    }

    [Fact]
    public void Read_WithoutADefinition_HasNothing()
    {
        Assert.Empty(ContentCardFields.Read(null).All);
    }

    private static ContentCardFields Read(params (string Type, string Name)[] fields)
    {
        var part = new ContentPartDefinitionBuilder().Named("Thing");

        foreach (var (type, name) in fields)
        {
            part.WithField(name, field => field.OfType(type));
        }

        return ContentCardFields.Read(new ContentTypeDefinitionBuilder().WithName("Thing").WithPart("Thing", part.Build(), _ => { }).Build());
    }
}
