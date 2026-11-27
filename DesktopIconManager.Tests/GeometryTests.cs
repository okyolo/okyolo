using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using DesktopIconManager;
using DesktopIconManager.Models;
using DesktopIconManager.Services;

static class GeometryTests
{
    public static Task RunAsync()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { Run(); completion.SetResult(); }
            catch (Exception ex) { completion.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private static void Run()
    {
        
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/DesktopIconManager;component/Resources/Themes/Midnight.xaml") });
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/DesktopIconManager;component/Resources/Styles.xaml") });
        var directory = Path.Combine(Path.GetTempPath(), "desktop-geometry-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "config.json");
        var seed = new Config { RootDir = directory, WindowX = 50, WindowY = 60,
            WindowWidth = 700, WindowHeight = 220, CategoryLayout = "bottom" };
        File.WriteAllText(path, JsonSerializer.Serialize(seed));
        MainWindow? window = null;
        var errors = new List<string>();
        try
        {
            window = new MainWindow(directory);
            window.Show();
            Pump();
            Check("startup restores geometry", () => AssertGeometry(Read(), 50, 60, 700, 220));
            // Resize without moving: LocationChanged must not be required for persistence.
            window.Width = 760;
            window.Height = 260;
            Pump();
            Check("resize saves before exit", () => AssertGeometry(Read(), 50, 60, 760, 260));
            window.Left = 80;
            window.Top = 90;
            Pump();
            Check("move saves before exit", () => AssertGeometry(Read(), 80, 90, 760, 260));
            Invoke("SetContentCollapsed", true);
            Pump();
            Invoke("SaveGeometry");
            Check("collapsed bottom layout preserves expanded origin", () => AssertGeometry(Read(), 80, 90, 760, 260));
            Invoke("SetContentCollapsed", false);
            Pump();
            window.WindowState = WindowState.Minimized;
            Pump();
            Invoke("SaveGeometry");
            Check("minimized window preserves normal geometry", () => AssertGeometry(Read(), 80, 90, 760, 260));
            window.WindowState = WindowState.Normal;
            Pump();
            window.Close();
            window = new MainWindow(directory);
            window.Show();
            Pump();
            Check("reopen restores saved geometry", () =>
                AssertGeometry(new Config { WindowX = (int)Math.Round(window.Left), WindowY = (int)Math.Round(window.Top),
                    WindowWidth = (int)Math.Round(window.ActualWidth), WindowHeight = (int)Math.Round(window.ActualHeight) }, 80, 90, 760, 260));
            Check("reopen keeps persisted geometry stable", () => AssertGeometry(Read(), 80, 90, 760, 260));
            window.Width = 780;
            window.UpdateLayout();
            Invoke("WndProc", IntPtr.Zero, 0x0011, IntPtr.Zero, IntPtr.Zero, false);
            Check("session end flushes pending resize", () => AssertGeometry(Read(), 80, 90, 780, 260));
            window.Close();
            window = null;
            using var extractor = new IconExtractor();
            using var manager = new ConfigManager(extractor, directory);
            manager.SetWindowGeometry(80, 90, 780, 260);
            manager.SetWindowGeometry(85, 95, 790, 270);
            Check("atomic save retains previous valid config", () =>
            {
                var backup = JsonSerializer.Deserialize<Config>(File.ReadAllText(path + ".bak"))!;
                AssertGeometry(backup, 80, 90, 780, 260);
            });
            File.WriteAllText(path, "{broken");
            manager.Load();
            Check("corrupt primary recovers backup", () => AssertGeometry(manager.GetConfig(), 80, 90, 780, 260));
            manager.Save();
            Check("recovery save repairs primary and keeps valid backup", () =>
            {
                AssertGeometry(Read(), 80, 90, 780, 260);
                AssertGeometry(JsonSerializer.Deserialize<Config>(File.ReadAllText(path + ".bak"))!, 80, 90, 780, 260);
            });
        }
        finally
        {
            window?.Close();
            app.Shutdown();
            Directory.Delete(directory, true);
        }
        if (errors.Count > 0) throw new Exception(string.Join("; ", errors));

        Config Read() => JsonSerializer.Deserialize<Config>(File.ReadAllText(path))!;
        void Invoke(string name, params object[] args) => typeof(MainWindow)
            .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, args);
        void Check(string name, Action assertion)
        {
            try { assertion(); Console.WriteLine("PASS: " + name); }
            catch (Exception ex) { errors.Add(name + ": " + ex.Message); }
        }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void AssertGeometry(Config config, int x, int y, int width, int height)
    {
        if (config.WindowX != x || config.WindowY != y || config.WindowWidth != width || config.WindowHeight != height)
            throw new Exception($"expected {x},{y},{width},{height}; got {config.WindowX},{config.WindowY},{config.WindowWidth},{config.WindowHeight}");
    }
}
