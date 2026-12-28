using System;
using System.Runtime.InteropServices;

namespace ProvaVoice.Demo
{
    /// <summary>Windows'un dosya seçme penceresi.</summary>
    static class FileDialog
    {
        const int KeepFolder = 0x8, MustExist = 0x1000, Explorer = 0x80000, Room = 2048;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Request
        {
            public int size;
            public IntPtr owner, instance;
            public string filter;
            public IntPtr customFilter;
            public int customRoom, filterIndex;
            public IntPtr file;
            public int fileRoom;
            public IntPtr fileTitle;
            public int titleRoom;
            public string folder, title;
            public int flags;
            public short fileOffset, extensionOffset;
            public string extension;
            public IntPtr data, hook;
            public string template;
            public IntPtr reserved;
            public int reservedNumber, moreFlags;
        }

        [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode)]
        static extern bool Ask(ref Request request);

        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();

        /// <summary>Seçilen dosyanın yolu; vazgeçilirse null.</summary>
        /// <param name="kinds">Uzantılar, noktalı virgülle ayrılmış (*.mp3;*.ogg).</param>
        public static string Open(string title, string about, string kinds)
        {
            var file = Marshal.AllocHGlobal(Room * 2);
            try
            {
                Marshal.WriteInt16(file, 0);
                var request = new Request
                {
                    size = Marshal.SizeOf<Request>(), owner = GetActiveWindow(), filter = $"{about}\0{kinds}\0\0", filterIndex = 1, file = file, fileRoom = Room,
                    title = title, folder = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), flags = KeepFolder | MustExist | Explorer,
                };
                return Ask(ref request) ? Marshal.PtrToStringUni(file) : null;
            }
            finally
            {
                Marshal.FreeHGlobal(file);
            }
        }
    }
}
