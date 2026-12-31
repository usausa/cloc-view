namespace ClocView.Tests;

using System.Collections.ObjectModel;

using ClocView.Services;

using Xunit;

public sealed class ClocParsingTests
{
    private static readonly string[] WindowsArguments = OperatingSystem.IsWindows() ? ["--unix", "--ignore-case-ext"] : [];

    private static readonly string[] FullArguments = ["--csv", .. WindowsArguments, "--by-file", "--include-lang=C#,Visual Basic", "--exclude-dir=obj,generated files", "--exclude-ext=min.js", "--exclude-content=auto-generated|<generated>", "C:\\source code\\project"];

    private static readonly string[] MinimalArguments = ["--csv", .. WindowsArguments, "target"];

    [Theory]
    [InlineData("language,filename,blank,comment,code\nC#,main.cs,1,2,3\n", "main.cs")]
    [InlineData("cloc 2.08\n\nlanguage,filename,blank,comment,code\nC#,\"a,b.cs\",1,2,3\n", "a,b.cs")]
    [InlineData("files,language,blank,comment,code\n2,C#,1,2,3\n", null)]
    public void ParsesFileAndLanguageSummaries(string csv, string? filename)
    {
        var (records, skipped) = Parse(csv);
        var record = Assert.Single(records);
        Assert.Equal("C#", record.Language);
        Assert.Equal(filename, record.Filename);
        Assert.Equal(1, record.Blank);
        Assert.Equal(2, record.Comment);
        Assert.Equal(3, record.Code);
        Assert.Equal(0, skipped);
    }

    [Theory]
    [InlineData("")]
    [InlineData("cloc: no files found")]
    [InlineData("language,filename,blank,comment,code\nSUM,,1,2,3\n")]
    public void EmptyOutputAndTotalsDoNotCreateRecords(string csv)
    {
        var (records, skipped) = Parse(csv);
        Assert.Empty(records);
        Assert.Equal(0, skipped);
    }

    [Fact]
    public void InvalidNumericRowIsCountedAndFollowingRowsAreKept()
    {
        var (records, skipped) = Parse("language,filename,blank,comment,code\nC#,bad.cs,invalid,2,3\nC#,good.cs,1,2,3\n");
        Assert.Equal("good.cs", Assert.Single(records).Filename);
        Assert.Equal(1, skipped);
    }

    [Fact]
    public void ArgumentsPreserveSpacesAndSpecialCharacters()
    {
        var service = new ClocService(new ClocSetting
        {
            Option = new()
            {
                IncludeLang = "C#,Visual Basic",
                ExcludeDir = "obj,generated files",
                ExcludeExt = "min.js",
                ExcludeContent = "auto-generated|<generated>"
            }
        });
        var args = Build(service, "C:\\source code\\project");
        Assert.Equal(FullArguments, args);
    }

    [Fact]
    public void EmptyOptionsAndLanguageModeDoNotAddSwitches()
    {
        var service = new ClocService(new ClocSetting { Option = new() { ByFile = false, IncludeLang = " ", ExcludeDir = string.Empty, ExcludeExt = null, ExcludeContent = "\t" } });
        Assert.Equal(MinimalArguments, Build(service, "target"));
    }

    private static (IReadOnlyList<ClocRecord> Records, int Skipped) Parse(string csv)
    {
        return ClocService.ParseCsv(csv);
    }

    private static Collection<string> Build(ClocService service, string target)
    {
        var args = new Collection<string>();
        service.BuildArguments(args, target);
        return args;
    }
}
