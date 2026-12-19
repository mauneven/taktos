using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;

namespace Taktos;

/// Deterministic memory hygiene for WinUI 3 + .NET 8:
/// Reclaims working-set pages once startup settles and whenever minimized or hidden to the system tray.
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

    /// Coalesced two-stage post-startup trim:
    /// Stage 1 (~1.4s): compacting Gen2+LOH GC + OS working-set trim right after first paint settles.
    /// Stage 2 (~5.0s): lightweight OS working-set trim only (zero GC pause) for any deferred COM/WinRT pages.
    public static void SchedulePostStartupTrim(Func<bool> isWindowClosed)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1400).ConfigureAwait(false);
                if (isWindowClosed()) return;
                RunTrimCore(aggressive: true);

                await Task.Delay(3600).ConfigureAwait(false);
                if (isWindowClosed()) return;
                TrimWorkingSetOnly();
            }
            catch { }
        });
    }

    public static void TrimWorkingSetOnly()
    {
        try
        {
            SetProcessWorkingSetSizeEx(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1), 0);
        }
        catch { }
    }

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
                RunTrimCore(aggressive);
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _trimInProgress, 0);
            }
        });
    }

    private static void RunTrimCore(bool aggressive)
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
}
