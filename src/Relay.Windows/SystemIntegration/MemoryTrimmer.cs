using System.Diagnostics;
using System.Runtime;
using Relay.Windows.Interop;

namespace Relay.Windows.SystemIntegration;

/// <summary>
/// Compacts the managed heap and asks Windows to trim unused pages from Relay's working set
/// when minimized to the system tray or after unloading local ONNX models.
/// </summary>
public static class MemoryTrimmer
{
    public static void TrimWorkingSet(bool compactHeap = true)
    {
        try
        {
            if (compactHeap)
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            }

            using var proc = Process.GetCurrentProcess();
            _ = NativeMethods.SetProcessWorkingSetSize(proc.Handle, new IntPtr(-1), new IntPtr(-1));
        }
        catch
        {
            // Safe best-effort optimization
        }
    }
}
