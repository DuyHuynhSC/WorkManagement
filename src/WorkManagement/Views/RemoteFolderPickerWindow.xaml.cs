using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WorkManagement.Helpers;
using WorkManagement.Models;
using WorkManagement.Services;

namespace WorkManagement.Views;

public partial class RemoteFolderPickerWindow : Window
{
    private readonly FtpSettings _settings;
    private readonly FtpCleanupService _ftpService;
    private readonly HashSet<string> _preselectedPaths;
    private readonly Dictionary<string, int> _existingRetentions;
    private bool _isUpdatingSelection;

    public ObservableCollection<FtpFolderNode> RootNodes { get; } = new();
    public List<string> SelectedPaths { get; private set; } = new();
    public Dictionary<string, int> SelectedPathRetentionDays { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public RemoteFolderPickerWindow(
        FtpSettings settings,
        FtpCleanupService ftpService,
        IEnumerable<string> currentPaths,
        IDictionary<string, int>? currentPathRetentionDays = null)
    {
        InitializeComponent();
        _settings = settings;
        _ftpService = ftpService;

        _existingRetentions = RemotePathRetentionHelper.NormalizeRetentionMap(
            currentPathRetentionDays ?? settings.RemotePathRetentionDays);

        var initialPaths = new List<string>();
        if (currentPaths != null) initialPaths.AddRange(currentPaths);
        _preselectedPaths = new HashSet<string>(
            FtpCleanupService.NormalizeRemotePaths(initialPaths),
            StringComparer.OrdinalIgnoreCase);

        // Nếu có các thư mục con cụ thể trong _existingRetentions (ngoài "/"), giữ preselected của chúng nếu currentPaths khớp
        var rootNode = new FtpFolderNode
        {
            Name = "Thư mục gốc",
            FullPath = "/",
            IsSelected = _preselectedPaths.Contains("/"),
            RetentionDays = ResolveInitialNodeRetention("/")
        };
        HookNodeEvents(rootNode);
        rootNode.Children.Add(new FtpFolderNode { Name = "Đang tải...", IsPlaceholder = true });

        RootNodes.Add(rootNode);
        FolderTreeView.ItemsSource = RootNodes;

        Loaded += async (_, _) =>
        {
            await LoadChildrenAsync(rootNode);
            rootNode.IsExpanded = true;
            UpdateSelectedSummary();
        };
    }

    private int ResolveInitialNodeRetention(string fullPath)
    {
        string normalized = RemotePathRetentionHelper.NormalizePath(fullPath);
        if (_existingRetentions.TryGetValue(normalized, out int savedDays) && savedDays >= 0)
        {
            return savedDays;
        }

        return RemotePathRetentionHelper.GetDefaultRetentionDaysForPath(normalized, _settings.RetentionDays);
    }

    private void HookNodeEvents(FtpFolderNode node)
    {
        node.PropertyChanged -= Node_PropertyChanged;
        node.PropertyChanged += Node_PropertyChanged;

        node.Children.CollectionChanged -= Children_CollectionChanged;
        node.Children.CollectionChanged += Children_CollectionChanged;

        foreach (var child in node.Children)
        {
            HookNodeEvents(child);
        }
    }

    private void Children_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
        {
            foreach (FtpFolderNode item in e.NewItems)
            {
                HookNodeEvents(item);
            }
        }
    }

    private async void FolderTreeViewItem_Expanded(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is TreeViewItem item && item.DataContext is FtpFolderNode node)
        {
            await LoadChildrenAsync(node);
        }
    }

    private void FolderTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        UpdateSelectedSummary();
    }

    private static bool IsInsideRetentionEditor(DependencyObject? source)
    {
        DependencyObject? current = source;
        while (current != null)
        {
            if (current is TextBox or Button)
            {
                return true;
            }
            if (current is FrameworkElement fe && fe.Name == "RetentionEditorPanel")
            {
                return true;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private void FolderRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is CheckBox || IsInsideRetentionEditor(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (sender is FrameworkElement element && element.DataContext is FtpFolderNode node && !node.IsPlaceholder)
        {
            node.IsSelected = !node.IsSelected;
            e.Handled = true;
        }
    }

    private void TreeViewItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideRetentionEditor(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (sender is TreeViewItem item && item.DataContext is FtpFolderNode node && !node.IsPlaceholder)
        {
            e.Handled = true;
            _isUpdatingSelection = true;
            try
            {
                foreach (var root in RootNodes)
                {
                    UncheckAll(root);
                }
                node.IsSelected = true;
            }
            finally
            {
                _isUpdatingSelection = false;
            }

            BtnConfirm_Click(sender, e);
        }
    }

    private void NumericTextBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsDigit);
    }

    private void RetentionTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is FtpFolderNode node)
        {
            node.CommitRetentionText();
            UpdateSelectedSummary();
        }
    }

    private void BtnDecNodeRetention_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement fe && fe.DataContext is FtpFolderNode node && !node.IsPlaceholder)
        {
            if (node.RetentionDays > 0)
            {
                node.RetentionDays--;
            }
            UpdateSelectedSummary();
        }
    }

    private void BtnIncNodeRetention_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement fe && fe.DataContext is FtpFolderNode node && !node.IsPlaceholder)
        {
            node.RetentionDays++;
            UpdateSelectedSummary();
        }
    }

    private async System.Threading.Tasks.Task LoadChildrenAsync(FtpFolderNode parentNode)
    {
        if (parentNode.ChildrenLoaded || parentNode.IsPlaceholder) return;

        try
        {
            StatusText.Text = $"Đang tải {parentNode.FullPath}...";
            var children = await _ftpService.GetSubDirectoriesAsync(_settings, parentNode.FullPath);
            parentNode.Children.Clear();
            foreach (var child in children)
            {
                child.FullPath = RemotePathRetentionHelper.NormalizePath(child.FullPath);
                child.RetentionDays = ResolveInitialNodeRetention(child.FullPath);
                if (_preselectedPaths.Contains(child.FullPath))
                {
                    child.IsSelected = true;
                }
                parentNode.Children.Add(child);
            }
            parentNode.ChildrenLoaded = true;
            UpdateSelectedSummary();
        }
        catch (Exception ex)
        {
            StatusText.Text = "Lỗi tải thư mục.";
            MessageBox.Show($"Không thể tải thư mục '{parentNode.FullPath}':\n{ex.Message}", "Lỗi FTP", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Node_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FtpFolderNode.RetentionDays))
        {
            UpdateSelectedSummary();
            return;
        }

        if (_isUpdatingSelection || e.PropertyName != nameof(FtpFolderNode.IsSelected)) return;
        if (sender is not FtpFolderNode node) return;

        _isUpdatingSelection = true;
        try
        {
            if (node.FullPath != "/" && node.IsSelected)
            {
                // Khi tích chọn thư mục con, tự động bỏ chọn Thư mục gốc ("/")
                var root = RootNodes.FirstOrDefault(n => n.FullPath == "/");
                if (root != null)
                {
                    root.IsSelected = false;
                }
            }
            else if (node.FullPath == "/" && node.IsSelected)
            {
                // Khi tích chọn Thư mục gốc, tự động bỏ chọn tất cả thư mục con bên dưới
                UncheckAllChildren(node);
            }
        }
        finally
        {
            _isUpdatingSelection = false;
        }

        UpdateSelectedSummary();
    }

    private static void UncheckAll(FtpFolderNode node)
    {
        if (node.IsPlaceholder) return;
        node.IsSelected = false;
        foreach (var child in node.Children)
        {
            UncheckAll(child);
        }
    }

    private static void UncheckAllChildren(FtpFolderNode parent)
    {
        foreach (var child in parent.Children)
        {
            if (!child.IsPlaceholder)
            {
                child.IsSelected = false;
                UncheckAllChildren(child);
            }
        }
    }

    private void UpdateSelectedSummary()
    {
        var collected = new List<FtpFolderNode>();
        foreach (var node in RootNodes)
        {
            CollectSelectedNodes(node, collected);
        }

        if (collected.Count > 1 && collected.Any(n => n.FullPath == "/"))
        {
            collected.RemoveAll(n => n.FullPath == "/");
        }

        if (collected.Count == 0)
        {
            if (FolderTreeView.SelectedItem is FtpFolderNode highlighted && !highlighted.IsPlaceholder)
            {
                StatusText.Text = $"Đang trỏ: {highlighted.FullPath} (+{highlighted.RetentionDays} ngày)";
            }
            else
            {
                StatusText.Text = "Chưa chọn thư mục nào.";
            }
        }
        else
        {
            string pathsDisplay = string.Join(", ", collected.Take(2).Select(n => $"{n.FullPath} (+{n.RetentionDays}d)"));
            if (collected.Count > 2) pathsDisplay += $", ... (+{collected.Count - 2})";
            StatusText.Text = $"Đã chọn ({collected.Count}): {pathsDisplay}";
        }
    }

    private void BtnConfirm_Click(object sender, RoutedEventArgs e)
    {
        var collected = new List<FtpFolderNode>();
        foreach (var node in RootNodes)
        {
            CollectSelectedNodes(node, collected);
        }

        // 1. Nếu có cả "/" và các thư mục con khác, ưu tiên thư mục con được chọn cụ thể
        if (collected.Count > 1 && collected.Any(n => n.FullPath == "/"))
        {
            collected.RemoveAll(n => n.FullPath == "/");
        }

        // 2. Nếu người dùng chưa tick checkbox nào hoặc chỉ có "/" từ trước,
        // nhưng đang click highlight vào một thư mục con cụ thể thì ưu tiên thư mục con đó
        if (collected.Count == 0 || (collected.Count == 1 && collected[0].FullPath == "/"))
        {
            if (FolderTreeView.SelectedItem is FtpFolderNode highlighted && !highlighted.IsPlaceholder && highlighted.FullPath != "/")
            {
                collected.Clear();
                collected.Add(highlighted);
            }
        }

        if (collected.Count == 0)
        {
            MessageBox.Show("Vui lòng tích chọn hoặc nhấp chọn ít nhất 1 thư mục!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var retentionMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var rawPaths = new List<string>();
        foreach (var node in collected)
        {
            node.CommitRetentionText();
            string normPath = RemotePathRetentionHelper.NormalizePath(node.FullPath);
            rawPaths.Add(normPath);
            retentionMap[normPath] = node.RetentionDays;
        }

        SelectedPaths = FtpCleanupService.NormalizeRemotePaths(rawPaths).ToList();
        SelectedPathRetentionDays = new Dictionary<string, int>(retentionMap, StringComparer.OrdinalIgnoreCase);
        foreach (string path in SelectedPaths)
        {
            if (!SelectedPathRetentionDays.ContainsKey(path))
            {
                SelectedPathRetentionDays[path] = ResolveInitialNodeRetention(path);
            }
        }

        DialogResult = true;
        Close();
    }

    private static void CollectSelectedNodes(FtpFolderNode node, List<FtpFolderNode> result)
    {
        if (node.IsPlaceholder) return;
        if (node.IsSelected)
        {
            result.Add(node);
        }
        foreach (var child in node.Children)
        {
            CollectSelectedNodes(child, result);
        }
    }
}
