using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopIconManager.Models;
using DesktopIconManager.Services;

namespace DesktopIconManager.Controls;

/// <summary>
/// WPF Icon card control (equivalent to icon_item.py IconWidget).
/// Displays system icon or a colored placeholder with first letter.
/// </summary>
public partial class IconCard : UserControl
{
    public IconItem IconItem { get; }
    public bool SuppressClickOnce { get; set; }
    private readonly IconExtractor _iconExtractor;
    private readonly Action<IconCard> _onClick;
    private readonly Action<IconCard>? _onDoubleClick;
    private readonly Action<IconCard> _onDelete;
    private readonly Action<IconCard>? _onRename;
    private readonly Action<IconCard>? _onCopy;
    private readonly Action<IconCard>? _onPaste;
    private int _iconVisualSize = 48;
    private double _collapsedHeight = 104;

    private static readonly string[] ColorPalette =
    {
        "#e74c3c", "#e67e22", "#f1c40f", "#2ecc71",
        "#1abc9c", "#3498db", "#9b59b6", "#e84393",
        "#00b894", "#6c5ce7", "#fd79a8", "#0984e3",
    };

    public IconCard(
        IconItem iconItem,
        IconExtractor iconExtractor,
        Action<IconCard> onClick,
        Action<IconCard>? onDoubleClick,
        Action<IconCard> onDelete,
        Action<IconCard>? onRename,
        Action<IconCard>? onCopy,
        Action<IconCard>? onPaste)
    {
        IconItem = iconItem;
        _iconExtractor = iconExtractor;
        _onClick = onClick;
        _onDoubleClick = onDoubleClick;
        _onDelete = onDelete;
        _onRename = onRename;
        _onCopy = onCopy;
        _onPaste = onPaste;

        InitializeComponent();

        NameText.Text = iconItem.Name;
        LoadIcon();
        UpdateTooltip();

        MouseLeftButtonUp += (_, _) =>
        {
            if (SuppressClickOnce)
            {
                SuppressClickOnce = false;
                return;
            }

            _onClick(this);
        };
        MouseDoubleClick += (_, _) => _onDoubleClick?.Invoke(this);
    }

    public void UpdateSize(int cellSize)
    {
        Width = cellSize;
        _collapsedHeight = cellSize + 18;
        Height = _collapsedHeight;

        var iconSize = GetIconVisualSize(cellSize);
        _iconVisualSize = (int)iconSize;
        IconBox.Width = iconSize + 4;
        IconBox.Height = iconSize + 4;
        IconImage.Width = iconSize;
        IconImage.Height = iconSize;
        PlaceholderBorder.Width = iconSize;
        PlaceholderBorder.Height = iconSize;
        PlaceholderText.FontSize = Math.Max(12, iconSize * 0.45);
        NameText.FontSize = cellSize >= 120 ? 12 : cellSize <= 64 ? 10 : 11;
        NameText.LineHeight = cellSize >= 120 ? 15 : 14;
        NameText.MaxHeight = NameText.LineHeight * 2;
        LoadIcon();
    }

    private static double GetIconVisualSize(int cellSize)
    {
        if (cellSize >= 120) return 72;
        if (cellSize <= 64) return 32;
        return 48;
    }

    public void RefreshIcon()
    {
        _iconExtractor.ClearCache();
        LoadIcon();
    }

    public void SetSelected(bool selected)
    {
        if (selected)
        {
            CardBorder.BorderBrush = FindResource("AccentBrush") as Brush ?? Brushes.DodgerBlue;
            CardBorder.Background = FindResource("ItemHoverBrush") as Brush ?? new SolidColorBrush(Color.FromArgb(60, 64, 160, 255));
            Height = double.NaN;
            NameText.MaxHeight = double.PositiveInfinity;
            NameText.TextTrimming = TextTrimming.None;
            Panel.SetZIndex(this, 10);
            return;
        }

        CardBorder.BorderBrush = Brushes.Transparent;
        CardBorder.Background = Brushes.Transparent;
        Height = _collapsedHeight;
        NameText.MaxHeight = NameText.LineHeight * 2;
        NameText.TextTrimming = TextTrimming.CharacterEllipsis;
        Panel.SetZIndex(this, 0);
    }

    private void LoadIcon()
    {
        var icon = _iconExtractor.GetIcon(IconItem.Path, IconItem.SourcePath, _iconVisualSize);
        if (icon != null)
        {
            IconImage.Source = icon;
            IconImage.Visibility = Visibility.Visible;
            PlaceholderBorder.Visibility = Visibility.Collapsed;
            return;
        }

        IconImage.Visibility = Visibility.Collapsed;
        PlaceholderBorder.Visibility = Visibility.Visible;

        var name = IconItem.Name;
        var hex = NameToHex(name);
        PlaceholderBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        PlaceholderText.Text = name.Length > 0 ? name[..1].ToUpper() : "?";
    }

    private void UpdateTooltip()
    {
        var tooltip = IconItem.Name;
        if (!string.IsNullOrEmpty(IconItem.SourcePath) && IconItem.SourcePath != IconItem.Path)
            tooltip += $"\n-> {IconItem.SourcePath}";
        else if (System.IO.File.Exists(IconItem.Path) || System.IO.Directory.Exists(IconItem.Path))
            tooltip += $"\n{IconItem.Path}";

        ToolTip = tooltip;
    }

    private static string NameToHex(string name)
    {
        if (string.IsNullOrEmpty(name))
            return ColorPalette[0];

        var hash = name.Sum(c => c);
        return ColorPalette[hash % ColorPalette.Length];
    }

    private void IconContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu menu)
            return;

        var headerBrush = FindResource("HeaderBgBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(0x16, 0x21, 0x3e));
        var textBrush = FindResource("TextBrush") as Brush ?? Brushes.White;
        var accentBrush = FindResource("AccentBrush") as Brush ?? Brushes.DodgerBlue;
        var accentSoftBrush = FindResource("AccentSoftBrush") as Brush ?? Brushes.DimGray;

        menu.Background = headerBrush;
        menu.Foreground = textBrush;
        menu.BorderBrush = accentBrush;
        menu.Resources[SystemColors.MenuBrushKey] = headerBrush;
        menu.Resources[SystemColors.MenuBarBrushKey] = headerBrush;
        menu.Resources[SystemColors.MenuTextBrushKey] = textBrush;
        menu.Resources[SystemColors.ControlBrushKey] = headerBrush;
        menu.Resources[SystemColors.ControlTextBrushKey] = textBrush;
        menu.Resources[SystemColors.WindowBrushKey] = headerBrush;
        menu.Resources[SystemColors.WindowTextBrushKey] = textBrush;
        menu.Resources[SystemColors.HighlightBrushKey] = accentSoftBrush;
        menu.Resources[SystemColors.HighlightTextBrushKey] = Brushes.White;

        var itemStyle = new Style(typeof(MenuItem));
        itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, headerBrush));
        itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, textBrush));
        itemStyle.Setters.Add(new Setter(Control.BorderBrushProperty, accentBrush));
        itemStyle.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
        menu.ItemContainerStyle = itemStyle;
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = IconItem.SourcePath ?? IconItem.Path;
            if (System.IO.File.Exists(path) || System.IO.Directory.Exists(path))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true,
                });
            }
        }
        catch { }
    }

    private void Rename_Click(object sender, RoutedEventArgs e) => _onRename?.Invoke(this);
    private void Copy_Click(object sender, RoutedEventArgs e) => _onCopy?.Invoke(this);
    private void Paste_Click(object sender, RoutedEventArgs e) => _onPaste?.Invoke(this);
    private void Properties_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = IconItem.SourcePath ?? IconItem.Path;
            if (System.IO.File.Exists(path) || System.IO.Directory.Exists(path))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = path,
                    Verb = "properties",
                    UseShellExecute = true,
                });
            }
        }
        catch { }
    }

    private void Delete_Click(object sender, RoutedEventArgs e) => _onDelete(this);
}
