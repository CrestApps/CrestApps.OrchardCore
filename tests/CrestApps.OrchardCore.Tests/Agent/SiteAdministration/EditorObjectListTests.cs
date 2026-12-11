using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Editors;
using CrestApps.OrchardCore.AI.Agent.Settings;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Zones;

namespace CrestApps.OrchardCore.Tests.Agent.SiteAdministration;

/// <summary>
/// An editor list of rows whose fields are all single values, such as the pickup locations of the shipping settings, can
/// be changed from the chat: the change gives the whole list, which replaces the stored rows. A list of rows too deep to
/// change is posted back as it was, so the rest of the settings page can still be saved instead of the whole page being
/// refused (issue #1412, wave 1).
/// </summary>
public sealed class EditorObjectListTests
{
    private const string Section = "ISite.PickupSettings";

    [Fact]
    public async Task Capture_ReadsAListOfFlatRows_AndPostsAListOfDeepRowsBackUnchanged()
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var editor = SiteSettingsEditor.Capture(services, await CreateEditorAsync());

        // Assert
        var section = Assert.Single(editor.Sections);
        var shown = SiteSettingsEditor.DescribeValues(section);

        Assert.Empty(editor.Unsupported);
        Assert.Equal(EditorFieldKind.ObjectList, Kind(section, nameof(PickupSettingsViewModel.Locations)));
        Assert.Equal(EditorFieldKind.Fixed, Kind(section, nameof(PickupSettingsViewModel.Templates)));
        Assert.Equal("Main store", shown["Locations"][0]["Name"].GetValue<string>());
        Assert.Equal("Mon", shown["Locations"][0]["Days"][0].GetValue<string>());
        Assert.False(shown.ContainsKey(nameof(PickupSettingsViewModel.Templates)));
    }

    [Fact]
    public async Task BuildFormValues_ReplacesTheRows_AndKeepsTheOtherFieldsAndTheDeepList()
    {
        // Arrange
        using var services = CreateServices();
        var editor = SiteSettingsEditor.Capture(services, await CreateEditorAsync());
        var changes = JsonNode.Parse($$"""
            {
              "{{Section}}": {
                "Locations": [
                  { "Name": "Warehouse", "Enabled": false, "Days": ["Sat"] }
                ]
              }
            }
            """).AsObject();

        // Act
        var errors = SiteSettingsEditor.ValidateChanges(editor, changes, out var normalized);
        var form = SiteSettingsEditor.BuildFormValues(editor, normalized);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("Warehouse", form[$"{Section}.Locations[0].Name"].ToString());
        Assert.Equal("false", form[$"{Section}.Locations[0].Enabled"].ToString());
        Assert.Equal("Sat", form[$"{Section}.Locations[0].Days[0]"].ToString());
        Assert.False(form.ContainsKey($"{Section}.Locations[1].Name"));
        Assert.Equal("Shop", form[$"{Section}.StoreName"].ToString());
        Assert.Equal("Order shipped", form[$"{Section}.Templates[0].Subject"].ToString());
        Assert.Equal("<p>Hi</p>", form[$"{Section}.Templates[0].Body.Html"].ToString());
    }

    [Fact]
    public async Task ValidateChanges_RefusesARowThatIsNotAnObject_AndAChangeToTheDeepList()
    {
        // Arrange
        using var services = CreateServices();
        var editor = SiteSettingsEditor.Capture(services, await CreateEditorAsync());
        var badRow = JsonNode.Parse($$"""{ "{{Section}}": { "Locations": [ "Warehouse" ] } }""").AsObject();
        var deep = JsonNode.Parse($$"""{ "{{Section}}": { "Templates": [] } }""").AsObject();

        // Act
        var rowErrors = SiteSettingsEditor.ValidateChanges(editor, badRow, out _);
        var deepErrors = SiteSettingsEditor.ValidateChanges(editor, deep, out _);

        // Assert
        Assert.Contains("must be an object of the row's fields", Assert.Single(rowErrors), StringComparison.Ordinal);
        Assert.Contains("cannot be changed here", Assert.Single(deepErrors), StringComparison.Ordinal);
    }

    private static ServiceProvider CreateServices()
        => new ServiceCollection()
            .AddMvcCore()
            .AddDataAnnotations()
            .Services
            .BuildServiceProvider();

    private static async Task<IShape> CreateEditorAsync()
    {
        var editorShape = new CompiledPickupSettingsShape
        {
            StoreName = "Shop",
            Locations =
            [
                new PickupLocationRow { Name = "Main store", Enabled = true, Days = ["Mon", "Tue"] },
                new PickupLocationRow { Name = "Outlet", Enabled = true, Days = [] },
            ],
            Templates = [new TemplateRow { Subject = "Order shipped", Body = new TemplateBody { Html = "<p>Hi</p>" } }],
        };
        editorShape.Metadata.Type = "PickupSettings_Edit";
        editorShape.Metadata.Prefix = Section;

        var zone = new Shape();
        await zone.AddAsync(editorShape, "1");

        var root = new ZoneHolding(() => ValueTask.FromResult<IShape>(new Shape()));
        root.Properties["Content"] = zone;

        return root;
    }

    private static EditorFieldKind Kind(EditorSection section, string fieldName)
        => Assert.Single(section.Fields, field => field.Name == fieldName).Kind;

    /// <summary>
    /// A settings editor with a list of flat rows and a list of rows that hold an object.
    /// </summary>
    public class PickupSettingsViewModel
    {
        public string StoreName { get; set; }

        public List<PickupLocationRow> Locations { get; set; } = [];

        public List<TemplateRow> Templates { get; set; } = [];
    }

    public sealed class PickupLocationRow
    {
        public string Name { get; set; }

        public bool Enabled { get; set; }

        public string[] Days { get; set; } = [];
    }

    public sealed class TemplateRow
    {
        public string Subject { get; set; }

        public TemplateBody Body { get; set; }
    }

    public sealed class TemplateBody
    {
        public string Html { get; set; }
    }

    /// <summary>
    /// A shape type as Orchard Core's shape source generator writes it.
    /// </summary>
    public sealed class CompiledPickupSettingsShape : PickupSettingsViewModel, IShape, IPositioned
    {
        private readonly List<IPositioned> _items = [];

        public ShapeMetadata Metadata { get; } = new();

        public string Id { get; set; }

        public string TagName { get; set; }

        public IList<string> Classes { get; } = [];

        public IDictionary<string, string> Attributes { get; } = new Dictionary<string, string>();

        public IDictionary<string, object> Properties { get; } = new Dictionary<string, object>();

        public IReadOnlyList<IPositioned> Items => _items;

        public string Position { get; set; }

        public ValueTask<IShape> AddAsync(object item, string position)
        {
            if (item is IPositioned positioned)
            {
                positioned.Position = position;
                _items.Add(positioned);
            }

            return ValueTask.FromResult<IShape>(this);
        }
    }
}
