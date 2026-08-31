using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopIconManager.Services;

/// <summary>
/// Extracts system icons from files (equivalent to icon_extractor.py).
/// Uses SHGetFileInfoW P/Invoke for icon extraction.
/// </summary>
public class IconExtractor : IDisposable
{
    private readonly Dictionary<string, ImageSource> _cache = new();
    private bool _disposed;

    [ComImport]
    [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageList
    {
        [PreserveSig]
        int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
        [PreserveSig]
        int ReplaceIcon(int i, IntPtr hicon, ref int pi);
        [PreserveSig]
        int SetOverlayImage(int iImage, int iOverlay);
        [PreserveSig]
        int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
        [PreserveSig]
        int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
        [PreserveSig]
        int Draw(IntPtr pimldp);
        [PreserveSig]
        int Remove(int i);
        [PreserveSig]
        int GetIcon(int i, int flags, out IntPtr picon);
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, out IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010B-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig]
        int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint SHGFI_SYSICONINDEX = 0x000004000;
    private const int SHIL_LARGE = 0x0;
    private const int SHIL_EXTRALARGE = 0x2;
    private const int SHIL_JUMBO = 0x4;
    private const int ILD_TRANSPARENT = 0x1;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes,
        ref SHFILEINFO psfi, uint cbSizeFileInfo, uint uFlags);

    [DllImport("shell32.dll", EntryPoint = "#727")]
    private static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList? ppv);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public ImageSource? GetIcon(string filePath, string? sourcePath = null, int desiredSize = 48)
    {
        var cacheKey = $"{sourcePath ?? filePath}|{desiredSize}";
        if (_cache.TryGetValue(cacheKey, out var cached))
            return cached;

        try
        {
            var targetPath = sourcePath ?? filePath;
            var systemIcon = GetSystemImageListIcon(targetPath, desiredSize);
            if (systemIcon != null)
            {
                _cache[cacheKey] = systemIcon;
                return systemIcon;
            }

            // Try SHGetFileInfo first (best quality)
            var shfi = new SHFILEINFO();
            var result = SHGetFileInfo(targetPath, 0, ref shfi,
                (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON);

            if (result != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
            {
                try
                {
                    var img = Imaging.CreateBitmapSourceFromHIcon(
                        shfi.hIcon,
                        System.Windows.Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    img.Freeze();
                    _cache[cacheKey] = img;
                    return img;
                }
                finally
                {
                    DestroyIcon(shfi.hIcon);
                }
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? GetSystemImageListIcon(string targetPath, int desiredSize)
    {
        var shfi = new SHFILEINFO();
        var result = SHGetFileInfo(targetPath, 0, ref shfi,
            (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_SYSICONINDEX);
        if (result == IntPtr.Zero || shfi.iIcon < 0)
            return null;

        var imageListSize = desiredSize >= 64 ? SHIL_JUMBO : desiredSize >= 40 ? SHIL_EXTRALARGE : SHIL_LARGE;
        var imageListId = typeof(IImageList).GUID;
        if (SHGetImageList(imageListSize, ref imageListId, out var imageList) != 0 || imageList == null)
            return null;

        var hResult = imageList.GetIcon(shfi.iIcon, ILD_TRANSPARENT, out var hIcon);
        if (hResult != 0 || hIcon == IntPtr.Zero)
            return null;

        try
        {
            var img = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                System.Windows.Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            img.Freeze();
            return img;
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    /// <summary>
    /// Resolve a .lnk shortcut to its target path via IShellLink COM interface.
    /// </summary>
    public static string? ResolveShortcutTarget(string lnkPath)
    {
        if (!File.Exists(lnkPath) ||
            !Path.GetExtension(lnkPath).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            var shellLink = (IShellLinkW)new ShellLink();
            if (shellLink is IPersistFile persistFile)
            {
                persistFile.Load(lnkPath, 0); // STGM_READ
                var targetPath = new StringBuilder(260);
                shellLink.GetPath(targetPath, targetPath.Capacity, out _, 0); // SLGP_SHORTPATH
                var result = targetPath.ToString();
                return string.IsNullOrEmpty(result) ? null : result;
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Create a .lnk shortcut file via IShellLink COM interface.
    /// </summary>
    public static bool CreateShortcut(string targetPath, string shortcutPath)
    {
        try
        {
            var shellLink = (IShellLinkW)new ShellLink();
            shellLink.SetPath(targetPath);

            var workingDir = Directory.Exists(targetPath)
                ? targetPath
                : (Path.GetDirectoryName(targetPath) ?? "");
            shellLink.SetWorkingDirectory(workingDir);

            if (shellLink is IPersistFile persistFile)
            {
                persistFile.Save(shortcutPath, true);
                return File.Exists(shortcutPath);
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    public void ClearCache()
    {
        _cache.Clear();
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _cache.Clear();
            _disposed = true;
        }
    }
}
