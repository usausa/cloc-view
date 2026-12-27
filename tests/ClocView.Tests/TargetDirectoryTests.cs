namespace ClocView.Tests;

using ClocView.Services;

using Xunit;

public sealed class TargetDirectoryTests
{
    [Fact]
    public async Task MissingTargetIsReportedBeforeExecutableLookup()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var service = new ClocService(new ClocSetting { ExecutablePath = "missing-cloc.exe" });

        var error = await Assert.ThrowsAsync<DirectoryNotFoundException>(() => service.ExecuteAsync(path, TestContext.Current.CancellationToken));

        Assert.Contains(path, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingExecutableHasSeparateMessage()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var service = new ClocService(new ClocSetting { ExecutablePath = Path.Combine(directory.FullName, "missing-cloc.exe") });

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExecuteAsync(directory.FullName, TestContext.Current.CancellationToken));

            Assert.Contains("cloc is not found", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
