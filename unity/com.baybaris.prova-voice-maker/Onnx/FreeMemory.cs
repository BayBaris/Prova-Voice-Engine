using System;
using System.Runtime.InteropServices;

namespace ProvaVoice.Making
{
    /// <summary>Ekran kartının ve bilgisayarın boş belleğini Windows'tan okur.</summary>
    static class FreeMemory
    {
        const int HighPerformance = 2, SoftwareCard = 2, NotFound = unchecked((int)0x887A0002);
        static readonly Guid factoryId = new Guid("c1b6694f-ff09-44a9-b03c-77900a0a1d17"), cardId = new Guid("645967a4-1392-4310-a798-8053ce3e93fd");

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CardInfo
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
            public uint Vendor, Device, System, Revision;
            public UIntPtr Video, Reserved, Shared;
            public long Id;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CardMemory
        {
            public ulong Budget, Used, Reservable, Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SystemMemory
        {
            public uint Size, Load;
            public ulong Whole, Free, WholeCommit, FreeCommit, WholeVirtual, FreeVirtual, FreeExtended;
        }

        [DllImport("dxgi.dll", ExactSpelling = true)]
        static extern int CreateDXGIFactory1(in Guid id, out IntPtr factory);

        [StructLayout(LayoutKind.Sequential)]
        struct Reading
        {
            public uint Status;
            public long Value;
        }

        [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int PdhOpenQueryW(string source, IntPtr user, out IntPtr query);

        [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);

        [DllImport("pdh.dll", ExactSpelling = true)]
        static extern int PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll", ExactSpelling = true)]
        static extern int PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr kind, out Reading reading);

        [DllImport("pdh.dll", ExactSpelling = true)]
        static extern int PdhCloseQuery(IntPtr query);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GlobalMemoryStatusEx(ref SystemMemory memory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int FindCard(IntPtr factory, uint place, int preference, in Guid id, out IntPtr card);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int DescribeCard(IntPtr card, out CardInfo info);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int ReadMemory(IntPtr card, uint node, int segment, out CardMemory memory);

        /// <summary>Bu programın kartta daha alabileceği bellek, bayt. Kart yoksa null, okunamıyorsa 0.</summary>
        public static long? OnCard()
        {
            if (CreateDXGIFactory1(factoryId, out var factory) < 0) return 0;
            try
            {
                for (uint place = 0; ; place++)
                {
                    // Motorun ONNX Runtime'dan istediği sıra da budur: en hızlı kart önce.
                    var found = Method<FindCard>(factory, 29)(factory, place, HighPerformance, cardId, out var card);
                    if (found == NotFound) return null;
                    if (found < 0) return 0;
                    try
                    {
                        if (Method<DescribeCard>(card, 10)(card, out var info) < 0) return 0;
                        if ((info.Flags & SoftwareCard) != 0) continue;
                        return Method<ReadMemory>(card, 14)(card, 0, 0, out var memory) < 0 ? 0 : Math.Max(0, Left(info, memory));
                    }
                    finally
                    {
                        Marshal.Release(card);
                    }
                }
            }
            finally
            {
                Marshal.Release(factory);
            }
        }

        static long Left(CardInfo info, CardMemory memory)
        {
            long left = (long)memory.Budget - (long)memory.Used, whole = (long)info.Video;
            // Windows'un bu programa tanıdığı pay öbür programların tuttuğu yeri düşmez; belleği kendine ait olan kartta o da çıkarılır.
            return (long)memory.Budget <= whole && UsedByAll(info.Id) is { } used ? Math.Min(left, whole - used) : left;
        }

        /// <summary>Bütün programların kartta tuttuğu bellek; sayaç okunamıyorsa null.</summary>
        static long? UsedByAll(long card)
        {
            const uint asLong = 0x400;
            if (PdhOpenQueryW(null, IntPtr.Zero, out var query) != 0) return null;
            try
            {
                var path = $@"\GPU Adapter Memory(luid_0x{(uint)(card >> 32):X8}_0x{(uint)card:X8}_phys_0)\Dedicated Usage";
                return PdhAddEnglishCounterW(query, path, IntPtr.Zero, out var counter) == 0 && PdhCollectQueryData(query) == 0
                    && PdhGetFormattedCounterValue(counter, asLong, IntPtr.Zero, out var reading) == 0 ? reading.Value : (long?)null;
            }
            finally
            {
                PdhCloseQuery(query);
            }
        }

        public static long OnSystem()
        {
            var memory = new SystemMemory { Size = (uint)Marshal.SizeOf<SystemMemory>() };
            return GlobalMemoryStatusEx(ref memory) ? (long)memory.FreeCommit : long.MaxValue;
        }

        /// <summary>COM nesnesinin, arayüzündeki sırasıyla verilen yöntemi.</summary>
        static T Method<T>(IntPtr target, int place) => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(target), place * IntPtr.Size));
    }
}
