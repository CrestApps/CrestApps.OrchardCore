using CrestApps.OrchardCore.AI.Agent.Editors;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.MailingLists.Mailchimp.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Zones;

namespace CrestApps.OrchardCore.Tests.MailingLists.AI;

/// <summary>
/// Since editor replay posts lists of flat rows (issue #1412, wave 1), the Mailing Lists settings page (its e-mail
/// templates are rows) and a Mailchimp list's card (its merge fields are rows) can be read and written from the chat:
/// nothing in them is refused, the option lists are left out, and the Mailchimp secret is named, never valued.
/// </summary>
public sealed class MailingListEditorReplayTests
{
    [Fact]
    public async Task TheMailingListsSettingsPage_CanBeWritten_WithItsTemplatesAsRows()
    {
        // Arrange
        using var services = CreateServices();
        var templates = new TemplatesShape
        {
            Layout = "{{ Content }}",
            Templates =
            [
                new TemplatedEmailTemplateEditorEntry { Kind = "mailing-list-confirm", Title = "Confirmation", IsEnabled = true, Subject = "Confirm", Body = "{{ Content }}" },
                new TemplatedEmailTemplateEditorEntry { Kind = "mailing-list-welcome", Title = "Welcome", Body = "{{ Content }}" },
            ],
        };
        templates.Metadata.Type = TemplatedEmailTemplatesEditor.TemplateShapeType;
        templates.Metadata.Prefix = "ISite.MailingListEmailSettings";

        var mailchimp = new MailchimpSettingsShape
        {
            SecretName = "Mailchimp.ApiKey",
            ServerPrefix = "us21",
            Secrets = [new SelectListItem("Mailchimp.ApiKey", "Mailchimp.ApiKey")],
        };
        mailchimp.Metadata.Type = "MailchimpSettings_Edit";
        mailchimp.Metadata.Prefix = "ISite.MailchimpSettings";

        // Act
        var editor = SiteSettingsEditor.Capture(services, await EditorAsync(templates, mailchimp));

        // Assert
        Assert.Empty(editor.Unsupported);

        var templateSection = editor.Sections.Single(section => section.Name == "ISite.MailingListEmailSettings");
        var rows = Assert.Single(templateSection.Fields, field => field.Name == nameof(TemplatedEmailTemplatesEditorViewModel.Templates));
        var mailchimpSection = editor.Sections.Single(section => section.Name == "ISite.MailchimpSettings");

        Assert.Equal(EditorFieldKind.ObjectList, rows.Kind);
        Assert.Contains(rows.Children, field => field.Name == nameof(TemplatedEmailTemplateEditorEntry.Subject));
        Assert.Equal(EditorFieldKind.Value, Assert.Single(mailchimpSection.Fields, field => field.Name == nameof(MailchimpSettingsViewModel.SecretName)).Kind);
        Assert.DoesNotContain(mailchimpSection.Fields, field => field.Name == nameof(MailchimpSettingsViewModel.Secrets) || field.Name == nameof(MailchimpSettingsViewModel.IsConfigured));
    }

    [Fact]
    public async Task AMailchimpListsCard_CanBeWritten_WithItsMergeFieldsAsRows_AndWithoutItsAudienceOptions()
    {
        // Arrange
        using var services = CreateServices();
        var card = new MailchimpListShape
        {
            Rendered = true,
            AudienceId = "aud123",
            Tags = "website",
            SendNameMergeFields = true,
            MergeFields = [new MailchimpMergeFieldViewModel { Field = "WelcomeCode", DisplayName = "Welcome code", Tag = "OFFER" }],
            Audiences = [new SelectListItem("Newsletter", "aud123")],
            ListId = "list-1",
        };
        card.Metadata.Type = "MailchimpMailingList_Edit";
        card.Metadata.Prefix = "Mailchimp";

        // Act
        var editor = EditorReplay.Capture(services, await EditorAsync(card), new EditorModel());

        // Assert
        Assert.Empty(editor.Unsupported);

        var section = Assert.Single(editor.Sections);
        var mergeFields = Assert.Single(section.Fields, field => field.Name == nameof(MailchimpMailingListViewModel.MergeFields));
        var shown = SiteSettingsEditor.DescribeValues(section);

        Assert.Equal(EditorFieldKind.ObjectList, mergeFields.Kind);
        Assert.Equal(["Field", "Tag"], mergeFields.Children.Select(field => field.Name).Order(StringComparer.Ordinal));
        Assert.Equal("OFFER", shown["MergeFields"][0]["Tag"].GetValue<string>());
        Assert.DoesNotContain(section.Fields, field => field.Name is nameof(MailchimpMailingListViewModel.Audiences) or nameof(MailchimpMailingListViewModel.ListId));
    }

    private static ServiceProvider CreateServices()
        => new ServiceCollection()
            .AddMvcCore()
            .AddDataAnnotations()
            .Services
            .BuildServiceProvider();

    private static async Task<IShape> EditorAsync(params IShape[] shapes)
    {
        var zone = new Shape();

        for (var i = 0; i < shapes.Length; i++)
        {
            await zone.AddAsync(shapes[i], (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        var root = new ZoneHolding(() => ValueTask.FromResult<IShape>(new Shape()));
        root.Properties["Content"] = zone;

        return root;
    }

    /// <summary>
    /// The e-mail templates card of the Mailing Lists settings, as Orchard Core's shape source generator writes its shape.
    /// </summary>
    public sealed class TemplatesShape : TemplatedEmailTemplatesEditorViewModel, IShape, IPositioned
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
            => ValueTask.FromResult<IShape>(this);
    }

    /// <summary>
    /// The Mailchimp card of the Mailing Lists settings.
    /// </summary>
    public sealed class MailchimpSettingsShape : MailchimpSettingsViewModel, IShape, IPositioned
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
            => ValueTask.FromResult<IShape>(this);
    }

    /// <summary>
    /// The Mailchimp card of the mailing list editor.
    /// </summary>
    public sealed class MailchimpListShape : MailchimpMailingListViewModel, IShape, IPositioned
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
            => ValueTask.FromResult<IShape>(this);
    }
}
