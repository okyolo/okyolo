using System.IO;

namespace DesktopIconManager.Services;

/// <summary>
/// Monitors root directory and category folders for changes.
/// Uses FileSystemWatcher for fast updates and snapshot polling as a fallback.
/// </summary>
public class FileWatcherService : IDisposable
{
    private readonly string _rootDir;
    private readonly Action _onChanged;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _syncRoot = new();
    private FileSystemWatcher? _watcher;
    private Task? _pollTask;
    private CancellationTokenSource? _debounceCts;
    private string _lastSnapshot = string.Empty;
    private bool _disposed;

    private const int PollIntervalMs = 1500;
    private const int DebounceMs = 500;

    public FileWatcherService(string rootDir, Action onChanged)
    {
        _rootDir = rootDir;
        _onChanged = onChanged;
        _lastSnapshot = CaptureSnapshot();

        StartWatcher();
    }

    private void StartWatcher()
    {
        if (!Directory.Exists(_rootDir)) return;

        try
        {
            _watcher = new FileSystemWatcher(_rootDir)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                               NotifyFilters.LastWrite | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };

            _watcher.Created += OnWatcherEvent;
            _watcher.Deleted += OnWatcherEvent;
            _watcher.Renamed += OnWatcherEvent;
            _watcher.Changed += OnWatcherEvent;
        }
        catch
        {
            // watcher not critical, polling will catch changes
        }

        _pollTask = Task.Run(PollLoopAsync, _cts.Token);
    }

    private void OnWatcherEvent(object sender, FileSystemEventArgs e)
    {
        ScheduleRefresh();
    }

    private void ScheduleRefresh()
    {
        CancellationTokenSource debounceCts;
        lock (_syncRoot)
        {
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            debounceCts = _debounceCts;
        }

        _ = DebounceNotifyAsync(debounceCts.Token);
    }

    private async Task DebounceNotifyAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(DebounceMs, token);
            _lastSnapshot = CaptureSnapshot();
            _onChanged();
        }
        catch (OperationCanceledException) { }
    }

    private async Task PollLoopAsync()
    {
        var token = _cts.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(PollIntervalMs, token);
                var snapshot = CaptureSnapshot();
                if (!string.Equals(snapshot, _lastSnapshot, StringComparison.Ordinal))
                {
                    _lastSnapshot = snapshot;
                    ScheduleRefresh();
                }
            }
            catch (TaskCanceledException) { break; }
        }
    }

    private string CaptureSnapshot()
    {
        try
        {
            if (!Directory.Exists(_rootDir))
                return string.Empty;

            var entries = Directory
                .EnumerateFileSystemEntries(_rootDir, "*", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path =>
                {
                    if (Directory.Exists(path))
                    {
                        var dirInfo = new DirectoryInfo(path);
                        return $"{path}|D|{dirInfo.LastWriteTimeUtc.Ticks}";
                    }

                    var fileInfo = new FileInfo(path);
                    return $"{path}|F|{fileInfo.Length}|{fileInfo.LastWriteTimeUtc.Ticks}";
                });

            return string.Join('\n', entries);
        }
        catch
        {
            return string.Empty;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cts.Cancel();
        lock (_syncRoot)
        {
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = null;
        }
        _watcher?.Dispose();
        _cts.Dispose();
    }
}
