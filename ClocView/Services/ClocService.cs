namespace ClocView.Services;

using System.ComponentModel;
using System.Diagnostics;

using CsvHelper;

public sealed record ClocResult(IReadOnlyList<ClocRecord> Records, int SkippedRows);

public sealed class ClocService
{
    private readonly ClocSetting settings;

    public ClocService(ClocSetting settings)
    {
        this.settings = settings;
    }

    public async Task<ClocResult> ExecuteAsync(string targetDirectory, CancellationToken cancel = default)
    {
        targetDirectory = Path.GetFullPath(targetDirectory);
        if (!Directory.Exists(targetDirectory))
        {
            throw new DirectoryNotFoundException($"Target directory does not exist or is unavailable: {targetDirectory}");
        }

        var executable = String.IsNullOrWhiteSpace(settings.ExecutablePath) ? "cloc" : settings.ExecutablePath;

        var outputEncoding = OperatingSystem.IsWindows()
            ? CodePagesEncodingProvider.Instance.GetEncoding(0) ?? Encoding.UTF8
            : Encoding.UTF8;

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = outputEncoding,
            StandardErrorEncoding = outputEncoding
        };

        BuildArguments(startInfo.ArgumentList, targetDirectory);

        using var process = new Process();
        process.StartInfo = startInfo;

        try
        {
            process.Start();
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException($"cloc is not found. Set Cloc:ExecutablePath. executable=[{executable}]", e);
        }

        var (output, error) = await ReadProcessOutputAsync(process, cancel).ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"cloc failed. exitCode=[{process.ExitCode}], error=[{error.Trim()}]");
        }

        var (records, skipped) = ParseCsv(output);
        return new ClocResult(ApplyExcludeSegmentPrefix(records, targetDirectory), skipped);
    }

    internal static async Task<(string Output, string Error)> ReadProcessOutputAsync(Process process, CancellationToken cancellationToken)
    {
        await using var registration = cancellationToken.Register(() => process.Kill(entireProcessTree: true));

        var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var streams = await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();
        return (streams[0], streams[1]);
    }

    internal void BuildArguments(Collection<string> args, string targetDirectory)
    {
        args.Add("--csv");
        if (OperatingSystem.IsWindows())
        {
            args.Add("--unix");
            args.Add("--ignore-case-ext");
        }

        var opt = settings.Option;

        if (opt.ByFile)
        {
            args.Add("--by-file");
        }

        if (!String.IsNullOrWhiteSpace(opt.IncludeLang))
        {
            args.Add($"--include-lang={opt.IncludeLang}");
        }

        if (!String.IsNullOrWhiteSpace(opt.ExcludeDir))
        {
            args.Add($"--exclude-dir={opt.ExcludeDir}");
        }

        if (!String.IsNullOrWhiteSpace(opt.ExcludeExt))
        {
            args.Add($"--exclude-ext={opt.ExcludeExt}");
        }

        if (!String.IsNullOrWhiteSpace(opt.ExcludeContent))
        {
            args.Add($"--exclude-content={opt.ExcludeContent}");
        }

        args.Add(targetDirectory);
    }

    internal List<ClocRecord> ApplyExcludeSegmentPrefix(List<ClocRecord> records, string targetDirectory)
    {
        var prefix = settings.Option.ExcludePrefix;
        if (String.IsNullOrWhiteSpace(prefix))
        {
            return records;
        }

        var prefixes = prefix.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (prefixes.Length == 0)
        {
            return records;
        }

        var baseDirectory = Path.GetFullPath(targetDirectory);
        return records.Where(record =>
        {
            var filename = record.Filename;
            if (String.IsNullOrEmpty(filename))
            {
                return true;
            }
            var relativePath = Path.GetRelativePath(baseDirectory, Path.GetFullPath(filename, baseDirectory));
            return !PathHasSegmentWithPrefix(relativePath, prefixes);
        }).ToList();
    }

    private static bool PathHasSegmentWithPrefix(string path, string[] prefixes)
    {
        var segments = path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        return segments.Any(seg => prefixes.Any(p => seg.StartsWith(p, StringComparison.OrdinalIgnoreCase)));
    }

    internal static (List<ClocRecord> Records, int Skipped) ParseCsv(string csv)
    {
        var lines = csv.Split('\n');
        var headerIndex = Array.FindIndex(
            lines,
            l =>
            {
                var trimmed = l.TrimStart();
                return trimmed.StartsWith("language,", StringComparison.OrdinalIgnoreCase) ||
                       trimmed.StartsWith("files,", StringComparison.OrdinalIgnoreCase);
            });

        if (headerIndex < 0)
        {
            return ([], 0);
        }

        var csvBody = String.Join('\n', lines.Skip(headerIndex));

        var options = new CsvReaderOptions
        {
            Separator = ',',
            HasHeader = true
        };

        using var csvReader = CsvReader.FromText(csvBody, options);

        var records = new List<ClocRecord>();
        var skipped = 0;

        while (csvReader.Read())
        {
            var language = csvReader.GetString("language");
            if (String.Equals(language, "SUM", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

#pragma warning disable CA1031
            try
            {
                records.Add(csvReader.GetRecord<ClocRecord>());
            }
            catch
            {
                skipped++;
            }
#pragma warning restore CA1031
        }

        return (records, skipped);
    }
}
