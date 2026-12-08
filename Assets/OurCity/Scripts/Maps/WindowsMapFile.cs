using System;
using System.IO;
using System.Runtime.InteropServices;

namespace OurCity.Maps
{
    internal static class WindowsMapFile
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OpenFileName
        {
            public int size;
            public IntPtr owner, instance;
            public string filter;
            public IntPtr customFilter;
            public int maxCustomFilter, filterIndex;
            public IntPtr file;
            public int maxFile;
            public IntPtr fileTitle;
            public int maxFileTitle;
            public string initialDir, title;
            public int flags;
            public short fileOffset, extensionOffset;
            public string defaultExtension;
            public IntPtr customData, hook, template, reserved;
            public int reservedValue, flagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool GetOpenFileNameW(ref OpenFileName data);
        [DllImport("comdlg32.dll")]
        static extern int CommDlgExtendedError();
        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();
#endif
        public static string Select(string extension, string previous)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            const int capacity = 32768;
            IntPtr buffer = Marshal.AllocHGlobal(capacity*2);
            try
            {
                Marshal.WriteInt16(buffer,0);
                var dialog = new OpenFileName {
                    size = Marshal.SizeOf(typeof(OpenFileName)), owner = GetActiveWindow(),
                    file = buffer, maxFile = capacity, filterIndex = 1,
                    filter = extension.ToUpperInvariant() + " files\0*." + extension + "\0\0",
                    title = "Select " + (extension == "csv" ? "building footprints" : "ground elevation"),
                    initialDir = File.Exists(previous) ? Path.GetDirectoryName(previous) : null,
                    flags = 0x80000 | 0x1000 | 0x800 | 0x8 // Explorer, existing file/path, preserve current directory
                };
                if (GetOpenFileNameW(ref dialog)) return Marshal.PtrToStringUni(buffer);
                int error = CommDlgExtendedError();
                if (error != 0) throw new IOException($"Windows file chooser error {error}. Enter the path directly.");
                return null;
            }
            finally { Marshal.FreeHGlobal(buffer); }
#else
            throw new PlatformNotSupportedException("Enter the local file path in the text field.");
#endif
        }
    }
}
