namespace ClocView.Tests;

using ClocView.Services;
using ClocView.Views;

using Xunit;

public sealed class UnicodePathTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisplayNormalizesPathSeparators(bool absolute)
    {
        var directory = Path.Combine(Path.GetTempPath(), "cloc-display");
        var filename = Path.Combine(directory, "日本語", "サンプル.cs");
        var record = new ClocRecord { Filename = absolute ? filename.Replace('\\', '/') : "日本語/サンプル.cs" };
        using var model = new MainWindowViewModel();
        model.ApplyResult(new ClocResult([record], 0), directory);
        Assert.Equal(Path.Combine("日本語", "サンプル.cs"), Assert.Single(model.Records).RelativePath);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task InstalledClocCountsJapanesePaths(bool byFile, bool relativeDirectory)
    {
        var executable = GetCloc();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var directory = root.CreateSubdirectory("日本語 空白");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "サンプル.cs"), "class Sample\n{\n    public int Value => 1;\n}\n", TestContext.Current.CancellationToken).ConfigureAwait(true);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "日本語.cs"), "class Japanese { }\n", TestContext.Current.CancellationToken).ConfigureAwait(true);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "UPPER.CS"), "class Upper { }\n", TestContext.Current.CancellationToken).ConfigureAwait(true);
            var target = relativeDirectory ? Path.GetRelativePath(Environment.CurrentDirectory, directory.FullName) : directory.FullName;
            var service = new ClocService(new ClocSetting { ExecutablePath = executable, Option = new() { ByFile = byFile, IncludeLang = "C#" } });
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var result = await service.ExecuteAsync(target, deadline.Token).ConfigureAwait(true);
            Assert.Equal(byFile ? 3 : 1, result.Records.Count);
            Assert.Equal(6, result.Records.Sum(record => record.Code));
            Assert.Equal(0, result.SkippedRows);
            using var model = new MainWindowViewModel();
            model.ApplyResult(result, target);
            Assert.Equal(6, model.TotalCode);
            if (byFile)
            {
                Assert.Contains(model.Records, record => record.RelativePath == "サンプル.cs");
                Assert.Contains(model.Records, record => record.RelativePath == "日本語.cs");
                Assert.Contains(model.Records, record => record.RelativePath == "UPPER.CS");
                Assert.All(model.Records, record => Assert.DoesNotContain("\uFFFD", record.Filename, StringComparison.Ordinal));
            }
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task UnreadableFileDoesNotDiscardOtherResults()
    {
        var executable = GetCloc();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "main.cs"), "class Main { }\n", TestContext.Current.CancellationToken).ConfigureAwait(true);
            var file = Path.Combine(directory.FullName, "locked.cs");
            await File.WriteAllTextAsync(file, "class Locked { }\n", TestContext.Current.CancellationToken).ConfigureAwait(true);
            using var locked = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var service = new ClocService(new ClocSetting { ExecutablePath = executable });
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var result = await service.ExecuteAsync(directory.FullName, deadline.Token).ConfigureAwait(true);
            Assert.Equal("main.cs", Path.GetFileName(Assert.Single(result.Records).Filename));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EmptyOrUnsupportedFilesRemainValid(bool unsupportedFile)
    {
        var executable = GetCloc();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            if (unsupportedFile)
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "unknown.xyz"), "unsupported content", TestContext.Current.CancellationToken).ConfigureAwait(true);
            }
            var service = new ClocService(new ClocSetting { ExecutablePath = executable });
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var result = await service.ExecuteAsync(directory.FullName, deadline.Token).ConfigureAwait(true);
            Assert.Empty(result.Records);
            Assert.Equal(0, result.SkippedRows);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    private static string GetCloc()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows cloc encoding verification.");
        }
        var executable = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator).Select(static x => Path.Combine(x, "cloc.exe")).FirstOrDefault(File.Exists);
        if (executable is null)
        {
            Assert.Skip("cloc.exe is not found in PATH.");
        }
        return executable;
    }
}
