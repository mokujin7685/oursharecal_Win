using System.Windows;
using System.Windows.Controls;

namespace ourShareCal_WIN.Views;

/// <summary>버튼 여러 개 중 하나 고르기 (취소 = null)</summary>
public static class ChoiceDialog
{
    public static string? Ask(Window owner, string title, string message, params (string value, string label)[] options)
    {
        string? result = null;
        var w = new Window
        {
            Title = title,
            Owner = owner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("AppFont"),
        };
        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20), MinWidth = 300 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 340, Margin = new Thickness(0, 0, 0, 16) });
        foreach (var (value, label) in options)
        {
            var b = new Button { Content = label, Height = 34, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 6) };
            b.Click += (_, _) =>
            {
                result = value;
                w.DialogResult = true;
            };
            panel.Children.Add(b);
        }
        panel.Children.Add(new Button { Content = "취소", IsCancel = true, Height = 34, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 0) });
        w.Content = panel;
        w.ShowDialog();
        return result;
    }
}
