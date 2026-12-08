using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WorkManagement.Models;

public class FtpFolderNode : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isExpanded;
    private int _retentionDays = 1;
    private string _retentionDaysText = "1";

    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = "/";
    public bool IsPlaceholder { get; set; }
    public bool ChildrenLoaded { get; set; }

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set { _isExpanded = value; OnPropertyChanged(); }
    }

    public int RetentionDays
    {
        get => _retentionDays;
        set
        {
            int safe = value < 0 ? 0 : value;
            _retentionDays = safe;
            _retentionDaysText = safe.ToString();
            OnPropertyChanged();
            OnPropertyChanged(nameof(RetentionDaysText));
        }
    }

    public string RetentionDaysText
    {
        get => _retentionDaysText;
        set
        {
            _retentionDaysText = value ?? string.Empty;
            OnPropertyChanged();
            if (int.TryParse(_retentionDaysText.Trim(), out int parsed) && parsed >= 0)
            {
                _retentionDays = parsed;
                OnPropertyChanged(nameof(RetentionDays));
            }
        }
    }

    public void CommitRetentionText()
    {
        if (int.TryParse(_retentionDaysText.Trim(), out int parsed) && parsed >= 0)
        {
            _retentionDays = parsed;
        }
        _retentionDaysText = _retentionDays.ToString();
        OnPropertyChanged(nameof(RetentionDays));
        OnPropertyChanged(nameof(RetentionDaysText));
    }

    public ObservableCollection<FtpFolderNode> Children { get; set; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
