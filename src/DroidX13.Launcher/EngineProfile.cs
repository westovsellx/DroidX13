namespace DroidX13.Launcher;

/// <summary>
/// DroidX13 host-aware runtime policy. This layer sizes the official Android guest
/// conservatively so Windows keeps resources for the desktop and background tasks.
/// It orchestrates the emulator; it is not a CPU hypervisor or Android compatibility engine.
/// </summary>
internal sealed record EngineProfile(int CpuCores, int MemoryMb, int Fps, string Resolution, long HostMemoryGb)
{
    public static EngineProfile Detect()
    {
        var logicalCores = Math.Max(2, Environment.ProcessorCount);
        var hostMemoryBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        var hostMemoryGb = Math.Max(4L, (long)Math.Round(hostMemoryBytes / 1024d / 1024d / 1024d));
        var cores = Math.Clamp(((logicalCores - 2) / 2) * 2, 2, 8);
        var guestMemoryGb = hostMemoryGb switch
        {
            <= 6 => 2,
            <= 8 => 3,
            <= 12 => 4,
            <= 16 => 6,
            _ => 8
        };
        // Never allocate more than half of host RAM to the Android guest.
        guestMemoryGb = (int)Math.Min(guestMemoryGb, Math.Max(2, hostMemoryGb / 2));
        var resolution = hostMemoryGb <= 8 || logicalCores <= 4 ? "720x1280" : "1080x1920";
        return new EngineProfile(cores, guestMemoryGb * 1024, 60, resolution, hostMemoryGb);
    }
}
