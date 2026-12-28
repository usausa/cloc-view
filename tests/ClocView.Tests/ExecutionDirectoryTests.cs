namespace ClocView.Tests;

using System.Reflection;

using ClocView.Views;

using Xunit;

public sealed class ExecutionDirectoryTests
{
    [Fact]
    public async Task ExecutionKeepsDirectoryCapturedBeforeAwait()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            using var model = new MainWindowViewModel();
            using var previous = new CancellationTokenSource();
            var original = Path.Combine(directory.FullName, "missing");
            model.TargetDirectory = original;
            typeof(MainWindowViewModel).GetField("cts", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(model, previous);
            using var registration = previous.Token.Register(() => model.TargetDirectory = directory.FullName);

            var execute = typeof(MainWindowViewModel).GetMethod("ExecuteAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await ((Task)execute.Invoke(model, null)!).ConfigureAwait(true);

            Assert.Equal(directory.FullName, model.TargetDirectory);
            Assert.Contains(original, model.StatusMessage, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void ResultUsesExecutionDirectoryForRelativePaths()
    {
        using var model = new MainWindowViewModel();
        var original = Path.Combine(Path.GetTempPath(), "original");
        model.TargetDirectory = Path.Combine(Path.GetTempPath(), "changed");
        var record = new ClocView.Services.ClocRecord { Filename = Path.Combine(original, "main.cs") };
        model.ApplyResult(new ClocView.Services.ClocResult([record], 0), original);
        Assert.Equal("main.cs", Assert.Single(model.Records).RelativePath);
    }
}
