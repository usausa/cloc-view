namespace ClocView.Tests;

using System.Globalization;

using ClocView.Services;
using ClocView.Views;

using Xunit;

public sealed class ClocResultTests
{
    [Fact]
    public void SkippedRowsAreShownAndTotalsUseValidRecords()
    {
        using var model = new MainWindowViewModel();
        var record = new ClocRecord { Filename = "main.cs", Blank = 1, Comment = 2, Code = 3 };
        model.ApplyResult(new ClocResult([record], 2), Path.GetTempPath());
        Assert.Equal("Completed. 1 items. (2 rows skipped)", model.StatusMessage);
        Assert.Equal(1, model.TotalBlank);
        Assert.Equal(2, model.TotalComment);
        Assert.Equal(3, model.TotalCode);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("sv-SE")]
    public void ResultsUseOrdinalDirectoryAndLanguageOrder(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            using var model = new MainWindowViewModel();
            var records = new List<ClocRecord>
            {
                new() { Filename = "z/main.cs", Language = "C#" },
                new() { Filename = "ä/main.cs", Language = "C#" },
                new() { Filename = "a/lower.cs", Language = "a" },
                new() { Filename = "a/upper.cs", Language = "Z" }
            };
            model.ApplyResult(new ClocResult(records, 0), Path.GetTempPath());
            Assert.Equal(new[] { records[3], records[2], records[0], records[1] }, model.Records);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
