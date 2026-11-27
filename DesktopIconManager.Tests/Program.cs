using System.IO;
using DesktopIconManager.Services;

var failures = new List<string>();
await RunAsync("Window geometry persistence", GeometryTests.RunAsync);
await RunAsync("Root category changes notify", RootCategoryChangesNotifyAsync);
await RunAsync("Category item changes notify", CategoryItemChangesNotifyAsync);
await RunAsync("Deep category changes are ignored", DeepCategoryChangesAreIgnoredAsync);
await RunAsync("Burst changes are debounced", BurstChangesAreDebouncedAsync);
await RunAsync("New categories become watched", NewCategoriesBecomeWatchedAsync);
await RunAsync("Removed categories stop being watched", RemovedCategoriesStopBeingWatchedAsync);
await RunAsync("Callback exceptions are observed", CallbackExceptionsAreObservedAsync);
await RunAsync("Dispose is idempotent and cancels callbacks", DisposeIsIdempotentAndCancelsCallbacksAsync);

if (failures.Count > 0)
{
    Console.Error.WriteLine($"FAILED: {failures.Count}");
    foreach (var failure in failures) Console.Error.WriteLine(failure);
    return 1;
}

Console.WriteLine("PASSED: all tests");
return 0;

async Task RunAsync(string name, Func<Task> test)
{
    try { await test(); Console.WriteLine($"PASS: {name}"); }
    catch (Exception ex) { failures.Add($"FAIL: {name}: {ex}"); }
}

static async Task RootCategoryChangesNotifyAsync() => await WithRootAsync(async (root, counter) =>
{
    using var watcher = new FileWatcherService(root, counter.Increment);
    Directory.CreateDirectory(Path.Combine(root, "new-category"));
    await counter.WaitForAtLeastAsync(1);
});

static async Task CategoryItemChangesNotifyAsync() => await WithRootAsync(async (root, counter) =>
{
    var category = Directory.CreateDirectory(Path.Combine(root, "category")).FullName;
    using var watcher = new FileWatcherService(root, counter.Increment);
    await File.WriteAllTextAsync(Path.Combine(category, "item.lnk"), "item");
    await counter.WaitForAtLeastAsync(1);
});

static async Task DeepCategoryChangesAreIgnoredAsync() => await WithRootAsync(async (root, counter) =>
{
    var nested = Directory.CreateDirectory(Path.Combine(root, "category", "project", "bin")).FullName;
    using var watcher = new FileWatcherService(root, counter.Increment);
    await File.WriteAllTextAsync(Path.Combine(nested, "build.tmp"), "change");
    await Task.Delay(1400);
    AssertEqual(0, counter.Value, "deep changes must not notify");
});

static async Task BurstChangesAreDebouncedAsync() => await WithRootAsync(async (root, counter) =>
{
    var category = Directory.CreateDirectory(Path.Combine(root, "category")).FullName;
    using var watcher = new FileWatcherService(root, counter.Increment);
    for (var i = 0; i < 8; i++) await File.WriteAllTextAsync(Path.Combine(category, $"item-{i}.lnk"), "item");
    await counter.WaitForAtLeastAsync(1);
    await Task.Delay(800);
    AssertEqual(1, counter.Value, "burst must produce one callback");
});

static async Task NewCategoriesBecomeWatchedAsync() => await WithRootAsync(async (root, counter) =>
{
    using var watcher = new FileWatcherService(root, counter.Increment);
    var category = Directory.CreateDirectory(Path.Combine(root, "later-category")).FullName;
    await counter.WaitForAtLeastAsync(1);
    counter.Reset();
    await Task.Delay(150);
    await File.WriteAllTextAsync(Path.Combine(category, "later.lnk"), "item");
    await counter.WaitForAtLeastAsync(1);
});

static async Task RemovedCategoriesStopBeingWatchedAsync() => await WithRootAsync(async (root, counter) =>
{
    var category = Directory.CreateDirectory(Path.Combine(root, "category")).FullName;
    var movedCategory = Path.Combine(Path.GetDirectoryName(root)!, $"moved-{Guid.NewGuid():N}");
    try
    {
        using var watcher = new FileWatcherService(root, counter.Increment);
        Directory.Move(category, movedCategory);
        await counter.WaitForAtLeastAsync(1);
        counter.Reset();
        await Task.Delay(150);
        await File.WriteAllTextAsync(Path.Combine(movedCategory, "outside.lnk"), "item");
        await Task.Delay(900);
        AssertEqual(0, counter.Value, "removed category must not remain watched");
    }
    finally
    {
        if (Directory.Exists(movedCategory)) Directory.Delete(movedCategory, recursive: true);
    }
});

static async Task CallbackExceptionsAreObservedAsync() => await WithRootAsync(async (root, _) =>
{
    var category = Directory.CreateDirectory(Path.Combine(root, "category")).FullName;
    var invoked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var unobservedCount = 0;
    EventHandler<UnobservedTaskExceptionEventArgs> handler = (_, e) =>
    {
        Interlocked.Increment(ref unobservedCount);
        e.SetObserved();
    };
    TaskScheduler.UnobservedTaskException += handler;
    try
    {
        using (var watcher = new FileWatcherService(root, () =>
        {
            invoked.TrySetResult();
            throw new InvalidOperationException("test callback failure");
        }))
        {
            await File.WriteAllTextAsync(Path.Combine(category, "item.lnk"), "item");
            await invoked.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }

        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Task.Delay(100);
        }
        AssertEqual(0, Volatile.Read(ref unobservedCount), "callback failure must be observed internally");
    }
    finally
    {
        TaskScheduler.UnobservedTaskException -= handler;
    }
});

static async Task DisposeIsIdempotentAndCancelsCallbacksAsync() => await WithRootAsync(async (root, counter) =>
{
    var category = Directory.CreateDirectory(Path.Combine(root, "category")).FullName;
    var watcher = new FileWatcherService(root, counter.Increment);
    await File.WriteAllTextAsync(Path.Combine(category, "item.lnk"), "item");
    watcher.Dispose();
    watcher.Dispose();
    await Task.Delay(900);
    AssertEqual(0, counter.Value, "dispose must cancel pending callback");
});

static async Task WithRootAsync(Func<string, CallbackCounter, Task> test)
{
    var root = Path.Combine(Path.GetTempPath(), $"DesktopIconManagerTests-{Guid.NewGuid():N}");
    Directory.CreateDirectory(root);
    try { await test(root, new CallbackCounter()); }
    finally { Directory.Delete(root, recursive: true); }
}

static void AssertEqual(int expected, int actual, string message)
{
    if (expected != actual) throw new InvalidOperationException($"{message}: expected {expected}, got {actual}.");
}

sealed class CallbackCounter
{
    private int _value;
    public int Value => Volatile.Read(ref _value);
    public void Increment() => Interlocked.Increment(ref _value);
    public void Reset() => Interlocked.Exchange(ref _value, 0);

    public async Task WaitForAtLeastAsync(int expected, int timeoutMs = 3000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (Value < expected && DateTime.UtcNow < deadline) await Task.Delay(25);
        if (Value < expected) throw new TimeoutException($"Expected at least {expected} callbacks, got {Value}.");
    }
}
