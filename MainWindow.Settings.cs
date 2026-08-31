using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using DesktopIconManager.Models;
using DesktopIconManager.Services;

namespace DesktopIconManager;

public partial class MainWindow
{
    private void ThemeBtn_Click(object sender, RoutedEventArgs e) => ShowThemeDialog();

    private void ShowThemeDialog()
    {
        var dialog = new Window
        {
            Title = "设置",
            Width = 868,
            Height = 399,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Background = WindowBgBrush,
            Foreground = TextBrush,
            ResizeMode = ResizeMode.NoResize,
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(460) });
        var leftPanel = new StackPanel { Margin = new Thickness(20, 20, 10, 20), MinWidth = 290 };
        var rightPanel = new StackPanel { Margin = new Thickness(10, 20, 20, 20) };
        Grid.SetColumn(leftPanel, 0);
        Grid.SetColumn(rightPanel, 1);
        grid.Children.Add(leftPanel);
        grid.Children.Add(rightPanel);

        leftPanel.Children.Add(new TextBlock
        {
            Text = "设置管理根目录、主题颜色和背景透明度。",
            Margin = new Thickness(0, 0, 0, 10),
        });

        var currentTheme = Config.Theme;
        var currentCustomColors = new Dictionary<string, string>(Config.CustomColors);
        var themeVar = currentTheme;
        var opacityVar = BackgroundAlpha;
        var cornerRadiusVar = WindowCornerRadius;
        var categoryFontSizeVar = CategoryFontSize;
        var categoryLayoutVar = CategoryLayout;
        var iconColumnGapVar = IconColumnGap;
        var iconRowGapVar = IconRowGap;
        var rootDirVar = _configMgr.GetRootDir() ?? string.Empty;
        dialog.FontSize = categoryFontSizeVar;

        var rootPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 8) };
        rootPanel.Children.Add(new TextBlock
        {
            Text = "管理根目录",
            VerticalAlignment = VerticalAlignment.Center,
            Width = 70,
            FontSize = 12,
        });
        var rootInput = new TextBox
        {
            Text = rootDirVar,
            Width = 230,
            FontSize = 11,
            IsReadOnly = true,
            Margin = new Thickness(0, 0, 6, 0),
        };
        rootPanel.Children.Add(rootInput);
        var chooseRootBtn = new Button
        {
            Content = "选择",
            Padding = new Thickness(8, 2, 8, 2),
            FontSize = 11,
            Cursor = Cursors.Hand,
            Background = AccentSoftBrush,
            Foreground = TextBrush,
        };
        chooseRootBtn.Click += (_, _) =>
        {
            if (PickFolder(firstRun: false, out var selectedRoot) && selectedRoot != null)
            {
                if (ApplyRootDirectory(selectedRoot))
                {
                    rootDirVar = selectedRoot;
                    rootInput.Text = selectedRoot;
                    MessageBox.Show("管理根目录已切换。", "设置",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        };
        rootPanel.Children.Add(chooseRootBtn);
        leftPanel.Children.Add(rootPanel);
        leftPanel.Children.Add(new TextBlock
        {
            Text = "根目录下的每个文件夹会对应一个分类；\n添加、删除、重命名分类会同步到这些文件夹，图标操作会同步到对应分类文件夹内。",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11,
            Foreground = MutedTextBrush,
            Margin = new Thickness(0, 0, 0, 10),
        });
        leftPanel.Children.Add(new Separator { Margin = new Thickness(0, 6, 0, 10) });

        var layoutPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
        layoutPanel.Children.Add(new TextBlock
        {
            Text = "分类布局",
            VerticalAlignment = VerticalAlignment.Center,
            Width = 70,
            FontSize = 12,
        });
        var layoutOptions = new (string key, string label)[]
        {
            (CategoryLayoutTop, "顶部"),
            (CategoryLayoutBottom, "底部"),
            (CategoryLayoutLeft, "左侧"),
            (CategoryLayoutRight, "右侧"),
        };
        var layoutCombo = new ComboBox
        {
            Width = 120,
            FontSize = 12,
            Background = Brushes.White,
            Foreground = Brushes.Black,
        };
        layoutCombo.Resources[SystemColors.WindowBrushKey] = Brushes.White;
        layoutCombo.Resources[SystemColors.WindowTextBrushKey] = Brushes.Black;
        layoutCombo.Resources[SystemColors.ControlBrushKey] = Brushes.White;
        layoutCombo.Resources[SystemColors.ControlTextBrushKey] = Brushes.Black;
        foreach (var (_, label) in layoutOptions)
            layoutCombo.Items.Add(label);
        layoutCombo.SelectedIndex = Math.Max(0, Array.FindIndex(layoutOptions, item => item.key == categoryLayoutVar));
        layoutCombo.SelectionChanged += (_, _) =>
        {
            if (layoutCombo.SelectedIndex < 0)
                return;

            categoryLayoutVar = layoutOptions[layoutCombo.SelectedIndex].key;
            ApplyCategoryLayout(categoryLayoutVar);
            UpdateIconGrid(_currentCategory);
        };
        layoutPanel.Children.Add(layoutCombo);
        rightPanel.Children.Add(layoutPanel);

        var themes = new Dictionary<string, string>
        {
            ["midnight"] = "午夜蓝",
            ["forest"] = "森林绿",
            ["sunset"] = "日落橙",
            ["blaze"] = "烈焰红",
            ["sakura"] = "樱花粉",
            ["violet"] = "紫罗兰",
            ["concrete"] = "水泥灰",
            ["onyx"] = "纯黑",
        };
        var colorRows = new List<(Border preview, string key)>();

        void RefreshColorPreviews()
        {
            foreach (var (preview, key) in colorRows)
            {
                var hex = GetThemeHex(key, themeVar, currentCustomColors);
                preview.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
            }
        }

        var themeGrid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        for (var ti = 0; ti < 4; ti++)
            themeGrid.ColumnDefinitions.Add(new ColumnDefinition());
        themeGrid.RowDefinitions.Add(new RowDefinition());
        themeGrid.RowDefinitions.Add(new RowDefinition());

        var tiIdx = 0;
        foreach (var (key, displayName) in themes)
        {
            var radio = new RadioButton
            {
                Content = displayName,
                IsChecked = themeVar == key,
                GroupName = "themeGroup",
                Margin = new Thickness(2, 3, 2, 3),
                Foreground = TextBrush,
            };
            radio.Checked += (_, _) =>
            {
                themeVar = key;
                currentCustomColors.Clear();
                ApplyThemeOverrides(opacityVar, themeVar, currentCustomColors);
                RefreshColorPreviews();
            };
            Grid.SetRow(radio, tiIdx / 4);
            Grid.SetColumn(radio, tiIdx % 4);
            themeGrid.Children.Add(radio);
            tiIdx++;
        }
        rightPanel.Children.Add(themeGrid);

        rightPanel.Children.Add(new Separator { Margin = new Thickness(0, 10, 0, 10) });

        var opacityPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
        opacityPanel.Children.Add(new TextBlock
        {
            Text = "背景透明度",
            VerticalAlignment = VerticalAlignment.Center,
            Width = 70,
            FontSize = 12,
        });
        var opacitySlider = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            Value = opacityVar * 100,
            Width = 200,
            TickFrequency = 5,
            IsSnapToTickEnabled = true,
        };
        opacityPanel.Children.Add(opacitySlider);
        var opacityLabel = new TextBlock
        {
            Text = $" {(int)Math.Round(opacitySlider.Value)}%",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(5, 0, 5, 0),
            FontSize = 12,
        };
        opacitySlider.ValueChanged += (_, _) =>
        {
            opacityVar = opacitySlider.Value / 100.0;
            opacityLabel.Text = $" {(int)Math.Round(opacitySlider.Value)}%";
            ApplyThemeOverrides(opacityVar);
        };
        opacityPanel.Children.Add(opacityLabel);
        leftPanel.Children.Add(opacityPanel);

        var cornerPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
        cornerPanel.Children.Add(new TextBlock
        {
            Text = "窗口圆角",
            VerticalAlignment = VerticalAlignment.Center,
            Width = 70,
            FontSize = 12,
        });
        var cornerSlider = new Slider
        {
            Minimum = 0,
            Maximum = 32,
            Value = cornerRadiusVar,
            Width = 200,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
        };
        cornerPanel.Children.Add(cornerSlider);
        var cornerLabel = new TextBlock
        {
            Text = $" {(int)Math.Round(cornerSlider.Value)}px",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(5, 0, 5, 0),
            FontSize = 12,
        };
        cornerSlider.ValueChanged += (_, _) =>
        {
            cornerRadiusVar = cornerSlider.Value;
            cornerLabel.Text = $" {(int)Math.Round(cornerSlider.Value)}px";
            ApplyWindowCornerRadius(cornerRadiusVar);
        };
        cornerPanel.Children.Add(cornerLabel);
        leftPanel.Children.Add(cornerPanel);

        var categoryFontPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
        categoryFontPanel.Children.Add(new TextBlock
        {
            Text = "分类字号",
            VerticalAlignment = VerticalAlignment.Center,
            Width = 70,
            FontSize = 12,
        });
        var categoryFontSlider = new Slider
        {
            Minimum = 10,
            Maximum = 22,
            Value = categoryFontSizeVar,
            Width = 200,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
        };
        categoryFontPanel.Children.Add(categoryFontSlider);
        var categoryFontLabel = new TextBlock
        {
            Text = $" {(int)Math.Round(categoryFontSlider.Value)}px",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(5, 0, 5, 0),
            FontSize = 12,
        };
        categoryFontSlider.ValueChanged += (_, _) =>
        {
            categoryFontSizeVar = categoryFontSlider.Value;
            dialog.FontSize = categoryFontSizeVar;
            categoryFontLabel.Text = $" {(int)Math.Round(categoryFontSlider.Value)}px";
            _categoryFontSizePreview = categoryFontSizeVar;
            RefreshCategoryTabs();
        };
        categoryFontPanel.Children.Add(categoryFontLabel);
        leftPanel.Children.Add(categoryFontPanel);

        var columnGapPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
        columnGapPanel.Children.Add(new TextBlock
        {
            Text = "图标列距",
            VerticalAlignment = VerticalAlignment.Center,
            Width = 70,
            FontSize = 12,
        });
        var columnGapSlider = new Slider
        {
            Minimum = 0,
            Maximum = 60,
            Value = iconColumnGapVar,
            Width = 200,
            TickFrequency = 2,
            IsSnapToTickEnabled = true,
        };
        columnGapPanel.Children.Add(columnGapSlider);
        var columnGapLabel = new TextBlock
        {
            Text = $" {(int)Math.Round(columnGapSlider.Value)}px",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(5, 0, 5, 0),
            FontSize = 12,
        };
        columnGapSlider.ValueChanged += (_, _) =>
        {
            iconColumnGapVar = columnGapSlider.Value;
            columnGapLabel.Text = $" {(int)Math.Round(columnGapSlider.Value)}px";
            _iconColumnGapPreview = iconColumnGapVar;
            UpdateIconGrid(_currentCategory);
        };
        columnGapPanel.Children.Add(columnGapLabel);
        leftPanel.Children.Add(columnGapPanel);

        var rowGapPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
        rowGapPanel.Children.Add(new TextBlock
        {
            Text = "图标行距",
            VerticalAlignment = VerticalAlignment.Center,
            Width = 70,
            FontSize = 12,
        });
        var rowGapSlider = new Slider
        {
            Minimum = 0,
            Maximum = 60,
            Value = iconRowGapVar,
            Width = 200,
            TickFrequency = 2,
            IsSnapToTickEnabled = true,
        };
        rowGapPanel.Children.Add(rowGapSlider);
        var rowGapLabel = new TextBlock
        {
            Text = $" {(int)Math.Round(rowGapSlider.Value)}px",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(5, 0, 5, 0),
            FontSize = 12,
        };
        rowGapSlider.ValueChanged += (_, _) =>
        {
            iconRowGapVar = rowGapSlider.Value;
            rowGapLabel.Text = $" {(int)Math.Round(rowGapSlider.Value)}px";
            _iconRowGapPreview = iconRowGapVar;
            UpdateIconGrid(_currentCategory);
        };
        rowGapPanel.Children.Add(rowGapLabel);
        leftPanel.Children.Add(rowGapPanel);
        leftPanel.Children.Add(new Separator { Margin = new Thickness(0, 10, 0, 10) });

        var colorFields = new (string key, string label)[]
        {
            ("window_bg", "窗口背景"),
            ("header_bg", "顶部背景"),
            ("content_bg", "内容背景"),
            ("accent", "强调色"),
            ("accent_soft", "柔和强调色"),
            ("text", "文字"),
            ("muted_text", "次要文字"),
            ("item_hover", "项目悬停"),
            ("item_border", "项目边框"),
            ("danger", "危险色"),
            ("success", "成功色"),
            ("warning", "警告色"),
        };

        var colorGrid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        for (var ci = 0; ci < 2; ci++)
            colorGrid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var ri = 0; ri < 6; ri++)
            colorGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (var idx = 0; idx < colorFields.Length; idx++)
        {
            var (key, label) = colorFields[idx];
            var cell = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
            cell.Children.Add(new TextBlock
            {
                Text = label,
                Width = 70,
                VerticalAlignment = VerticalAlignment.Center,
            });
            var colorPreview = new Border
            {
                Width = 48,
                Height = 20,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(4, 0, 0, 0),
                Cursor = Cursors.Hand,
                Background = GetThemeBrush(key, themeVar, currentCustomColors),
                ToolTip = "点击打开调色板",
            };
            colorPreview.MouseLeftButtonUp += (_, _) =>
            {
                using var cd = new System.Windows.Forms.ColorDialog();
                if (colorPreview.Background is SolidColorBrush currentBrush)
                {
                    var c = currentBrush.Color;
                    cd.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
                }

                if (cd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    var c = cd.Color;
                    var hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
                    currentCustomColors[key] = hex;
                    colorPreview.Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
                    ApplyThemeOverrides(opacityVar, themeVar, currentCustomColors);
                }
            };
            cell.Children.Add(colorPreview);
            Grid.SetRow(cell, idx / 2);
            Grid.SetColumn(cell, idx % 2);
            colorGrid.Children.Add(cell);
            colorRows.Add((colorPreview, key));
        }
        rightPanel.Children.Add(colorGrid);

        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 15, 0, 5),
        };

        var applyBtn = new Button
        {
            Content = "应用",
            Width = 76,
            Margin = new Thickness(4),
            Foreground = Brushes.White,
            Cursor = Cursors.Hand,
        };
        applyBtn.SetResourceReference(Button.BackgroundProperty, "AccentBrush");
        applyBtn.Click += (_, _) =>
        {
            var currentRoot = _configMgr.GetRootDir() ?? string.Empty;
            if (!string.Equals(rootDirVar, currentRoot, StringComparison.OrdinalIgnoreCase))
            {
                if (!ApplyRootDirectory(rootDirVar))
                    return;
            }

            _configMgr.SetTheme(themeVar);
            _configMgr.SetCustomColors(currentCustomColors);
            _configMgr.SetWindowOpacity(opacityVar);
            _configMgr.SetWindowCornerRadius(cornerRadiusVar);
            _configMgr.SetCategoryFontSize(categoryFontSizeVar);
            _configMgr.SetCategoryLayout(categoryLayoutVar);
            _configMgr.SetIconSpacing(iconColumnGapVar, iconRowGapVar);
            _categoryFontSizePreview = null;
            _iconColumnGapPreview = null;
            _iconRowGapPreview = null;
            ApplyTheme();
            ApplyCategoryLayout();
            ApplyWindowCornerRadius();
            RefreshCategoryTabs();
            UpdateIconGrid(_currentCategory);
            dialog.Close();
        };
        btnPanel.Children.Add(applyBtn);

        var resetBtn = new Button
        {
            Content = "重置颜色",
            Width = 76,
            Margin = new Thickness(4),
            Foreground = Brushes.White,
            Cursor = Cursors.Hand,
        };
        resetBtn.SetResourceReference(Button.BackgroundProperty, "AccentSoftBrush");
        resetBtn.Click += (_, _) =>
        {
            currentCustomColors.Clear();
            MessageBox.Show("颜色已重置，点击【应用】后生效。");
        };
        btnPanel.Children.Add(resetBtn);

        var cancelBtn = new Button
        {
            Content = "取消",
            Width = 76,
            Margin = new Thickness(4),
            Foreground = Brushes.White,
            Cursor = Cursors.Hand,
        };
        cancelBtn.SetResourceReference(Button.BackgroundProperty, "AccentSoftBrush");
        cancelBtn.Click += (_, _) => dialog.Close();
        dialog.Closed += (_, _) =>
        {
            ApplyThemeOverrides();
            ApplyCategoryLayout();
            ApplyWindowCornerRadius();
            _categoryFontSizePreview = null;
            _iconColumnGapPreview = null;
            _iconRowGapPreview = null;
            RefreshCategoryTabs();
            UpdateIconGrid(_currentCategory);
        };
        btnPanel.Children.Add(cancelBtn);

        var closeAppBtn = new Button
        {
            Content = "关闭",
            Width = 76,
            Margin = new Thickness(4),
            Foreground = Brushes.White,
            Cursor = Cursors.Hand,
        };
        closeAppBtn.SetResourceReference(Button.BackgroundProperty, "DangerBrush");
        closeAppBtn.Click += (_, _) =>
        {
            dialog.Close();
            Quit();
        };
        btnPanel.Children.Add(closeAppBtn);

        leftPanel.Children.Add(btnPanel);
        dialog.Content = grid;
        dialog.ShowDialog();
    }

    private void ApplyTheme()
    {
        var mergedDicts = Application.Current.Resources.MergedDictionaries;
        var oldTheme = mergedDicts.FirstOrDefault(d => d.Source?.OriginalString?.Contains("/Themes/") == true);
        if (oldTheme != null)
            mergedDicts.Remove(oldTheme);

        mergedDicts.Add(new ResourceDictionary
        {
            Source = new Uri($"Resources/Themes/{GetThemeFile(Config.Theme)}", UriKind.Relative),
        });
        ApplyThemeOverrides();
    }

    private static string GetThemeFile(string theme) => theme switch
    {
        "midnight" => "Midnight.xaml",
        "forest" => "Forest.xaml",
        "sunset" => "Sunset.xaml",
        "blaze" => "Blaze.xaml",
        "sakura" => "Sakura.xaml",
        "violet" => "Violet.xaml",
        "concrete" => "Concrete.xaml",
        "onyx" => "Onyx.xaml",
        _ => "Midnight.xaml",
    };

    private string GetThemeHex(string key, string themeName, Dictionary<string, string> customColors)
    {
        var t = ThemeColors.GetEffective(themeName, customColors);
        return key switch
        {
            "window_bg" => t.WindowBg,
            "header_bg" => t.HeaderBg,
            "content_bg" => t.ContentBg,
            "accent" => t.Accent,
            "accent_soft" => t.AccentSoft,
            "text" => t.Text,
            "muted_text" => t.MutedText,
            "item_hover" => t.ItemHover,
            "item_border" => t.ItemBorder,
            "danger" => t.Danger,
            "success" => t.Success,
            "warning" => t.Warning,
            _ => "#ffffff",
        };
    }

    private Brush GetThemeBrush(string key, string themeName, Dictionary<string, string> customColors)
    {
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(GetThemeHex(key, themeName, customColors))!);
    }

    private void ApplyThemeOverrides(double? backgroundAlphaOverride = null, string? themeOverride = null, Dictionary<string, string>? customColorsOverride = null)
    {
        var theme = ThemeColors.GetEffective(themeOverride ?? Config.Theme, customColorsOverride ?? Config.CustomColors);
        var backgroundAlpha = backgroundAlphaOverride ?? BackgroundAlpha;
        ApplyBrushOverride("WindowBgBrush", theme.WindowBg, backgroundAlpha);
        ApplyBrushOverride("HeaderBgBrush", theme.HeaderBg, backgroundAlpha);
        ApplyBrushOverride("ContentBgBrush", theme.ContentBg, backgroundAlpha);
        ApplyBrushOverride("AccentBrush", theme.Accent);
        ApplyBrushOverride("AccentSoftBrush", theme.AccentSoft);
        ApplyBrushOverride("TextBrush", theme.Text);
        ApplyBrushOverride("MutedTextBrush", theme.MutedText);
        ApplyBrushOverride("ItemHoverBrush", theme.ItemHover);
        ApplyBrushOverride("ItemBorderBrush", theme.ItemBorder);
        ApplyBrushOverride("DangerBrush", theme.Danger);
        ApplyBrushOverride("SuccessBrush", theme.Success);
        ApplyBrushOverride("WarningBrush", theme.Warning);
        ApplySystemBrushOverride(SystemColors.ControlBrushKey, theme.AccentSoft);
        ApplySystemBrushOverride(SystemColors.ControlDarkBrushKey, theme.Accent);
        ApplySystemBrushOverride(SystemColors.ControlLightBrushKey, theme.AccentSoft);
        ApplySystemBrushOverride(SystemColors.ControlLightLightBrushKey, theme.AccentSoft);
        ApplySystemBrushOverride(SystemColors.ControlTextBrushKey, theme.Text);
        ApplySystemBrushOverride(SystemColors.HighlightBrushKey, theme.Accent);
        ApplySystemBrushOverride(SystemColors.HighlightTextBrushKey, "#ffffff");
        ApplySystemBrushOverride(SystemColors.WindowBrushKey, theme.ContentBg, backgroundAlpha);
    }

    private void ApplyWindowCornerRadius(double? cornerRadiusOverride = null)
    {
        var radius = Math.Clamp(cornerRadiusOverride ?? WindowCornerRadius, 0, 32);
        OuterChrome.CornerRadius = new CornerRadius(radius);
        var layout = CategoryLayout;
        HeaderChrome.CornerRadius = layout switch
        {
            CategoryLayoutBottom => new CornerRadius(0, 0, radius, radius),
            CategoryLayoutLeft => new CornerRadius(radius, 0, 0, radius),
            CategoryLayoutRight => new CornerRadius(0, radius, radius, 0),
            _ => new CornerRadius(radius, radius, 0, 0),
        };
        ContentChrome.CornerRadius = layout switch
        {
            CategoryLayoutBottom => new CornerRadius(radius, radius, 0, 0),
            CategoryLayoutLeft => new CornerRadius(0, radius, radius, 0),
            CategoryLayoutRight => new CornerRadius(radius, 0, 0, radius),
            _ => new CornerRadius(0, 0, radius, radius),
        };

        var chrome = WindowChrome.GetWindowChrome(this);
        if (chrome != null)
            chrome.CornerRadius = new CornerRadius(radius);
    }

    private void ApplyBrushOverride(string resourceKey, string colorHex, double alpha = 1.0)
    {
        if (ColorConverter.ConvertFromString(colorHex) is Color color)
        {
            color.A = (byte)Math.Round(Math.Clamp(alpha, 0.0, 1.0) * 255);
            Application.Current.Resources[resourceKey] = new SolidColorBrush(color);
        }
    }

    private void ApplySystemBrushOverride(ResourceKey resourceKey, string colorHex, double alpha = 1.0)
    {
        if (ColorConverter.ConvertFromString(colorHex) is Color color)
        {
            color.A = (byte)Math.Round(Math.Clamp(alpha, 0.0, 1.0) * 255);
            Application.Current.Resources[resourceKey] = new SolidColorBrush(color);
        }
    }
}
