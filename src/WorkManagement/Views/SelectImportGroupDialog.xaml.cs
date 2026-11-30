using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MaterialDesignThemes.Wpf;

namespace WorkManagement.Views;

public class ImportGroupOptionItem : INotifyPropertyChanged
{
    private bool _isSelected = true;

    public string RawKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public int ItemCount { get; set; }
    public string UnitLabel { get; set; } = string.Empty;
    public string CountBadgeText => $"{ItemCount} {UnitLabel}";

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
}

public partial class SelectImportGroupDialog : Window
{
    private readonly ObservableCollection<ImportGroupOptionItem> _items = new();
    private readonly ICollectionView _itemsView;
    private readonly string _roleLabel;
    private readonly string _unitLabel;
    private string _searchQuery = string.Empty;

    public HashSet<string> SelectedKeys { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public SelectImportGroupDialog(
        string title,
        string headerTitle,
        string headerSubtitle,
        string searchHint,
        string roleLabel,
        string unitLabel,
        string emptyAssignSubtitle,
        string footerHelp,
        IEnumerable<string?> rawKeys,
        IEnumerable<string>? previouslySelected = null,
        PackIconKind headerIcon = PackIconKind.AccountFilterOutline)
    {
        InitializeComponent();

        _roleLabel = roleLabel;
        _unitLabel = unitLabel;

        Title = title;
        HeaderIcon.Kind = headerIcon;
        TxtHeaderTitle.Text = headerTitle;
        TxtSubtitle.Text = headerSubtitle;
        HintAssist.SetHint(TxtSearch, searchHint);
        TxtFooterHelp.Text = footerHelp;

        var keyList = rawKeys?.ToList() ?? new List<string?>();
        var grouped = keyList
            .GroupBy(k => (k ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key);

        var prevSet = previouslySelected != null
            ? new HashSet<string>(previouslySelected, StringComparer.OrdinalIgnoreCase)
            : null;

        foreach (var group in grouped)
        {
            string rawKey = group.Key;
            _items.Add(new ImportGroupOptionItem
            {
                RawKey = rawKey,
                DisplayName = string.IsNullOrEmpty(rawKey) ? "(Chưa phân công)" : rawKey,
                Subtitle = string.IsNullOrEmpty(rawKey) ? emptyAssignSubtitle : $"{roleLabel}: {rawKey}",
                ItemCount = group.Count(),
                UnitLabel = unitLabel,
                IsSelected = prevSet == null || prevSet.Contains(rawKey)
            });
        }

        _itemsView = CollectionViewSource.GetDefaultView(_items);
        _itemsView.Filter = FilterItem;
        ListItems.ItemsSource = _itemsView;

        TxtHeaderBadge.Text = $"{_items.Count} người ({keyList.Count} {unitLabel})";
        UpdateSelectionStatus();
    }

    private bool FilterItem(object obj)
    {
        if (obj is not ImportGroupOptionItem item) return false;
        if (string.IsNullOrWhiteSpace(_searchQuery)) return true;

        return item.DisplayName.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
               item.RawKey.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase);
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchQuery = TxtSearch.Text?.Trim() ?? string.Empty;
        BtnClearSearch.Visibility = string.IsNullOrEmpty(_searchQuery) ? Visibility.Collapsed : Visibility.Visible;
        _itemsView.Refresh();
    }

    private void BtnClearSearch_Click(object sender, RoutedEventArgs e) => TxtSearch.Clear();

    private void BtnSelectAll_Click(object sender, RoutedEventArgs e) => SetAllVisible(true);

    private void BtnDeselectAll_Click(object sender, RoutedEventArgs e) => SetAllVisible(false);

    private void SetAllVisible(bool selected)
    {
        foreach (var item in _itemsView.Cast<ImportGroupOptionItem>())
        {
            item.IsSelected = selected;
        }
        UpdateSelectionStatus();
    }

    private void ItemCheckBox_Click(object sender, RoutedEventArgs e) => UpdateSelectionStatus();

    private void UpdateSelectionStatus()
    {
        int selected = _items.Count(t => t.IsSelected);
        int selectedUnits = _items.Where(t => t.IsSelected).Sum(t => t.ItemCount);
        TxtSelectionStatus.Text = $"Đã chọn: {selected}/{_items.Count} ({selectedUnits} {_unitLabel})";
    }

    private void BtnConfirm_Click(object sender, RoutedEventArgs e)
    {
        var selected = _items.Where(t => t.IsSelected).Select(t => t.RawKey).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(
                this,
                $"Vui lòng chọn ít nhất một {_roleLabel.ToLowerInvariant()} để import.",
                $"Chưa chọn {_roleLabel.ToLowerInvariant()}",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        SelectedKeys = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
