using System.Windows;
using System.Windows.Controls;

namespace WorkManagement.Helpers;

public static class DialogHostHelper
{
    public static bool? ShowContentDialog(
        Window? owner,
        string title,
        UserControl content,
        double width,
        double height,
        double minWidth = 480,
        double minHeight = 400)
    {
        var window = new Window
        {
            Title = title,
            Width = width,
            Height = height,
            MinWidth = minWidth,
            MinHeight = minHeight,
            Owner = owner,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Content = content,
            Style = Application.Current?.TryFindResource("AppWindowStyle") as Style
        };
        return window.ShowDialog();
    }
}
