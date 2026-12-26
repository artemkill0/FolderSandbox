using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Data;
using FolderSandbox.Core.Models;
using FolderSandbox.Core.Services;
using FolderSandbox.Gui.Services;
using FolderSandbox.Gui.Views;
using Microsoft.Win32;

namespace FolderSandbox.Gui.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly ISandboxService? _service;
    private string _sourcePath = string.Empty;
    private CopyMode _selectedMode = CopyMode.Fast;
    private string _commandText = string.Empty;
    private string _sessionId = string.Empty;
    private string _sandboxPath = string.Empty;
    private string _workspacePath = string.Empty;
    private string _statusText = UiSettingsManager.L("Status.Ready", "Ready.");
    private string _logText = string.Empty;
    private string _filterText = string.Empty;
    private StatusFilterOption _selectedStatusFilter = StatusFilterOption.All;
    private DiffEntryViewModel? _selectedDiffEntry;
    private string _detailText = UiSettingsManager.L("Detail.SelectFile", "Select a changed file to see details.");
    private bool _isBusy;
    private ConflictResolution _conflictResolution = ConflictResolution.KeepBoth;
    private int _lastExitCode;
    private bool _hasLastExitCode;

    public MainViewModel()
    {
        _service = SandboxServiceLocator.TryGet();

        DiffEntries = new ObservableCollection<DiffEntryViewModel>();
        DiffEntriesView = CollectionViewSource.GetDefaultView(DiffEntries);
        DiffEntriesView.Filter = FilterDiffEntry;

        Modes = Enum.GetValues<CopyMode>();
        StatusFilters = Enum.GetValues<StatusFilterOption>();
        ConflictResolutions = Enum.GetValues<ConflictResolution>();

        BrowseCommand = new RelayCommand(BrowseSource);
        CreateSandboxCommand = new AsyncRelayCommand(CreateSandboxAsync, () => !IsBusy);
        RunCommandCommand = new AsyncRelayCommand(RunCommandAsync, () => !IsBusy);
        OpenShellCommand = new RelayCommand(OpenShell, () => !IsBusy && HasSession);
        RefreshDiffCommand = new AsyncRelayCommand(RefreshDiffAsync, () => !IsBusy && HasSession);
        ApplySelectedCommand = new AsyncRelayCommand(ApplySelectedAsync, () => !IsBusy && HasSession);
        ApplyAllCommand = new AsyncRelayCommand(ApplyAllAsync, () => !IsBusy && HasSession);
        DiscardCommand = new AsyncRelayCommand(DiscardAsync, () => !IsBusy && HasSession);
        ClearLogCommand = new RelayCommand(() => LogText = string.Empty);
        SelectAllCommand = new RelayCommand(SelectAll, () => DiffEntries.Count > 0);
        SelectNoneCommand = new RelayCommand(SelectNone, () => DiffEntries.Count > 0);

        if (_service is null)
        {
            AppendLog("[warning] No ISandboxService implementation found in FolderSandbox.Core. UI is ready, but sandbox operations require a Core service implementation.");
            StatusText = L("Status.CoreNotAvailable", "Core service not available (UI only).");
        }
    }

    public ObservableCollection<DiffEntryViewModel> DiffEntries { get; }
    public ICollectionView DiffEntriesView { get; }

    public IReadOnlyList<CopyMode> Modes { get; }
    public IReadOnlyList<StatusFilterOption> StatusFilters { get; }
    public IReadOnlyList<ConflictResolution> ConflictResolutions { get; }

    public RelayCommand BrowseCommand { get; }
    public AsyncRelayCommand CreateSandboxCommand { get; }
    public AsyncRelayCommand RunCommandCommand { get; }
    public RelayCommand OpenShellCommand { get; }
    public AsyncRelayCommand RefreshDiffCommand { get; }
    public AsyncRelayCommand ApplySelectedCommand { get; }
    public AsyncRelayCommand ApplyAllCommand { get; }
    public AsyncRelayCommand DiscardCommand { get; }
    public RelayCommand ClearLogCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand SelectNoneCommand { get; }

    public string SourcePath
    {
        get => _sourcePath;
        set => SetProperty(ref _sourcePath, value);
    }

    public CopyMode SelectedMode
    {
        get => _selectedMode;
        set => SetProperty(ref _selectedMode, value);
    }

    public string CommandText
    {
        get => _commandText;
        set => SetProperty(ref _commandText, value);
    }

    public string SessionId
    {
        get => _sessionId;
        private set
        {
            if (SetProperty(ref _sessionId, value))
            {
                RaisePropertyChanged(nameof(HasSession));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string SandboxPath
    {
        get => _sandboxPath;
        private set => SetProperty(ref _sandboxPath, value);
    }

    public string WorkspacePath
    {
        get => _workspacePath;
        private set => SetProperty(ref _workspacePath, value);
    }

    public bool HasSession => !string.IsNullOrWhiteSpace(SessionId);

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string LogText
    {
        get => _logText;
        private set => SetProperty(ref _logText, value);
    }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (SetProperty(ref _filterText, value))
                DiffEntriesView.Refresh();
        }
    }

    public StatusFilterOption SelectedStatusFilter
    {
        get => _selectedStatusFilter;
        set
        {
            if (SetProperty(ref _selectedStatusFilter, value))
                DiffEntriesView.Refresh();
        }
    }

    public DiffEntryViewModel? SelectedDiffEntry
    {
        get => _selectedDiffEntry;
        set
        {
            if (SetProperty(ref _selectedDiffEntry, value))
                _ = UpdateDetailAsync(value);
        }
    }

    public string DetailText
    {
        get => _detailText;
        private set => SetProperty(ref _detailText, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RaisePropertyChanged(nameof(IsNotBusy));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsNotBusy => !IsBusy;

    public ConflictResolution SelectedConflictResolution
    {
        get => _conflictResolution;
        set => SetProperty(ref _conflictResolution, value);
    }

    public int LastExitCode
    {
        get => _lastExitCode;
        private set => SetProperty(ref _lastExitCode, value);
    }

    public bool HasLastExitCode
    {
        get => _hasLastExitCode;
        private set => SetProperty(ref _hasLastExitCode, value);
    }

    public string SummaryText => $"Changes: {DiffEntries.Count} (A:{DiffEntries.Count(x => x.Kind == ChangeKind.Added)} M:{DiffEntries.Count(x => x.Kind == ChangeKind.Modified)} D:{DiffEntries.Count(x => x.Kind == ChangeKind.Deleted)} R:{DiffEntries.Count(x => x.Kind == ChangeKind.Renamed)})";

    private void SelectAll()
    {
        foreach (var e in DiffEntries) e.IsSelected = true;
        AppendLog(L("Log.SelectedAll", "Selected all changes."));
    }

    private void SelectNone()
    {
        foreach (var e in DiffEntries) e.IsSelected = false;
        AppendLog(L("Log.ClearedSelection", "Cleared selection."));
    }

    private void BrowseSource()
    {
        try
        {
            var dlg = new OpenFolderDialog
            {
                Title = L("Dialog.SelectSource", "Select source folder to sandbox"),
                Multiselect = false,
            };

            if (Directory.Exists(SourcePath))
                dlg.InitialDirectory = SourcePath;

            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
            {
                SourcePath = dlg.FolderName;
                AppendLog($"{L("Log.SourceFolder", "Source folder:")} {SourcePath}");
            }
        }
        catch (Exception ex)
        {
            AppendLog("[error] Browse failed: " + ex.Message);
            SetStatus(L("Status.BrowseFailed", "Browse failed:") + " " + ex.Message, isError: true);
        }
    }

    private async Task CreateSandboxAsync()
    {
        if (!TryGetService(out var svc)) return;
        var source = ValidateSourcePath();
        if (source is null) return;

        await RunBusyAsync(L("Status.CreatingSandbox", "Creating sandbox..."), async ct =>
        {
            await CreateSandboxCoreAsync(svc, source, ct).ConfigureAwait(false);
        });
    }

    private async Task CreateSandboxCoreAsync(ISandboxService svc, string source, CancellationToken ct)
    {
        var meta = await svc.CreateSessionAsync(source, SelectedMode, NullIfWhiteSpace(CommandText), ct).ConfigureAwait(false);
        DispatcherInvoke(() =>
        {
            ApplySession(meta);
            RaisePropertyChanged(nameof(SummaryText));
        });
        AppendLog($"Session created: {meta.SessionId}");
        AppendLog($"  source:  {meta.SourcePath}");
        AppendLog($"  sandbox: {meta.SandboxPath}");
        AppendLog($"  workspace: {WorkspacePath}");
        AppendLog($"  mode:    {meta.Mode}");
        SetStatus($"{L("Status.SandboxCreated", "Sandbox created:")} {meta.SessionId}");
    }

    private async Task RunCommandAsync()
    {
        var command = (CommandText ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(command))
        {
            SetStatus(L("Status.CommandRequired", "Command is required."), isError: true);
            return;
        }

        if (!TryGetService(out var svc)) return;

        // Ensure session exists (create if missing) within the same busy scope.
        string? source = null;
        if (!HasSession)
        {
            source = ValidateSourcePath();
            if (source is null) return;
        }

        await RunBusyAsync(L("Status.PreparingSandbox", "Preparing sandbox..."), async ct =>
        {
            if (!HasSession)
            {
                await CreateSandboxCoreAsync(svc, source!, ct).ConfigureAwait(false);
            }

            var workspace = WorkspacePath;
            if (string.IsNullOrWhiteSpace(workspace) || !Directory.Exists(workspace))
                throw new DirectoryNotFoundException("Sandbox workspace not found: " + workspace);

            DispatcherInvoke(() => StatusText = $"{L("Status.Running", "Running:")} {command}");
            AppendLog($"> {command}");
            AppendLog($"  (cwd: {workspace})");

            var result = await ProcessRunner.RunAsync(
                command,
                workspace,
                line => DispatcherInvoke(() => AppendLog(line)),
                ct).ConfigureAwait(false);

            DispatcherInvoke(() =>
            {
                LastExitCode = result.ExitCode;
                HasLastExitCode = true;
            });

            AppendLog($"[exit {result.ExitCode}] duration={result.Duration.TotalSeconds:0.###}s");
            SetStatus($"{L("Status.CommandFinished", "Command finished with exit code")} {result.ExitCode}.");
        });

        // Refresh diff after command (best effort).
        if (HasSession && _service is not null)
        {
            try
            {
                await RefreshDiffAsync().ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                AppendLog("[warning] Auto diff refresh failed: " + ex.Message);
            }
        }
    }

    private void OpenShell()
    {
        if (!HasSession)
        {
            SetStatus(L("Status.NoActiveSession", "No active session."), isError: true);
            return;
        }

        var workspace = WorkspacePath;
        try
        {
            if (string.IsNullOrWhiteSpace(workspace) || !Directory.Exists(workspace))
            {
                SetStatus(L("Status.WorkspaceNotFound", "Workspace directory not found:") + " " + workspace, isError: true);
                return;
            }

            ProcessRunner.OpenShell(workspace);
            AppendLog($"Opened shell in: {workspace}");
            SetStatus(L("Status.ShellOpened", "Shell opened in sandbox workspace."));
        }
        catch (Exception ex)
        {
            SetStatus(L("Status.FailedOpenShell", "Failed to open shell:") + " " + ex.Message, isError: true);
            AppendLog("[error] " + ex);
        }
    }

    private async Task RefreshDiffAsync()
    {
        if (!TryGetService(out var svc)) return;
        if (!EnsureSession()) return;

        await RunBusyAsync(L("Status.ComputingDiff", "Computing diff..."), async ct =>
        {
            var report = await svc.DiffAsync(SessionId, ct).ConfigureAwait(false);
            DispatcherInvoke(() =>
            {
                DiffEntries.Clear();
                foreach (var entry in report.Entries.OrderBy(e => e.RelativePath, StringComparer.OrdinalIgnoreCase))
                    DiffEntries.Add(new DiffEntryViewModel(entry));

                RaisePropertyChanged(nameof(SummaryText));
                DiffEntriesView.Refresh();
                SelectedDiffEntry = DiffEntries.FirstOrDefault();
            });

            AppendLog($"Diff: +{report.Added} ~{report.Modified} -{report.Deleted} (total {report.Entries.Count})");
            SetStatus($"{L("Status.DiffReady", "Diff ready:")} {report.Entries.Count}");
        });
    }

    private async Task ApplySelectedAsync()
    {
        var selected = DiffEntries.Where(e => e.IsSelected).Select(e => e.RelativePath).ToList();
        if (selected.Count == 0)
        {
            SetStatus(L("Status.NoRowsSelected", "No rows selected."), isError: true);
            return;
        }

        await ApplyInternalAsync(selected, $"Apply {selected.Count} selected change(s)?");
    }

    private async Task ApplyAllAsync()
    {
        if (DiffEntries.Count == 0)
        {
            SetStatus(L("Status.NoChangesToApply", "No changes to apply. Refresh diff first."), isError: true);
            return;
        }

        await ApplyInternalAsync(null, $"Apply ALL {DiffEntries.Count} change(s) to source?");
    }

    private async Task ApplyInternalAsync(IReadOnlyList<string>? selectedPaths, string confirmation)
    {
        if (!TryGetService(out var svc)) return;
        if (!EnsureSession()) return;

        var resolution = PromptConflictResolution(confirmation);
        if (resolution is null)
        {
            AppendLog(L("Status.ApplyCanceled", "Apply canceled."));
            SetStatus(L("Status.ApplyCanceled", "Apply canceled."));
            return;
        }

        await RunBusyAsync(L("Status.ApplyingChanges", "Applying changes..."), async ct =>
        {
            var result = await svc.ApplyAsync(SessionId, selectedPaths, resolution.Value, ct).ConfigureAwait(false);
            AppendLog($"Apply result: applied={result.AppliedPaths.Count} conflicts={result.Conflicts.Count} skipped={result.SkippedPaths.Count}");
            foreach (var p in result.AppliedPaths.Take(200))
                AppendLog("  [applied] " + p);
            foreach (var c in result.Conflicts)
                AppendLog($"  [conflict] {c.RelativePath}: {c.Reason} (source={c.SourceHashNow ?? "-"}, manifest={c.ManifestHash ?? "-"})");
            foreach (var p in result.SkippedPaths.Take(200))
                AppendLog("  [skipped] " + p);

            if (result.HasConflicts)
            {
                DispatcherInvoke(() => ShowConflictsSummary(result));
                SetStatus(Lf("Status.AppliedWithConflicts", "Applied with {0} conflict(s).", result.Conflicts.Count));
            }
            else
            {
                SetStatus(Lf("Status.AppliedChanges", "Applied {0} change(s).", result.AppliedPaths.Count));
            }
        });

        await RefreshDiffAsync().ConfigureAwait(true);
    }

    private async Task DiscardAsync()
    {
        if (!TryGetService(out var svc)) return;
        if (!EnsureSession()) return;

        var confirm = MessageBox.Show(
            Lf("Dialog.DiscardConfirm", "Discard sandbox session '{0}'?{1}{1}This removes sandbox workspace data (source files are not changed).", SessionId, Environment.NewLine),
            L("Dialog.DiscardTitle", "Discard sandbox"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes)
        {
            AppendLog(L("Status.DiscardCanceled", "Discard canceled."));
            SetStatus(L("Status.DiscardCanceled", "Discard canceled."));
            return;
        }

        await RunBusyAsync(L("Status.DiscardingSandbox", "Discarding sandbox..."), async ct =>
        {
            await svc.DiscardAsync(SessionId, ct).ConfigureAwait(false);
            AppendLog($"Session discarded: {SessionId}");
            DispatcherInvoke(() =>
            {
                DiffEntries.Clear();
                RaisePropertyChanged(nameof(SummaryText));
                DetailText = L("Detail.SelectFile", "Select a changed file to see details.");
                SessionId = string.Empty;
                SandboxPath = string.Empty;
                WorkspacePath = string.Empty;
                HasLastExitCode = false;
                LastExitCode = 0;
            });
            SetStatus(L("Status.SessionDiscarded", "Session discarded."));
        });
    }

    private ConflictResolution? PromptConflictResolution(string confirmation)
    {
        var dialog = new ConflictResolutionDialog(SelectedConflictResolution, confirmation)
        {
            Owner = Application.Current?.MainWindow
        };

        var ok = dialog.ShowDialog();
        if (ok == true)
        {
            SelectedConflictResolution = dialog.SelectedResolution;
            return dialog.SelectedResolution;
        }

        return null;
    }

    private static void ShowConflictsSummary(ApplyResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Applied: {result.AppliedPaths.Count}");
        sb.AppendLine($"Conflicts: {result.Conflicts.Count}");
        sb.AppendLine($"Skipped: {result.SkippedPaths.Count}");
        sb.AppendLine();
        sb.AppendLine("Conflicts:");
        foreach (var c in result.Conflicts.Take(50))
        {
            sb.AppendLine($"- {c.RelativePath}: {c.Reason}");
        }
        if (result.Conflicts.Count > 50)
            sb.AppendLine($"... and {result.Conflicts.Count - 50} more.");

        MessageBox.Show(sb.ToString(), L("Dialog.ApplyCompletedWithConflicts", "Apply completed with conflicts"), MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void ApplySession(SessionMeta meta)
    {
        SessionId = meta.SessionId ?? string.Empty;
        SandboxPath = meta.SandboxPath ?? string.Empty;
        WorkspacePath = string.IsNullOrWhiteSpace(meta.SandboxPath)
            ? string.Empty
            : Path.Combine(meta.SandboxPath, "workspace");
        if (!string.IsNullOrWhiteSpace(meta.SourcePath))
            SourcePath = meta.SourcePath;
        HasLastExitCode = meta.ExitCode.HasValue;
        if (meta.ExitCode.HasValue) LastExitCode = meta.ExitCode.Value;
    }

    private string? ValidateSourcePath()
    {
        var source = (SourcePath ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(source))
        {
            SetStatus(L("Status.SourceRequired", "Source folder is required."), isError: true);
            return null;
        }

        try
        {
            source = Path.GetFullPath(source);
        }
        catch (Exception ex)
        {
            SetStatus(L("Status.InvalidSourcePath", "Invalid source path:") + " " + ex.Message, isError: true);
            return null;
        }

        if (!Directory.Exists(source))
        {
            SetStatus(L("Status.SourceNotFound", "Source folder does not exist:") + " " + source, isError: true);
            return null;
        }

        return source;
    }

    private bool FilterDiffEntry(object obj)
    {
        if (obj is not DiffEntryViewModel vm) return false;

        if (SelectedStatusFilter != StatusFilterOption.All)
        {
            var ok = SelectedStatusFilter switch
            {
                StatusFilterOption.Added => vm.Kind == ChangeKind.Added,
                StatusFilterOption.Modified => vm.Kind == ChangeKind.Modified,
                StatusFilterOption.Deleted => vm.Kind == ChangeKind.Deleted,
                StatusFilterOption.Renamed => vm.Kind == ChangeKind.Renamed,
                _ => true
            };
            if (!ok) return false;
        }

        var filter = (FilterText ?? string.Empty).Trim();
        if (filter.Length == 0) return true;

        if (filter.Contains('*') || filter.Contains('?'))
        {
            var pattern = "^" + System.Text.RegularExpressions.Regex.Escape(filter)
                .Replace("\\*", ".*")
                .Replace("\\?", ".") + "$";
            return System.Text.RegularExpressions.Regex.IsMatch(vm.RelativePath, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        return vm.RelativePath.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    private async Task UpdateDetailAsync(DiffEntryViewModel? entry)
    {
        if (entry is null)
        {
            DispatcherInvoke(() => DetailText = L("Detail.SelectFile", "Select a changed file to see details."));
            return;
        }

        try
        {
            var detail = await BuildDetailTextAsync(entry).ConfigureAwait(false);
            DispatcherInvoke(() => DetailText = detail);
        }
        catch (Exception ex)
        {
            DispatcherInvoke(() => DetailText = L("Detail.Failed", "Failed to build detail view:") + " " + ex.Message);
        }
    }

    private async Task<string> BuildDetailTextAsync(DiffEntryViewModel entry)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Path:      {entry.RelativePath}");
        sb.AppendLine($"Status:    {entry.Status}");
        sb.AppendLine($"Binary:    {entry.IsBinary}");
        sb.AppendLine($"Text:      {entry.IsText}");
        sb.AppendLine($"Size:      {entry.SizeBeforeDisplay}  ->  {entry.SizeAfterDisplay}");
        sb.AppendLine($"Modified:  {entry.ModifiedBeforeDisplay}  ->  {entry.ModifiedAfterDisplay}");
        sb.AppendLine($"Hash:      {entry.HashBeforeDisplay}  ->  {entry.HashAfterDisplay}");
        sb.AppendLine();

        if (entry.IsBinary)
        {
            sb.AppendLine(L("Detail.BinaryChanged", "binary file changed"));
            return sb.ToString();
        }

        if (!entry.IsText && !LooksLikeTextByExtension(entry.RelativePath))
        {
            sb.AppendLine(L("Detail.BinaryChanged", "binary file changed"));
            return sb.ToString();
        }

        string? left = null;
        string? right = null;
        var sourceRoot = (SourcePath ?? string.Empty).Trim();
        var workspace = (WorkspacePath ?? string.Empty).Trim();

        if (entry.Kind != ChangeKind.Added && !string.IsNullOrWhiteSpace(sourceRoot))
            left = Path.Combine(sourceRoot, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));

        if (entry.Kind != ChangeKind.Deleted && !string.IsNullOrWhiteSpace(workspace))
            right = Path.Combine(workspace, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));

        var lines = await TextDiffService.BuildDiffAsync(left, right).ConfigureAwait(false);
        foreach (var line in lines)
        {
            var prefix = line.Kind switch
            {
                DiffLineKind.Added => "+ ",
                DiffLineKind.Removed => "- ",
                DiffLineKind.Header => string.Empty,
                _ => "  "
            };
            sb.AppendLine(prefix + line.Text);
        }

        return sb.ToString();
    }

    private static bool LooksLikeTextByExtension(string path)
    {
        var ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext)) return false;
        return ext.Equals(".txt", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".md", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".json", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".xml", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".yml", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".yaml", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".cs", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".sln", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".slnx", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".props", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".targets", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".config", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".ini", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".cfg", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".ps1", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".bat", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".sh", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".py", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".js", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".ts", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".tsx", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".jsx", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".html", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".css", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".scss", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".csv", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".tsv", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".log", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".gitignore", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".gitattributes", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".editorconfig", StringComparison.OrdinalIgnoreCase);
    }

    private bool TryGetService(out ISandboxService svc)
    {
        if (_service is null)
        {
            SetStatus(L("Status.CoreNotAvailable", "Core service not available (UI only)."), isError: true);
            AppendLog("[error] No ISandboxService implementation found. Add a concrete SandboxService in Core.");
            svc = null!;
            return false;
        }

        svc = _service;
        return true;
    }

    private bool EnsureSession()
    {
        if (HasSession) return true;
        SetStatus(L("Status.NoSessionCreateFirst", "No active session. Create a sandbox first."), isError: true);
        return false;
    }

    private async Task RunBusyAsync(string status, Func<CancellationToken, Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = status;
        try
        {
            using var cts = new CancellationTokenSource();
            await Task.Run(() => action(cts.Token)).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            AppendLog("[canceled] Operation canceled.");
            SetStatus(L("Status.Canceled", "Canceled."));
        }
        catch (Exception ex)
        {
            AppendLog("[error] " + ex);
            SetStatus(L("Status.Error", "Error:") + " " + ex.Message, isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SetStatus(string message, bool isError = false)
    {
        DispatcherInvoke(() =>
        {
            StatusText = message;
            if (isError)
                AppendLog("[error] " + message);
        });
    }

    private void AppendLog(string line)
    {
        var ts = DateTime.Now.ToString("HH:mm:ss");
        var entry = $"[{ts}] {line}{Environment.NewLine}";

        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess())
            AppendLogRaw(entry);
        else
            d.Invoke(() => AppendLogRaw(entry));
    }

    private void AppendLogRaw(string entry)
    {
        const int maxChars = 200_000;
        var next = (_logText ?? string.Empty) + entry;
        if (next.Length > maxChars)
            next = next.Substring(next.Length - maxChars);
        LogText = next;
    }


    private static string L(string key, string fallback) => UiSettingsManager.L(key, fallback);
    private static string Lf(string key, string fallback, params object[] args)
    {
        var fmt = UiSettingsManager.L(key, fallback);
        try { return string.Format(fmt, args); } catch { return fmt; }
    }

    public void RefreshLocalizedTexts()
    {
        // Refresh defaults that were captured at construction time.
        if (string.IsNullOrWhiteSpace(SessionId) && DiffEntries.Count == 0)
        {
            StatusText = L("Status.Ready", "Ready.");
            DetailText = L("Detail.SelectFile", "Select a changed file to see details.");
        }
        else
        {
            // Keep current status/log but refresh the placeholder detail if it was the default.
            var en = "Select a changed file to see details.";
            var ru = "Выберите изменённый файл, чтобы увидеть детали.";
            if (DetailText == en || DetailText == ru)
                DetailText = L("Detail.SelectFile", en);
        }
    }

    public async Task CheckForUpdatesOnStartupAsync()
    {
        try
        {
            if (!FolderSandbox.Gui.App.CurrentConfig.CheckUpdatesOnStartup) return;

            var result = await UpdateChecker.CheckAsync().ConfigureAwait(true);
            if (result == null) return;

            if (result.UpdateAvailable)
            {
                AppendLog($"[update] New version available: {result.LatestVersion} (current {result.CurrentVersion}) {result.ReleaseUrl}");
                StatusText = Lf("Status.UpdateAvailable", "Update available: {0} (current {1}).", result.LatestVersion, result.CurrentVersion);

                var msg = Lf("Update.AvailableMessage",
                    "A new version of FolderSandbox is available: {0} (current: {1}).\nOpen the release page?",
                    result.LatestVersion, result.CurrentVersion);
                var title = L("Update.AvailableTitle", "Update available");
                var answer = MessageBox.Show(msg, title, MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (answer == MessageBoxResult.Yes)
                    UpdateChecker.OpenReleasePage(result.ReleaseUrl);
            }
            else
            {
                AppendLog($"[update] Up to date ({result.CurrentVersion}).");
                StatusText = Lf("Status.UpdateUpToDate", "You are using the latest version ({0}).", result.CurrentVersion);
            }
        }
        catch
        {
            // Silent: update check must never break the app.
        }
    }
    private static void DispatcherInvoke(Action action)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess()) action();
        else d.Invoke(action);
    }

    private static string? NullIfWhiteSpace(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public enum StatusFilterOption
{
    All,
    Added,
    Modified,
    Deleted,
    Renamed
}





