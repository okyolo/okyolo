using System.IO;
using System.Text.Json;
using DesktopIconManager.Models;

namespace DesktopIconManager.Services;

/// <summary>
/// Filesystem-backed configuration manager (equivalent to config_manager.py).
/// Manages JSON config, category->folder mapping, icon CRUD, and shortcut operations.
/// </summary>
public class ConfigManager : IDisposable
{
    private readonly string _configDir;
    private readonly string _configPath;
    private Config _config = new();
    private bool _loadedFromBackup;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
    };
    private readonly IconExtractor _iconExtractor;

    private static readonly HashSet<char> InvalidFolderChars =
        new(Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }));

    public ConfigManager(IconExtractor iconExtractor) : this(iconExtractor, null) { }

    internal ConfigManager(IconExtractor iconExtractor, string? configDirectory)
    {
        _iconExtractor = iconExtractor;
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        _configDir = configDirectory ?? Path.Combine(appData, "DHL-DesktopIcons");
        _configPath = Path.Combine(_configDir, "config.json");
        Directory.CreateDirectory(_configDir);
        Load();
    }

    // ========== Config ==========

    public Config GetConfig() => _config;

    public void Load()
    {
        _loadedFromBackup = false;
        if (TryLoadConfig(_configPath, out var config))
            _config = config!;
        else if (TryLoadConfig(_configPath + ".bak", out config))
        {
            _config = config!;
            _loadedFromBackup = true;
        }
        else
            _config = new Config();
        RefreshCategoriesFromDisk();
    }

    private static bool TryLoadConfig(string path, out Config? config)
    {
        try
        {
            config = JsonSerializer.Deserialize<Config>(File.ReadAllText(path));
            return config != null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            config = null;
            return false;
        }
    }

    public void Save()
    {
        var tempPath = _configPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(_configDir);
            // Finish and flush a separate file before replacing the last valid settings.
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, _config, _jsonOptions);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(_configPath) && !_loadedFromBackup)
                File.Replace(tempPath, _configPath, _configPath + ".bak");
            else
                File.Move(tempPath, _configPath, overwrite: true);
            _loadedFromBackup = false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("Unable to save desktop configuration: {0}", ex);
        }
        finally
        {
            try { File.Delete(tempPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // ========== Root Directory ==========

    public bool HasValidRootDir() =>
        !string.IsNullOrEmpty(_config.RootDir) && Directory.Exists(_config.RootDir);

    public bool SetRootDir(string rootDir)
    {
        if (string.IsNullOrEmpty(rootDir)) return false;
        rootDir = Path.GetFullPath(rootDir);
        try
        {
            Directory.CreateDirectory(rootDir);
        }
        catch { return false; }

        _config.RootDir = rootDir;
        RefreshCategoriesFromDisk();
        Save();
        return true;
    }

    public string? GetRootDir() => _config.RootDir;

    // ========== Window Geometry ==========

    public void SetWindowGeometry(int? x = null, int? y = null, int? width = null, int? height = null)
    {
        if (x.HasValue) _config.WindowX = x.Value;
        if (y.HasValue) _config.WindowY = y.Value;
        if (width.HasValue) _config.WindowWidth = width.Value;
        if (height.HasValue) _config.WindowHeight = height.Value;
        Save();
    }

    public void SetWindowOpacity(double opacity)
    {
        _config.WindowOpacity = Math.Clamp(opacity, 0.0, 1.0);
        Save();
    }

    public void SetWindowCornerRadius(double cornerRadius)
    {
        _config.WindowCornerRadius = Math.Clamp(cornerRadius, 0, 32);
        Save();
    }

    public void SetCategoryFontSize(double fontSize)
    {
        _config.CategoryFontSize = Math.Clamp(fontSize, 10, 22);
        Save();
    }

    public void SetCategoryLayout(string layout)
    {
        _config.CategoryLayout = layout is "bottom" or "left" or "right" ? layout : "top";
        Save();
    }

    public void SetLockGeometry(bool locked)
    {
        _config.LockGeometry = locked;
        Save();
    }

    public void SetIconSize(int iconSize)
    {
        _config.IconSize = Math.Clamp(iconSize, 56, 140);
        Save();
    }

    public void SetIconSpacing(double columnGap, double rowGap)
    {
        _config.IconColumnGap = Math.Clamp(columnGap, 0, 60);
        _config.IconRowGap = Math.Clamp(rowGap, 0, 60);
        Save();
    }

    public void SetIconArrangeMode(string mode)
    {
        _config.IconArrangeMode = mode;
        Save();
    }

    public IconPosition? GetIconPosition(string iconPath)
    {
        return _config.IconPositions.TryGetValue(iconPath, out var position)
            ? position
            : null;
    }

    public void SetIconPosition(string iconPath, double x, double y)
    {
        _config.IconPositions[iconPath] = new IconPosition { X = x, Y = y };
        Save();
    }

    public void SetTheme(string theme)
    {
        _config.Theme = theme;
        Save();
    }

    public void SetCustomColors(Dictionary<string, string> colors)
    {
        _config.CustomColors = new Dictionary<string, string>(colors);
        Save();
    }

    // ========== Categories (mirror folders on disk) ==========

    public List<Category> RefreshCategoriesFromDisk()
    {
        var categories = new List<Category>();
        var rootDir = _config.RootDir;
        if (!string.IsNullOrEmpty(rootDir) && Directory.Exists(rootDir))
        {
            foreach (var dir in Directory.EnumerateDirectories(rootDir))
            {
                var items = ScanCategoryItems(dir);
                categories.Add(new Category
                {
                    Name = Path.GetFileName(dir),
                    StorageDir = dir,
                    Items = items,
                });
            }
        }
        _config.Categories = ApplyCategoryOrder(categories);

        // 清理已删除图标的残留位置信息
        var validPaths = new HashSet<string>(
            _config.Categories.SelectMany(c => c.Items).Select(i => i.Path),
            StringComparer.OrdinalIgnoreCase);
        var staleKeys = _config.IconPositions.Keys
            .Where(k => !validPaths.Contains(k))
            .ToList();
        foreach (var key in staleKeys)
            _config.IconPositions.Remove(key);
        if (staleKeys.Count > 0)
            Save();

        return _config.Categories;
    }

    public List<Category> GetCategories() => RefreshCategoriesFromDisk();

    public Category? FindCategory(string name)
    {
        RefreshCategoriesFromDisk();
        return _config.Categories.FirstOrDefault(c =>
            c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public Category? AddCategory(string name)
    {
        if (!HasValidRootDir() || !ValidateCategoryName(name)) return null;

        var dir = GetCategoryDir(name.Trim());
        if (Directory.Exists(dir)) return null;

        try
        {
            Directory.CreateDirectory(dir);
            RefreshCategoriesFromDisk();
            if (!_config.CategoryOrder.Any(c => c.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)))
                _config.CategoryOrder.Add(name.Trim());
            Save();
            return FindCategory(name.Trim());
        }
        catch { return null; }
    }

    public bool RenameCategory(string oldName, string newName)
    {
        newName = newName.Trim();
        if (oldName.Equals(newName, StringComparison.OrdinalIgnoreCase)) return true;
        if (!HasValidRootDir() || !ValidateCategoryName(newName)) return false;

        var oldDir = GetCategoryDir(oldName);
        var newDir = GetCategoryDir(newName);
        if (!Directory.Exists(oldDir) || Directory.Exists(newDir)) return false;

        try
        {
            Directory.Move(oldDir, newDir);
            var orderIndex = _config.CategoryOrder.FindIndex(c => c.Equals(oldName, StringComparison.OrdinalIgnoreCase));
            if (orderIndex >= 0)
                _config.CategoryOrder[orderIndex] = newName;
            RefreshCategoriesFromDisk();
            Save();
            return true;
        }
        catch { return false; }
    }

    public bool DeleteCategory(string name)
    {
        var dir = GetCategoryDir(name);
        if (!Directory.Exists(dir)) return false;

        try
        {
            Directory.Delete(dir, recursive: true);
            _config.CategoryOrder.RemoveAll(c => c.Equals(name, StringComparison.OrdinalIgnoreCase));
            RefreshCategoriesFromDisk();
            Save();
            return true;
        }
        catch { return false; }
    }

    public bool MoveCategoryOrder(string name, int targetIndex)
    {
        RefreshCategoriesFromDisk();
        var categories = _config.Categories;
        var currentIndex = categories.FindIndex(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (currentIndex < 0) return false;

        targetIndex = Math.Clamp(targetIndex, 0, categories.Count - 1);
        if (targetIndex == currentIndex) return true;

        var orderedNames = categories.Select(c => c.Name).ToList();
        var item = orderedNames[currentIndex];
        orderedNames.RemoveAt(currentIndex);
        orderedNames.Insert(targetIndex, item);

        _config.CategoryOrder = orderedNames;
        RefreshCategoriesFromDisk();
        Save();
        return true;
    }

    // ========== Icon CRUD ==========

    /// <summary>
    /// Import a file/folder into a category by creating a .lnk shortcut.
    /// If source is already .lnk or .url, copy directly.
    /// </summary>
    public IconItem? ImportPathToCategory(string categoryName, string sourcePath)
    {
        var category = FindCategory(categoryName);
        if (category == null || string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath) && !Directory.Exists(sourcePath))
            return null;

        var item = ImportPathToDirectory(category.StorageDir, sourcePath);
        if (item == null) return null;

        RefreshCategoriesFromDisk();
        return item;
    }

    public int ImportPathsToCategory(string categoryName, IEnumerable<string> sourcePaths)
    {
        var category = FindCategory(categoryName);
        if (category == null) return 0;

        var count = 0;
        foreach (var sourcePath in sourcePaths)
        {
            if (ImportPathToDirectory(category.StorageDir, sourcePath) != null)
                count++;
        }

        RefreshCategoriesFromDisk();
        return count;
    }

    private IconItem? ImportPathToDirectory(string categoryDir, string sourcePath)
    {
        if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath) && !Directory.Exists(sourcePath))
            return null;

        sourcePath = Path.GetFullPath(sourcePath);
        var baseName = Path.GetFileName(sourcePath);
        var sourceExt = Path.GetExtension(sourcePath).ToLowerInvariant();

        string targetPath;

        if (sourceExt is ".lnk" or ".url")
        {
            targetPath = GetUniquePath(categoryDir, baseName);
            try { File.Copy(sourcePath, targetPath); }
            catch { return null; }
        }
        else
        {
            var shortcutName = Path.GetFileNameWithoutExtension(baseName) + ".lnk";
            targetPath = GetUniquePath(categoryDir, shortcutName);
            if (!IconExtractor.CreateShortcut(sourcePath, targetPath))
                return null;
        }

        return new IconItem
        {
            Name = Path.GetFileNameWithoutExtension(targetPath),
            Path = targetPath,
            SourcePath = sourcePath,
        };
    }

    public bool RemoveIcon(string categoryName, string iconPath)
    {
        var category = FindCategory(categoryName);
        if (category == null) return false;

        try
        {
            if (Directory.Exists(iconPath))
                Directory.Delete(iconPath, recursive: true);
            else if (File.Exists(iconPath))
                File.Delete(iconPath);
            else
                return false;

            RefreshCategoriesFromDisk();
            return true;
        }
        catch { return false; }
    }

    public bool RenameIcon(string categoryName, string iconPath, string newName)
    {
        var category = FindCategory(categoryName);
        if (category == null || !File.Exists(iconPath)) return false;

        newName = newName.Trim();
        if (string.IsNullOrEmpty(newName)) return false;

        var ext = Path.GetExtension(iconPath);
        var newPath = Path.Combine(Path.GetDirectoryName(iconPath)!, newName + ext);

        if (File.Exists(newPath) &&
            !string.Equals(newPath, iconPath, StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            File.Move(iconPath, newPath);
            RefreshCategoriesFromDisk();
            return true;
        }
        catch { return false; }
    }

    public bool PasteIcon(string categoryName, IconItem icon)
    {
        var category = FindCategory(categoryName);
        if (category == null || icon == null) return false;
        if (!File.Exists(icon.Path) && !Directory.Exists(icon.Path)) return false;

        var newPath = GetUniquePath(category.StorageDir, Path.GetFileName(icon.Path));
        try
        {
            if (Directory.Exists(icon.Path))
                CopyDirectory(icon.Path, newPath);
            else
                File.Copy(icon.Path, newPath);

            RefreshCategoriesFromDisk();
            return true;
        }
        catch { return false; }
    }

    public bool MoveIcon(string iconPath, string fromCategory, string toCategory)
    {
        var source = FindCategory(fromCategory);
        var target = FindCategory(toCategory);
        if (source == null || target == null) return false;
        if (!File.Exists(iconPath)) return false;

        var newPath = GetUniquePath(target.StorageDir, Path.GetFileName(iconPath));
        try
        {
            File.Move(iconPath, newPath);
            RefreshCategoriesFromDisk();
            return true;
        }
        catch { return false; }
    }

    // ========== Helpers ==========

    private List<Category> ApplyCategoryOrder(List<Category> categories)
    {
        var byName = categories.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        var ordered = new List<Category>();
        var normalizedOrder = new List<string>();

        foreach (var name in _config.CategoryOrder)
        {
            if (byName.TryGetValue(name, out var category))
            {
                ordered.Add(category);
                normalizedOrder.Add(category.Name);
                byName.Remove(name);
            }
        }

        foreach (var category in byName.Values.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            ordered.Add(category);
            normalizedOrder.Add(category.Name);
        }

        if (!normalizedOrder.SequenceEqual(_config.CategoryOrder, StringComparer.OrdinalIgnoreCase))
        {
            _config.CategoryOrder = normalizedOrder;
            Save();
        }

        return ordered;
    }

    private bool ValidateCategoryName(string name)
    {
        var trimmed = name.Trim();
        return !string.IsNullOrEmpty(trimmed) &&
               !trimmed.Any(ch => InvalidFolderChars.Contains(ch));
    }

    private string GetCategoryDir(string categoryName) =>
        Path.Combine(_config.RootDir ?? "", categoryName);

    private static List<IconItem> ScanCategoryItems(string categoryDir)
    {
        var items = new List<IconItem>();
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(categoryDir))
            {
                var name = Path.GetFileNameWithoutExtension(entry);
                items.Add(new IconItem
                {
                    Name = name,
                    Path = entry,
                });
            }
        }
        catch { /* silently handle access errors */ }
        return items;
    }

    private static string GetUniquePath(string directory, string filename)
    {
        var baseName = Path.GetFileNameWithoutExtension(filename);
        var ext = Path.GetExtension(filename);
        var candidate = Path.Combine(directory, filename);

        if (!File.Exists(candidate) && !Directory.Exists(candidate))
            return candidate;

        var index = 1;
        do
        {
            candidate = Path.Combine(directory, $"{baseName}_{index}{ext}");
            index++;
        } while (File.Exists(candidate) || Directory.Exists(candidate));

        return candidate;
    }

    private static void CopyDirectory(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            var dest = Path.Combine(destDir, Path.GetFileName(file));
            File.Copy(file, dest);
        }
        foreach (var dir in Directory.EnumerateDirectories(sourceDir))
        {
            var dest = Path.Combine(destDir, Path.GetFileName(dir));
            CopyDirectory(dir, dest);
        }
    }

    public void Dispose()
    {
        _iconExtractor.Dispose();
    }
}
