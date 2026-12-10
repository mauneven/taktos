using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;

namespace Taktos;

/// Deterministic memory hygiene for WinUI 3 + .NET 8:
/// Reclaims working-set pages once startup settles and whenever hidden to the system tray.
public static class MemoryHelper
{
    private static long _lastSoftTrimTicks;
    private static int _trimInProgress;

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSizeEx(
        IntPtr hProcess,
        IntPtr dwMinimumWorkingSetSize,
        IntPtr dwMaximumWorkingSetSize,
        uint flags);

    public static void TrimMemory(bool aggressive)
    {
        long nowTicks = DateTime.UtcNow.Ticks;
        if (!aggressive)
        {
            long prevTicks = Interlocked.Read(ref _lastSoftTrimTicks);
            if (prevTicks != 0 && TimeSpan.FromTicks(nowTicks - prevTicks).TotalSeconds < 20.0)
                return;
        }

        if (Interlocked.CompareExchange(ref _trimInProgress, 1, 0) != 0)
            return;

        Interlocked.Exchange(ref _lastSoftTrimTicks, nowTicks);

        _ = Task.Run(() =>
        {
            try
            {
                if (aggressive)
                {
                    GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                }
                else
                {
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
                }

                SetProcessWorkingSetSizeEx(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1), 0);
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _trimInProgress, 0);
            }
        });
    }
}
