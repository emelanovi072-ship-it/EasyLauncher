using System.Runtime.InteropServices;
using System.Text;

namespace Launcher;

public static class Pickers
{
    public static string? PickFile(IntPtr owner)
    {
        var buffer = Marshal.AllocHGlobal(4096 * 2);
        try
        {
            Marshal.Copy(new byte[4096 * 2], 0, buffer, 4096 * 2);
            var ofn = new OpenFileName
            {
                lStructSize = Marshal.SizeOf<OpenFileName>(),
                hwndOwner = owner,
                lpstrFilter = "Программы\0*.exe;*.com;*.bat;*.cmd;*.ps1;*.vbs;*.js;*.py;*.msc;*.lnk\0Все файлы\0*.*\0\0",
                lpstrFile = buffer,
                nMaxFile = 4096,
                lpstrTitle = "Добавить приложение",
                Flags = OfnExplorer | OfnFileMustExist | OfnPathMustExist | OfnNoChangeDir,
            };
            return GetOpenFileName(ref ofn) ? Marshal.PtrToStringUni(buffer) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static string? PickFolder(IntPtr owner)
    {
        var name = Marshal.AllocHGlobal(520);
        try
        {
            var info = new BrowseInfo
            {
                hwndOwner = owner,
                pszDisplayName = name,
                lpszTitle = "Рабочая папка",
                ulFlags = BifReturnOnlyFsDirs | BifNewDialogStyle | BifEditBox,
            };
            var pidl = SHBrowseForFolder(ref info);
            if (pidl == IntPtr.Zero)
                return null;
            try
            {
                var path = new StringBuilder(260);
                return SHGetPathFromIDList(pidl, path) ? path.ToString() : null;
            }
            finally
            {
                CoTaskMemFree(pidl);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(name);
        }
    }

    public static void SelfCheck()
    {
        var size = Marshal.SizeOf<OpenFileName>();
        if (size != 152)
            throw new InvalidOperationException($"OpenFileName size {size}");

        var filter = "Программы\0*.exe\0\0";
        var ptr = Marshal.StringToHGlobalUni(filter);
        try
        {
            var text = Marshal.PtrToStringUni(ptr, filter.Length);
            if (text == null || !text.Contains("*.exe", StringComparison.Ordinal))
                throw new InvalidOperationException("filter marshal lost the extension");
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    const int OfnExplorer = 0x00080000;
    const int OfnFileMustExist = 0x00001000;
    const int OfnPathMustExist = 0x00000800;
    const int OfnNoChangeDir = 0x00000008;
    const uint BifReturnOnlyFsDirs = 0x0001;
    const uint BifNewDialogStyle = 0x0040;
    const uint BifEditBox = 0x0010;

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetOpenFileName(ref OpenFileName ofn);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHBrowseForFolder(ref BrowseInfo info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern bool SHGetPathFromIDList(IntPtr pidl, StringBuilder path);

    [DllImport("ole32.dll")]
    static extern void CoTaskMemFree(IntPtr ptr);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OpenFileName
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public string? lpstrFilter;
        public string? lpstrCustomFilter;
        public int nMaxCustFilter;
        public int nFilterIndex;
        public IntPtr lpstrFile;
        public int nMaxFile;
        public IntPtr lpstrFileTitle;
        public int nMaxFileTitle;
        public string? lpstrInitialDir;
        public string? lpstrTitle;
        public int Flags;
        public short nFileOffset;
        public short nFileExtension;
        public string? lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public string? lpTemplateName;
        public IntPtr pvReserved;
        public int dwReserved;
        public int FlagsEx;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct BrowseInfo
    {
        public IntPtr hwndOwner;
        public IntPtr pidlRoot;
        public IntPtr pszDisplayName;
        public string? lpszTitle;
        public uint ulFlags;
        public IntPtr lpfn;
        public IntPtr lParam;
        public int iImage;
    }
}
