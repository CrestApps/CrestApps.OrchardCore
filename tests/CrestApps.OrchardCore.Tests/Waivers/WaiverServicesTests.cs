using System.Text.Json;
using CrestApps.Core.Handlers;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.MailingLists;
using CrestApps.OrchardCore.Waivers;
using CrestApps.OrchardCore.Waivers.Core.Indexes;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Deployments;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Recipes;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.Deployment;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.Waivers;

/// <summary>
/// The waiver services end to end on a real store: documents are checked and their text sanitized; a person signs for
/// themself, or a guardian signs for someone in their care, who becomes a dependent only that guardian may sign for;
/// and the compliance service gates on what is signed, until a new version, the re-sign interval or a withdrawal asks
/// for a new signature.
/// </summary>
public sealed class WaiverServicesTests
{
    private const string Guardian = "guardian";
    private const string Stranger = "stranger";

    // A one-pixel PNG.
    private const string Drawing = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    [Fact]
    public async Task ADocument_NeedsANameAWayToSignAValidSeasonAndText_AndItsTextIsSanitized()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        await kit.CreateDocumentAsync("Liability waiver");

        // Act
        var errors = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<WaiverDocument>>();
            var document = await manager.NewAsync();

            document.Name = "Liability waiver";
            document.SignatureMethods = WaiverSignatureMethods.None;
            document.ResignInterval = new WaiverResignInterval { Kind = WaiverResignIntervalKind.Season, SeasonStartMonth = 2, SeasonStartDay = 30 };

            return (await manager.ValidateAsync(document)).Errors.Select(error => error.MemberNames.First()).ToList();
        }, commit: false);

        var stored = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<WaiverDocument>>();

            return (await manager.GetAllAsync()).Single();
        }, commit: false);

        // Assert
        Assert.Equal([nameof(WaiverDocument.Name), nameof(WaiverDocument.SignatureMethods), nameof(WaiverDocument.ResignInterval), nameof(WaiverDocument.Versions)], errors);
        Assert.DoesNotContain("<script", stored.GetCurrentVersion().Body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("I agree", stored.GetCurrentVersion().Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGuardian_SignsForSomeoneNewInTheirCare_WhoOnlyThatGuardianMaySignFor()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var document = await kit.CreateDocumentAsync("Media consent", onBehalf: true);

        // Act
        var result = await kit.SignAsync(document, new PartyRef(WaiversConstants.DependentPartyKind, null), "Sam Doe", WaiverSignerRelationship.Parent);
        var child = result.Signature.SignedFor;

        var (guardianMay, strangerMay, dependents, members, met) = await kit.Harness.RunAsync(async services =>
        {
            var signatures = services.GetRequiredService<IWaiverSignatureService>();
            var membership = services.GetRequiredService<IPartyMembershipService>();
            var compliance = services.GetRequiredService<IWaiverComplianceService>();

            return (
                await signatures.CanSignForAsync(Guardian, child),
                await signatures.CanSignForAsync(Stranger, child),
                await signatures.GetDependentsAsync(Guardian),
                await membership.GetMemberUserIdsAsync(child),
                await compliance.HasSignedAsync(child, [document.ItemId]));
        }, commit: false);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(error => error.ErrorMessage)));
        Assert.Equal(WaiversConstants.DependentPartyKind, child.Kind);
        Assert.False(string.IsNullOrEmpty(child.Id));
        Assert.Equal("Sam Doe", result.Signature.SignedForName);
        Assert.Equal("Jane Doe", result.Signature.SignerName);
        Assert.Equal(WaiverSignerRelationship.Parent, result.Signature.Relationship);
        Assert.True(guardianMay);
        Assert.False(strangerMay);
        Assert.Equal([new PartyOption(child.Id, "Sam Doe")], dependents);
        Assert.Equal([Guardian], members);
        Assert.True(met);
    }

    [Fact]
    public async Task SigningOnBehalf_IsRefused_WhenTheDocumentIsSignedByEachPersonThemself()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var document = await kit.CreateDocumentAsync("Code of conduct", onBehalf: false);

        // Act
        var result = await kit.SignAsync(document, new PartyRef(WaiversConstants.DependentPartyKind, null), "Sam Doe", WaiverSignerRelationship.Parent);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.MemberNames.Contains(nameof(WaiverSignRequest.SignedFor)));
    }

    [Fact]
    public async Task ADocumentAskedForOnlyWhereNeeded_IsSignedWithATick_AndNobodyElseIsAskedForIt()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var document = await kit.CreateDocumentAsync("Terms of service", configure: terms =>
        {
            terms.SignatureMethods = WaiverSignatureMethods.Click;
            terms.AskOnlyWhereNeeded = true;
        });
        var me = new PartyRef(PartyKinds.User, Guardian);

        // Act
        var typed = await kit.SignAsync(document, default);
        var everything = await kit.CheckAsync(me);
        var named = await kit.CheckAsync(me, document.ItemId);
        var ticked = await kit.SignAsync(document, default, configure: request => request.Method = WaiverSignatureMethods.Click);

        // Assert
        Assert.Contains(typed.Errors, error => error.MemberNames.Contains(nameof(WaiverSignRequest.Method)));
        Assert.Empty(everything.Standings);
        Assert.False(named.IsMet);
        Assert.Equal((WaiverSignatureMethods.Click, AssentMethod.Click, null, null), (ticked.Signature.Method, ticked.Signature.Evidence.Method, ticked.Signature.TypedSignature, ticked.Signature.DrawnSignature));
        Assert.True((await kit.CheckAsync(me, document.ItemId)).IsMet);
    }

    [Fact]
    public async Task ASignature_IsRefused_ForAStaleVersion_AMismatchedTypedName_OrADrawingThatIsNotAPicture()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var document = await kit.CreateDocumentAsync("Liability waiver");

        // Act
        var stale = await kit.SignAsync(document, default, configure: request => request.VersionNumber = 7);
        var mismatched = await kit.SignAsync(document, default, configure: request => request.TypedSignature = "Someone Else");
        var notAPicture = await kit.SignAsync(document, default, configure: request =>
        {
            request.Method = WaiverSignatureMethods.Drawn;
            request.DrawnSignature = "data:image/png;base64,PHN2Zz48L3N2Zz4=";
        });
        var drawn = await kit.SignAsync(document, default, configure: request =>
        {
            request.Method = WaiverSignatureMethods.Drawn;
            request.DrawnSignature = Drawing;
        });

        // Assert
        Assert.Contains(stale.Errors, error => error.MemberNames.Contains(nameof(WaiverSignRequest.VersionNumber)));
        Assert.Contains(mismatched.Errors, error => error.MemberNames.Contains(nameof(WaiverSignRequest.TypedSignature)));
        Assert.Contains(notAPicture.Errors, error => error.MemberNames.Contains(nameof(WaiverSignRequest.DrawnSignature)));
        Assert.True(drawn.Succeeded);
        Assert.Equal(new PartyRef(PartyKinds.User, Guardian), drawn.Signature.SignedFor);
        Assert.Equal(WaiverSignerRelationship.Self, drawn.Signature.Relationship);
    }

    [Fact]
    public async Task ASignature_KeepsItsEvidence_WhenSignedInTheSite()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var document = await kit.CreateDocumentAsync("Liability waiver");

        // Act
        var signed = await kit.SignAsync(document, default, configure: request =>
        {
            request.RemoteAddress = "203.0.113.7";
            request.UserAgent = "Browser";
        });

        // Assert
        var evidence = signed.Signature.Evidence;
        Assert.True(signed.Succeeded, string.Join(" ", signed.Errors.Select(error => error.ErrorMessage)));
        Assert.Equal((AssentMethod.Typed, "jane doe", Guardian, "Browser"), (evidence.Method, evidence.TypedName, evidence.SignerUserId, evidence.UserAgent));
        Assert.Equal(AssentHashing.Sha256(document.GetCurrentVersion().Body), evidence.DocumentSha256);
        Assert.Equal("I have read the text above and I agree to it.", evidence.ConsentText);
        Assert.NotNull(evidence.Address);
    }

    [Fact]
    public async Task ASignatureThroughASigningLink_NeedsNoAccount_ButNeedsThePersonItIsFor()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var document = await kit.CreateDocumentAsync("Liability waiver");
        var evidence = new AssentEvidence
        {
            Method = AssentMethod.Drawn,
            SignerName = "Casey Customer",
            DrawnImage = Drawing,
            DocumentSha256 = AssentHashing.Sha256(document.GetCurrentVersion().Body),
            SignatureRequestId = "request1",
        };

        // Act
        var nobody = await kit.SignAsync(document, default, configure: request =>
        {
            request.SignerUserId = null;
            request.Evidence = evidence;
        });
        var signed = await kit.SignAsync(document, new PartyRef(PartyKinds.Customer, "c1"), "Casey Customer", configure: request =>
        {
            request.SignerUserId = null;
            request.SignerName = "Casey Customer";
            request.TypedSignature = null;
            request.Evidence = evidence;
        });

        // Assert
        Assert.Contains(nobody.Errors, error => error.MemberNames.Contains(nameof(WaiverSignRequest.SignedFor)));
        Assert.True(signed.Succeeded, string.Join(" ", signed.Errors.Select(error => error.ErrorMessage)));
        Assert.Equal((WaiverSignatureMethods.Drawn, Drawing, null), (signed.Signature.Method, signed.Signature.DrawnSignature, signed.Signature.SignerUserId));
        Assert.Equal("request1", signed.Signature.Evidence.SignatureRequestId);
        Assert.True(await kit.HasSignedAsync(new PartyRef(PartyKinds.Customer, "c1"), document.ItemId));
    }

    [Fact]
    public async Task TheGate_OpensOnceSigned_AndClosesForANewVersionThatAsksAgain_TheIntervalPassing_OrAWithdrawal()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var waiver = await kit.CreateDocumentAsync("Liability waiver", interval: new WaiverResignInterval { Kind = WaiverResignIntervalKind.Months, Value = 12 });
        var conduct = await kit.CreateDocumentAsync("Code of conduct");
        var me = new PartyRef(PartyKinds.User, Guardian);

        // Act
        var beforeSigning = await kit.HasSignedAsync(me);
        await kit.SignAsync(waiver, default);
        var withOneSigned = await kit.CheckAsync(me);
        var conductSigned = await kit.SignAsync(conduct, default);
        var withBothSigned = await kit.HasSignedAsync(me);
        var onlyTheWaiver = await kit.HasSignedAsync(me, waiver.ItemId);

        await kit.PublishAsync(conduct.ItemId, "<p>Be kind, always.</p>", requiresResign: false);
        var afterASmallChange = await kit.HasSignedAsync(me, conduct.ItemId);

        await kit.PublishAsync(conduct.ItemId, "<p>New rules.</p>", requiresResign: true);
        var afterNewRules = await kit.CheckAsync(me, conduct.ItemId);

        kit.Now = kit.Now.AddMonths(13);
        var afterAYear = await kit.CheckAsync(me, waiver.ItemId);

        kit.Now = kit.Now.AddMonths(-13);
        await kit.Harness.RunAsync(services => services.GetRequiredService<IWaiverSignatureService>().WithdrawAsync(conductSigned.Signature.ItemId, "admin", "Taken back"));
        var conductStanding = await kit.CheckAsync(me, conduct.ItemId);

        // Assert
        Assert.False(beforeSigning);
        Assert.False(withOneSigned.IsMet);
        Assert.Equal(["Code of conduct"], withOneSigned.Outstanding.Select(standing => standing.Document.Name));
        Assert.True(withBothSigned);
        Assert.True(onlyTheWaiver);
        Assert.True(afterASmallChange);
        Assert.Equal(WaiverSignAgainReason.NewVersion, afterNewRules.Standings[0].SignAgainReason);
        Assert.Equal(WaiverSignAgainReason.IntervalPassed, afterAYear.Standings[0].SignAgainReason);
        Assert.Equal(WaiverStandingState.NotSigned, conductStanding.Standings[0].State);
    }

    [Fact]
    public async Task ARetiredDocument_IsNeverNeeded()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var document = await kit.CreateDocumentAsync("Old waiver");
        var me = new PartyRef(PartyKinds.User, Guardian);

        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<WaiverDocument>>();
            var stored = await manager.FindByIdAsync(document.ItemId);
            stored.IsActive = false;
            await manager.UpdateAsync(stored);
        });

        // Act
        var everything = await kit.CheckAsync(me);
        var askedFor = await kit.CheckAsync(me, document.ItemId);

        // Assert
        Assert.True(everything.IsMet);
        Assert.Empty(askedFor.Standings);
    }

    [Fact]
    public async Task APersonalDataErasure_KeepsThatADocumentWasSigned_ButRemovesTheSignersNameAndSignature()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var document = await kit.CreateDocumentAsync("Media consent", onBehalf: true);
        await kit.SignAsync(document, new PartyRef(WaiversConstants.DependentPartyKind, null), "Sam Doe", WaiverSignerRelationship.Parent);

        // Act
        var exported = await kit.Harness.RunAsync(async services =>
        {
            var export = new PersonalDataExport();
            await services.GetRequiredService<IEnumerable<IPersonalDataContributor>>().OfType<WaiverPersonalDataContributor>().Single()
                .ExportAsync(new PersonalDataExportContext(new PersonalDataSubject(Guardian), export));

            return export.Records;
        }, commit: false);

        await kit.Harness.RunAsync(services => services.GetRequiredService<IEnumerable<IPersonalDataContributor>>().OfType<WaiverPersonalDataContributor>().Single()
            .AnonymizeAsync(new PersonalDataAnonymizeContext(new PersonalDataSubject(Guardian), "[erased]", new PersonalDataAnonymizeResult())));

        var stored = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<ICatalogManager<WaiverSignature>>().GetAllAsync()).Single(), commit: false);

        // Assert
        var fields = Assert.Single(exported).Fields;
        Assert.Contains(nameof(AssentEvidence.UserAgent), fields.Keys);
        Assert.Contains(nameof(AssentEvidence.Address), fields.Keys);
        Assert.Contains(nameof(WaiverSignature.DrawnSignature), fields.Keys);
        Assert.Null(stored.SignerUserId);
        Assert.Null(stored.TypedSignature);
        Assert.NotEqual("Jane Doe", stored.SignerName);
        Assert.Equal("Sam Doe", stored.SignedForName);
        Assert.Equal(document.ItemId, stored.DocumentId);
        Assert.Equal((stored.SignerName, null, null, null), (stored.Evidence.SignerName, stored.Evidence.TypedName, stored.Evidence.SignerUserId, stored.Evidence.UserAgent));
        Assert.Equal(AssentHashing.Sha256(document.GetCurrentVersion().Body), stored.Evidence.DocumentSha256);
    }

    [Theory]
    [InlineData(WaiverSignerRelationship.Self, true)]
    [InlineData(WaiverSignerRelationship.Parent, false)]
    public async Task AnErasure_RemovesTheSigner_OfAWaiverAUserSignedForThemselfThroughALink_WithoutBeingSignedIn(WaiverSignerRelationship relationship, bool isTheirs)
    {
        // Arrange: no user was signed in, so the signature says only whom it is for.
        await using var kit = await Kit.CreateAsync();
        var document = await kit.CreateDocumentAsync("Liability waiver", onBehalf: true);
        var signed = await kit.SignAsync(document, new PartyRef(PartyKinds.User, Guardian), "Jane Doe");
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<WaiverSignature>>();
            var signature = await manager.FindByIdAsync(signed.Signature.ItemId);
            signature.SignerUserId = null;
            signature.Relationship = relationship;
            signature.SignerName = "Jane Doe";
            signature.TypedSignature = "Jane Doe";
            signature.DrawnSignature = "data:image/png;base64,AAAA";
            await manager.UpdateAsync(signature);
        });

        // Act
        var exported = await kit.Harness.RunAsync(async services =>
        {
            var export = new PersonalDataExport();
            await services.GetRequiredService<IEnumerable<IPersonalDataContributor>>().OfType<WaiverPersonalDataContributor>().Single()
                .ExportAsync(new PersonalDataExportContext(new PersonalDataSubject(Guardian), export));

            return export.Records;
        }, commit: false);
        await kit.Harness.RunAsync(services => services.GetRequiredService<IEnumerable<IPersonalDataContributor>>().OfType<WaiverPersonalDataContributor>().Single()
            .AnonymizeAsync(new PersonalDataAnonymizeContext(new PersonalDataSubject(Guardian), "[erased]", new PersonalDataAnonymizeResult())));
        var stored = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<ICatalogManager<WaiverSignature>>().GetAllAsync()).Single(), commit: false);

        // Assert: another person who signed for the user keeps their name.
        Assert.Equal(isTheirs, Assert.Single(exported).Fields.ContainsKey(nameof(WaiverSignature.DrawnSignature)));
        Assert.Equal(
            isTheirs ? ("[erased]", null, null) : ("Jane Doe", "Jane Doe", "data:image/png;base64,AAAA"),
            (stored.SignerName, stored.TypedSignature, stored.DrawnSignature));
        Assert.Equal("[erased]", stored.SignedForName);
    }

    [Fact]
    public async Task TheSchemaOfTheSignaturesStep_AcceptsWhatTheSiteExports()
    {
        // Arrange: a signature with evidence and an address, exported by the deployment step.
        await using var kit = await Kit.CreateAsync();
        var document = await kit.CreateDocumentAsync("Liability waiver");
        var signed = await kit.SignAsync(document, new PartyRef(PartyKinds.User, Guardian), "Jane Doe", configure: request =>
        {
            request.RemoteAddress = "203.0.113.7";
            request.UserAgent = "Browser/1.0";
        });
        var plan = new DeploymentPlanResult(Mock.Of<IFileBuilder>(), new RecipeDescriptor());

        await kit.Harness.RunAsync(
            services => new WaiverSignaturesDeploymentSource(services.GetRequiredService<ICatalogManager<WaiverSignature>>()).ProcessDeploymentStepAsync(new WaiverSignaturesDeploymentStep(), plan),
            commit: false);
        var schema = await new WaiverSignaturesRecipeStepSchema().GetSchemaAsync(TestContext.Current.CancellationToken);

        // Act
        var step = Assert.Single(plan.Steps);
        var result = schema.Evaluate(JsonSerializer.SerializeToElement(step), new Json.Schema.EvaluationOptions { OutputFormat = Json.Schema.OutputFormat.List });

        // Assert
        Assert.True(signed.Succeeded);
        Assert.False(string.IsNullOrEmpty(step[WaiverSignaturesRecipeStep.EntriesName]?[0]?["Evidence"]?["Address"]?["Value"]?.GetValue<string>()), "The export has no address, so this proves nothing.");
        Assert.True(result.IsValid, step.ToJsonString() + Environment.NewLine + JsonSerializer.Serialize(result));
    }

    private sealed class Kit : IAsyncDisposable
    {
        public CalendarTestHarness Harness { get; private set; }

        public DateTime Now { get; set; } = new(2026, 11, 2, 17, 0, 0, DateTimeKind.Utc);

        public static async Task<Kit> CreateAsync()
        {
            var kit = new Kit();
            var clock = new Mock<IClock>();
            clock.SetupGet(value => value.UtcNow).Returns(() => kit.Now);

            kit.Harness = await CalendarTestHarness.CreateAsync(
                services =>
                {
                    services.RemoveAll<IClock>();
                    services.AddSingleton(clock.Object);
                    services.AddSingleton<IHtmlSanitizerService, HtmlSanitizerService>();
                    services.AddWaiversCore();

                    // The site's key for hashed addresses is in the tenant's database, which this harness has none of.
                    services.Replace(ServiceDescriptor.Singleton<IRemoteAddressProtector>(ConsentAddressesDoubles.Protector()));
                    services.AddScoped<ICatalogEntryHandler<WaiverDocument>, WaiverDocumentHandler>();
                    services.AddScoped<ICatalogEntryHandler<WaiverSignature>, WaiverSignatureHandler>();
                },
                WaiversIndexSchema.CreateAsync,
                [new WaiverDocumentIndexProvider(), new WaiverSignatureIndexProvider()],
                [WaiversConstants.CollectionName]);

            return kit;
        }

        public Task<WaiverDocument> CreateDocumentAsync(string name, bool onBehalf = false, WaiverResignInterval interval = null, Action<WaiverDocument> configure = null)
            => Harness.RunAsync(async services =>
            {
                var manager = services.GetRequiredService<ICatalogManager<WaiverDocument>>();
                var document = await manager.NewAsync();

                document.Name = name;
                document.AllowSigningOnBehalf = onBehalf;
                document.ResignInterval = interval ?? new WaiverResignInterval();
                configure?.Invoke(document);
                WaiverDocumentVersions.Publish(document, "<p>I agree to the terms.</p><script>alert(1)</script>", requiresResign: true, null, Now, "admin");

                var validation = await manager.ValidateAsync(document);
                Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
                await manager.CreateAsync(document);

                return document;
            });

        public Task PublishAsync(string documentId, string body, bool requiresResign)
            => Harness.RunAsync(async services =>
            {
                var manager = services.GetRequiredService<ICatalogManager<WaiverDocument>>();
                var document = await manager.FindByIdAsync(documentId);

                WaiverDocumentVersions.Publish(document, body, requiresResign, null, Now, "admin");
                await manager.UpdateAsync(document);
            });

        public Task<WaiverSignResult> SignAsync(
            WaiverDocument document,
            PartyRef party,
            string forName = null,
            WaiverSignerRelationship relationship = WaiverSignerRelationship.Self,
            Action<WaiverSignRequest> configure = null)
            => Harness.RunAsync(async services =>
            {
                var stored = await services.GetRequiredService<ICatalogManager<WaiverDocument>>().FindByIdAsync(document.ItemId);
                var request = new WaiverSignRequest
                {
                    DocumentId = document.ItemId,
                    VersionNumber = stored.GetCurrentVersion().Number,
                    SignedFor = party,
                    SignedForName = forName,
                    SignerUserId = Guardian,
                    SignerName = "Jane  Doe",
                    Relationship = relationship,
                    Method = WaiverSignatureMethods.Typed,
                    TypedSignature = "jane doe",
                };

                configure?.Invoke(request);

                return await services.GetRequiredService<IWaiverSignatureService>().SignAsync(request);
            });

        public Task<WaiverCompliance> CheckAsync(PartyRef party, params string[] documentIds)
            => Harness.RunAsync(services => services.GetRequiredService<IWaiverComplianceService>().CheckAsync(party, documentIds), commit: false);

        public Task<bool> HasSignedAsync(PartyRef party, params string[] documentIds)
            => Harness.RunAsync(services => services.GetRequiredService<IWaiverComplianceService>().HasSignedAsync(party, documentIds), commit: false);

        public ValueTask DisposeAsync()
            => Harness.DisposeAsync();
    }
}
