using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;

namespace CrestApps.OrchardCore.Tests.Modules.DncRegistry;

/// <summary>
/// The lines of the registries' files, and that a cut-off line is never read as a number.
/// </summary>
public sealed class RegistryFileReaderTests
{
    [Theory]
    [InlineData("3055550101", RegistryFileKind.Full, "+13055550101", false)]
    [InlineData("305,5550101", RegistryFileKind.Full, "+13055550101", false)]
    [InlineData("416,555-0101", RegistryFileKind.Full, "+14165550101", false)]
    [InlineData("305,5550101,2026-12-01,A", RegistryFileKind.Changes, "+13055550101", false)]
    [InlineData("3055550101,2026-12-01,D", RegistryFileKind.Changes, "+13055550101", true)]
    public void ARecord_IsRead(string line, RegistryFileKind kind, string number, bool isRemoved)
    {
        // Act
        var isRead = RegistryFileReader.TryRead(line, kind, out var record);

        // Assert
        Assert.True(isRead);
        Assert.Equal((number, isRemoved), (record.Number, record.IsRemoved));
        Assert.Equal(number.Substring(2, 3), record.AreaCode);
    }

    [Theory]
    [InlineData("305555010", RegistryFileKind.Full)]
    [InlineData("305,555010", RegistryFileKind.Full)]
    [InlineData("305,", RegistryFileKind.Full)]
    [InlineData("1055550101", RegistryFileKind.Full)]
    [InlineData("<html>", RegistryFileKind.Full)]
    [InlineData("305,5550101", RegistryFileKind.Changes)]
    [InlineData("305,5550101,2026-12-01,", RegistryFileKind.Changes)]
    [InlineData("305,5550101,2026-12-01,X", RegistryFileKind.Changes)]
    public void AnythingElse_IsNotARecord(string line, RegistryFileKind kind)
    {
        // Act
        var isRead = RegistryFileReader.TryRead(line, kind, out _);

        // Assert
        Assert.False(isRead);
    }
}
