using System.Windows;

namespace WorkManagement.Views;

public enum SendPreviewEmailAction
{
    Cancel,
    SendImmediately,
    PreviewBeforeSend
}

public partial class SendPreviewEmailOptionDialog : Window
{
    public SendPreviewEmailAction SelectedAction { get; private set; } = SendPreviewEmailAction.Cancel;

    public SendPreviewEmailOptionDialog(int selectedFileCount, int recipientCount)
    {
        InitializeComponent();
        TxtSummary.Text = $"{selectedFileCount:N0} file được chọn — Gửi tới {recipientCount} địa chỉ email";
    }

    public static SendPreviewEmailAction Show(Window? owner, int selectedFileCount, int recipientCount)
    {
        var dlg = new SendPreviewEmailOptionDialog(selectedFileCount, recipientCount)
        {
            Owner = owner
        };
        dlg.ShowDialog();
        return dlg.SelectedAction;
    }

    private void BtnSendImmediately_Click(object sender, RoutedEventArgs e)
    {
        SelectedAction = SendPreviewEmailAction.SendImmediately;
        DialogResult = true;
        Close();
    }

    private void BtnPreviewBeforeSend_Click(object sender, RoutedEventArgs e)
    {
        SelectedAction = SendPreviewEmailAction.PreviewBeforeSend;
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        SelectedAction = SendPreviewEmailAction.Cancel;
        DialogResult = false;
        Close();
    }
}
