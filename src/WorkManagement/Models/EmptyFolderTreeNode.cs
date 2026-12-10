using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WorkManagement.Models;

/// <summary>
/// Đại diện cho một nút thư mục trên cây kết quả kiểm tra thư mục trống FTP.
/// </summary>
public class EmptyFolderTreeNode : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isExpanded = true;
    private string _statusText = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = "/";
    public string ProfileName { get; set; } = string.Empty;

    /// <summary>
    /// Cho phép người dùng tích chọn xóa (chỉ true với thư mục thực sự trống hoặc chỉ chứa thư mục con trống).
    /// False đối với node gốc Profile/Root hoặc thư mục cha đang chứa file.
    /// </summary>
    public bool IsCheckable { get; set; }

    public EmptyFolderTreeNode? Parent { get; set; }

    public ObservableCollection<EmptyFolderTreeNode> Children { get; set; } = new();

    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(); }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set { _isExpanded = value; OnPropertyChanged(); }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            bool target = IsCheckable && value;
            if (_isSelected == target) return;

            _isSelected = target;
            OnPropertyChanged();

            // Khi chọn hoặc bỏ chọn một thư mục cha, đồng bộ xuống các thư mục con có thể chọn
            foreach (var child in Children)
            {
                child.SetIsSelectedFromParent(target);
            }

            // Nếu bỏ chọn thư mục con, tự động bỏ chọn thư mục cha để tránh xóa nhầm cha chứa nó
            if (!target)
            {
                Parent?.UncheckFromChild();
            }
        }
    }

    internal void SetIsSelectedFromParent(bool value)
    {
        bool target = IsCheckable && value;
        if (_isSelected != target)
        {
            _isSelected = target;
            OnPropertyChanged(nameof(IsSelected));
        }

        foreach (var child in Children)
        {
            child.SetIsSelectedFromParent(target);
        }
    }

    internal void UncheckFromChild()
    {
        if (_isSelected)
        {
            _isSelected = false;
            OnPropertyChanged(nameof(IsSelected));
        }
        Parent?.UncheckFromChild();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
