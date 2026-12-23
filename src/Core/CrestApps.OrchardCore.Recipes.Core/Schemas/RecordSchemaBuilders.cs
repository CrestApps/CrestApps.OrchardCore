using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas;

/// <summary>
/// Builds the schema of the members of a stored record, such as a content part or a settings object, each with a
/// description, as Orchard Core's serializer writes and reads them.
/// </summary>
public static class RecordSchemaBuilders
{
    /// <summary>
    /// Creates the schema of a text member, which may be null.
    /// </summary>
    /// <param name="description">What the member holds.</param>
    public static JsonSchemaBuilder Text(string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.String | SchemaValueType.Null)
            .Description(description);

    /// <summary>
    /// Creates the schema of a yes or no member.
    /// </summary>
    /// <param name="description">What the member says.</param>
    /// <param name="optional">Whether the member may be null.</param>
    public static JsonSchemaBuilder Flag(string description, bool optional = false)
        => Value(SchemaValueType.Boolean, description, optional);

    /// <summary>
    /// Creates the schema of a whole number member.
    /// </summary>
    /// <param name="description">What the member counts.</param>
    /// <param name="optional">Whether the member may be null.</param>
    public static JsonSchemaBuilder WholeNumber(string description, bool optional = false)
        => Value(SchemaValueType.Integer, description, optional);

    /// <summary>
    /// Creates the schema of a number member that may have decimals.
    /// </summary>
    /// <param name="description">What the member measures.</param>
    /// <param name="optional">Whether the member may be null.</param>
    public static JsonSchemaBuilder DecimalNumber(string description, bool optional = false)
        => Value(SchemaValueType.Number, description, optional);

    /// <summary>
    /// Creates the schema of a date and time member, in UTC.
    /// </summary>
    /// <param name="description">What happens at that time.</param>
    /// <param name="optional">Whether the member may be null.</param>
    public static JsonSchemaBuilder UtcDateTime(string description, bool optional = false)
        => Value(SchemaValueType.String, description, optional).Format(Formats.DateTime);

    /// <summary>
    /// Creates the schema of a date member without a time.
    /// </summary>
    /// <param name="description">What happens on that date.</param>
    /// <param name="optional">Whether the member may be null.</param>
    public static JsonSchemaBuilder CalendarDate(string description, bool optional = false)
        => Value(SchemaValueType.String, description, optional).Format(Formats.Date);

    /// <summary>
    /// Creates the schema of a member that takes one of an enumeration's values, by name or by number. The names of a
    /// flags enumeration, which can be combined, are suggestions.
    /// </summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="description">What the member chooses.</param>
    /// <param name="optional">Whether the member may be null.</param>
    public static JsonSchemaBuilder Choice<TEnum>(string description, bool optional = false)
        where TEnum : struct, Enum
    {
        var choice = new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Integer);

        choice = typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false)
            ? choice.WithSuggestions(Enum.GetNames<TEnum>())
            : choice.Enum(GetValues<TEnum>());

        return (optional ? RecipeStepSchemaBuilders.Nullable(choice) : choice).Description(description);
    }

    /// <summary>
    /// Creates the schema of a list of texts.
    /// </summary>
    /// <param name="description">What the list holds.</param>
    public static JsonSchemaBuilder TextList(string description)
        => ListOf(RecipeStepSchemaBuilders.String(), description);

    /// <summary>
    /// Creates the schema of a list.
    /// </summary>
    /// <param name="item">The schema of an entry.</param>
    /// <param name="description">What the list holds.</param>
    public static JsonSchemaBuilder ListOf(JsonSchemaBuilder item, string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Array | SchemaValueType.Null)
            .Items(item)
            .Description(description);

    /// <summary>
    /// Creates the schema of an object that holds values by key.
    /// </summary>
    /// <param name="value">The schema of a value.</param>
    /// <param name="description">What the keys and the values are.</param>
    public static JsonSchemaBuilder MapOf(JsonSchemaBuilder value, string description)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object | SchemaValueType.Null)
            .AdditionalProperties(value)
            .Description(description);

    /// <summary>
    /// Creates the schema of an object with the members described. Other members are allowed.
    /// </summary>
    /// <param name="description">What the object is.</param>
    /// <param name="members">The members, by name.</param>
    public static JsonSchemaBuilder Record(string description, params (string Name, JsonSchemaBuilder Schema)[] members)
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object | SchemaValueType.Null)
            .Description(description)
            .Properties(members.ToDictionary(member => member.Name, member => member.Schema))
            .AdditionalProperties(true);

    /// <summary>
    /// Creates the schema of a reference to a person or company, written as an object with its kind and id.
    /// </summary>
    /// <param name="description">Whom the member names.</param>
    public static JsonSchemaBuilder Party(string description)
        => Record(
            description,
            ("Kind", Text("The kind of party, such as User, Contact or Customer.")),
            ("Id", Text("The party's id in its kind.")));

    /// <summary>
    /// Creates the schema of a postal address.
    /// </summary>
    /// <param name="description">What the address is for.</param>
    public static JsonSchemaBuilder PostalAddress(string description)
        => Record(
            description,
            ("Name", Text("The person or attention line the address is addressed to.")),
            ("Company", Text("The company, when the address belongs to a business.")),
            ("AddressLine1", Text("The first street line: street number and name, or PO box.")),
            ("AddressLine2", Text("The second street line, such as an apartment, suite or building.")),
            ("DependentLocality", Text("The part of the city, for the countries whose post uses one.")),
            ("City", Text("The city.")),
            ("SortingCode", Text("The sorting code a few countries add after the city, such as the French CEDEX.")),
            ("Region", Text("The state, province or region, by its code when the country has a list of them, such as CA.")),
            ("PostalCode", Text("The postal or ZIP code.")),
            ("Country", Text("The ISO 3166-1 alpha-2 country code, such as US.")),
            ("County", Text("The county, by name or code.")),
            ("District", Text("The special or tax district.")),
            ("Phone", Text("The phone number for deliveries.")),
            ("Latitude", DecimalNumber("The latitude, when the address was geocoded or pinned on a map.", optional: true)),
            ("Longitude", DecimalNumber("The longitude, when the address was geocoded or pinned on a map.", optional: true)),
            ("GeocodedUtc", UtcDateTime("When the address was geocoded, in UTC.", optional: true)),
            ("GeocodeSource", Text("Where the coordinates came from: a geocoding provider's name, or Manual.")));

    private static JsonSchemaBuilder Value(SchemaValueType type, string description, bool optional)
        => new JsonSchemaBuilder()
            .Type(optional ? type | SchemaValueType.Null : type)
            .Description(description);

    private static JsonNode[] GetValues<TEnum>()
        where TEnum : struct, Enum
        => [
            .. Enum.GetNames<TEnum>().Select(name => (JsonNode)name),
            .. Enum.GetValues<TEnum>().Select(value => Convert.ToInt64(value, CultureInfo.InvariantCulture)).Distinct().Select(value => (JsonNode)value),
        ];
}
