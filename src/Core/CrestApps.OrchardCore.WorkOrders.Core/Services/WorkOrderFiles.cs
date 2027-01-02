using OrchardCore.FileStorage;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.WorkOrders.Core.Services;

// A path that names nothing in the media library is refused. Media is another feature: without it there is no library to
// look in.
internal static class WorkOrderFiles
{
    public static async Task<bool> ExistsAsync(IMediaFileStore files, string path)
    {
        if (files is null)
        {
            return true;
        }

        try
        {
            return await files.GetFileInfoAsync(path) is not null;
        }
        catch (Exception exception) when (exception is FileStoreException or ArgumentException or IOException)
        {
            return false;
        }
    }
}
