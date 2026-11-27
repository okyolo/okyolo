using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using DesktopIconManager.Controls;
using DesktopIconManager.Helpers;
using DesktopIconManager.Models;
using DesktopIconManager.Services;

namespace DesktopIconManager;

public partial class MainWindow : Window
{
    private const string CategoryLayoutTop = "top";
    private const string CategoryLayoutBottom = "bottom";
    private const string CategoryLayoutLeft = "left";
    private const string CategoryLayoutRight = "right";
    private const string ArrangeFree = "free";
    private const string ArrangeName = "name";
    private const string ArrangeSize = "size";
    private const string ArrangeType = "type";
    private const string ArrangeModified = "modified";
    private const int WM_SYSCOMMAND = 0x0112;
    private const int WM_SIZE = 0x0005;
    private const int SC_MINIMIZE = 0xF020;
    private const int SIZE_MINIMIZED = 1;
    private const int SmallIconCellSize = 64;
    private const int MediumIconCellSize = 86;
    private const int LargeIconCellSize = 128;

    private readonly IconExtractor _iconExtractor;
    private readonly ConfigManager _configMgr;
    private FileWatcherService? _fileWatcher;
    private Hardcodet.Wpf.TaskbarNotification.TaskbarIcon? _trayIcon;

    private Config Config => _configMgr.GetConfig();
    private Category? _currentCategory;
    private IconItem? _clipboard;
    private int _cellSize;
    private int _iconGridVersion;
    private readonly HashSet<IconCard> _selectedCards = [];
    private Point _selectionStart;
    private bool _isSelecting;
    private bool _selectionMoved;
    private bool _selectionCanStart;
    private bool _clearSelectionOnClick;
    private IconCard? _draggedIconCard;
    private Point _iconDragStartMouse;
    private Point _iconDragStartPosition;
    private bool _isDraggingIcon;
    private bool _isContentCollapsed;
    private double _expandedWindowHeight;
    private double _expandedWindowWidth;

    private DispatcherTimer? _saveTimer;
    private double? _categoryFontSizePreview;
    private double? _iconColumnGapPreview;
    private double? _iconRowGapPreview;
    private double BackgroundAlpha => Math.Clamp(Config.WindowOpacity, 0.0, 1.0);
    private double WindowCornerRadius => Math.Clamp(Config.WindowCornerRadius, 0, 32);
    private double CategoryFontSize => Math.Clamp(_categoryFontSizePreview ?? Config.CategoryFontSize, 10, 22);
    private string CategoryLayout => NormalizeCategoryLayout(Config.CategoryLayout);
    private double IconColumnGap => Math.Clamp(_iconColumnGapPreview ?? Config.IconColumnGap, 0, 60);
    private double IconRowGap => Math.Clamp(_iconRowGapPreview ?? Config.IconRowGap, 0, 60);
    private double FreeColumnStep => _cellSize + IconColumnGap;
    private double FreeRowStep => _cellSize + IconRowGap;

    public MainWindow() : this(null) { }

    internal MainWindow(string? configDirectory)
    {
        _iconExtractor = new IconExtractor();
        _configMgr = new ConfigManager(_iconExtractor, configDirectory);
        _cellSize = Config.IconSize;

        InitializeComponent();
        Activated += (_, _) => Topmost = false;
        StateChanged += (_, _) => RestoreLockedWindowAfterShowDesktop();
        SourceInitialized += (_, _) => AttachWindowHooks();
        ApplyTheme();
        ApplyCategoryLayout();
        ApplyWindowCornerRadius();
        RestoreGeometry();
        InitTrayIcon();

        if (_configMgr.HasValidRootDir())
        {
            LoadCategories();
            StartFileWatcher();

            // 自由模式需要布局完成后的正确尺寸来计算位置
            Loaded += (_, _) =>
            {
                if (_currentCategory != null && IsFreeArrangeMode())
                    UpdateIconGrid(_currentCategory);
            };
        }
        else
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (!PromptRootDirectory(firstRun: true))
                {
                    Quit();
                    return;
                }

                LoadCategories();
                StartFileWatcher();
            });
        }

        LocationChanged += (_, _) =>
        {
            if (!IsLoaded || Config.LockGeometry || WindowState != WindowState.Normal) return;

            // 限制窗口不超出工作区
            var wa = SystemParameters.WorkArea;
            if (Top < wa.Top) Top = wa.Top;
            if (Left < wa.Left) Left = wa.Left;
            if (Top + ActualHeight > wa.Bottom) Top = wa.Bottom - ActualHeight;
            if (Left + ActualWidth > wa.Right) Left = wa.Right - ActualWidth;

            ScheduleGeometrySave();
        };
        SizeChanged += (_, _) => ScheduleGeometrySave();
    }

    private void ScheduleGeometrySave()
    {
        if (!IsLoaded || WindowState != WindowState.Normal) return;
        if (_saveTimer == null)
        {
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _saveTimer.Tick += (_, _) =>
            {
                _saveTimer.Stop();
                SaveGeometry();
            };
        }
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void MoveBtn_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (Config.LockGeometry || e.ChangedButton != MouseButton.Left)
            return;

        try
        {
            Topmost = false;
            DragMove();
            SaveGeometry();
            e.Handled = true;
        }
        catch { }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Quit();

    private void RestoreLockedWindowAfterShowDesktop()
    {
        if (!Config.LockGeometry || WindowState != WindowState.Minimized)
            return;

        Dispatcher.BeginInvoke(() =>
        {
            if (!Config.LockGeometry || WindowState != WindowState.Minimized)
                return;

            Show();
            WindowState = WindowState.Normal;
            Topmost = false;
        }, DispatcherPriority.ApplicationIdle);
    }

    private void AttachWindowHooks()
    {
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        source?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Flush pending changes before Windows ends the session or a native drag/resize ends.
        if (msg is 0x0011 or 0x0232) // WM_QUERYENDSESSION / WM_EXITSIZEMOVE
        {
            _saveTimer?.Stop();
            SaveGeometry();
        }
        if (!Config.LockGeometry)
            return IntPtr.Zero;

        if (msg == WM_SYSCOMMAND && ((wParam.ToInt32() & 0xFFF0) == SC_MINIMIZE))
        {
            handled = true;
            Dispatcher.BeginInvoke(RestoreLockedWindowAfterShowDesktop, DispatcherPriority.ApplicationIdle);
            return IntPtr.Zero;
        }

        if (msg == WM_SIZE && wParam.ToInt32() == SIZE_MINIMIZED)
        {
            Dispatcher.BeginInvoke(RestoreLockedWindowAfterShowDesktop, DispatcherPriority.ApplicationIdle);
        }

        return IntPtr.Zero;
    }

    private void Quit()
    {
        SaveGeometry();
        _saveTimer?.Stop();
        _fileWatcher?.Dispose();
        _trayIcon?.Dispose();
        _iconExtractor.Dispose();
        Application.Current.Shutdown();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        SaveGeometry();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _saveTimer?.Stop();
        _fileWatcher?.Dispose();
        _trayIcon?.Dispose();
        _iconExtractor.Dispose();
        base.OnClosed(e);
    }

    private void RestoreGeometry()
    {
        var workArea = SystemParameters.WorkArea;
        var screenW = (int)workArea.Width;
        var screenH = (int)workArea.Height;
        var width = Math.Clamp(Config.WindowWidth ?? Math.Min(screenW, 1000), (int)MinWidth, screenW);
        var height = Math.Clamp(Config.WindowHeight ?? 180, (int)MinHeight, screenH);
        var defaultX = (int)workArea.Left + (screenW - width) / 2;
        var x = Math.Clamp(Config.WindowX ?? defaultX, (int)workArea.Left, (int)workArea.Left + Math.Max(0, screenW - width));
        var y = Math.Clamp(Config.WindowY ?? (int)workArea.Top, (int)workArea.Top, (int)workArea.Top + Math.Max(0, screenH - height));

        Left = x;
        Top = y;
        Width = width;
        Height = height;
        ApplyLockState();
    }

    private void SaveGeometry()
    {
        if (!IsLoaded || WindowState != WindowState.Normal) return;
        var height = _isContentCollapsed && _expandedWindowHeight > 0
            ? _expandedWindowHeight
            : ActualHeight;
        var width = _isContentCollapsed && _expandedWindowWidth > 0
            ? _expandedWindowWidth
            : ActualWidth;
        var x = Left;
        var y = Top;
        // Persist the expanded window's origin, not the shifted bottom/right header.
        if (_isContentCollapsed && CategoryLayout == CategoryLayoutBottom)
            y -= Math.Max(0, height - ActualHeight);
        if (_isContentCollapsed && CategoryLayout == CategoryLayoutRight)
            x -= Math.Max(0, width - ActualWidth);
        if (!double.IsFinite(x) || !double.IsFinite(y) ||
            !double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0) return;
        _configMgr.SetWindowGeometry((int)Math.Round(x), (int)Math.Round(y),
            (int)Math.Round(width), (int)Math.Round(height));
    }

    private void SetContentCollapsed(bool collapsed)
    {
        if (collapsed == _isContentCollapsed)
            return;

        var layout = CategoryLayout;
        var oldHeight = ActualHeight;
        var oldWidth = ActualWidth;

        if (collapsed)
        {
            _expandedWindowHeight = ActualHeight > HeaderChrome.ActualHeight
                ? ActualHeight
                : Math.Max(_expandedWindowHeight, Config.WindowHeight ?? 180);
            _expandedWindowWidth = ActualWidth > HeaderChrome.ActualWidth
                ? ActualWidth
                : Math.Max(_expandedWindowWidth, Config.WindowWidth ?? 1000);
            ContentChrome.Visibility = Visibility.Collapsed;
            _isContentCollapsed = true;
            ApplyCategoryLayout();
            var isSide = CategoryLayout is CategoryLayoutLeft or CategoryLayoutRight;
            if (isSide)
            {
                MinWidth = Math.Max(180, HeaderChrome.ActualWidth);
                var newWidth = Math.Max(MinWidth, HeaderChrome.ActualWidth);
                if (layout == CategoryLayoutRight)
                    Left += Math.Max(0, oldWidth - newWidth);
                Width = newWidth;
            }
            else
            {
                MinHeight = Math.Max(48, HeaderChrome.ActualHeight);
                var newHeight = Math.Max(MinHeight, HeaderChrome.ActualHeight);
                if (layout == CategoryLayoutBottom)
                    Top += Math.Max(0, oldHeight - newHeight);
                Height = newHeight;
            }
        }
        else
        {
            ContentChrome.Visibility = Visibility.Visible;
            _isContentCollapsed = false;
            ApplyCategoryLayout();
            MinWidth = 520;
            MinHeight = 150;
            var newWidth = Math.Max(MinWidth, _expandedWindowWidth > 0 ? _expandedWindowWidth : Config.WindowWidth ?? 1000);
            var newHeight = Math.Max(MinHeight, _expandedWindowHeight > 0 ? _expandedWindowHeight : Config.WindowHeight ?? 180);
            if (layout == CategoryLayoutRight)
                Left -= Math.Max(0, newWidth - oldWidth);
            if (layout == CategoryLayoutBottom)
                Top -= Math.Max(0, newHeight - oldHeight);
            Width = newWidth;
            Height = newHeight;
        }
    }

    private void LockBtn_Click(object sender, RoutedEventArgs e)
    {
        _configMgr.SetLockGeometry(!Config.LockGeometry);
        ApplyLockState();
    }

    private void ApplyLockState()
    {
        var locked = Config.LockGeometry;
        LockBtnText.Text = locked ? "🔒" : "🔓";
        LockBtn.Background = AccentSoftBrush;
        LockBtnText.Foreground = Brushes.White;

        Topmost = false;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = locked ? new Thickness(0) : new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(WindowCornerRadius),
        });

        MoveBtn.IsEnabled = !locked;
        MoveBtn.Opacity = locked ? 0.45 : 1.0;
        RestoreLockedWindowAfterShowDesktop();
    }

    private Brush AccentSoftBrush => FindResource("AccentSoftBrush") as Brush ?? Brushes.Gray;
    private Brush DangerBrush => FindResource("DangerBrush") as Brush ?? Brushes.Red;
    private Brush HoverBrush => FindResource("ItemHoverBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x44));
    private Brush SuccessBrush => FindResource("SuccessBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(0x20, 0x5b, 0x44));
    private Brush WindowBgBrush => FindResource("WindowBgBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(0x1a, 0x1a, 0x2e));
    private Brush HeaderBgBrush => FindResource("HeaderBgBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(0x16, 0x21, 0x3e));
    private Brush TextBrush => FindResource("TextBrush") as Brush ?? Brushes.White;
    private Brush MutedTextBrush => FindResource("MutedTextBrush") as Brush ?? Brushes.LightGray;
    private Brush AccentBrush => FindResource("AccentBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(0x0f, 0x34, 0x60));

    private void LoadCategories() => ReloadCategories(_currentCategory?.Name);

    private void ReloadCategories(string? preferredCategoryName)
    {
        var categories = _configMgr.GetCategories();
        _currentCategory = ResolveCategory(categories, preferredCategoryName);
        RebuildCategoryTabs(categories);
        ApplyCategoryLayout();
        UpdateIconGrid(_currentCategory);
    }

    private void RebuildCategoryTabs(IReadOnlyList<Category> categories)
    {
        CategoryTabsControl.Children.Clear();
        foreach (var cat in categories)
            CategoryTabsControl.Children.Add(CreateCategoryTab(cat));
    }

    private static Category? ResolveCategory(IEnumerable<Category> categories, string? preferredCategoryName)
    {
        if (!string.IsNullOrWhiteSpace(preferredCategoryName))
        {
            var selected = categories.FirstOrDefault(c =>
                c.Name.Equals(preferredCategoryName, StringComparison.OrdinalIgnoreCase));
            if (selected != null) return selected;
        }

        return categories.FirstOrDefault();
    }

    private Border CreateCategoryTab(Category cat)
    {
        var isActive = string.Equals(_currentCategory?.Name, cat.Name, StringComparison.OrdinalIgnoreCase);
        var border = new Border
        {
            Padding = new Thickness(10, 4, 10, 4),
            Margin = new Thickness(0, 0, 8, 6),
            CornerRadius = new CornerRadius(3),
            Cursor = Cursors.Hand,
            Background = isActive ? AccentBrush : HeaderBgBrush,
            Tag = cat.Name,
        };

        var sideLayout = IsSideCategoryLayout();
        border.Child = new TextBlock
        {
            Text = cat.Name,
            Foreground = isActive ? Brushes.White : TextBrush,
            FontSize = CategoryFontSize,
            TextWrapping = sideLayout ? TextWrapping.NoWrap : TextWrapping.Wrap,
            MaxWidth = sideLayout ? 210 : 150,
        };

        border.MouseLeftButtonDown += (_, e) =>
        {
            if (border.Tag is string name)
            {
                var isSameCategory = string.Equals(_currentCategory?.Name, name, StringComparison.OrdinalIgnoreCase);
                SelectCategory(name);
                if (isSameCategory)
                    SetContentCollapsed(!_isContentCollapsed);
                e.Handled = true;
            }
        };
        border.PreviewMouseRightButtonUp += (_, e) =>
        {
            if (border.Tag is string name)
            {
                var menu = CreateCategoryContextMenu(name);
                menu.PlacementTarget = border;
                menu.Placement = PlacementMode.Bottom;
                menu.IsOpen = true;
                e.Handled = true;
            }
        };

        return border;
    }

    private ContextMenu CreateCategoryContextMenu(string categoryName)
    {
        var menu = new ContextMenu { Background = HeaderBgBrush, Foreground = TextBrush, FontSize = 12 };
        ApplyNativeMenuColors(menu);

        var renameItem = CreateCategoryMenuItem("重命名分类");
        renameItem.Click += (_, _) => ShowCategoryDialog(categoryName, categoryName);
        menu.Items.Add(renameItem);

        var deleteItem = CreateCategoryMenuItem("删除分类");
        deleteItem.Click += (_, _) => DeleteCategory(categoryName);
        menu.Items.Add(deleteItem);

        var refreshItem = CreateCategoryMenuItem("刷新图标");
        refreshItem.Click += (_, _) => RefreshIcons(categoryName);
        menu.Items.Add(refreshItem);

        menu.Items.Add(new Separator());

        var categories = _configMgr.GetCategories();
        var currentIndex = categories.FindIndex(c => c.Name.Equals(categoryName, StringComparison.OrdinalIgnoreCase));
        var sortItem = CreateCategoryMenuItem("排序");
        sortItem.Items.Add(CreateCategorySortMenuItem("到最前", categoryName, 0, currentIndex > 0));
        sortItem.Items.Add(CreateCategorySortMenuItem("向前1个", categoryName, currentIndex - 1, currentIndex > 0));
        sortItem.Items.Add(CreateCategorySortMenuItem("向后1个", categoryName, currentIndex + 1, currentIndex >= 0 && currentIndex < categories.Count - 1));
        sortItem.Items.Add(CreateCategorySortMenuItem("到最后", categoryName, categories.Count - 1, currentIndex >= 0 && currentIndex < categories.Count - 1));
        menu.Items.Add(sortItem);

        return menu;
    }

    private MenuItem CreateCategorySortMenuItem(string label, string categoryName, int targetIndex, bool enabled)
    {
        var item = CreateCategoryMenuItem(label);
        item.IsEnabled = enabled;
        item.Click += (_, _) => MoveCategoryTo(categoryName, targetIndex);
        return item;
    }

    private void MoveCategoryTo(string categoryName, int targetIndex)
    {
        if (_configMgr.MoveCategoryOrder(categoryName, targetIndex))
            ReloadCategories(categoryName);
    }

    private void ApplyNativeMenuColors(ContextMenu menu)
    {
        menu.Background = HeaderBgBrush;
        menu.Foreground = TextBrush;
        menu.BorderBrush = AccentBrush;
        menu.Resources[SystemColors.MenuBrushKey] = HeaderBgBrush;
        menu.Resources[SystemColors.MenuBarBrushKey] = HeaderBgBrush;
        menu.Resources[SystemColors.MenuTextBrushKey] = TextBrush;
        menu.Resources[SystemColors.ControlBrushKey] = HeaderBgBrush;
        menu.Resources[SystemColors.ControlTextBrushKey] = TextBrush;
        menu.Resources[SystemColors.WindowBrushKey] = HeaderBgBrush;
        menu.Resources[SystemColors.WindowTextBrushKey] = TextBrush;
        menu.Resources[SystemColors.HighlightBrushKey] = AccentSoftBrush;
        menu.Resources[SystemColors.HighlightTextBrushKey] = Brushes.White;

    }

    private bool IsSideCategoryLayout() =>
        CategoryLayout is CategoryLayoutLeft or CategoryLayoutRight;

    private MenuItem CreateCategoryMenuItem(string label)
    {
        var item = new MenuItem
        {
            Header = label,
            Background = HeaderBgBrush,
            Foreground = TextBrush,
            Icon = new Border
            {
                Width = 14,
                Height = 14,
                Background = HeaderBgBrush,
                BorderThickness = new Thickness(0),
            },
        };

        return item;
    }

    private void SelectCategory(string name)
    {
        var categories = _configMgr.GetConfig().Categories;
        var category = categories.FirstOrDefault(c =>
            c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (category == null)
        {
            ReloadCategories(name);
            return;
        }

        _currentCategory = category;
        RebuildCategoryTabs(categories);
        UpdateIconGrid(category);
    }

    private void RefreshCategoryTabs()
    {
        var categories = _configMgr.GetCategories();
        _currentCategory = ResolveCategory(categories, _currentCategory?.Name);
        RebuildCategoryTabs(categories);
        ApplyCategoryLayout();
    }

    private void AddCategoryBtn_Click(object sender, RoutedEventArgs e) => ShowCategoryDialog();

    private void ShowCategoryDialog(string? initialName = null, string? oldName = null)
    {
        var name = DialogHelper.PromptDialog(this,
            oldName != null ? "重命名分类" : "新建分类",
            "请输入分类名称：",
            initialName ?? string.Empty,
            WindowBgBrush, TextBrush, AccentBrush);
        if (string.IsNullOrEmpty(name)) return;

        if (oldName == null)
        {
            var cat = _configMgr.AddCategory(name);
            if (cat == null)
            {
                MessageBox.Show("创建分类失败。");
                return;
            }
            ReloadCategories(name);
        }
        else
        {
            if (!_configMgr.RenameCategory(oldName, name))
            {
                MessageBox.Show("重命名分类失败，可能存在同名分类。");
                return;
            }
            ReloadCategories(name);
        }
    }

    private void DeleteCategory(string name)
    {
        if (_configMgr.DeleteCategory(name))
            ReloadCategories(_currentCategory?.Name == name ? null : _currentCategory?.Name);
    }

    private void SwitchRootDirectory()
    {
        if (PickFolder(firstRun: false, out var newRoot) && newRoot != null)
            ApplyRootDirectory(newRoot);
    }

    private bool ApplyRootDirectory(string rootDir)
    {
        if (_configMgr.SetRootDir(rootDir))
        {
            _fileWatcher?.Dispose();
            _fileWatcher = null;
            _iconExtractor.ClearCache();
            ReloadCategories(null);
            StartFileWatcher();
            return true;
        }

        MessageBox.Show("无法保存管理根目录，请检查路径权限。", "错误",
            MessageBoxButton.OK, MessageBoxImage.Error);
        return false;
    }

    private bool PromptRootDirectory(bool firstRun)
    {
        while (true)
        {
            var prompt = firstRun
                ? "首次使用需要选择一个根目录。每个分类会作为该目录下的文件夹保存。\n请选择要管理的桌面图标根目录。"
                : "请选择新的根目录。";
            MessageBox.Show(prompt, "选择根目录", MessageBoxButton.OK, MessageBoxImage.Information);

            if (PickFolder(firstRun, out var selectedRoot) && selectedRoot != null)
            {
                if (_configMgr.SetRootDir(selectedRoot))
                    return true;

                MessageBox.Show("无法保存根目录，请检查路径权限。", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }

            if (!firstRun)
                return false;

            var retry = MessageBox.Show(
                "没有选择根目录，程序无法继续运行。\n是否重新选择？",
                "需要选择目录",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (retry != MessageBoxResult.Yes)
                return false;
        }
    }

    private static bool PickFolder(bool firstRun, out string? selectedPath)
    {
        selectedPath = null;
        try
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = firstRun ? "请选择首次使用的图标管理根目录" : "请选择图标管理根目录",
                Multiselect = false,
            };

            if (dialog.ShowDialog() == true && Directory.Exists(dialog.FolderName))
            {
                selectedPath = dialog.FolderName;
                return true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Folder picker failed: {ex.Message}");
        }

        return false;
    }

    private void UpdateIconGrid(Category? category)
    {
        var loadVersion = ++_iconGridVersion;
        ClearIconSelection();
        IconGridControl.Items.Clear();
        FreeIconCanvas.Children.Clear();

        if (category == null || category.Items.Count == 0)
        {
            EmptyHint.Visibility = Visibility.Visible;
            return;
        }

        EmptyHint.Visibility = Visibility.Collapsed;

        var items = ArrangeItems(category.Items).ToList();
        if (IsFreeArrangeMode())
        {
            items = category.Items
                .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            IconGridControl.Visibility = Visibility.Collapsed;
            FreeIconCanvas.Visibility = Visibility.Visible;
            UpdateFreeCanvasSize(items.Count);
            var occupied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (var i = 0; i < items.Count; i++)
            {
                if (loadVersion != _iconGridVersion)
                    return;

                var item = items[i];
                var card = CreateIconCard(item);
                AttachFreeIconDragHandlers(card);
                card.UpdateSize(_cellSize);
                card.Margin = new Thickness(0);

                var position = _configMgr.GetIconPosition(item.Path) ?? GetDefaultFreePosition(i);
                var snapped = FindAvailableFreeGridPosition(position.X, position.Y, occupied);
                occupied.Add($"{(int)Math.Round(snapped.x / FreeColumnStep)}:{(int)Math.Round(snapped.y / FreeRowStep)}");
                Canvas.SetLeft(card, snapped.x);
                Canvas.SetTop(card, snapped.y);
                FreeIconCanvas.Children.Add(card);
            }

            return;
        }

        IconGridControl.Visibility = Visibility.Visible;
        FreeIconCanvas.Visibility = Visibility.Collapsed;
        var index = 0;
        const int batchSize = 5;

        void LoadBatch()
        {
            if (loadVersion != _iconGridVersion)
                return;

            var count = 0;
            while (index < items.Count && count < batchSize)
            {
                if (loadVersion != _iconGridVersion)
                    return;

                var item = items[index++];
                var card = CreateIconCard(item);
                card.UpdateSize(_cellSize);
                card.Margin = new Thickness(0, 0, IconColumnGap, IconRowGap);
                IconGridControl.Items.Add(card);
                count++;
            }

            if (index < items.Count)
                Dispatcher.BeginInvoke(new Action(LoadBatch), DispatcherPriority.Background);
        }

        LoadBatch();
    }

    private IconCard CreateIconCard(IconItem item)
    {
        return new IconCard(item, _iconExtractor,
            onClick: OnIconClick,
            onDoubleClick: OnIconDoubleClick,
            onDelete: OnIconDelete,
            onRename: OnIconRename,
            onCopy: OnIconCopy,
            onPaste: OnIconPaste);
    }

    private bool IsFreeArrangeMode() =>
        string.Equals(Config.IconArrangeMode, ArrangeFree, StringComparison.OrdinalIgnoreCase);

    private void UpdateFreeCanvasSize(int itemCount)
    {
        var columns = Math.Max(1, (int)Math.Floor(Math.Max(1, IconArea.ActualWidth - 24) / Math.Max(1, FreeColumnStep)));
        var defaultRows = (int)Math.Ceiling(itemCount / (double)columns);

        // 计算已保存位置的最大行号，确保画布足够容纳所有图标
        var maxRow = defaultRows;
        if (_currentCategory != null)
        {
            foreach (var item in _currentCategory.Items)
            {
                var pos = _configMgr.GetIconPosition(item.Path);
                if (pos != null)
                {
                    var r = (int)(pos.Y / Math.Max(1, FreeRowStep));
                    maxRow = Math.Max(maxRow, r);
                }
            }
        }
        var rows = Math.Max(1, maxRow + 3); // +3 额外预留

        FreeIconCanvas.Width = Math.Max(IconArea.ActualWidth - 24, columns * FreeColumnStep);
        FreeIconCanvas.Height = Math.Max(IconArea.ActualHeight - 24, rows * FreeRowStep + 16);
    }

    private IconPosition GetDefaultFreePosition(int index)
    {
        var columns = Math.Max(1, (int)Math.Floor(Math.Max(1, IconArea.ActualWidth - 24) / Math.Max(1, FreeColumnStep)));
        return new IconPosition
        {
            X = index % columns * FreeColumnStep,
            Y = index / columns * FreeRowStep,
        };
    }

    private void AttachFreeIconDragHandlers(IconCard card)
    {
        card.PreviewMouseLeftButtonDown += FreeIcon_PreviewMouseLeftButtonDown;
        card.PreviewMouseMove += FreeIcon_PreviewMouseMove;
        card.PreviewMouseLeftButtonUp += FreeIcon_PreviewMouseLeftButtonUp;
        card.LostMouseCapture += FreeIcon_LostMouseCapture;
    }

    private void FreeIcon_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsFreeArrangeMode() || sender is not IconCard card || e.ChangedButton != MouseButton.Left)
            return;

        _draggedIconCard = card;
        _iconDragStartMouse = e.GetPosition(FreeIconCanvas);
        _iconDragStartPosition = new Point(Canvas.GetLeft(card), Canvas.GetTop(card));
        _isDraggingIcon = false;
    }

    private void FreeIcon_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!IsFreeArrangeMode() ||
            _draggedIconCard == null ||
            e.LeftButton != MouseButtonState.Pressed)
            return;

        var current = e.GetPosition(FreeIconCanvas);
        var delta = current - _iconDragStartMouse;
        if (!_isDraggingIcon)
        {
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            _isDraggingIcon = true;
            _draggedIconCard.CaptureMouse();
            _draggedIconCard.SuppressClickOnce = true;
            ClearIconSelection();
        }

        var newX = SnapFreeX(_iconDragStartPosition.X + delta.X);
        var newY = SnapFreeY(_iconDragStartPosition.Y + delta.Y);
        Canvas.SetLeft(_draggedIconCard, newX);
        Canvas.SetTop(_draggedIconCard, newY);
        e.Handled = true;
    }

    private void FreeIcon_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var wasDragging = _isDraggingIcon;
        FinishFreeIconDrag(save: wasDragging);
        if (wasDragging)
            e.Handled = true;
    }

    private void FreeIcon_LostMouseCapture(object sender, MouseEventArgs e)
    {
        FinishFreeIconDrag(save: _isDraggingIcon);
    }

    private void FinishFreeIconDrag(bool save)
    {
        var card = _draggedIconCard;
        if (card == null)
            return;

        _draggedIconCard = null;
        _isDraggingIcon = false;

        if (card.IsMouseCaptured)
            card.ReleaseMouseCapture();

        if (save)
        {
            var snapped = FindAvailableFreeGridPosition(
                Canvas.GetLeft(card),
                Canvas.GetTop(card),
                GetOccupiedFreeGridKeys(card));
            Canvas.SetLeft(card, snapped.x);
            Canvas.SetTop(card, snapped.y);
            var x = snapped.x;
            var y = snapped.y;
            _configMgr.SetIconPosition(card.IconItem.Path, x, y);
        }
    }

    private double GetMaxFreeX() => Math.Max(0, GetFreeCanvasWidth() - _cellSize);
    private double GetMaxFreeY() => Math.Max(0, GetFreeCanvasHeight() - _cellSize);
    private double GetFreeCanvasWidth() => FreeIconCanvas.ActualWidth > 0 ? FreeIconCanvas.ActualWidth : FreeIconCanvas.Width;
    private double GetFreeCanvasHeight() => FreeIconCanvas.ActualHeight > 0 ? FreeIconCanvas.ActualHeight : FreeIconCanvas.Height;
    private double SnapToGrid(double value, double max, double step) => Clamp(Math.Round(value / Math.Max(1, step)) * step, 0, max);
    private double SnapFreeX(double value) => SnapToGrid(value, GetMaxFreeX(), FreeColumnStep);
    private double SnapFreeY(double value) => SnapToGrid(value, GetMaxFreeY(), FreeRowStep);
    private string GetFreeGridKey(double x, double y) => $"{(int)Math.Round(SnapFreeX(x) / Math.Max(1, FreeColumnStep))}:{(int)Math.Round(SnapFreeY(y) / Math.Max(1, FreeRowStep))}";

    private HashSet<string> GetOccupiedFreeGridKeys(IconCard? exceptCard = null)
    {
        var occupied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in FreeIconCanvas.Children.OfType<IconCard>())
        {
            if (ReferenceEquals(card, exceptCard))
                continue;

            occupied.Add(GetFreeGridKey(Canvas.GetLeft(card), Canvas.GetTop(card)));
        }

        return occupied;
    }

    private (double x, double y) FindAvailableFreeGridPosition(double x, double y, HashSet<string> occupied)
    {
        var columns = Math.Max(1, (int)Math.Floor(GetFreeCanvasWidth() / Math.Max(1, FreeColumnStep)));
        var col = (int)Math.Round(x / Math.Max(1, FreeColumnStep));
        var row = (int)Math.Round(y / Math.Max(1, FreeRowStep));

        // 直接用网格坐标做键值，不依赖 SnapFree 的裁剪
        var key = $"{col}:{row}";
        if (!occupied.Contains(key))
            return (col * FreeColumnStep, row * FreeRowStep);

        // 搜索范围：列数 x 200行，确保足够大不会回卷
        for (var step = 1; step < columns * 200; step++)
        {
            var idx = row * columns + col + step;
            var c = idx % columns;
            var r = idx / columns;
            key = $"{c}:{r}";
            if (!occupied.Contains(key))
                return (c * FreeColumnStep, r * FreeRowStep);
        }

        return (col * FreeColumnStep, row * FreeRowStep);
    }
    private static double Clamp(double value, double min, double max) => Math.Min(Math.Max(value, min), max);

    private IEnumerable<IconItem> ArrangeItems(IEnumerable<IconItem> items)
    {
        return Config.IconArrangeMode switch
        {
            ArrangeName => items
                .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase),
            ArrangeSize => items
                .OrderBy(GetItemSize)
                .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase),
            ArrangeType => items
                .OrderBy(GetItemType, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase),
            ArrangeModified => items
                .OrderByDescending(GetItemModifiedTime)
                .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => items,
        };
    }

    private void IconArea_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (IsIconElement(e.OriginalSource as DependencyObject))
            return;

        var menu = CreateArrangeContextMenu();
        menu.PlacementTarget = IconArea;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private ContextMenu CreateArrangeContextMenu()
    {
        var menu = new ContextMenu
        {
            Background = HeaderBgBrush,
            Foreground = TextBrush,
            FontSize = 12,
        };
        ApplyMenuColors(menu);

        var viewItem = CreateStyledMenuItem("查看");
        viewItem.Items.Add(CreateIconViewMenuItem("大图标", LargeIconCellSize));
        viewItem.Items.Add(CreateIconViewMenuItem("中等图标", MediumIconCellSize));
        viewItem.Items.Add(CreateIconViewMenuItem("小图标", SmallIconCellSize));
        menu.Items.Add(viewItem);

        var arrangeItem = CreateStyledMenuItem("排列方式");
        arrangeItem.Items.Add(CreateArrangeMenuItem("名称", ArrangeName));
        arrangeItem.Items.Add(CreateArrangeMenuItem("大小", ArrangeSize));
        arrangeItem.Items.Add(CreateArrangeMenuItem("项目类型", ArrangeType));
        arrangeItem.Items.Add(CreateArrangeMenuItem("修改日期", ArrangeModified));
        arrangeItem.Items.Add(new Separator());
        arrangeItem.Items.Add(CreateArrangeMenuItem("自由放置", ArrangeFree));
        menu.Items.Add(arrangeItem);

        var refreshItem = new MenuItem { Header = "刷新", Background = HeaderBgBrush, Foreground = TextBrush, FontSize = 12 };
        refreshItem.Click += (_, _) =>
        {
            var cats = _configMgr.GetCategories();
            if (cats.Count >= 2)
            {
                var first = cats[0].Name;
                var second = cats[1].Name;
                SelectCategory(first);
                Dispatcher.BeginInvoke(() =>
                {
                    SelectCategory(second);
                    Dispatcher.BeginInvoke(() => SelectCategory(first), DispatcherPriority.Background);
                }, DispatcherPriority.Background);
            }
        };
        menu.Items.Add(refreshItem);
        return menu;
    }

    private void ApplyMenuColors(ContextMenu menu)
    {
        if (TryFindResource("ThemedContextMenuItemStyle") is Style menuItemStyle)
            menu.ItemContainerStyle = menuItemStyle;
        if (TryFindResource("ThemedContextMenuSeparatorStyle") is Style separatorStyle)
            menu.Resources[typeof(Separator)] = separatorStyle;

        menu.Resources[SystemColors.MenuBrushKey] = HeaderBgBrush;
        menu.Resources[SystemColors.MenuTextBrushKey] = TextBrush;
        menu.Resources[SystemColors.ControlBrushKey] = HeaderBgBrush;
        menu.Resources[SystemColors.ControlTextBrushKey] = TextBrush;
        menu.Resources[SystemColors.WindowBrushKey] = HeaderBgBrush;
        menu.Resources[SystemColors.WindowTextBrushKey] = TextBrush;
        menu.Resources[SystemColors.HighlightBrushKey] = AccentBrush;
        menu.Resources[SystemColors.HighlightTextBrushKey] = Brushes.White;
    }

    private MenuItem CreateStyledMenuItem(string label)
    {
        var item = new MenuItem
        {
            Header = label,
            Background = HeaderBgBrush,
            Foreground = TextBrush,
            BorderBrush = AccentBrush,
        };

        if (TryFindResource("ThemedContextMenuItemStyle") is Style menuItemStyle)
        {
            item.Style = menuItemStyle;
            item.ItemContainerStyle = menuItemStyle;
        }

        return item;
    }

    private MenuItem CreateIconViewMenuItem(string label, int cellSize)
    {
        var item = CreateStyledMenuItem(label);
        item.Header = CreateChoiceHeader(label, _cellSize == cellSize);
        item.Click += (_, _) =>
        {
            _cellSize = cellSize;
            _configMgr.SetIconSize(cellSize);
            UpdateIconGrid(_currentCategory);
        };
        return item;
    }

    private MenuItem CreateArrangeMenuItem(string label, string mode)
    {
        var item = CreateStyledMenuItem(label);
        item.Header = CreateChoiceHeader(label, string.Equals(Config.IconArrangeMode, mode, StringComparison.OrdinalIgnoreCase));
        item.Click += (_, _) =>
        {
            _configMgr.SetIconArrangeMode(mode);
            UpdateIconGrid(_currentCategory);
        };
        return item;
    }

    private StackPanel CreateChoiceHeader(string label, bool selected)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Background = Brushes.Transparent,
        };
        panel.Children.Add(new Border
        {
            Width = 12,
            Height = 12,
            Margin = new Thickness(0, 0, 8, 0),
            BorderThickness = new Thickness(1),
            BorderBrush = AccentBrush,
            Background = selected ? AccentBrush : Brushes.Transparent,
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center,
        });
        panel.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = TextBrush,
            VerticalAlignment = VerticalAlignment.Center,
        });
        return panel;
    }

    private static long GetItemSize(IconItem item)
    {
        try
        {
            if (File.Exists(item.Path))
                return new FileInfo(item.Path).Length;
        }
        catch { }

        return 0;
    }

    private static string GetItemType(IconItem item)
    {
        try
        {
            if (Directory.Exists(item.Path))
                return "Folder";

            var extension = Path.GetExtension(item.Path);
            return string.IsNullOrEmpty(extension) ? "File" : extension.TrimStart('.').ToUpperInvariant();
        }
        catch
        {
            return "";
        }
    }

    private static DateTime GetItemModifiedTime(IconItem item)
    {
        try
        {
            if (Directory.Exists(item.Path))
                return Directory.GetLastWriteTime(item.Path);
            if (File.Exists(item.Path))
                return File.GetLastWriteTime(item.Path);
        }
        catch { }

        return DateTime.MinValue;
    }

    private void RefreshIcons(string? categoryName = null)
    {
        var targetName = categoryName ?? _currentCategory?.Name;
        _iconExtractor.ClearCache();
        ReloadCategories(targetName);
    }

    private void OnIconClick(IconCard card)
    {
        if (_selectionMoved)
            return;

        SelectSingleIcon(card);
    }

    private void SelectSingleIcon(IconCard card)
    {
        foreach (var selectedCard in _selectedCards.ToList())
            selectedCard.SetSelected(false);

        _selectedCards.Clear();
        card.SetSelected(true);
        _selectedCards.Add(card);
    }

    private void OnIconDoubleClick(IconCard card)
    {
        try
        {
            var path = card.IconItem.SourcePath ?? card.IconItem.Path;
            if (File.Exists(path) || Directory.Exists(path))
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

    private void OnIconDelete(IconCard card)
    {
        if (_currentCategory?.Name == null) return;

        _configMgr.RemoveIcon(_currentCategory.Name, card.IconItem.Path);
        ReloadCategories(_currentCategory.Name);
    }

    private void DeleteSelectedBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentCategory?.Name == null || _selectedCards.Count == 0)
            return;

        var categoryName = _currentCategory.Name;
        var selectedPaths = _selectedCards
            .Select(card => card.IconItem.Path)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var confirm = MessageBox.Show(
            $"确定删除选中的 {selectedPaths.Count} 个项目吗？",
            "删除选中项目",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
            return;

        foreach (var path in selectedPaths)
            _configMgr.RemoveIcon(categoryName, path);

        ClearIconSelection();
        ReloadCategories(categoryName);
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && _selectedCards.Count > 0)
        {
            DeleteSelectedBtn_Click(sender, e);
            e.Handled = true;
        }
    }

    private void IconArea_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        _selectionStart = e.GetPosition(SelectionOverlay);
        _isSelecting = false;
        _selectionMoved = false;
        var originalSource = e.OriginalSource as DependencyObject;
        _selectionCanStart = !IsSelectionBlockedElement(originalSource) &&
            (!IsFreeArrangeMode() || !IsIconElement(originalSource));
        _clearSelectionOnClick = _selectedCards.Count > 0 &&
            !IsIconElement(originalSource) &&
            !IsSelectionBlockedElement(originalSource);
    }

    private void IconArea_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_selectionCanStart || e.LeftButton != MouseButtonState.Pressed)
            return;

        var current = e.GetPosition(SelectionOverlay);
        if (!_isSelecting)
        {
            var delta = current - _selectionStart;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            _isSelecting = true;
            _selectionMoved = true;
            ClearIconSelection();
            IconArea.CaptureMouse();
            SelectionRect.Visibility = Visibility.Visible;
        }

        UpdateSelectionRect(current);
        SelectCardsInRect(GetSelectionBounds(_selectionStart, current));
        e.Handled = true;
    }

    private void IconArea_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSelecting)
        {
            if (_clearSelectionOnClick)
            {
                ClearIconSelection();
                e.Handled = true;
            }

            _selectionCanStart = false;
            _clearSelectionOnClick = false;
            return;
        }

        if (IconArea.IsMouseCaptured)
            IconArea.ReleaseMouseCapture();
        SelectionRect.Visibility = Visibility.Collapsed;
        _isSelecting = false;

        if (_selectionMoved)
            e.Handled = true;

        _selectionCanStart = false;
        _clearSelectionOnClick = false;
    }

    private void IconArea_LostMouseCapture(object sender, MouseEventArgs e)
    {
        SelectionRect.Visibility = Visibility.Collapsed;
        _isSelecting = false;
        _selectionCanStart = false;
        _clearSelectionOnClick = false;
    }

    private static bool IsIconElement(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is IconCard)
                return true;

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private static bool IsSelectionBlockedElement(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is ScrollBar or Thumb)
                return true;

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void UpdateSelectionRect(Point current)
    {
        var rect = GetSelectionBounds(_selectionStart, current);
        Canvas.SetLeft(SelectionRect, rect.Left);
        Canvas.SetTop(SelectionRect, rect.Top);
        SelectionRect.Width = rect.Width;
        SelectionRect.Height = rect.Height;
    }

    private static Rect GetSelectionBounds(Point start, Point end)
    {
        var left = Math.Min(start.X, end.X);
        var top = Math.Min(start.Y, end.Y);
        return new Rect(left, top, Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
    }

    private void SelectCardsInRect(Rect selectionBounds)
    {
        var selectedNow = new HashSet<IconCard>();
        foreach (var card in EnumerateVisibleIconCards())
        {
            if (card.ActualWidth <= 0 || card.ActualHeight <= 0)
                continue;

            try
            {
                var bounds = card.TransformToAncestor(IconArea)
                    .TransformBounds(new Rect(0, 0, card.ActualWidth, card.ActualHeight));
                if (selectionBounds.IntersectsWith(bounds))
                    selectedNow.Add(card);
            }
            catch
            {
                // The visual may briefly be disconnected while categories are rebuilding.
            }
        }

        foreach (var card in _selectedCards.Except(selectedNow).ToList())
            card.SetSelected(false);

        foreach (var card in selectedNow)
            card.SetSelected(true);

        _selectedCards.Clear();
        foreach (var card in selectedNow)
            _selectedCards.Add(card);
    }

    private void ClearIconSelection()
    {
        foreach (var card in _selectedCards.ToList())
            card.SetSelected(false);

        _selectedCards.Clear();
        SelectionRect.Visibility = Visibility.Collapsed;
    }

    private IEnumerable<IconCard> EnumerateVisibleIconCards()
    {
        if (IsFreeArrangeMode())
            return FreeIconCanvas.Children.OfType<IconCard>();

        return IconGridControl.Items.OfType<IconCard>();
    }

    private void OnIconRename(IconCard card)
    {
        var newName = DialogHelper.PromptDialog(this, "重命名项目", "请输入新名称：",
            card.IconItem.Name, WindowBgBrush, TextBrush, AccentBrush);
        if (!string.IsNullOrEmpty(newName) && newName != card.IconItem.Name && _currentCategory?.Name != null)
        {
            _configMgr.RenameIcon(_currentCategory.Name, card.IconItem.Path, newName);
            ReloadCategories(_currentCategory.Name);
        }
    }

    private void OnIconCopy(IconCard card)
    {
        _clipboard = new IconItem
        {
            Name = card.IconItem.Name,
            Path = card.IconItem.Path,
            SourcePath = card.IconItem.SourcePath,
        };
    }

    private void OnIconPaste(IconCard card)
    {
        if (_clipboard == null)
        {
            MessageBox.Show("剪贴板为空，请先复制一个项目。");
            return;
        }

        if (_currentCategory?.Name != null && _configMgr.PasteIcon(_currentCategory.Name, _clipboard))
            ReloadCategories(_currentCategory.Name);
    }

    private void IconGrid_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && _currentCategory != null)
        {
            e.Effects = DragDropEffects.Copy;
            IconScrollViewer.Background = HoverBrush;
        }
        else
        {
            e.Effects = DragDropEffects.None;
            IconScrollViewer.Background = Brushes.Transparent;
        }

        e.Handled = true;
    }

    private async void IconGrid_Drop(object sender, DragEventArgs e)
    {
        IconScrollViewer.Background = Brushes.Transparent;

        if (_currentCategory == null) return;
        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            var categoryName = _currentCategory.Name;
            var fileList = files.ToArray();
            Cursor = Cursors.Wait;
            IsEnabled = false;
            var count = 0;
            _fileWatcher?.Dispose();
            _fileWatcher = null;

            try
            {
                count = await Task.Run(() => _configMgr.ImportPathsToCategory(categoryName, fileList));
            }
            catch (Exception ex)
            {
                LogRuntimeIssue("ImportPathsToCategory", ex);
            }
            finally
            {
                IsEnabled = true;
                Cursor = null;
                StartFileWatcher();
            }

            ReloadCategories(categoryName);

            if (count > 0)
            {
                var originalBg = CategoryTabsControl.Background;
                CategoryTabsControl.Background = SuccessBrush;
                _ = Dispatcher.BeginInvoke(() => CategoryTabsControl.Background = originalBg, DispatcherPriority.Background);
            }
        }

        e.Handled = true;
    }

    private static void LogRuntimeIssue(string kind, Exception exception)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DHL-DesktopIcons");
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, "runtime.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {kind}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { }
    }

    private void IconScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        IconScrollViewer.ScrollToVerticalOffset(IconScrollViewer.VerticalOffset - e.Delta);
        e.Handled = true;
    }

    private void StartFileWatcher()
    {
        var rootDir = _configMgr.GetRootDir();
        if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir)) return;

        _fileWatcher?.Dispose();
        _fileWatcher = new FileWatcherService(rootDir, () =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                var previousName = _currentCategory?.Name;
                ReloadCategories(previousName);
            });
        });
    }

    private static string NormalizeCategoryLayout(string? layout) =>
        layout is CategoryLayoutBottom or CategoryLayoutLeft or CategoryLayoutRight ? layout : CategoryLayoutTop;

    private void ApplyCategoryLayout(string? layoutOverride = null)
    {
        var layout = NormalizeCategoryLayout(layoutOverride ?? Config.CategoryLayout);
        var isSide = layout is CategoryLayoutLeft or CategoryLayoutRight;
        var headerFirst = layout is CategoryLayoutTop or CategoryLayoutLeft;
        var isCollapsed = _isContentCollapsed;

        if (isSide)
        {
            HeaderRow.Height = new GridLength(1, GridUnitType.Star);
            ContentRow.Height = new GridLength(1, GridUnitType.Star);
            HeaderColumn.Width = layout == CategoryLayoutLeft
                ? new GridLength(230)
                : (isCollapsed ? new GridLength(0) : new GridLength(1, GridUnitType.Star));
            ContentColumn.Width = layout == CategoryLayoutLeft
                ? (isCollapsed ? new GridLength(0) : new GridLength(1, GridUnitType.Star))
                : new GridLength(230);
        }
        else
        {
            HeaderColumn.Width = GridLength.Auto;
            ContentColumn.Width = new GridLength(1, GridUnitType.Star);
            HeaderRow.Height = layout == CategoryLayoutTop ? GridLength.Auto : (isCollapsed ? new GridLength(0) : new GridLength(1, GridUnitType.Star));
            ContentRow.Height = layout == CategoryLayoutTop ? (isCollapsed ? new GridLength(0) : new GridLength(1, GridUnitType.Star)) : GridLength.Auto;
        }

        Grid.SetRow(HeaderChrome, isSide ? 0 : headerFirst ? 0 : 1);
        Grid.SetColumn(HeaderChrome, isSide ? headerFirst ? 0 : 1 : 0);
        Grid.SetRowSpan(HeaderChrome, isSide ? 2 : 1);
        Grid.SetColumnSpan(HeaderChrome, isSide ? 1 : 2);

        Grid.SetRow(ContentChrome, isSide ? 0 : headerFirst ? 1 : 0);
        Grid.SetColumn(ContentChrome, isSide ? headerFirst ? 1 : 0 : 0);
        Grid.SetRowSpan(ContentChrome, isSide ? 2 : 1);
        Grid.SetColumnSpan(ContentChrome, isSide ? 1 : 2);

        CategoryTabsControl.Orientation = isSide ? Orientation.Vertical : Orientation.Horizontal;
        CategoryTabsControl.Margin = new Thickness(0);
        ActionButtonsPanel.Orientation = isSide ? Orientation.Vertical : Orientation.Horizontal;
        ActionButtonsPanel.Margin = isSide ? new Thickness(0, 8, 12, 8) : new Thickness(0, 8, 12, 8);
        ActionButtonsPanel.HorizontalAlignment = isSide ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        ActionButtonsPanel.VerticalAlignment = VerticalAlignment.Top;
        foreach (var child in ActionButtonsPanel.Children.OfType<FrameworkElement>())
            child.Margin = isSide ? new Thickness(0, 0, 0, 2) : new Thickness(0, 0, 2, 0);
        HeaderChrome.Width = isSide ? 230 : double.NaN;
        HeaderChrome.Height = double.NaN;
        ContentChrome.Visibility = _isContentCollapsed ? Visibility.Collapsed : Visibility.Visible;
        ApplyWindowCornerRadius();
    }

    private void InitTrayIcon()
    {
        try
        {
            System.Drawing.Icon? appIcon = null;
            try
            {
                var exePath = Environment.ProcessPath ?? string.Empty;
                appIcon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
            }
            catch { }

            _trayIcon = new Hardcodet.Wpf.TaskbarNotification.TaskbarIcon
            {
                ToolTipText = "桌面图标管理器",
                Icon = appIcon ?? System.Drawing.SystemIcons.Application,
                Visibility = Visibility.Visible,
            };
            _trayIcon.TrayMouseDoubleClick += (_, _) =>
            {
                Show();
                Activate();
            };
            _trayIcon.ContextMenu = new ContextMenu
            {
                Items =
                {
                    new MenuItem { Header = "显示窗口" },
                    new MenuItem { Header = "退出" },
                }
            };
            if (_trayIcon.ContextMenu.Items[0] is MenuItem showItem)
                showItem.Click += (_, _) =>
                {
                    Show();
                    Activate();
                };
            if (_trayIcon.ContextMenu.Items[1] is MenuItem quitItem)
                quitItem.Click += (_, _) => Quit();
        }
        catch
        {
            // Tray icon not critical
        }
    }
}
