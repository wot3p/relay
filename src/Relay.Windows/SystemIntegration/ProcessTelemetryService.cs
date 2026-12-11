using System.Diagnostics;

namespace Relay.Windows.SystemIntegration;

public sealed record ResourceUsageSnapshot(
    double WorkingSetMb,
    double PrivateMemoryMb,
    double CpuPercent,
    int ThreadCount);

/// <summary>
/// Measures actual live process RAM and CPU consumption with zero synthetic or hardcoded metrics.
/// </summary>
public sealed class ProcessTelemetryService
{
    private DateTime _lastSampleUtc = DateTime.UtcNow;
    private TimeSpan _lastCpuTime = Process.GetCurrentProcess().TotalProcessorTime;

    public ResourceUsageSnapshot Sample()
    {
        using var proc = Process.GetCurrentProcess();
        proc.Refresh();

        var now = DateTime.UtcNow;
        var cpuNow = proc.TotalProcessorTime;

        var wallMs = (now - _lastSampleUtc).TotalMilliseconds;
        var cpuMs = (cpuNow - _lastCpuTime).TotalMilliseconds;

        double cpuPercent = 0.0;
        if (wallMs > 100)
        {
            cpuPercent = Math.Clamp(
                (cpuMs / (wallMs * Environment.ProcessorCount)) * 100.0,
                0.0,
                100.0);
            _lastSampleUtc = now;
            _lastCpuTime = cpuNow;
        }

        return new ResourceUsageSnapshot(
            WorkingSetMb: Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1),
            PrivateMemoryMb: Math.Round(proc.PrivateMemorySize64 / (1024.0 * 1024.0), 1),
            CpuPercent: Math.Round(cpuPercent, 2),
            ThreadCount: proc.Threads.Count);
    }
}
