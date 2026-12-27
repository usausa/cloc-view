namespace ClocView.Tests;

using System.Diagnostics;
using System.Globalization;

using ClocView.Services;

using Xunit;

public sealed class ClocProcessTests
{
    [Fact]
    public async Task CancellationStopsProcessTree()
    {
        var directory = Directory.CreateTempSubdirectory();
        using var cancellation = new CancellationTokenSource();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        var process = new Process { StartInfo = CreateStartInfo(Path.Combine(directory.FullName, "child.pid")) };
        Process? child = null;
        try
        {
            Assert.True(process.Start());
            var pid = await WaitForChildPidAsync(Path.Combine(directory.FullName, "child.pid"), deadline.Token).ConfigureAwait(true);
            child = Process.GetProcessById(pid);

            await using var timer = new Timer(_ => cancellation.Cancel(), null, TimeSpan.FromMilliseconds(100), Timeout.InfiniteTimeSpan).ConfigureAwait(true);
            var cancelled = false;
            try
            {
                await ClocService.ReadProcessOutputAsync(process, cancellation.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }

            Assert.True(cancelled);
            Assert.True(process.HasExited);
            await child.WaitForExitAsync(deadline.Token).WaitAsync(TimeSpan.FromSeconds(5), deadline.Token).ConfigureAwait(true);
            Assert.True(child.HasExited);
        }
        finally
        {
            await cancellation.CancelAsync().ConfigureAwait(true);
            await StopProcessAsync(process).ConfigureAwait(true);
            if (child is not null)
            {
                await StopProcessAsync(child).ConfigureAwait(true);
            }
            child?.Dispose();
            process.Dispose();
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task SuccessfulProcessReturnsBothStreams()
    {
        using var process = new Process { StartInfo = CreateStartInfo(null) };
        Assert.True(process.Start());

        var (output, error) = await ClocService.ReadProcessOutputAsync(process, TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.Equal("csv", output);
        Assert.Equal("warning", error);
        Assert.True(process.HasExited);
    }

    private static async Task<int> WaitForChildPidAsync(string path, CancellationToken cancellationToken)
    {
        while (true)
        {
            if (File.Exists(path))
            {
                var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(true);
                if (Int32.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid))
                {
                    return pid;
                }
            }
            await Task.Delay(20, cancellationToken).ConfigureAwait(true);
        }
    }

    private static async Task StopProcessAsync(Process process)
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(true);
        }
    }

    private static ProcessStartInfo CreateStartInfo(string? pidFile)
    {
        var info = new ProcessStartInfo
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (OperatingSystem.IsWindows())
        {
            info.FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            info.ArgumentList.Add("-NoProfile");
            info.ArgumentList.Add("-NonInteractive");
            info.ArgumentList.Add("-Command");
            if (pidFile is null)
            {
                info.ArgumentList.Add("[Console]::Out.Write('csv');[Console]::Error.Write('warning')");
            }
            else
            {
                var path = pidFile.Replace("'", "''", StringComparison.Ordinal);
                var executable = info.FileName.Replace("'", "''", StringComparison.Ordinal);
                info.ArgumentList.Add($"$child=Start-Process -FilePath '{executable}' -ArgumentList @('-NoProfile','-NonInteractive','-Command','Start-Sleep -Seconds 30') -PassThru -WindowStyle Hidden;[IO.File]::WriteAllText('{path}.tmp',$child.Id);[IO.File]::Move('{path}.tmp','{path}');Start-Sleep -Seconds 30");
            }
        }
        else
        {
            info.FileName = "/bin/sh";
            info.ArgumentList.Add("-c");
            var path = pidFile?.Replace("'", "'\\''", StringComparison.Ordinal);
            info.ArgumentList.Add(pidFile is null
                ? "printf csv; printf warning >&2"
                : $"sleep 30 & child=$!; printf '%s' \"$child\" > '{path}.tmp'; mv '{path}.tmp' '{path}'; wait \"$child\"");
        }
        return info;
    }
}
