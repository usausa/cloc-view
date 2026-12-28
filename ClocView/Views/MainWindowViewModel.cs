namespace ClocView.Views;

using System.Text.Json;

using CsvHelper;

using Microsoft.Win32;

using Smart.Windows.Input;

[ObservableGeneratorOption(Reactive = true, ViewModel = true)]
public sealed partial class MainWindowViewModel : ExtendViewModelBase
{
    private readonly ClocService clocService;

    private readonly bool canAutoExecute;

    private CancellationTokenSource? cts;

    [ObservableProperty]
    public partial string TargetDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int TotalBlank { get; set; }

    [ObservableProperty]
    public partial int TotalComment { get; set; }

    [ObservableProperty]
    public partial int TotalCode { get; set; }

    public ObservableCollection<ClocRecord> Records { get; } = [];

    public ICommand ExecuteCommand { get; }

    public ICommand CancelCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand ExportCsvCommand { get; }

    public ICommand SelectDirectoryCommand { get; }

    public ICommand ExitCommand { get; }

    public ICommand LoadedCommand { get; }

    public ICommand DropCommand { get; }

    public MainWindowViewModel()
        : this(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
    {
    }

    internal MainWindowViewModel(string settingsPath)
    {
        var (settings, settingsError) = LoadSettings(settingsPath);
        StatusMessage = settingsError ?? string.Empty;
        canAutoExecute = settingsError is null;
        clocService = new ClocService(settings);

        var args = Environment.GetCommandLineArgs();
        if ((args.Length > 1) && Directory.Exists(args[1]))
        {
            TargetDirectory = args[1];
        }

        ExecuteCommand = MakeAsyncCommand(ExecuteAsync, () => !BusyState.IsBusy);
        CancelCommand = new DelegateCommand(Cancel, () => BusyState.IsBusy);
        DeleteCommand = new DelegateCommand<IList>(DeleteSelected);
        ExportCsvCommand = new DelegateCommand(ExportCsv, () => Records.Count > 0);
        SelectDirectoryCommand = new DelegateCommand(SelectDirectory, () => !BusyState.IsBusy);
        ExitCommand = new DelegateCommand(() =>
        {
            Cancel();
            Application.Current.Shutdown();
        });
        LoadedCommand = MakeAsyncCommand(OnLoadedAsync);
        DropCommand = MakeAsyncCommand<IDataObject>(OnDropAsync);
    }

    //--------------------------------------------------------------------------------
    // Dispose
    //--------------------------------------------------------------------------------

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            cts?.Cancel();
            cts?.Dispose();
            cts = null;
        }

        base.Dispose(disposing);
    }

    //--------------------------------------------------------------------------------
    // Loaded / Drop
    //--------------------------------------------------------------------------------

    private async Task OnLoadedAsync()
    {
        if (canAutoExecute && !String.IsNullOrWhiteSpace(TargetDirectory))
        {
            await ExecuteAsync().ConfigureAwait(true);
        }
    }

    private async Task OnDropAsync(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is not string[] paths)
        {
            return;
        }

        var directory = paths.FirstOrDefault(Directory.Exists);
        if (directory is null)
        {
            return;
        }

        TargetDirectory = directory;
        await ExecuteAsync().ConfigureAwait(true);
    }

    //--------------------------------------------------------------------------------
    // Commands
    //--------------------------------------------------------------------------------

    private void DeleteSelected(IList? selectedItems)
    {
        if ((selectedItems is null) || (selectedItems.Count == 0))
        {
            return;
        }

        foreach (var item in selectedItems.Cast<ClocRecord>().ToList())
        {
            Records.Remove(item);
        }

        UpdateTotals();
    }

    private void Cancel()
    {
        cts?.Cancel();
    }

    private async Task ExecuteAsync()
    {
        var targetDirectory = TargetDirectory;
        if (String.IsNullOrWhiteSpace(targetDirectory))
        {
            return;
        }

        if (cts is not null)
        {
            await cts.CancelAsync();
            cts.Dispose();
        }
        cts = new CancellationTokenSource();
        var ct = cts.Token;

        Records.Clear();
        UpdateTotals();
        StatusMessage = "Running cloc...";

#pragma warning disable CA1031
        try
        {
            var result = await clocService.ExecuteAsync(targetDirectory, ct).ConfigureAwait(true);

            ApplyResult(result, targetDirectory);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Cancelled.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
        }
#pragma warning restore CA1031
    }

    internal void ApplyResult(ClocResult result, string targetDirectory)
    {
        var baseDir = targetDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                      + Path.DirectorySeparatorChar;

        foreach (var record in result.Records)
        {
            if (!String.IsNullOrEmpty(record.Filename))
            {
                record.RelativePath = record.Filename.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase)
                    ? record.Filename[baseDir.Length..]
                    : record.Filename;
            }
        }

        foreach (var record in result.Records.OrderBy(r => Path.GetDirectoryName(r.RelativePath), StringComparer.Ordinal).ThenBy(r => r.Language, StringComparer.Ordinal))
        {
            Records.Add(record);
        }

        UpdateTotals();
        StatusMessage = result.SkippedRows > 0
            ? $"Completed. {Records.Count} items. ({result.SkippedRows} rows skipped)"
            : $"Completed. {Records.Count} items.";
    }

    private void ExportCsv()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv",
            DefaultExt = "csv",
            FileName = "cloc_result"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        ExportCsv(dialog.FileName);
    }

    internal void ExportCsv(string path)
    {
        try
        {
            var options = new CsvWriterOptions
            {
                Quoting = CsvQuoting.WhenNeededOrWhitespace
            };
            using var writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            using var csv = CsvWriter.Create(writer, options);
            csv.WriteRecords(Records);

            StatusMessage = $"Saved: {path}";
        }
        catch (Exception ex) when ((ex is IOException) || (ex is UnauthorizedAccessException))
        {
            StatusMessage = $"Error: {ex.Message}";
        }
    }

    private void SelectDirectory()
    {
        var dialog = new OpenFolderDialog();

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        TargetDirectory = dialog.FolderName;
    }

    private void UpdateTotals()
    {
        TotalBlank = Records.Sum(r => r.Blank);
        TotalComment = Records.Sum(r => r.Comment);
        TotalCode = Records.Sum(r => r.Code);
    }

    //--------------------------------------------------------------------------------
    // Setting
    //--------------------------------------------------------------------------------

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static (ClocSetting Settings, string? Error) LoadSettings(string path)
    {
        try
        {
            var json = File.ReadAllText(path);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("Cloc", out var clocElement))
            {
                return (new ClocSetting(), null);
            }

            return (JsonSerializer.Deserialize<ClocSetting>(clocElement.GetRawText(), JsonOptions) ?? new ClocSetting(), null);
        }
        catch (FileNotFoundException)
        {
            return (new ClocSetting(), null);
        }
        catch (DirectoryNotFoundException)
        {
            return (new ClocSetting(), null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return (new ClocSetting(), $"Error: Cannot load settings [{path}]. {ex.Message}");
        }
    }
}
