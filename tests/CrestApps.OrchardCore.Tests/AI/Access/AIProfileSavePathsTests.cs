using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Tests.Architecture;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Every place that saves an AI profile either checks what the save adds (tools, tool instances, agents, connections, a
/// post-session role) for the user who makes it, or is listed here with the reason it needs no check. A new save path
/// fails this test until it does one or the other, and the admin restore, the Profile Builder and the wizard are held to
/// checking before they save, so removing the call fails a test, not only the helper's own tests.
/// </summary>
public sealed partial class AIProfileSavePathsTests
{
    // Save paths that check the change, by the check they call.
    private static readonly Dictionary<string, string> _checked = new(StringComparer.Ordinal)
    {
        ["src/Modules/CrestApps.OrchardCore.AI/Controllers/AIProfileVersionsController.cs"] = "CheckRestoreAsync(",
        ["src/Modules/CrestApps.OrchardCore.AI.Chat.Interactions/Controllers/ProfileBuilderController.cs"] = "CheckCapabilitiesAsync(",
        ["src/Modules/CrestApps.OrchardCore.AI/Controllers/ProfileWizardController.cs"] = "CheckTemplateCapabilitiesAsync(",
        ["src/Modules/CrestApps.OrchardCore.AI/Endpoints/Api/AIProfilesApiEndpoints.cs"] = "CheckToolsAsync(",
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Profiles/RestoreAIProfileVersionTool.cs"] = "CheckCapabilityChangeAsync(",
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Profiles/SaveAIProfileTool.cs"] = "CheckCapabilityChangeAsync(",
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Profiles/SetAIProfileCapabilitiesTool.cs"] = "CheckCapabilityChangeAsync(",
    };

    // Save paths that need no check, with the reason.
    private static readonly Dictionary<string, string> _unchecked = new(StringComparer.Ordinal)
    {
        ["src/Core/CrestApps.OrchardCore.AI.Core/Conversations/AIProfileVersionCopies.cs"] = "a hidden copy of an old version for its chats, which takes the current rule and role and is never exposed",
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/AIProfileTemplateProfileFactory.cs"] = "its callers (the wizard and saveAIProfile's policy) check the profile before they create it",
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/LaterAgentsFeatureHandler.cs"] = "adds only the agents its template announced, to a profile that runs as the person in the chat, whom the agent's own rule still checks",
        ["src/Modules/CrestApps.OrchardCore.AI.Documents/Endpoints/AIProfileDocumentsApiEndpoints.cs"] = "changes only the profile's documents",
        ["src/Modules/CrestApps.OrchardCore.AI/Controllers/ProfilesController.cs"] = "the editor's display drivers check each capability they save",
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIProfileDocumentMigrations.cs"] = "an upgrade of stored data, with no caller",
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIProfileV1DocumentMigrations.cs"] = "an upgrade of stored data, with no caller",
        ["src/Modules/CrestApps.OrchardCore.AI/Recipes/AIProfileStep.cs"] = "recipes run only for a user with the admin-only import or recipe permission",
        ["src/Modules/CrestApps.OrchardCore.AI/Recipes/CreateAIProfileFromTemplateStep.cs"] = "recipes run only for a user with the admin-only import or recipe permission",
    };

    [Fact]
    public void EveryAIProfileSavePath_ChecksTheChange_OrIsListedWithAReason()
    {
        // Arrange
        var root = ProjectReferenceRulesTests.FindRepositoryRoot();
        var found = new List<string>();

        // Act
        foreach (var file in SourceTreeFiles.Enumerate(Path.Combine(root, "src"), "*.cs", directory => SourceTreeFiles.IsBuildOutputDirectory(directory) || Path.GetFileName(directory) == "node_modules"))
        {
            var text = File.ReadAllText(file);

            if (SavesAProfile(text))
            {
                found.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
            }
        }

        // Assert
        Assert.True(found.Count >= 10, $"Only {found.Count} AI profile save paths were found; the scan no longer matches the code.");

        var unlisted = found.Where(path => !_checked.ContainsKey(path) && !_unchecked.ContainsKey(path)).Order(StringComparer.Ordinal).ToList();
        Assert.True(unlisted.Count == 0, "These files save an AI profile without being listed. Check the change with AIProfileCapabilityAccess before saving, or list the file with the reason it needs no check:" + Environment.NewLine + string.Join(Environment.NewLine, unlisted));

        var unchecking = _checked.Where(pair => !CallsCheck(File.ReadAllText(Path.Combine(root, pair.Key)), pair.Value)).Select(pair => pair.Key).ToList();
        Assert.True(unchecking.Count == 0, "These save paths no longer call their capability check: " + string.Join(", ", unchecking));
    }

    /// <summary>
    /// Verifies that the admin restore, the Profile Builder and the wizard check before they save, and return without
    /// saving when the check refuses.
    /// </summary>
    [Theory]
    [InlineData("src/Modules/CrestApps.OrchardCore.AI/Controllers/AIProfileVersionsController.cs", "CheckRestoreAsync(HttpContext", "_profileManager.UpdateAsync(")]
    [InlineData("src/Modules/CrestApps.OrchardCore.AI.Chat.Interactions/Controllers/ProfileBuilderController.cs", "CheckCapabilitiesAsync(HttpContext", "_profileManager.CreateAsync(")]
    [InlineData("src/Modules/CrestApps.OrchardCore.AI.Chat.Interactions/Controllers/ProfileBuilderController.cs", "CheckCapabilitiesAsync(HttpContext", "_profileManager.UpdateAsync(")]
    [InlineData("src/Modules/CrestApps.OrchardCore.AI/Controllers/ProfileWizardController.cs", "CheckTemplateCapabilitiesAsync(HttpContext", "profileFactory.CreateAsync(")]
    public void TheAdminSavePaths_CheckBeforeTheySave_AndStopWhenRefused(string path, string check, string save)
    {
        // Arrange
        var text = File.ReadAllText(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), path));

        // Act
        var checkAt = text.IndexOf(check, StringComparison.Ordinal);
        var saveAt = text.IndexOf(save, checkAt < 0 ? 0 : checkAt, StringComparison.Ordinal);

        // Assert
        Assert.True(checkAt >= 0, $"{path} does not call {check}.");
        Assert.True(saveAt > checkAt, $"{path} does not save with {save} after {check}.");

        var between = text[checkAt..saveAt];
        Assert.True(RefusalReturns().IsMatch(between), $"{path} does not return when {check} refuses, before {save}.");
    }

    // The call itself, not the method's own definition or a comment that names it.
    private static bool CallsCheck(string text, string check)
        => Regex.IsMatch(text, @"(?m)^(?!\s*//).*\bawait\s+(?:[\w.]+\.)?" + Regex.Escape(check));

    private static bool SavesAProfile(string text)
    {
        foreach (Match match in ProfileManagerVariable().Matches(text))
        {
            if (Regex.IsMatch(text, @"\b" + Regex.Escape(match.Groups[1].Value) + @"\.(CreateAsync|UpdateAsync)\("))
            {
                return true;
            }
        }

        return text.Contains("AIProfileTemplateProfileFactory>()", StringComparison.Ordinal) && ProfileFactoryCreate().IsMatch(text);
    }

    [GeneratedRegex(@"IAIProfileManager\s+(\w+)")]
    private static partial Regex ProfileManagerVariable();

    [GeneratedRegex(@"\b(profileFactory|factory)\.CreateAsync\(")]
    private static partial Regex ProfileFactoryCreate();

    // A refusal either returns at once, or adds a model error to a page that returns before saving when it is invalid.
    // The messages hold format placeholders, so the block is matched by a bounded run of any text, not by braces.
    [GeneratedRegex(@"if\s*\((refusal|refusedTools)\s+is\s+not\s+null\)\s*\{(.{0,400}?\breturn\b|.{0,400}?AddModelError.{0,400}?if\s*\(!ModelState\.IsValid\)\s*\{.{0,400}?\breturn\b)", RegexOptions.Singleline)]
    private static partial Regex RefusalReturns();
}
