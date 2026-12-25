using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Rcmd;

public record InstalledApp(string Id, string Name, string Launch);

/// <summary>Names, icons and the list of installed apps. Icons are kept, since asking for one is slow.</summary>
public static class ShellApps
{
    private static readonly Dictionary<string, (string Name, ImageSource? Icon)> cache = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="launch">Path of a program or shell:AppsFolder\(app id)</param>
    public static (string Name, ImageSource? Icon) Describe(string launch, string fallback)
    {
        lock (cache)
            if (cache.TryGetValue(launch, out var found)) return found;
        var icon = Icon(launch);
        var result = (Name(launch) is { Length: > 0 } name ? name : fallback, icon);
        if (icon != null) lock (cache) cache[launch] = result;
        return result;
    }

    private static string Name(string launch)
    {
        if (!launch.StartsWith(Assignment.AppsFolder, StringComparison.OrdinalIgnoreCase))
        {
            try { return FileVersionInfo.GetVersionInfo(launch).FileDescription?.Trim() ?? ""; }
            catch (IOException) { return ""; }
        }
        if (Native.SHCreateItemFromParsingName(launch, 0, typeof(Native.IShellItem).GUID, out nint p) != 0) return "";
        var item = (Native.IShellItem)Marshal.GetObjectForIUnknown(p);
        Marshal.Release(p);
        if (item.GetDisplayName(0, out nint text) != 0) return "";
        var name = Marshal.PtrToStringUni(text);
        Marshal.FreeCoTaskMem(text);
        return name ?? "";
    }

    private static ImageSource? Icon(string launch)
    {
        if (Native.SHCreateItemFromParsingName(launch, 0, typeof(Native.IShellItemImageFactory).GUID, out nint p) != 0) return null;
        var factory = (Native.IShellItemImageFactory)Marshal.GetObjectForIUnknown(p);
        Marshal.Release(p);
        // 96 pixels: sharp up to 200% scaling. Flag 4 = the icon, never a preview of the file
        if (factory.GetImage(new() { X = 96, Y = 96 }, 4, out nint bitmap) != 0) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally { Native.DeleteObject(bitmap); }
    }

    /// <summary>What Start shows under All apps, without web pages, documents and uninstallers. Slow.</summary>
    public static List<InstalledApp> Installed()
    {
        var apps = new Dictionary<string, InstalledApp>(StringComparer.OrdinalIgnoreCase);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        foreach (var item in shell.NameSpace("shell:AppsFolder").Items())
        {
            string name = item.Name, id = item.Path;
            string target = item.ExtendedProperty("System.Link.TargetParsingPath") as string ?? "";
            InstalledApp app;
            if (target == "" && id.Contains('!'))
                app = new(id.Split('_')[0], name, Assignment.AppsFolder + id);
            else if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target)
                     && !target.EndsWith("_proxy.exe", StringComparison.OrdinalIgnoreCase) // web apps
                     && !name.Contains("uninstall", StringComparison.OrdinalIgnoreCase))
                app = new(Path.GetFileNameWithoutExtension(target), name, target);
            else continue;
            apps.TryAdd(app.Launch, app);
        }
        return apps.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static void Start(string launch)
    {
        // The shell knows how to open both programs and Store apps
        var info = launch.StartsWith(Assignment.AppsFolder, StringComparison.OrdinalIgnoreCase)
            ? new ProcessStartInfo(launch)
            : new ProcessStartInfo(launch) { WorkingDirectory = Path.GetDirectoryName(launch) };
        info.UseShellExecute = true;
        Process.Start(info)?.Dispose();
    }
}
