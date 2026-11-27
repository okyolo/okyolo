using System.IO;

namespace DesktopIconManager.Services;

/// <summary>
/// Watches the root category list and each category's direct children.
/// Deliberately ignores deeper descendants so large project trees cannot cause refresh storms.
/// </summary>
public sealed class FileWatcherService : IDisposable
{
    private readonly string _rootDir;
    private readonly Action _onChanged;
    private readonly object _syncRoot = new();
    private readonly Dictionary<string, FileSystemWatcher> _categoryWatchers =
        new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _rootWatcher;
    private CancellationTokenSource? _debounceCts;
    private bool _disposed;

    private const int DebounceMs = 500;

    public FileWatcherService(string rootDir, Action onChanged)
    {
        _rootDir = rootDir;
        _onChanged = onChanged;
        InitializeWatchers();
    }

    private void InitializeWatchers()
    {
        lock (_syncRoot)
        {
            if (_disposed || !Directory.Exists(_rootDir))
                return;

            _rootWatcher = CreateRootWatcher();
            if (_rootWatcher != null)
                _rootWatcher.EnableRaisingEvents = true;
            SynchronizeCategoryWatchersLocked();
        }
    }

    private FileSystemWatcher? CreateRootWatcher()
    {
        try
        {
            var watcher = new FileSystemWatcher(_rootDir)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.DirectoryName,
                EnableRaisingEvents = false,
            };
            watcher.Created += OnRootChanged;
            watcher.Deleted += OnRootChanged;
            watcher.Renamed += OnRootChanged;
            watcher.Error += OnWatcherError;
            return watcher;
        }
        catch
        {
            return null;
        }
    }

    private FileSystemWatcher? CreateCategoryWatcher(string categoryDir)
    {
        try
        {
            var watcher = new FileSystemWatcher(categoryDir)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                               NotifyFilters.LastWrite | NotifyFilters.Size,
                EnableRaisingEvents = false,
            };
            watcher.Created += OnCategoryChanged;
            watcher.Deleted += OnCategoryChanged;
            watcher.Renamed += OnCategoryChanged;
            watcher.Changed += OnCategoryChanged;
            watcher.Error += OnWatcherError;
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch
        {
            return null;
        }
    }

    private void OnRootChanged(object sender, FileSystemEventArgs e)
    {
        lock (_syncRoot)
        {
            if (_disposed)
                return;
            SynchronizeCategoryWatchersLocked();
        }
        ScheduleRefresh();
    }

    private void OnCategoryChanged(object sender, FileSystemEventArgs e)
    {
        // A deep change can update its direct parent directory's LastWrite timestamp.
        // Ignore Changed notifications for directories while preserving direct create/delete/rename.
        if (e.ChangeType == WatcherChangeTypes.Changed && Directory.Exists(e.FullPath))
            return;

        ScheduleRefresh();
    }

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        RebuildWatchers();
        ScheduleRefresh();
    }

    private void SynchronizeCategoryWatchersLocked()
    {
        string[] categoryDirs;
        try
        {
            categoryDirs = Directory.GetDirectories(_rootDir, "*", SearchOption.TopDirectoryOnly);
        }
        catch
        {
            return;
        }

        var current = new HashSet<string>(categoryDirs, StringComparer.OrdinalIgnoreCase);
        foreach (var removed in _categoryWatchers.Keys.Where(path => !current.Contains(path)).ToList())
        {
            _categoryWatchers[removed].Dispose();
            _categoryWatchers.Remove(removed);
        }

        foreach (var categoryDir in categoryDirs)
        {
            if (_categoryWatchers.ContainsKey(categoryDir))
                continue;
            var watcher = CreateCategoryWatcher(categoryDir);
            if (watcher != null)
                _categoryWatchers.Add(categoryDir, watcher);
        }
    }

    private void RebuildWatchers()
    {
        lock (_syncRoot)
        {
            if (_disposed)
                return;

            _rootWatcher?.Dispose();
            _rootWatcher = null;
            foreach (var watcher in _categoryWatchers.Values)
                watcher.Dispose();
            _categoryWatchers.Clear();

            if (!Directory.Exists(_rootDir))
                return;
            _rootWatcher = CreateRootWatcher();
            if (_rootWatcher != null)
                _rootWatcher.EnableRaisingEvents = true;
            SynchronizeCategoryWatchersLocked();
        }
    }

    private void ScheduleRefresh()
    {
        CancellationTokenSource debounceCts;
        lock (_syncRoot)
        {
            if (_disposed)
                return;
            _debounceCts?.Cancel();
            debounceCts = new CancellationTokenSource();
            _debounceCts = debounceCts;
        }

        _ = DebounceNotifyAsync(debounceCts);
    }

    private async Task DebounceNotifyAsync(CancellationTokenSource debounceCts)
    {
        try
        {
            await Task.Delay(DebounceMs, debounceCts.Token).ConfigureAwait(false);
            lock (_syncRoot)
            {
                if (_disposed || !ReferenceEquals(_debounceCts, debounceCts))
                    return;
                _debounceCts = null;
                _onChanged();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"File watcher callback failed: {ex}");
        }
        finally
        {
            debounceCts.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed)
                return;
            _disposed = true;

            _rootWatcher?.Dispose();
            _rootWatcher = null;
            foreach (var watcher in _categoryWatchers.Values)
                watcher.Dispose();
            _categoryWatchers.Clear();

            _debounceCts?.Cancel();
            _debounceCts = null;
        }
    }
}
