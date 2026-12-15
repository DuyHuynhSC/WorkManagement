using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WorkManagement.Services;

namespace WorkManagement.Views;

public partial class EmailPreviewWindow : Window
{
    private readonly IReadOnlyList<string> _initialRecipients;
    private readonly string _initialSubject;
    private readonly string _initialHtml;
    private string _currentHtml;
    private bool _isSyncingTabs;
    private bool _browserLoaded;

    public List<string> EditedRecipients { get; private set; } = new();
    public string EditedSubject { get; private set; } = string.Empty;
    public string EditedHtmlBody { get; private set; } = string.Empty;

    public EmailPreviewWindow(
        IEnumerable<string> initialRecipients,
        string initialSubject,
        string initialHtml)
    {
        InitializeComponent();

        _initialRecipients = initialRecipients?
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim())
            .ToList() ?? new List<string>();
        _initialSubject = initialSubject ?? string.Empty;
        _initialHtml = initialHtml ?? string.Empty;
        _currentHtml = _initialHtml;

        TxtRecipients.Text = string.Join("; ", _initialRecipients);
        TxtSubject.Text = _initialSubject;
        TxtHtmlSource.Text = _currentHtml;

        EmailWebBrowser.LoadCompleted += (_, _) => _browserLoaded = true;
        Loaded += (_, _) => LoadHtmlIntoBrowser(_currentHtml);
    }

    private void LoadHtmlIntoBrowser(string html)
    {
        _browserLoaded = false;
        string editableHtml = EmailNotificationService.PrepareEditablePreviewHtml(html);
        EmailWebBrowser.NavigateToString(editableHtml);
    }

    private string ExtractHtmlFromBrowser()
    {
        if (!_browserLoaded || EmailWebBrowser.Document == null)
        {
            return _currentHtml;
        }

        try
        {
            object? result = EmailWebBrowser.InvokeScript("__wmGetCleanHtml");
            if (result is string clean && !string.IsNullOrWhiteSpace(clean))
            {
                return EmailNotificationService.SanitizeEditedHtml(clean);
            }
        }
        catch
        {
            try
            {
                object? fallback = EmailWebBrowser.InvokeScript("eval", new object[] { "document.documentElement.outerHTML" });
                if (fallback is string raw && !string.IsNullOrWhiteSpace(raw))
                {
                    return EmailNotificationService.SanitizeEditedHtml("<!DOCTYPE html>\n" + raw);
                }
            }
            catch
            {
                // Ignore script fallback errors and keep _currentHtml
            }
        }

        return _currentHtml;
    }

    private void PreviewTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingTabs || e.Source != PreviewTabControl || !IsLoaded) return;

        _isSyncingTabs = true;
        try
        {
            if (PreviewTabControl.SelectedItem == TabHtmlSource)
            {
                _currentHtml = ExtractHtmlFromBrowser();
                TxtHtmlSource.Text = _currentHtml;
            }
            else if (PreviewTabControl.SelectedItem == TabVisualEdit)
            {
                _currentHtml = EmailNotificationService.SanitizeEditedHtml(TxtHtmlSource.Text);
                LoadHtmlIntoBrowser(_currentHtml);
            }
        }
        finally
        {
            _isSyncingTabs = false;
        }
    }

    private void BtnResetDefault_Click(object sender, RoutedEventArgs e)
    {
        TxtRecipients.Text = string.Join("; ", _initialRecipients);
        TxtSubject.Text = _initialSubject;
        _currentHtml = _initialHtml;
        TxtHtmlSource.Text = _currentHtml;

        if (PreviewTabControl.SelectedItem == TabVisualEdit)
        {
            LoadHtmlIntoBrowser(_currentHtml);
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void BtnSendEmail_Click(object sender, RoutedEventArgs e)
    {
        var recipients = EmailNotificationService.ParseRecipientEmails(TxtRecipients.Text);
        if (recipients.Count == 0)
        {
            MessageBox.Show(
                this,
                "Danh sách người nhận không hợp lệ hoặc đang trống. Vui lòng nhập ít nhất 1 địa chỉ email.",
                "Thiếu Người Nhận",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            TxtRecipients.Focus();
            return;
        }

        string subject = TxtSubject.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(subject))
        {
            MessageBox.Show(
                this,
                "Tiêu đề email (Subject) không được để trống.",
                "Thiếu Tiêu Đề",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            TxtSubject.Focus();
            return;
        }

        string finalHtml = PreviewTabControl.SelectedItem == TabHtmlSource
            ? EmailNotificationService.SanitizeEditedHtml(TxtHtmlSource.Text)
            : ExtractHtmlFromBrowser();

        EditedRecipients = recipients;
        EditedSubject = subject;
        EditedHtmlBody = finalHtml;

        DialogResult = true;
        Close();
    }
}
