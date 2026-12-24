using CrestApps.OrchardCore.ContentTransfer;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer;

public sealed class ContentTransferPermissionsTests
{
    [Fact]
    public void DeleteContentTransferEntries_IsNotGrantedByListing()
        => Assert.DoesNotContain(ContentTransferPermissions.ListContentTransferEntries, ContentTransferPermissions.DeleteContentTransferEntries.ImpliedBy ?? []);

    [Fact]
    public void ListContentTransferEntries_IsGrantedByDeleting()
        => Assert.Contains(ContentTransferPermissions.DeleteContentTransferEntries, ContentTransferPermissions.ListContentTransferEntries.ImpliedBy ?? []);
}
