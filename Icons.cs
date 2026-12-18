using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using DrawingIcon = System.Drawing.Icon;

namespace Launcher;

public static class Icons
{
    public static DrawingIcon TrayIcon(string? path)
    {
        using var icon = Open(path);
        return (DrawingIcon)icon.Clone();
    }

    public static ImageSource? Preview(string? path)
    {
        using var icon = Open(path);
        using var bitmap = icon.ToBitmap();
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        var image = new BitmapImage();
        using var ras = stream.AsRandomAccessStream();
        image.SetSource(ras);
        return image;
    }

    static DrawingIcon Open(string? path)
    {
        var icon = LoadShell(path, useAttributes: false) ?? LoadShell(path, useAttributes: true);
        if (icon != null)
            return icon;
        return Fallback();
    }

    static DrawingIcon? LoadShell(string? path, bool useAttributes)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        if (!useAttributes && !File.Exists(path))
            return null;

        var info = new ShFileInfo();
        var flags = ShgfiIcon | ShgfiLargeIcon;
        if (useAttributes)
            flags |= ShgfiUseFileAttributes;
        var result = SHGetFileInfo(path, FileAttributeNormal, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), flags);
        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
            return null;

        var tmp = DrawingIcon.FromHandle(info.hIcon);
        try
        {
            return (DrawingIcon)tmp.Clone();
        }
        finally
        {
            tmp.Dispose();
            DestroyIcon(info.hIcon);
        }
    }

    static DrawingIcon Fallback()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.FromArgb(0, 103, 192));
            using var white = new SolidBrush(Color.White);
            g.FillRectangle(white, 14, 6, 4, 20);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var tmp = DrawingIcon.FromHandle(handle);
            return (DrawingIcon)tmp.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    const uint ShgfiIcon = 0x100;
    const uint ShgfiLargeIcon = 0x0;
    const uint ShgfiUseFileAttributes = 0x10;
    const uint FileAttributeNormal = 0x80;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path, uint attributes, ref ShFileInfo info, uint size, uint flags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShFileInfo
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string displayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string typeName;
    }
}
