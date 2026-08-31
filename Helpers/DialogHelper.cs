using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DesktopIconManager.Helpers;

public static class DialogHelper
{
    public static string? PromptDialog(Window owner, string title, string prompt, string initialText,
        Brush windowBg, Brush textBrush, Brush accentBrush)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 360,
            Height = 170,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            Background = windowBg,
            Foreground = textBrush,
            ResizeMode = ResizeMode.NoResize,
        };

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock
        {
            Text = prompt,
            FontSize = 14,
            Margin = new Thickness(0, 10, 0, 10),
        });

        var input = new TextBox
        {
            Text = initialText,
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 10),
        };
        input.Focus();
        input.SelectAll();
        panel.Children.Add(input);

        string? result = null;

        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        var confirmBtn = new Button
        {
            Content = "确定",
            Padding = new Thickness(16, 6, 16, 6),
            Margin = new Thickness(0, 0, 10, 0),
            Background = accentBrush,
            Foreground = Brushes.White,
            Cursor = Cursors.Hand,
        };
        confirmBtn.Click += (_, _) =>
        {
            result = input.Text.Trim();
            if (string.IsNullOrEmpty(result))
            {
                MessageBox.Show("名称不能为空。");
                return;
            }

            dialog.Close();
        };
        btnPanel.Children.Add(confirmBtn);

        var cancelBtn = new Button
        {
            Content = "取消",
            Padding = new Thickness(16, 6, 16, 6),
            Background = new SolidColorBrush(Color.FromRgb(0x3a, 0x3a, 0x4a)),
            Foreground = Brushes.White,
            Cursor = Cursors.Hand,
        };
        cancelBtn.Click += (_, _) => dialog.Close();
        btnPanel.Children.Add(cancelBtn);

        panel.Children.Add(btnPanel);
        dialog.Content = panel;

        input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) confirmBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (e.Key == Key.Escape) dialog.Close();
        };

        dialog.ShowDialog();
        return string.IsNullOrEmpty(result) ? null : result;
    }
}
