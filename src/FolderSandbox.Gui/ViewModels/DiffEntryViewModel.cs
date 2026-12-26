using FolderSandbox.Core.Models;

namespace FolderSandbox.Gui.ViewModels;

public sealed class DiffEntryViewModel : ObservableObject
{
    private bool _isSelected;

    public DiffEntryViewModel(DiffEntry entry)
    {
        Entry = entry ?? throw new ArgumentNullException(nameof(entry));
        _isSelected = entry.Kind is ChangeKind.Added or ChangeKind.Modified or ChangeKind.Renamed;
    }

    public DiffEntry Entry { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public ChangeKind Kind => Entry.Kind;
    public string Status => Entry.Kind.ToString();
    public string RelativePath => Entry.RelativePath;
    public long? SizeBefore => Entry.SizeBefore;
    public long? SizeAfter => Entry.SizeAfter;
    public DateTimeOffset? ModifiedBeforeUtc => Entry.ModifiedBeforeUtc;
    public DateTimeOffset? ModifiedAfterUtc => Entry.ModifiedAfterUtc;
    public string? HashBefore => Entry.HashBefore;
    public string? HashAfter => Entry.HashAfter;
    public bool IsBinary => Entry.IsBinary;
    public bool IsText => Entry.IsText;

    public string SizeBeforeDisplay => FormatSize(SizeBefore);
    public string SizeAfterDisplay => FormatSize(SizeAfter);
    public string ModifiedBeforeDisplay => FormatTime(ModifiedBeforeUtc);
    public string ModifiedAfterDisplay => FormatTime(ModifiedAfterUtc);
    public string HashBeforeDisplay => HashBefore ?? string.Empty;
    public string HashAfterDisplay => HashAfter ?? string.Empty;

    private static string FormatSize(long? bytes)
    {
        if (bytes is null) return string.Empty;
        double v = bytes.Value;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        int u = 0;
        while (v >= 1024 && u < units.Length - 1)
        {
            v /= 1024;
            u++;
        }
        return u == 0 ? $"{bytes.Value} B" : $"{v:0.##} {units[u]}";
    }

    private static string FormatTime(DateTimeOffset? value)
        => value is null ? string.Empty : value.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
}
