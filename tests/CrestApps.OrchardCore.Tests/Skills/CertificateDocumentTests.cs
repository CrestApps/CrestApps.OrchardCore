using System.Security.Claims;
using System.Text;
using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.Attachments.Core.Services;
using CrestApps.OrchardCore.Attachments.Core.Indexes;
using CrestApps.OrchardCore.Attachments.Endpoints;
using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.FileStorage;
using OrchardCore.Media;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Skills;

/// <summary>
/// Copies of certificates are private attachments: a copy counts toward the copy a certification requires only when it
/// is a file of that very certificate, it is served only to the holder (as a user or a linked staff member) and to people
/// who may view certificates, it goes with its certificate, a record built elsewhere can't replace it, and an upgrade
/// moves the copies older versions kept in the public media library.
/// </summary>
public sealed class CertificateDocumentTests
{
    private static readonly byte[] _pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n");

    [Fact]
    public async Task ARequiredCopy_CountsOnlyWhenItIsAPrivateFileOfTheCertificate()
    {
        // Arrange
        await using var harness = await CreateAsync(new InMemoryAttachmentFileStore());
        var forklift = await harness.AddCertificationAsync("Forklift", certification => certification.RequiresDocument = true);
        var record = await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("ben"), forklift.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);
        var other = await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("cara"), forklift.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);

        // Act
        var withoutCopy = await VerifyAsync(harness, record.ItemId);

        // A public media library path, which older versions took as the copy.
        await UpdateAsync(harness, record.ItemId, stored =>
        {
#pragma warning disable CS0618 // The test proves the old public path no longer counts.
            stored.DocumentPath = "certificates/ben-forklift.pdf";
#pragma warning restore CS0618
        });

        var withPublicPath = await VerifyAsync(harness, record.ItemId);

        // A file attached to another certificate.
        var othersCopy = await AttachAsync(harness, other.ItemId);
        await UpdateAsync(harness, record.ItemId, stored => stored.DocumentId = othersCopy);
        var withOthersCopy = await VerifyAsync(harness, record.ItemId);

        var ownCopy = await AttachAsync(harness, record.ItemId);
        await UpdateAsync(harness, record.ItemId, stored => stored.DocumentId = ownCopy);
        var withOwnCopy = await VerifyAsync(harness, record.ItemId);
        var saved = await FindAsync(harness, record.ItemId);

        // Assert
        Assert.Equal(["Add a copy of the certificate before marking it valid."], withoutCopy.Errors);
        Assert.False(withPublicPath.Succeeded);
        Assert.False(withOthersCopy.Succeeded);
        Assert.True(withOwnCopy.Succeeded, string.Join(" ", withOwnCopy.Errors));
        Assert.Equal(CertificationStatus.Valid, saved.Status);
        Assert.Equal("manager", saved.VerifiedBy);
        Assert.Equal(ownCopy, saved.DocumentId);
    }

    [Fact]
    public async Task ACopy_IsServedToTheHolderAndToViewers_AndToNobodyElse()
    {
        // Arrange
        await using var harness = await CreateAsync(
            new InMemoryAttachmentFileStore(),
            services => services.AddSingleton<ISkillSubjectLinkProvider>(new StaffLinks(("ana-user", SkillSubject.Staff("ana-staff")))));
        var gas = await harness.AddCertificationAsync("Gas safety");
        var bens = await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("ben"), gas.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);
        var anas = await SkillsTests.SaveRecordAsync(harness, SkillSubject.Staff("ana-staff"), gas.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);
        var bensCopy = await AttachAsync(harness, bens.ItemId);
        var anasCopy = await AttachAsync(harness, anas.ItemId);

        // Act
        var (holder, linkedHolder, viewer, recorder, colleague, guest, colleagueOnAnas) = await harness.RunAsync(async services => (
            await DownloadAsync(services, bensCopy, User("ben")),
            await DownloadAsync(services, anasCopy, User("ana-user")),
            await DownloadAsync(services, bensCopy, User("auditor", SkillsPermissions.ViewSkills)),
            await DownloadAsync(services, bensCopy, User("hr", SkillsPermissions.AssignSkills)),
            await DownloadAsync(services, bensCopy, User("cara")),
            await DownloadAsync(services, bensCopy, new ClaimsPrincipal(new ClaimsIdentity())),
            await DownloadAsync(services, anasCopy, User("ben"))), commit: false);

        // Assert
        Assert.Equal(_pdf, Assert.IsType<FileContentHttpResult>(holder).FileContents.ToArray());
        Assert.Equal(_pdf, Assert.IsType<FileContentHttpResult>(linkedHolder).FileContents.ToArray());
        Assert.IsType<FileContentHttpResult>(viewer);
        Assert.IsType<FileContentHttpResult>(recorder);
        Assert.IsType<NotFound>(colleague);
        Assert.IsType<ChallengeHttpResult>(guest);
        Assert.IsType<NotFound>(colleagueOnAnas);
    }

    [Fact]
    public async Task OnlyPeopleWhoRecordCertificates_MayChangeACopy()
    {
        // Arrange
        await using var harness = await CreateAsync(new InMemoryAttachmentFileStore());
        var gas = await harness.AddCertificationAsync("Gas safety");
        var record = await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("ben"), gas.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);
        var owner = CertificateDocuments.OwnerOf(record.ItemId);

        // Act
        var (recorder, viewer, holder, unknownCertificate) = await harness.RunAsync(async services =>
        {
            var access = services.GetRequiredService<IAttachmentAccessService>();

            return (
                await access.CanManageAsync(User("hr", SkillsPermissions.AssignSkills), owner),
                await access.CanManageAsync(User("auditor", SkillsPermissions.ViewSkills), owner),
                await access.CanManageAsync(User("ben"), owner),
                await access.CanViewAsync(User("auditor", SkillsPermissions.ViewSkills), CertificateDocuments.OwnerOf("missing")));
        }, commit: false);

        // Assert
        Assert.True(recorder);
        Assert.False(viewer);
        Assert.False(holder);
        Assert.False(unknownCertificate);
    }

    [Fact]
    public async Task DeletingACertificate_DeletesItsCopy()
    {
        // Arrange
        var files = new InMemoryAttachmentFileStore();
        await using var harness = await CreateAsync(files);
        var gas = await harness.AddCertificationAsync("Gas safety");
        var record = await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("ben"), gas.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);
        var copy = await AttachAsync(harness, record.ItemId);

        // Act
        var deleted = await harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().DeleteAsync(record.ItemId));
        var attachment = await harness.RunAsync(services => services.GetRequiredService<IAttachmentService>().FindAsync(copy), commit: false);

        // Assert
        Assert.True(deleted);
        Assert.Null(attachment);
        Assert.Empty(files.Files);
    }

    [Fact]
    public async Task ARecordBuiltElsewhere_NeitherNamesNorClearsTheCopy()
    {
        // Arrange
        await using var harness = await CreateAsync(new InMemoryAttachmentFileStore());
        var gas = await harness.AddCertificationAsync("Gas safety");
        var record = await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("ben"), gas.ItemId, SkillsTestHarness.Today, CertificationStatus.Pending);
        var copy = await AttachAsync(harness, record.ItemId);

        await UpdateAsync(harness, record.ItemId, stored => stored.DocumentId = copy);

        // Act: an API body or a recipe holds the same certificate without the copy, then with another id.
        await SaveOutsideAsync(harness, record, documentId: null);
        var afterEmpty = await FindAsync(harness, record.ItemId);
        await SaveOutsideAsync(harness, record, documentId: "someone-elses-file");
        var afterOther = await FindAsync(harness, record.ItemId);

        // Assert
        Assert.Equal(copy, afterEmpty.DocumentId);
        Assert.Equal(copy, afterOther.DocumentId);
        Assert.Equal("Changed elsewhere", afterOther.Notes);
    }

    [Fact]
    public async Task AnUpgrade_MovesPublicCopiesIntoPrivateAttachments_AndDeletesThePublicFiles()
    {
        // Arrange
        await using var harness = await CreateAsync(new InMemoryAttachmentFileStore());
        var gas = await harness.AddCertificationAsync("Gas safety");
        var moved = await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("ben"), gas.ItemId, SkillsTestHarness.Today, CertificationStatus.Valid);
        var missing = await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("cara"), gas.ItemId, SkillsTestHarness.Today, CertificationStatus.Valid);
        var untouched = await SkillsTests.SaveRecordAsync(harness, SkillSubject.User("dan"), gas.ItemId, SkillsTestHarness.Today, CertificationStatus.Valid);

#pragma warning disable CS0618 // The test builds the copies older versions kept in the media library.
        await UpdateAsync(harness, moved.ItemId, stored => stored.DocumentPath = "certificates/ben.pdf");
        await UpdateAsync(harness, missing.ItemId, stored => stored.DocumentPath = "certificates/gone.pdf");
#pragma warning restore CS0618

        var media = new Mock<IMediaFileStore>();
        var entry = new Mock<IFileStoreEntry>();

        entry.SetupGet(e => e.Name).Returns("ben.pdf");
        entry.SetupGet(e => e.Path).Returns("certificates/ben.pdf");
        media.Setup(m => m.GetFileInfoAsync("certificates/ben.pdf")).ReturnsAsync(entry.Object);
        media.Setup(m => m.GetFileInfoAsync("certificates/gone.pdf")).ReturnsAsync((IFileStoreEntry)null);
        media.Setup(m => m.GetFileStreamAsync(entry.Object)).ReturnsAsync(() => new MemoryStream(_pdf));
        media.Setup(m => m.TryDeleteFileAsync(It.IsAny<string>())).ReturnsAsync(true);

        // Act
        var count = await harness.RunAsync(
            services => ActivatorUtilities.CreateInstance<LegacyCertificateDocumentMover>(services, new[] { media.Object }.AsEnumerable()).MoveAsync(TestContext.Current.CancellationToken));

        var (movedRecord, missingRecord, untouchedRecord, bytes) = await harness.RunAsync(async services =>
        {
            var records = services.GetRequiredService<ICertificationRecordService>();
            var attachments = services.GetRequiredService<IAttachmentService>();
            var movedRecord = await records.FindByIdAsync(moved.ItemId);
            var attachment = await attachments.FindAsync(movedRecord.DocumentId);

            return (movedRecord, await records.FindByIdAsync(missing.ItemId), await records.FindByIdAsync(untouched.ItemId), await attachments.ReadAsync(attachment));
        }, commit: false);

        // Assert
        Assert.Equal(1, count);
        Assert.Equal(_pdf, bytes);
#pragma warning disable CS0618 // The paths are read back to prove what the upgrade did.
        Assert.Null(movedRecord.DocumentPath);
        Assert.Equal("certificates/gone.pdf", missingRecord.DocumentPath);
#pragma warning restore CS0618
        Assert.Null(missingRecord.DocumentId);
        Assert.Null(untouchedRecord.DocumentId);
        media.Verify(m => m.TryDeleteFileAsync("certificates/ben.pdf"), Times.Once);
        media.Verify(m => m.TryDeleteFileAsync("certificates/gone.pdf"), Times.Never);
    }

    private static Task<SkillsTestHarness> CreateAsync(InMemoryAttachmentFileStore files, Action<IServiceCollection> configure = null)
        => SkillsTestHarness.CreateAsync(
            services =>
            {
                services.AddAttachmentsCore();
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                services.AddSingleton<IAttachmentFileStore>(files);
                services.AddSingleton<IAuthorizationService, ClaimsAuthorizationService>();
                services.AddAttachmentAccessProvider<CertificateDocumentAccessProvider>();
                configure?.Invoke(services);
            },
            AttachmentsIndexSchema.CreateAsync,
            [new AttachmentIndexProvider()],
            [AttachmentsConstants.CollectionName]);

    private static Task<string> AttachAsync(SkillsTestHarness harness, string certificateId)
    {
        return harness.RunAsync(async services =>
        {
            var result = await services.GetRequiredService<IAttachmentService>().AddAsync(
            [
                new AttachmentUpload
                {
                    Owner = CertificateDocuments.OwnerOf(certificateId),
                    FileName = "certificate.pdf",
                    Content = _pdf,
                },
            ]);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Attachments[0].ItemId;
        });
    }

    private static Task UpdateAsync(SkillsTestHarness harness, string certificateId, Action<CertificationRecord> change)
    {
        return harness.RunAsync(async services =>
        {
            var records = services.GetRequiredService<ICertificationRecordService>();
            var record = await records.FindByIdAsync(certificateId);

            change(record);

            var result = await records.SaveAsync(record, "tester");

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        });
    }

    private static Task SaveOutsideAsync(SkillsTestHarness harness, CertificationRecord record, string documentId)
    {
        return harness.RunAsync(async services =>
        {
            var outside = new CertificationRecord
            {
                ItemId = record.ItemId,
                SubjectKind = record.SubjectKind,
                SubjectId = record.SubjectId,
                CertificationId = record.CertificationId,
                IssuedOn = record.IssuedOn,
                Status = record.Status,
                Notes = "Changed elsewhere",
                DocumentId = documentId,
            };

            var result = await services.GetRequiredService<ICertificationRecordService>().SaveAsync(outside, "api");

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        });
    }

    private static Task<SkillsResult> VerifyAsync(SkillsTestHarness harness, string certificateId)
        => harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().VerifyAsync(certificateId, "manager"));

    private static Task<CertificationRecord> FindAsync(SkillsTestHarness harness, string certificateId)
        => harness.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().FindByIdAsync(certificateId), commit: false);

    private static Task<IResult> DownloadAsync(IServiceProvider services, string attachmentId, ClaimsPrincipal user)
    {
        var context = new DefaultHttpContext { User = user, RequestServices = services };

        return AttachmentDownloadEndpoint.HandleAsync(
            attachmentId,
            null,
            download: true,
            context,
            services.GetRequiredService<IAttachmentService>(),
            services.GetRequiredService<IAttachmentAccessService>(),
            services.GetRequiredService<SignedTokenService>());
    }

    private static ClaimsPrincipal User(string userId, params Permission[] permissions)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId), new(ClaimTypes.Name, userId) };

        claims.AddRange(permissions.Select(permission => new Claim(Permission.ClaimType, permission.Name)));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    // Grants a permission when the user holds it, or a permission that implies it, as a permission claim.
    private sealed class ClaimsAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
        {
            var granted = requirements.OfType<PermissionRequirement>().All(requirement => Holds(user, requirement.Permission));

            return Task.FromResult(granted ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => Task.FromResult(AuthorizationResult.Failed());

        private static bool Holds(ClaimsPrincipal user, Permission permission)
            => user.HasClaim(Permission.ClaimType, permission.Name) || (permission.ImpliedBy?.Any(implied => Holds(user, implied)) ?? false);
    }

    private sealed class StaffLinks : ISkillSubjectLinkProvider
    {
        private readonly (string UserId, SkillSubject Staff)[] _links;

        public StaffLinks(params (string UserId, SkillSubject Staff)[] links)
        {
            _links = links;
        }

        public Task<IReadOnlyList<SkillSubject>> GetLinkedSubjectsAsync(SkillSubject subject, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<SkillSubject> linked = subject.Kind == SkillSubjectKind.User
                ? [.. _links.Where(link => link.UserId == subject.Id).Select(link => link.Staff)]
                : [];

            return Task.FromResult(linked);
        }
    }

    private sealed class InMemoryAttachmentFileStore : IAttachmentFileStore
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

        public Task WriteAsync(string attachmentId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
        {
            Files[attachmentId] = content.ToArray();

            return Task.CompletedTask;
        }

        public Task<byte[]> ReadAsync(string attachmentId, CancellationToken cancellationToken = default)
            => Task.FromResult(Files.GetValueOrDefault(attachmentId));

        public Task<bool> DeleteAsync(string attachmentId, CancellationToken cancellationToken = default)
            => Task.FromResult(Files.Remove(attachmentId));
    }
}
