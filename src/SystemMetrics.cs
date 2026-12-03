using System;
using System.Runtime.InteropServices;

namespace GameHelper
{
    internal static class SystemMetrics
    {
        private static readonly object Sync = new object();
        private static ulong _lastIdle;
        private static ulong _lastKernel;
        private static ulong _lastUser;
        private static bool _hasCpu;

        public static int CpuPercent()
        {
            lock (Sync)
            {
                FILETIME idle;
                FILETIME kernel;
                FILETIME user;
                if (!GetSystemTimes(out idle, out kernel, out user)) return 0;
                ulong i = ToUlong(idle);
                ulong k = ToUlong(kernel);
                ulong u = ToUlong(user);
                if (!_hasCpu)
                {
                    _lastIdle = i;
                    _lastKernel = k;
                    _lastUser = u;
                    _hasCpu = true;
                    return 0;
                }
                ulong idleDiff = i - _lastIdle;
                ulong totalDiff = (k - _lastKernel) + (u - _lastUser);
                _lastIdle = i;
                _lastKernel = k;
                _lastUser = u;
                if (totalDiff == 0) return 0;
                ulong busy = totalDiff > idleDiff ? totalDiff - idleDiff : 0;
                int percent = (int)(busy * 100UL / totalDiff);
                return Math.Max(0, Math.Min(100, percent));
            }
        }

        public static int RamPercent()
        {
            MEMORYSTATUSEX status = new MEMORYSTATUSEX();
            status.Length = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (!GlobalMemoryStatusEx(ref status)) return 0;
            if (status.TotalPhys == 0) return 0;
            ulong used = status.TotalPhys > status.AvailPhys ? status.TotalPhys - status.AvailPhys : 0;
            return (int)(used * 100UL / status.TotalPhys);
        }

        private static ulong ToUlong(FILETIME value)
        {
            return ((ulong)value.High << 32) | value.Low;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint Low;
            public uint High;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);
    }
}