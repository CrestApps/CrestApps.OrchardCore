using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Editors;
using CrestApps.OrchardCore.AI.Agent.Settings;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Zones;

namespace CrestApps.OrchardCore.Tests.Agent.SiteAdministration;

/// <summary>
/// An editor field that holds a credential is found by its name: it is shown only as set or not set and is never
/// accepted in the chat. A text whose name ends with "Credential" is one, as the TURN credential of the Telnyx
/// settings is. A field that only has the word inside its name, as the "use default credentials" switch of the SMTP
/// settings has, stays a normal field (review of pull request 1334, L7).
/// </summary>
public sealed class EditorSecretFieldNameTests
{
    private const string Section = "ISite.TurnSettings";

    [Fact]
    public async Task Capture_WhenATextFieldNameEndsWithCredential_TreatsItAsASecret()
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var editor = SiteSettingsEditor.Capture(services, await CreateEditorAsync());

        // Assert
        var section = Assert.Single(editor.Sections);

        Assert.Equal(EditorFieldKind.Secret, GetKind(section, nameof(TurnSettingsViewModel.TurnCredential)));
        Assert.Equal(EditorFieldKind.Value, GetKind(section, nameof(TurnSettingsViewModel.TurnUsername)));
        Assert.Equal(EditorFieldKind.Value, GetKind(section, nameof(TurnSettingsViewModel.CredentialType)));
        Assert.Equal(EditorFieldKind.Value, GetKind(section, nameof(TurnSettingsViewModel.UseDefaultCredentials)));
        Assert.Empty(editor.Unsupported);
    }

    [Fact]
    public async Task ValidateChanges_WhenACredentialIsSent_RefusesItAndStillTakesTheOtherFields()
    {
        // Arrange
        using var services = CreateServices();

        var editor = SiteSettingsEditor.Capture(services, await CreateEditorAsync());
        var credentialChange = JsonNode.Parse($$"""{ "{{Section}}": { "TurnCredential": "typed-in-the-chat" } }""").AsObject();
        var otherChanges = JsonNode.Parse($$"""{ "{{Section}}": { "CredentialType": "ShortTerm", "UseDefaultCredentials": false } }""").AsObject();

        // Act
        var credentialErrors = SiteSettingsEditor.ValidateChanges(editor, credentialChange, out _);
        var otherErrors = SiteSettingsEditor.ValidateChanges(editor, otherChanges, out var normalized);

        // Assert
        Assert.Contains("is a secret", Assert.Single(credentialErrors), StringComparison.Ordinal);
        Assert.Empty(otherErrors);
        Assert.Equal("ShortTerm", normalized[Section][nameof(TurnSettingsViewModel.CredentialType)].GetValue<string>());
        Assert.False(normalized[Section][nameof(TurnSettingsViewModel.UseDefaultCredentials)].GetValue<bool>());
    }

    [Fact]
    public async Task Capture_WhenATextIsMarkedSensitive_TreatsItAsASecret_AndRefusesItInTheChat()
    {
        // Arrange: bank-transfer instructions hold the store's bank account, though no part of their name says so.
        using var services = CreateServices();

        var editor = SiteSettingsEditor.Capture(services, await CreateEditorAsync());
        var change = JsonNode.Parse($$"""{ "{{Section}}": { "Instructions": "IBAN typed in the chat" } }""").AsObject();

        // Act
        var errors = SiteSettingsEditor.ValidateChanges(editor, change, out _);

        // Assert
        Assert.Equal(EditorFieldKind.Secret, GetKind(Assert.Single(editor.Sections), nameof(TurnSettingsViewModel.Instructions)));
        Assert.Contains("is a secret", Assert.Single(errors), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Capture_WhenATextFieldNameHoldsSigningKey_TreatsItAsASecret()
    {
        // Arrange: the Mailgun signing key of the inbound e-mail settings has no other secret word in its name.
        using var services = CreateServices();

        var editor = SiteSettingsEditor.Capture(services, await CreateEditorAsync());
        var change = JsonNode.Parse($$"""{ "{{Section}}": { "MailgunSigningKey": "key-typed-in-the-chat" } }""").AsObject();

        // Act
        var errors = SiteSettingsEditor.ValidateChanges(editor, change, out _);

        // Assert
        Assert.Equal(EditorFieldKind.Secret, GetKind(Assert.Single(editor.Sections), nameof(TurnSettingsViewModel.MailgunSigningKey)));
        Assert.Contains("is a secret", Assert.Single(errors), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Capture_WhenASwitchIsMarkedSensitive_NeitherShowsNorTakesIt()
    {
        // Arrange: a switch that renews the webhook key breaks every provider's webhook, so the chat never sets it.
        using var services = CreateServices();

        var editor = SiteSettingsEditor.Capture(services, await CreateEditorAsync());
        var section = Assert.Single(editor.Sections);
        var change = JsonNode.Parse($$"""{ "{{Section}}": { "RegenerateWebhookKey": true } }""").AsObject();

        // Act
        var errors = SiteSettingsEditor.ValidateChanges(editor, change, out _);
        var shown = SiteSettingsEditor.DescribeValues(section);

        // Assert
        Assert.Equal(EditorFieldKind.Fixed, GetKind(section, nameof(TurnSettingsViewModel.RegenerateWebhookKey)));
        Assert.False(shown.ContainsKey(nameof(TurnSettingsViewModel.RegenerateWebhookKey)));
        Assert.Contains("cannot be changed here", Assert.Single(errors), StringComparison.Ordinal);
    }

    private static ServiceProvider CreateServices()
    {
        return new ServiceCollection()
            .AddMvcCore()
            .AddDataAnnotations()
            .Services
            .BuildServiceProvider();
    }

    private static async Task<IShape> CreateEditorAsync()
    {
        var editorShape = new CompiledTurnSettingsShape
        {
            TurnUsername = "turn-user",
            TurnCredential = "turn-credential",
            CredentialType = "LongTerm",
            UseDefaultCredentials = true,
            Instructions = "Pay to our bank account 12345678.",
            MailgunSigningKey = "stored-signing-key",
        };
        editorShape.Metadata.Type = "TurnSettings_Edit";
        editorShape.Metadata.Prefix = Section;

        var zone = new Shape();
        await zone.AddAsync(editorShape, "1");

        var root = new ZoneHolding(() => ValueTask.FromResult<IShape>(new Shape()));
        root.Properties["Content"] = zone;

        return root;
    }

    private static EditorFieldKind GetKind(EditorSection section, string fieldName)
        => Assert.Single(section.Fields, field => field.Name == fieldName).Kind;

    /// <summary>
    /// The editor view model of a settings page with a credential, as the TURN fields of a telephony provider are, and
    /// two fields that only have the word in their name. It is public, as Orchard Core builds a shape type of each
    /// editor view model.
    /// </summary>
    public class TurnSettingsViewModel
    {
        public string TurnUsername { get; set; }

        public string TurnCredential { get; set; }

        public string CredentialType { get; set; }

        public bool UseDefaultCredentials { get; set; }

        [SensitiveValue]
        public string Instructions { get; set; }

        public string MailgunSigningKey { get; set; }

        [SensitiveValue]
        public bool RegenerateWebhookKey { get; set; }
    }

    /// <summary>
    /// A shape type as Orchard Core's shape source generator writes it: sealed, derived from the view model, with
    /// <see cref="IShape"/> added.
    /// </summary>
    public sealed class CompiledTurnSettingsShape : TurnSettingsViewModel, IShape, IPositioned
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
