using CrestApps.Core.AI;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tools;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.Tools;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using CrestApps.OrchardCore.Throttling;
using Microsoft.Extensions.Configuration;
using OrchardCore.Jobs;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.FileStorage;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.Tests.Modules.AI;

#pragma warning disable MEAI001 // Image generation in Microsoft.Extensions.AI is experimental.

/// <summary>
/// SEC-A16: CrestApps.Core's <c>generate_image</c> tool writes the provider's image address into the answer, which the
/// chat (it shows images only from the site and the hosts it lists) and the site's image policy refuse, and an image
/// returned as data went back to the model as text. When the host turns it on (media files are public), the tool keeps
/// the image in the tenant's media, within a size limit and a per-caller cap, and a daily sweep deletes old images.
/// </summary>
public sealed class MediaGenerateImageToolTests
{
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public void MediaStartup_ByDefault_KeepsThePackageTool_AndStoresNothing()
    {
        using var provider = ConfigureMediaStartup(new Dictionary<string, string>());

        Assert.NotNull(provider.GetRequiredKeyedService<AITool>(GenerateImageTool.TheName).GetService<GenerateImageTool>());
        Assert.Equal(typeof(GenerateImageTool), provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[GenerateImageTool.TheName].ToolType);
        Assert.Null(provider.GetRequiredService<IOptions<JobOptions>>().Value.Find(GeneratedImageRetentionJob.Name));
    }

    [Fact]
    public void MediaStartup_WhenTheHostTurnsItOn_ReplacesThePackageTool_AndSweepsOldImages()
    {
        using var provider = ConfigureMediaStartup(new Dictionary<string, string>
        {
            ["CrestApps_AI:GeneratedImages:StoreInMedia"] = "true",
            ["CrestApps_AI:GeneratedImages:RetentionDays"] = "7",
        });

        Assert.NotNull(provider.GetRequiredKeyedService<AITool>(GenerateImageTool.TheName).GetService<MediaGenerateImageTool>());

        // Whoever may call the package's tool may call this one: a tool without a rule never runs.
        var definition = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[GenerateImageTool.TheName];
        Assert.Equal(typeof(MediaGenerateImageTool), definition.ToolType);
        Assert.True(definition.AccessRule?.IsAnonymousSafe);

        Assert.Equal(typeof(GeneratedImageRetentionJob), provider.GetRequiredService<IOptions<JobOptions>>().Value.Find(GeneratedImageRetentionJob.Name)?.JobType);
        Assert.Equal(7, provider.GetRequiredService<IOptions<GeneratedImageMediaOptions>>().Value.RetentionDays);

        var policies = provider.GetRequiredService<IOptions<AttemptLimitOptions>>().Value.Policies;
        Assert.Equal(GeneratedImageMediaOptions.DefaultAttemptLimit, policies[GeneratedImageMediaOptions.AttemptPolicyName].PermitLimit);
        Assert.Equal(GeneratedImageMediaOptions.DefaultTenantAttemptLimit, policies[GeneratedImageMediaOptions.TenantAttemptPolicyName].PermitLimit);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheTenantReachedItsLimit_GeneratesNothing_EvenForACallerWithinTheirs()
    {
        var generator = new FakeImageGenerator(new DataContent(_png, "image/png"));
        var limiter = new Mock<IAttemptLimiter>();
        limiter
            .Setup(l => l.PeekAsync(GeneratedImageMediaOptions.AttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(true, 19, TimeSpan.Zero));
        limiter
            .Setup(l => l.AcquireAsync(GeneratedImageMediaOptions.AttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(true, 19, TimeSpan.Zero));
        limiter
            .Setup(l => l.AcquireAsync(GeneratedImageMediaOptions.TenantAttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(10)));

        var result = await InvokeAsync(generator, new Mock<IMediaFileStore>(MockBehavior.Strict).Object, limiter: limiter.Object, session: new AIChatSession { SessionId = "voice-call-1" });

        Assert.Contains("limit", result, StringComparison.OrdinalIgnoreCase);
        Assert.Null(generator.Options);
        limiter.Verify(l => l.AcquireAsync(GeneratedImageMediaOptions.TenantAttemptPolicyName, "tenant", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheTenantRefuses_TheCallersCountIsNotTaken()
    {
        var limiter = new Mock<IAttemptLimiter>();
        limiter
            .Setup(l => l.PeekAsync(GeneratedImageMediaOptions.AttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(true, 19, TimeSpan.Zero));
        limiter
            .Setup(l => l.AcquireAsync(GeneratedImageMediaOptions.AttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(true, 18, TimeSpan.Zero));
        limiter
            .Setup(l => l.AcquireAsync(GeneratedImageMediaOptions.TenantAttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(10)));

        // Retrying while the tenant is full must not use up the caller's own images.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await InvokeAsync(new FakeImageGenerator(new DataContent(_png, "image/png")), new Mock<IMediaFileStore>(MockBehavior.Strict).Object, limiter: limiter.Object, session: new AIChatSession { SessionId = "session-a" });
        }

        limiter.Verify(l => l.AcquireAsync(GeneratedImageMediaOptions.AttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        limiter.Verify(l => l.AcquireAsync(GeneratedImageMediaOptions.TenantAttemptPolicyName, "tenant", It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public async Task InvokeAsync_ACallerOverTheirLimit_DoesNotUseTheTenantsBudget()
    {
        var limiter = new Mock<IAttemptLimiter>();
        limiter
            .Setup(l => l.PeekAsync(GeneratedImageMediaOptions.AttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(5)));

        await InvokeAsync(new FakeImageGenerator(new DataContent(_png, "image/png")), new Mock<IMediaFileStore>(MockBehavior.Strict).Object, limiter: limiter.Object);

        limiter.Verify(l => l.AcquireAsync(GeneratedImageMediaOptions.TenantAttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheCallerReachedTheLimit_GeneratesAndStoresNothing()
    {
        var generator = new FakeImageGenerator(new DataContent(_png, "image/png"));
        var limiter = new Mock<IAttemptLimiter>();
        limiter
            .Setup(l => l.PeekAsync(GeneratedImageMediaOptions.AttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(5)));

        var result = await InvokeAsync(generator, new Mock<IMediaFileStore>(MockBehavior.Strict).Object, limiter: limiter.Object);

        Assert.Contains("limit", result, StringComparison.OrdinalIgnoreCase);
        Assert.Null(generator.Options);
    }

    [Fact]
    public async Task InvokeAsync_DoesNotKeepAnImageOverTheSizeLimit()
    {
        var generator = new FakeImageGenerator(new DataContent(new byte[64], "image/png"));

        var result = await InvokeAsync(generator, new Mock<IMediaFileStore>(MockBehavior.Strict).Object, new GeneratedImageMediaOptions { StoreInMedia = true, MaxImageBytes = 32 });

        Assert.Equal("No images were generated.", result);
    }

    [Fact]
    public async Task RetentionSweep_DeletesOnlyTheImagesOlderThanTheCutoff()
    {
        var now = new DateTime(2026, 12, 1, 3, 40, 0, DateTimeKind.Utc);
        var store = new Mock<IMediaFileStore>();
        store.Setup(s => s.GetDirectoryInfoAsync(MediaGenerateImageTool.MediaFolder)).ReturnsAsync(Entry(MediaGenerateImageTool.MediaFolder, now, isDirectory: true));
        store.Setup(s => s.GetDirectoryContentAsync(MediaGenerateImageTool.MediaFolder, true)).Returns(Entries(
            Entry("ai-generated-images/2026/10", now.AddDays(-40), isDirectory: true),
            Entry("ai-generated-images/2026/10/old.png", now.AddDays(-40)),
            Entry("ai-generated-images/2026/11/recent.png", now.AddDays(-2))));
        store.Setup(s => s.TryDeleteFileAsync(It.IsAny<string>())).ReturnsAsync(true);
        store.Setup(s => s.GetDirectoryContentAsync(It.IsAny<string>(), false)).Returns(() => Entries());
        store.Setup(s => s.GetDirectoryContentAsync("ai-generated-images/2026/11", false)).Returns(() => Entries(Entry("ai-generated-images/2026/11/recent.png", now.AddDays(-2))));

        var (files, _) = await GeneratedImageRetentionJob.DeleteExpiredAsync(store.Object, now.AddDays(-30), now, TestContext.Current.CancellationToken);

        Assert.Equal(1, files);
        store.Verify(s => s.TryDeleteFileAsync("ai-generated-images/2026/10/old.png"), Times.Once);
        store.Verify(s => s.TryDeleteFileAsync(It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task RetentionSweep_DeletesTheMonthAndYearFoldersItEmptied_ButNotTheCurrentOnes()
    {
        var now = new DateTime(2026, 12, 1, 3, 40, 0, DateTimeKind.Utc);
        var store = new Mock<IMediaFileStore>();
        store.Setup(s => s.GetDirectoryInfoAsync(MediaGenerateImageTool.MediaFolder)).ReturnsAsync(Entry(MediaGenerateImageTool.MediaFolder, now, isDirectory: true));
        store.Setup(s => s.GetDirectoryContentAsync(MediaGenerateImageTool.MediaFolder, true)).Returns(() => Entries(
            Entry("ai-generated-images/2025", now.AddDays(-60), isDirectory: true),
            Entry("ai-generated-images/2025/11", now.AddDays(-60), isDirectory: true),
            Entry("ai-generated-images/2025/11/old.png", now.AddDays(-60)),
            Entry("ai-generated-images/2026", now, isDirectory: true),
            Entry("ai-generated-images/2026/10", now.AddDays(-40), isDirectory: true),
            Entry("ai-generated-images/2026/10/old.png", now.AddDays(-40)),
            Entry("ai-generated-images/2026/11", now.AddDays(-2), isDirectory: true),
            Entry("ai-generated-images/2026/11/recent.png", now.AddDays(-2)),
            Entry("ai-generated-images/2026/12", now, isDirectory: true),
            Entry("ai-generated-images/notes", now.AddDays(-90), isDirectory: true)));
        store.Setup(s => s.TryDeleteFileAsync(It.IsAny<string>())).ReturnsAsync(true);
        store.Setup(s => s.TryDeleteDirectoryAsync(It.IsAny<string>())).ReturnsAsync(true);

        // After the sweep's file deletions only November 2026 still holds an image.
        store.Setup(s => s.GetDirectoryContentAsync(It.IsAny<string>(), false)).Returns(() => Entries());
        store.Setup(s => s.GetDirectoryContentAsync("ai-generated-images/2026/11", false)).Returns(() => Entries(Entry("ai-generated-images/2026/11/recent.png", now.AddDays(-2))));

        var (files, folders) = await GeneratedImageRetentionJob.DeleteExpiredAsync(store.Object, now.AddDays(-30), now, TestContext.Current.CancellationToken);

        Assert.Equal(2, files);
        Assert.Equal(3, folders);
        store.Verify(s => s.TryDeleteDirectoryAsync("ai-generated-images/2026/10"), Times.Once);
        store.Verify(s => s.TryDeleteDirectoryAsync("ai-generated-images/2025/11"), Times.Once);
        store.Verify(s => s.TryDeleteDirectoryAsync("ai-generated-images/2025"), Times.Once);

        // Not the folder that still holds an image, not the current month or year, nothing that isn't a month or year.
        store.Verify(s => s.TryDeleteDirectoryAsync("ai-generated-images/2026/11"), Times.Never);
        store.Verify(s => s.TryDeleteDirectoryAsync("ai-generated-images/2026/12"), Times.Never);
        store.Verify(s => s.TryDeleteDirectoryAsync("ai-generated-images/2026"), Times.Never);
        store.Verify(s => s.TryDeleteDirectoryAsync("ai-generated-images/notes"), Times.Never);
        store.Verify(s => s.TryDeleteDirectoryAsync(MediaGenerateImageTool.MediaFolder), Times.Never);
    }

    [Fact]
    public async Task InvokeAsync_WithoutARequest_GivesEachChatSessionItsOwnBudget()
    {
        var keys = new List<string>();
        var limiter = new Mock<IAttemptLimiter>();
        limiter
            .Setup(l => l.AcquireAsync(GeneratedImageMediaOptions.AttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string policy, string key, CancellationToken token) => keys.Add(key))
            .ReturnsAsync(new AttemptLimitResult(true, 10, TimeSpan.Zero));
        limiter
            .Setup(l => l.PeekAsync(GeneratedImageMediaOptions.AttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(true, 10, TimeSpan.Zero));
        limiter
            .Setup(l => l.AcquireAsync(GeneratedImageMediaOptions.TenantAttemptPolicyName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(true, 100, TimeSpan.Zero));
        var mediaFileStore = new Mock<IMediaFileStore>();
        mediaFileStore.Setup(store => store.CreateFileFromStreamAsync(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<bool>())).ReturnsAsync((string path, Stream stream, bool overwrite) => path);
        mediaFileStore.Setup(store => store.MapPathToPublicUrl(It.IsAny<string>())).Returns((string path) => "/media/" + path);

        await InvokeAsync(new FakeImageGenerator(new DataContent(_png, "image/png")), mediaFileStore.Object, limiter: limiter.Object, session: new AIChatSession { SessionId = "session-a", ProfileId = "profile-1" });
        await InvokeAsync(new FakeImageGenerator(new DataContent(_png, "image/png")), mediaFileStore.Object, limiter: limiter.Object, session: new AIChatSession { SessionId = "session-b", ProfileId = "profile-1" });
        await InvokeAsync(new FakeImageGenerator(new DataContent(_png, "image/png")), mediaFileStore.Object, limiter: limiter.Object);

        Assert.Equal(3, keys.Count);
        Assert.Equal(3, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("session-a", keys[0], StringComparison.Ordinal);
        Assert.Contains("session-b", keys[1], StringComparison.Ordinal);
        Assert.Equal("background", keys[2]);
    }

    [Fact]
    public async Task InvokeAsync_KeepsTheImageInTheTenantMedia_AndAnswersWithItsAddress()
    {
        var generator = new FakeImageGenerator(new DataContent(_png, "image/png"));
        var storedPaths = new List<string>();
        var mediaFileStore = new Mock<IMediaFileStore>();
        mediaFileStore
            .Setup(store => store.CreateFileFromStreamAsync(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<bool>()))
            .ReturnsAsync((string path, Stream stream, bool overwrite) =>
            {
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                Assert.Equal(_png, buffer.ToArray());
                storedPaths.Add(path);

                return path;
            });
        mediaFileStore
            .Setup(store => store.MapPathToPublicUrl(It.IsAny<string>()))
            .Returns((string path) => "/media/" + path);

        var result = await InvokeAsync(generator, mediaFileStore.Object);

        var path = Assert.Single(storedPaths);
        Assert.StartsWith(MediaGenerateImageTool.MediaFolder + "/", path, StringComparison.Ordinal);
        Assert.EndsWith(".png", path, StringComparison.Ordinal);
        Assert.Equal($"![Generated Image](/media/{path})", result.Trim());
        Assert.DoesNotContain("data:", result, StringComparison.Ordinal);
        Assert.Equal(ImageGenerationResponseFormat.Data, generator.Options.ResponseFormat);
    }

    [Fact]
    public async Task InvokeAsync_WhenTheProviderReturnsOnlyAnAddress_WritesTheAddress()
    {
        var generator = new FakeImageGenerator(new UriContent(new Uri("https://images.provider.example/abc.png"), "image/png"));
        var mediaFileStore = new Mock<IMediaFileStore>(MockBehavior.Strict);

        var result = await InvokeAsync(generator, mediaFileStore.Object);

        Assert.Equal("![Generated Image](https://images.provider.example/abc.png)", result.Trim());
    }

    [Fact]
    public async Task InvokeAsync_DoesNotKeepAFileThatIsNotAnImage()
    {
        var generator = new FakeImageGenerator(new DataContent(_png, "text/html"));
        var mediaFileStore = new Mock<IMediaFileStore>(MockBehavior.Strict);

        var result = await InvokeAsync(generator, mediaFileStore.Object);

        Assert.Equal("No images were generated.", result);
    }

    private static ServiceProvider ConfigureMediaStartup(Dictionary<string, string> settings)
    {
        var services = new ServiceCollection().AddOptions();
        services.AddCoreAITool<GenerateImageTool>(GenerateImageTool.TheName);

        var configuration = new ShellConfiguration(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddSingleton<IShellConfiguration>(configuration);
        var startup = ActivatorUtilities.CreateInstance<GeneratedImagesMediaStartup>(
            new ServiceCollection().AddSingleton<IShellConfiguration>(configuration).BuildServiceProvider());

        startup.ConfigureServices(services);

        return services.BuildServiceProvider();
    }

    private static IFileStoreEntry Entry(string path, DateTime lastModifiedUtc, bool isDirectory = false)
    {
        var entry = new Mock<IFileStoreEntry>();
        entry.SetupGet(e => e.Path).Returns(path);
        entry.SetupGet(e => e.LastModifiedUtc).Returns(lastModifiedUtc);
        entry.SetupGet(e => e.IsDirectory).Returns(isDirectory);

        return entry.Object;
    }

#pragma warning disable CS1998 // An async iterator without awaits returns the entries as given.
    private static async IAsyncEnumerable<IFileStoreEntry> Entries(params IFileStoreEntry[] entries)
    {
        foreach (var entry in entries)
        {
            yield return entry;
        }
    }
#pragma warning restore CS1998

    private static async Task<string> InvokeAsync(IImageGenerator generator, IMediaFileStore mediaFileStore, GeneratedImageMediaOptions options = null, IAttemptLimiter limiter = null, AIChatSession session = null)
    {
        var deployment = new AIDeployment { Name = "image-model", ClientName = "OpenAI" };
        var deploymentManager = new Mock<IAIDeploymentManager>();
        deploymentManager
            .Setup(manager => manager.ResolveSlotAsync(AIDeploymentSlotNames.Image, It.IsAny<string>(), "OpenAI", It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(deployment);

        var clientFactory = new Mock<IAIClientFactory>();
        clientFactory
            .Setup(factory => factory.CreateImageGeneratorAsync(deployment, It.IsAny<Action<ImageGeneratorBuilder>>()))
            .ReturnsAsync(generator);

        var services = new ServiceCollection()
            .AddSingleton(deploymentManager.Object)
            .AddSingleton(clientFactory.Object)
            .AddSingleton(mediaFileStore)
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddSingleton(Options.Create(options ?? new GeneratedImageMediaOptions { StoreInMedia = true }));

        if (limiter is not null)
        {
            services.AddSingleton(limiter);
        }

        await using var provider = services.BuildServiceProvider();

        using var scope = AIInvocationScope.Begin(new AIInvocationContext
        {
            ToolExecutionContext = new AIToolExecutionContext(new object()) { ClientName = "OpenAI" },
            ChatSession = session,
        });

        var result = await new MediaGenerateImageTool().InvokeAsync(
            new AIFunctionArguments(new Dictionary<string, object> { ["prompt"] = "A lighthouse at dusk" }) { Services = provider });

        return Assert.IsType<string>(result);
    }

    private sealed class FakeImageGenerator : IImageGenerator
    {
        private readonly AIContent _content;

        public FakeImageGenerator(AIContent content)
        {
            _content = content;
        }

        public ImageGenerationOptions Options { get; private set; }

        public Task<ImageGenerationResponse> GenerateAsync(ImageGenerationRequest request, ImageGenerationOptions options = null, CancellationToken cancellationToken = default)
        {
            Options = options;

            return Task.FromResult(new ImageGenerationResponse([_content]));
        }

        public object GetService(Type serviceType, object serviceKey = null)
            => null;

        public void Dispose()
        {
        }
    }
}

#pragma warning restore MEAI001
