namespace ClocView.Tests;

using System.Collections.ObjectModel;
using System.Reflection;

using ClocView.Services;
using ClocView.Views;

using Xunit;

public sealed class SettingsTests
{
    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"Cloc\": {\"Option\": {\"ByFile\": \"invalid\"}}}")]
    public void InvalidSettingsAreReported(string json)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "settings.json");
            File.WriteAllText(path, json);
            using var model = new MainWindowViewModel(path);
            Assert.StartsWith("Error:", model.StatusMessage, StringComparison.Ordinal);
            Assert.Contains(path, model.StatusMessage, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task AutomaticExecutionKeepsSettingsErrorVisible()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "settings.json");
            await File.WriteAllTextAsync(path, "{", TestContext.Current.CancellationToken).ConfigureAwait(true);
            using var model = new MainWindowViewModel(path) { TargetDirectory = directory.FullName };
            var original = model.StatusMessage;
            var loaded = typeof(MainWindowViewModel).GetMethod("OnLoadedAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await ((Task)loaded.Invoke(model, null)!).ConfigureAwait(true);
            Assert.StartsWith("Error:", model.StatusMessage, StringComparison.Ordinal);
            Assert.Equal(original, model.StatusMessage);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void MissingSettingsUseDefaults()
    {
        using var model = new MainWindowViewModel(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json"));
        Assert.Equal(string.Empty, model.StatusMessage);
    }

    [Fact]
    public void LockedSettingsAreReported()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "settings.json");
            using var locked = File.Open(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            using var model = new MainWindowViewModel(path);
            Assert.StartsWith("Error:", model.StatusMessage, StringComparison.Ordinal);
            Assert.Contains(path, model.StatusMessage, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void ValidSettingsDoNotShowAnError()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "settings.json");
            File.WriteAllText(path, "{\"Cloc\": {\"ExecutablePath\": \"cloc-custom\", \"Option\": {\"ByFile\": false}}}");
            using var model = new MainWindowViewModel(path);
            Assert.Equal(string.Empty, model.StatusMessage);
            var service = (ClocService)typeof(MainWindowViewModel).GetField("clocService", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(model)!;
            var args = new Collection<string>();
            service.BuildArguments(args, "target");
            Assert.DoesNotContain("--by-file", args);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
