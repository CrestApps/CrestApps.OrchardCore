using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Recipes;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Tests.TenantHierarchy.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// The record a child tenant belongs to is named only to users who may see it, and a user can only link to a record they
/// may see.
/// </summary>
public sealed class ChildTenantOwnerTests
{
    private static readonly ClaimsPrincipal _user = new(new ClaimsIdentity("test"));
    private static readonly RecordRef _seen = new("Contract", "seen");
    private static readonly RecordRef _hidden = new("Contract", "hidden");
    private static readonly RecordRef _unknownKind = new("Boat", "b1");

    [Fact]
    public async Task Describe_NamesOnlyTheRecordsTheUserMaySee()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        await using var services = harness.Build();
        var gone = new RecordRef("Contract", "gone");

        // Act
        var owners = await Owners(services).DescribeAsync([_seen, _hidden, _unknownKind, gone, default, _seen], _user, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(4, owners.Count);
        Assert.True(owners[_seen].IsVisible);
        Assert.Equal("Contract one", owners[_seen].Title);
        Assert.Equal("Contract", owners[_seen].KindName);
        Assert.Equal("/Admin/contracts/seen", owners[_seen].Url);
        Assert.All([_hidden, _unknownKind, gone], record =>
        {
            Assert.False(owners[record].IsVisible);
            Assert.Null(owners[record].Title);
            Assert.Null(owners[record].Url);
        });
    }

    [Fact]
    public async Task ReadChoice_KeepsChangesAndClearsTheOwner()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        await using var services = harness.Build();
        var owners = Owners(services);
        var values = new Dictionary<string, string> { ["Contract"] = "contract:seen" };

        // Act
        var kept = await owners.ReadChoiceAsync(null, values, _hidden, _user, TestContext.Current.CancellationToken);
        var current = await owners.ReadChoiceAsync(ChildTenantOwnerService.CurrentOwner, values, _hidden, _user, TestContext.Current.CancellationToken);
        var cleared = await owners.ReadChoiceAsync(ChildTenantOwnerService.NoOwner, values, _hidden, _user, TestContext.Current.CancellationToken);
        var changed = await owners.ReadChoiceAsync("Contract", values, _hidden, _user, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(_hidden, kept.Owner);
        Assert.Equal(_hidden, current.Owner);
        Assert.True(cleared.Owner.IsEmpty);
        Assert.Equal(_seen, changed.Owner);
        Assert.All(new[] { kept, current, cleared, changed }, choice => Assert.Null(choice.Error));
    }

    [Theory]
    [InlineData("Contract", "Contract:hidden")]
    [InlineData("Contract", "Contract:gone")]
    [InlineData("Contract", "Boat:b1")]
    [InlineData("Contract", "")]
    [InlineData("Boat", "Boat:b1")]
    public async Task ReadChoice_OfARecordTheUserCannotPick_IsRefused(string kind, string value)
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        await using var services = harness.Build();

        // Act
        var (_, error) = await Owners(services).ReadChoiceAsync(kind, new Dictionary<string, string> { [kind] = value }, default, _user, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public async Task Validate_AcceptsAKindNoModuleRegisters_ButNotAnOverlongOne()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        await using var services = harness.Build();
        var owners = Owners(services);

        // Act
        var unknown = await owners.ValidateAsync(_unknownKind, TestContext.Current.CancellationToken);
        var longId = await owners.ValidateAsync(new RecordRef("Boat", new string('x', ChildTenantOwnerLimits.IdLength + 1)), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(unknown);
        Assert.NotNull(longId);
    }

    [Fact]
    public void TheRecipeStep_ReadsWhatTheDeploymentStepWrites()
    {
        // Arrange
        var entry = new ChildTenantEntry { EntryId = "entry-north", Slug = "north", Owner = _seen, CreationKey = "workflow:w1:a1:north" };

        // Act
        var json = ChildOwnersStep.Export(entry).ToJsonString();
        var request = ChildOwnersStep.Read(JsonNode.Parse(json).AsObject());
        var cleared = ChildOwnersStep.Read(JsonNode.Parse("""{ "ChildSlug": "north", "Owner": "" }""").AsObject());
        var unreadable = ChildOwnersStep.Read(JsonNode.Parse("""{ "ChildSlug": "north" }""").AsObject());

        // Assert
        Assert.DoesNotContain("workflow:", json, StringComparison.Ordinal);
        Assert.Equal(new ChildOwnerRequest("entry-north", "north", "Contract:seen"), request);
        Assert.Equal(new ChildOwnerRequest(null, "north", null), cleared);
        Assert.Null(unreadable);
    }

    [Theory]
    [InlineData("Server=db;Database=north;User ID=north_user;Password=hunter2;")]
    [InlineData("postgres://north_user:hunter2@db/north")]
    public void ASetupError_LosesTheConnectionStringAndThePasswords(string connectionString)
    {
        // Arrange
        var message = $"Login failed with '{connectionString}'. The user bootstrap-secret was not saved.";

        // Act
        var redacted = SecretRedactor.Redact(message, connectionString, "bootstrap-secret");

        // Assert
        Assert.DoesNotContain("hunter2", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("bootstrap-secret", redacted, StringComparison.Ordinal);
        Assert.StartsWith("Login failed with '", redacted, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Server=db;UserID=north_user;Password=\"hun\"\"ter2\";", "Rejected hun\"ter2 and hun\"\"ter2.")]
    [InlineData("Server=db;User Name=north_user;Password=hun ter+2;", "Rejected hun%20ter%2B2 and hun+ter%2B2.")]
    [InlineData("postgres://north_user:hun%2Fter2@db/north?sslmode=require", "Rejected hun/ter2 and hun%2Fter2.")]
    [InlineData("postgres://db/north?user=north_user&password=hunter2", "Rejected hunter2.")]
    [InlineData("Server=db;Password=ab1;", "Rejected Password=ab1;Server=db.")]
    [InlineData(null, "Rejected Pwd='ab1' and mysql://north_user:ab1@db/north.")]
    public void ASetupError_LosesASecretHoweverItIsWritten(string connectionString, string message)
    {
        // Act
        var redacted = SecretRedactor.Redact($"{message} The user north_user=x", connectionString);

        // Assert
        Assert.DoesNotContain("ter2", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("ter%2B2", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("ab1", redacted, StringComparison.Ordinal);
        Assert.StartsWith("Rejected ", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void ADescribedException_NamesItsTypesAndLosesTheirSecrets()
    {
        // Arrange
        var exception = new InvalidOperationException("Outer Password=hunter2", new TimeoutException("Inner hunter2"));

        // Act
        var description = SecretRedactor.Describe(exception, "Server=db;Password=hunter2;");

        // Assert
        Assert.DoesNotContain("hunter2", description, StringComparison.Ordinal);
        Assert.Contains(typeof(InvalidOperationException).FullName, description, StringComparison.Ordinal);
        Assert.Contains(typeof(TimeoutException).FullName, description, StringComparison.Ordinal);
    }

    [Fact]
    public void ASetupError_LosesThePasswordOnItsOwn()
    {
        // Act
        var redacted = SecretRedactor.Redact("Bad password hunter2 for north_user.", "Server=db;User ID=north_user;Password=hunter2;");

        // Assert
        Assert.Equal("Bad password *** for ***.", redacted);
        Assert.Null(SecretRedactor.Redact(null, "Server=db"));
        Assert.Equal("Fine.", SecretRedactor.Redact("Fine.", null));
    }

    private static ChildTenantOwnerService Owners(IServiceProvider services)
        => services.GetRequiredService<ChildTenantOwnerService>();

    private static async Task<ParentToolHarness> CreateHarnessAsync()
    {
        var harness = await ParentToolHarness.CreateAsync();
        var source = new TestRecordSource("Contract", ("seen", "Contract one"), ("hidden", "Contract two"));
        source.Hidden.Add("hidden");
        harness.RecordSources.Add(source);

        return harness;
    }
}
