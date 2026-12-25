namespace ClocView.Tests;

using ClocView.Services;
using ClocView.Views;

using Xunit;

public sealed class CsvExportTests
{
    [Fact]
    public void LockedDestinationIsReportedWithoutThrowing()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "result.csv");
            using var locked = File.Open(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            using var model = new MainWindowViewModel();

            model.ExportCsv(path);

            Assert.StartsWith("Error:", model.StatusMessage, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void SuccessfulExportSetsStatus()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "result.csv");
            using var model = new MainWindowViewModel();

            model.Records.Add(new ClocRecord { Language = "C#", Filename = "a,b.cs", Code = 3 });
            model.ExportCsv(path);

            Assert.Contains("\"a,b.cs\"", File.ReadAllText(path), StringComparison.Ordinal);
            Assert.Equal($"Saved: {path}", model.StatusMessage);
            Assert.True(File.Exists(path));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
