namespace ClocView.Tests;

using ClocView.Services;

using Xunit;

public sealed class ExclusionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExclusionUsesPathsRelativeToTarget(bool absolute)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var target = directory.CreateSubdirectory("__parent").CreateSubdirectory("project").FullName;
            var normal = new ClocRecord { Filename = absolute ? Path.Combine(target, "main.cs") : "main.cs" };
            var excluded = new ClocRecord { Filename = absolute ? Path.Combine(target, "__generated", "file.cs") : Path.Combine("__generated", "file.cs") };
            var service = new ClocService(new ClocSetting { Option = new() { ExcludePrefix = "__" } });

            var result = service.ApplyExcludeSegmentPrefix([normal, excluded], target);

            Assert.Same(normal, Assert.Single(result));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void EmptyPrefixDoesNotExclude()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var records = new List<ClocRecord> { new() { Filename = "__generated/file.cs" }, new() };
            var service = new ClocService(new ClocSetting());
            Assert.Equal(records, service.ApplyExcludeSegmentPrefix(records, directory.FullName));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void SummaryWithoutFilenameIsPreserved()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var record = new ClocRecord { Language = "C#", Code = 10 };
            var service = new ClocService(new ClocSetting { Option = new() { ExcludePrefix = "__" } });
            Assert.Same(record, Assert.Single(service.ApplyExcludeSegmentPrefix([record], directory.FullName)));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
