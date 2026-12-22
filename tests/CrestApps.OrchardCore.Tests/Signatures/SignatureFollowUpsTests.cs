using CrestApps.Core;
using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using CrestApps.OrchardCore.Signatures.Core.Indexes;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.MailingLists;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Signatures;

/// <summary>
/// What follows a change of a signature request, on a real store: every observer the request was made with is told, even
/// when its feature was off at the time, each piece of work is claimed when its turn comes, and a lost race is no error.
/// What the timeline observer writes is written once, at the time it happened, and an erasure removes the person's name
/// and nothing that only looks like it.
/// </summary>
public sealed class SignatureFollowUpsTests
{
    [Fact]
    public async Task AnObserverWhoseFeatureWasOffWhenThePersonSigned_IsToldOnceItIsBack()
    {
        // Arrange: made while the feature was on, signed while it is off.
        await using var kit = await Kit.CreateAsync();
        var requestId = await kit.CreateRequestAsync();
        kit.ObserverIsRegistered = false;

        // Act
        await kit.SignAsync(requestId);
        var waiting = await kit.OutstandingAsync(requestId);
        var toldWhileOff = kit.Observer.Signed.Count;

        kit.ObserverIsRegistered = true;
        kit.Now = kit.Now.AddHours(2);
        var (done, failed) = await kit.RunDueAsync();

        // Assert
        var work = Assert.Single(waiting);
        Assert.Equal((typeof(Observer).FullName, SignatureRequestEvent.Signed, LeasedWorkItemStatus.Pending), (work.Observer, work.Event, work.Status));
        Assert.Equal(0, toldWhileOff);
        Assert.Equal((1, 0), (done, failed));
        Assert.Equal([requestId], kit.Observer.Signed);
        Assert.Empty(await kit.OutstandingAsync(requestId));
    }

    [Fact]
    public async Task DueWork_IsClaimedOneAtATime()
    {
        // Arrange: three requests signed while the observer failed.
        await using var kit = await Kit.CreateAsync();
        kit.Observer.Fails = true;

        for (var i = 0; i < 3; i++)
        {
            await kit.SignAsync(await kit.CreateRequestAsync());
        }

        kit.Observer.Fails = false;
        kit.Now = kit.Now.AddHours(1);
        var claimed = new List<int>();
        kit.Observer.OnSigned = async () => claimed.Add(await kit.CountClaimedAsync());

        // Act
        var (done, failed) = await kit.RunDueAsync();

        // Assert: while one is done, no other is under a lease that runs out meanwhile.
        Assert.Equal((3, 0), (done, failed));
        Assert.Equal([1, 1, 1], claimed);
    }

    [Fact]
    public async Task TryingAgain_WhileTheBackgroundTaskTakesTheWork_LeavesItToTheTask()
    {
        // Arrange: another server claims the work between this one reading it and saving it.
        await using var kit = await Kit.CreateAsync();
        kit.Observer.Fails = true;
        var requestId = await kit.CreateRequestAsync();
        await kit.SignAsync(requestId);
        kit.Observer.Fails = false;
        var workId = Assert.Single(await kit.OutstandingAsync(requestId)).ItemId;
        kit.OnNextClockRead = () => kit.ClaimElsewhereAsync(workId).GetAwaiter().GetResult();

        // Act
        var left = await kit.RetryAsync(requestId);

        // Assert
        Assert.Null(kit.OnNextClockRead);
        Assert.Equal(1, left);
        Assert.Empty(kit.Observer.Signed);
        Assert.Equal(LeasedWorkItemStatus.Claimed, Assert.Single(await kit.OutstandingAsync(requestId)).Status);
    }

    [Fact]
    public async Task TheTimeline_GetsOneEntryPerEvent_AtTheTimeItHappened()
    {
        // Arrange: told hours later, and told twice.
        var written = new List<TimelineEntry>();
        var timeline = new Mock<ITimelineService>();
        timeline.Setup(service => service.AddAsync(It.IsAny<TimelineEntry>(), It.IsAny<CancellationToken>()))
            .Callback((TimelineEntry entry, CancellationToken _) => written.Add(entry))
            .ReturnsAsync(new TimelineResult());
        timeline.Setup(service => service.FindByExternalIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string externalId, CancellationToken _) => written.Find(entry => entry.ExternalId == externalId));

        var asked = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        var signed = asked.AddHours(3);
        var clock = Mock.Of<IClock>(value => value.UtcNow == asked.AddDays(2));
        var observer = new SignatureTimelineObserver(timeline.Object, clock, new PassThroughStringLocalizer<SignatureTimelineObserver>());
        var request = new SignatureRequest
        {
            ItemId = "request1",
            Owner = new RecordRef("TestRecord", "1"),
            DocumentTitle = "Agreement",
            Signer = new SignatureSigner { Name = "Pat Doe" },
            CreatedUtc = asked,
            LinkCreatedUtc = asked,
        };

        // Act
        await observer.RequestedAsync(request, null, TestContext.Current.CancellationToken);
        await observer.RequestedAsync(request, null, TestContext.Current.CancellationToken);
        request.LinkCreatedUtc = asked.AddHours(1);
        await observer.RequestedAsync(request, null, TestContext.Current.CancellationToken);
        request.Evidence = new AssentEvidence { SignerName = "Pat Doe", SignedUtc = signed };
        request.ClosedUtc = signed;
        await observer.SignedAsync(request, TestContext.Current.CancellationToken);
        await observer.SignedAsync(request, TestContext.Current.CancellationToken);

        // Assert: asked twice, signed once.
        Assert.Equal([asked, asked.AddHours(1), signed], written.Select(entry => entry.CreatedUtc));
        Assert.Equal(3, written.Select(entry => entry.ExternalId).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task ErasingASigner_RemovesTheirName_AndNoWordThatHoldsIt()
    {
        // Arrange: a request that was never signed, for someone named Ann.
        await using var kit = await Kit.CreateAsync();
        await kit.CreateRequestAsync(new SignatureSigner { Name = "Ann", Email = "ann@example.com" });
        string scrubbed = null;
        var timeline = new Mock<ITimelineService>();
        timeline.Setup(service => service.ScrubAsync(It.IsAny<RecordRef>(), It.IsAny<Func<string, string>>(), It.IsAny<CancellationToken>()))
            .Callback((RecordRef _, Func<string, string> scrub, CancellationToken _) => scrubbed = scrub("Annual plan: signature of 'Annex' requested from Ann (ann@example.com)."))
            .ReturnsAsync(1);

        // Act
        await kit.Harness.RunAsync(services => new SignatureTimelinePersonalDataContributor(
            services.GetRequiredService<SignatureRequestStore>(),
            timeline.Object,
            new PassThroughStringLocalizer<SignatureTimelinePersonalDataContributor>())
            .AnonymizeAsync(new PersonalDataAnonymizeContext(new PersonalDataSubject(email: "ann@example.com"), "[erased]", new PersonalDataAnonymizeResult()), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal("Annual plan: signature of 'Annex' requested from [erased] ([erased]).", scrubbed);
    }

    [Fact]
    public async Task ACertificateNoFontCanWrite_IsNotedOnTheRequest_AndMadeOnceItCanBe()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        kit.StoreCertificate = request =>
        {
            request.CertificateProblem = BusinessDocumentPdfProblem.MissingCharacters;
            request.CertificateMissingCharacters = "\u00A3";

            return null;
        };
        var requestId = await kit.CreateRequestAsync();

        // Act
        await kit.SignAsync(requestId);
        var refused = await kit.FindAsync(requestId);
        var waiting = await kit.OutstandingAsync(requestId);

        kit.StoreCertificate = request =>
        {
            request.CertificateProblem = BusinessDocumentPdfProblem.None;
            request.CertificateMissingCharacters = null;

            return request.CertificateAttachmentId = "copy1";
        };
        var left = await kit.RetryAsync(requestId);
        var made = await kit.FindAsync(requestId);

        // Assert: the request says why there is no copy, and the signature stands; trying again makes it.
        Assert.Equal((SignatureRequestStatus.Signed, BusinessDocumentPdfProblem.MissingCharacters, "\u00A3"), (refused.Status, refused.CertificateProblem, refused.CertificateMissingCharacters));
        Assert.False(refused.HasSignedCopy());
        Assert.Equal(LeasedWorkItemStatus.Pending, Assert.Single(waiting).Status);
        Assert.Equal(0, left);
        Assert.Equal((BusinessDocumentPdfProblem.None, "copy1"), (made.CertificateProblem, made.CertificateAttachmentId));
        Assert.True(made.HasSignedCopy());
    }

    [Fact]
    public async Task ACertificateNoFontHelps_IsNotTriedAgainByItself()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        kit.StoreCertificate = request =>
        {
            request.CertificateProblem = BusinessDocumentPdfProblem.UnsupportedText;

            return null;
        };
        var requestId = await kit.CreateRequestAsync();

        // Act
        await kit.SignAsync(requestId);

        // Assert
        Assert.Equal(LeasedWorkItemStatus.DeadLettered, Assert.Single(await kit.OutstandingAsync(requestId)).Status);
        Assert.Equal(BusinessDocumentPdfProblem.UnsupportedText, (await kit.FindAsync(requestId)).CertificateProblem);
    }

    [Theory]
    [InlineData(null, "clerk@example.com", null, "u9")]
    [InlineData("pat@example.com", null, null, "u9")]
    [InlineData("pat@example.com", "PAT@example.com", "u9", null)]
    public async Task ASignedInBystander_IsKeptInTheEvidence_ButNeverAsTheSigner(string sentTo, string visitorEmail, string signerUserId, string otherUserId)
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var requestId = await kit.CreateRequestAsync(new SignatureSigner { Name = "Pat Doe", Email = sentTo });

        // Act
        var result = await kit.SignThroughLinkAsync(requestId, new SignatureSubmission { Method = AssentMethod.Typed, SignerName = "Pat Doe", TypedName = "Pat Doe", Agreed = true, UserId = "u9", UserEmail = visitorEmail });
        var signed = await kit.FindAsync(requestId);
        var foundByUser = await kit.Harness.RunAsync(services => services.GetRequiredService<SignatureRequestStore>().ListBySignerAsync([], ["u9"], [], TestContext.Current.CancellationToken), commit: false);

        // Assert: a search for the bystander's own data, as an erasure does, doesn't find the signature either.
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal((signerUserId, otherUserId), (signed.Evidence.SignerUserId, signed.Evidence.OtherSignedInUserId));
        Assert.Equal(signerUserId is null ? 0 : 1, foundByUser.Count);
    }

    [Fact]
    public async Task ANameWithAnEmoji_IsRefusedBesideItsField_AndTheLinkStillSigns()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var requestId = await kit.CreateRequestAsync();

        // Act
        var refused = await kit.SignThroughLinkAsync(requestId, Typed("Pat Doe \U0001F600"));
        var waiting = await kit.FindAsync(requestId);
        var signed = await kit.SignThroughLinkAsync(requestId, Typed("Jos\u00E9 O'Brien"));

        // Assert
        Assert.Equal(nameof(SignatureSubmission.SignerName), refused.GetMemberName(Assert.Single(refused.Errors)));
        Assert.Equal((SignatureRequestStatus.Pending, null), (waiting.Status, waiting.Evidence));
        Assert.True(signed.Succeeded, string.Join(" ", signed.Errors));

        static SignatureSubmission Typed(string name)
            => new() { Method = AssentMethod.Typed, SignerName = name, TypedName = name, Agreed = true };
    }

    [Fact]
    public async Task APastedName_IsSignedWithoutTheInvisibleCharactersThatCameWithIt()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var requestId = await kit.CreateRequestAsync();

        // Act
        var result = await kit.SignThroughLinkAsync(requestId, new SignatureSubmission { Method = AssentMethod.Typed, SignerName = "\u200EPat Doe\u200F", TypedName = "\u200FPat Doe", Agreed = true });
        var signed = await kit.FindAsync(requestId);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal(("Pat Doe", "Pat Doe"), (signed.Evidence.SignerName, signed.Evidence.TypedName));
    }

    [Fact]
    public async Task ARequestForAUserNamedAsItsParty_IsFoundAmongTheirData()
    {
        // Arrange: a member's own waiver, sent as a copied link: without an e-mail address, and naming them as the party.
        await using var kit = await Kit.CreateAsync();
        var requestId = await kit.CreateRequestAsync(new SignatureSigner { Name = "Ann Doe", Party = new PartyRef(PartyKinds.User, "member1") });

        // Act
        var found = await kit.Harness.RunAsync(services => services.GetRequiredService<SignatureRequestStore>().ListBySignerAsync([], ["member1"], [], TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.Equal(requestId, Assert.Single(found).ItemId);
    }

    [Fact]
    public async Task ErasingASigner_ClearsTheTextTheTitleAndTheWaiverOfARequestNeverSigned_AndKeepsASignedOneWhole()
    {
        // Arrange: a waiver sent to a parent for their child, and a document they signed.
        await using var kit = await Kit.CreateAsync();
        var signer = new SignatureSigner { Name = "Ann Doe", Email = "ann@example.com" };
        var waitingId = await kit.CreateRequestAsync(signer, request =>
        {
            request.DocumentTitle = "Waiver of Ann Doe";
            request.Put(new WaiverSigningLinkMetadata { DocumentId = "waiver1", VersionNumber = 2, SignedFor = new PartyRef("Dependent", "child1"), SignedForName = "Billy Doe" });
        });
        var signedId = await kit.CreateRequestAsync(signer);
        await kit.SignAsync(signedId);

        // Act
        await kit.Harness.RunAsync(services => new SignaturePersonalDataContributor(
            services.GetRequiredService<SignatureRequestStore>(),
            Mock.Of<IAssentEvidenceFactory>(),
            [new WaiverSignatureRequestEraser()],
            services.GetRequiredService<IClock>(),
            new PassThroughStringLocalizer<SignaturePersonalDataContributor>())
            .AnonymizeAsync(new PersonalDataAnonymizeContext(new PersonalDataSubject(email: "ann@example.com"), "[erased]", new PersonalDataAnonymizeResult()), TestContext.Current.CancellationToken));
        var waiting = await kit.FindAsync(waitingId);
        var signed = await kit.FindAsync(signedId);

        // Assert
        Assert.Equal((SignatureRequestStatus.Revoked, "[erased]", "Erased document", null, null), (waiting.Status, waiting.Signer.Name, waiting.DocumentTitle, waiting.DocumentText, waiting.DocumentSha256));
        Assert.False(waiting.TryGet<WaiverSigningLinkMetadata>(out _));
        Assert.True(waiting.IsErased());

        // Its page doesn't take the missing text for one that was changed.
        Assert.True(DefaultSignatureCertificateService.IsDocumentIntact(waiting));
        Assert.Equal(("Ann Doe", "I agree."), (signed.Evidence.SignerName, signed.DocumentText));
        Assert.True(AssentHashing.Matches(signed.DocumentText, signed.Evidence.DocumentSha256));
    }

    private sealed class Observer : ISignatureObserver
    {
        public List<string> Signed { get; } = [];

        public bool Fails { get; set; }

        public Func<Task> OnSigned { get; set; }

        public async Task SignedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        {
            if (Fails)
            {
                throw new InvalidOperationException("The observer failed on purpose.");
            }

            if (OnSigned is not null)
            {
                await OnSigned();
            }

            Signed.Add(request.ItemId);
        }
    }

    private sealed class Kit : IAsyncDisposable
    {
        public CalendarTestHarness Harness { get; private set; }

        public DateTime Now { get; set; } = new(2026, 12, 1, 17, 0, 0, DateTimeKind.Utc);

        public Observer Observer { get; } = new();

        public bool ObserverIsRegistered { get; set; } = true;

        public Action OnNextClockRead { get; set; }

        public Func<SignatureRequest, string> StoreCertificate { get; set; } = request => request.CertificateAttachmentId = "copy-of-" + request.ItemId;

        public static async Task<Kit> CreateAsync()
        {
            var kit = new Kit();
            var clock = new Mock<IClock>();
            clock.SetupGet(value => value.UtcNow).Returns(() =>
            {
                var read = kit.OnNextClockRead;
                kit.OnNextClockRead = null;
                read?.Invoke();

                return kit.Now;
            });

            var certificates = new Mock<ISignatureCertificateService>();
            certificates.Setup(service => service.VerifyAsync(It.IsAny<SignatureRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SignatureIntegrity { IsDocumentIntact = true });
            certificates.Setup(service => service.StoreAsync(It.IsAny<SignatureRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SignatureRequest request, CancellationToken _) => kit.StoreCertificate(request));

            kit.Harness = await CalendarTestHarness.CreateAsync(
                services =>
                {
                    services.RemoveAll<IClock>();
                    services.AddSingleton(clock.Object);
                    services.AddSingleton(certificates.Object);
                    services.AddScoped<SignatureRequestStore>();
                    services.AddScoped<SignatureFollowUps>();
                    services.AddLeasedWorkQueue<SignatureWork>(options =>
                    {
                        options.CollectionName = SignatureWork.CollectionName;
                        options.MaxAttempts = SignatureFollowUps.MaxAttempts;
                        options.RemoveCompletedItems = true;
                    });

                    // As a feature turned off and on again: its observer is there or not.
                    services.AddTransient<IEnumerable<ISignatureObserver>>(_ => kit.ObserverIsRegistered ? [kit.Observer] : []);
                },
                async schema =>
                {
                    await SignaturesIndexSchema.CreateAsync(schema);
                    await LeasedWorkItemIndexSchema.CreateAsync(schema, SignatureWork.CollectionName);
                },
                [new SignatureRequestIndexProvider(), new LeasedWorkItemIndexProvider<SignatureWork>(SignatureWork.CollectionName)],
                [SignaturesConstants.CollectionName, SignatureWork.CollectionName]);

            return kit;
        }

        public async Task<string> CreateRequestAsync(SignatureSigner signer = null, Action<SignatureRequest> configure = null)
        {
            var request = new SignatureRequest
            {
                ItemId = Guid.NewGuid().ToString("n")[..26],
                Owner = new RecordRef("TestRecord", "1"),
                DocumentTitle = "Agreement",
                DocumentText = "I agree.",
                DocumentSha256 = AssentHashing.Sha256("I agree."),
                Signer = signer ?? new SignatureSigner { Name = "Pat Doe" },
                LinkNonce = "nonce1",
                CreatedUtc = Now,
                ExpiresUtc = Now.AddDays(30),
            };

            configure?.Invoke(request);
            await FollowAsync(request, SignatureRequestEvent.Requested, isNew: true);

            return request.ItemId;
        }

        public async Task SignAsync(string requestId)
        {
            var request = await Harness.RunAsync(services => services.GetRequiredService<SignatureRequestStore>().FindByIdAsync(requestId, TestContext.Current.CancellationToken).AsTask(), commit: false);

            request.Status = SignatureRequestStatus.Signed;
            request.Evidence = new AssentEvidence { SignerName = request.Signer.Name, DocumentSha256 = request.DocumentSha256, SignedUtc = Now };

            await FollowAsync(request, SignatureRequestEvent.Signed, isNew: false);
        }

        public Task<SignatureRequest> FindAsync(string requestId)
            => Harness.RunAsync(services => services.GetRequiredService<SignatureRequestStore>().FindByIdAsync(requestId, TestContext.Current.CancellationToken).AsTask(), commit: false);

        // Signs as the signing page does, through the request service.
        public Task<SignatureRequestResult> SignThroughLinkAsync(string requestId, SignatureSubmission submission)
            => Harness.RunAsync(async services =>
            {
                var clock = services.GetRequiredService<IClock>();
                var store = services.GetRequiredService<SignatureRequestStore>();
                var tokens = new SignatureLinkTokens(new SignedTokenService(new EphemeralDataProtectionProvider(), clock));
                var site = Mock.Of<ISite>(value => value.GetOrCreate<SignatureSettings>() == new SignatureSettings());
                var siteService = Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult(site));
                var requests = new DefaultSignatureRequestService(
                    store,
                    tokens,
                    links: null,
                    services.GetRequiredService<SignatureFollowUps>(),
                    new DefaultAssentEvidenceFactory(new EvidenceAddresses(ConsentAddressesDoubles.Protector()), siteService, clock, new PassThroughStringLocalizer<DefaultAssentEvidenceFactory>()),
                    Mock.Of<IHtmlSanitizerService>(),
                    siteService,
                    services.GetRequiredService<IDistributedLock>(),
                    Mock.Of<ILocalClock>(),
                    services,
                    services.GetRequiredService<ISession>(),
                    clock,
                    NullLogger<DefaultSignatureRequestService>.Instance,
                    new PassThroughStringLocalizer<DefaultSignatureRequestService>());
                var request = await store.FindByIdAsync(requestId, TestContext.Current.CancellationToken);

                return await requests.SignAsync(tokens.Create(requestId, request.LinkNonce, TimeSpan.FromDays(1)), submission, TestContext.Current.CancellationToken);
            }, commit: false);

        public Task<IReadOnlyList<SignatureWork>> OutstandingAsync(string requestId)
            => WithRequestAsync(requestId, (followUps, request) => followUps.ListOutstandingAsync(request, TestContext.Current.CancellationToken));

        public Task<int> RetryAsync(string requestId)
            => WithRequestAsync(requestId, (followUps, request) => followUps.RetryAsync(request, TestContext.Current.CancellationToken));

        public Task<(int Done, int Failed)> RunDueAsync()
            => Harness.RunAsync(services => services.GetRequiredService<SignatureFollowUps>().RunDueAsync(TestContext.Current.CancellationToken), commit: false);

        public async Task<int> CountClaimedAsync()
        {
            await using var session = Harness.Store.CreateSession();

            return await session.Query<SignatureWork, LeasedWorkItemIndex>(index => index.Status == LeasedWorkItemStatus.Claimed, collection: SignatureWork.CollectionName).CountAsync(TestContext.Current.CancellationToken);
        }

        public async Task ClaimElsewhereAsync(string workId)
        {
            await using var session = Harness.Store.CreateSession();
            var work = await session.Query<SignatureWork, LeasedWorkItemIndex>(index => index.ItemId == workId, collection: SignatureWork.CollectionName).FirstOrDefaultAsync(TestContext.Current.CancellationToken);

            work.Status = LeasedWorkItemStatus.Claimed;
            work.OwnerToken = "elsewhere";
            work.FenceToken++;
            work.NextAttemptUtc = Now.AddMinutes(10);

            await session.SaveAsync(work, checkConcurrency: true, collection: SignatureWork.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        public ValueTask DisposeAsync()
            => Harness.DisposeAsync();

        private Task<T> WithRequestAsync<T>(string requestId, Func<SignatureFollowUps, SignatureRequest, Task<T>> work)
            => Harness.RunAsync(async services =>
            {
                var request = await services.GetRequiredService<SignatureRequestStore>().FindByIdAsync(requestId, TestContext.Current.CancellationToken);

                return await work(services.GetRequiredService<SignatureFollowUps>(), request);
            }, commit: false);

        // Saves the change with the work that follows it, then does the work, as the request service does.
        private Task FollowAsync(SignatureRequest changed, SignatureRequestEvent change, bool isNew)
            => Harness.RunAsync(async services =>
            {
                var store = services.GetRequiredService<SignatureRequestStore>();
                var followUps = services.GetRequiredService<SignatureFollowUps>();
                var request = changed;

                if (!isNew)
                {
                    request = await store.FindByIdAsync(changed.ItemId, TestContext.Current.CancellationToken);
                    request.Status = changed.Status;
                    request.Evidence = changed.Evidence;
                }

                var added = await followUps.AddAsync(request, change, TestContext.Current.CancellationToken);

                if (isNew)
                {
                    // As if a newer link was made meanwhile, so the observer is told without one: this kit has no site
                    // whose address a link needs.
                    request.LinkNonce = "newer";
                    await store.CreateAsync(request, TestContext.Current.CancellationToken);
                }
                else
                {
                    await store.UpdateAsync(request, TestContext.Current.CancellationToken);
                }

                await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
                await followUps.RunAsync(added);
            }, commit: false);
    }
}
