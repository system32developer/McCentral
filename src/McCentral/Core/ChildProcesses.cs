using System.Diagnostics;
using System.Runtime.InteropServices;

namespace McCentral.Core;

/// <summary>Job object that kills the Java processes if McCentral dies, so worlds are never left locked.</summary>
public static partial class ChildProcesses
{
    static readonly nint Job = Create();

    public static void Track(Process process) => AssignProcessToJobObject(Job, process.Handle);

    static unsafe nint Create()
    {
        var job = CreateJobObjectW(0, 0);
        var info = new ExtendedLimit { LimitFlags = 0x2000 }; // KILL_ON_JOB_CLOSE
        SetInformationJobObject(job, 9, &info, (uint)sizeof(ExtendedLimit));
        return job;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimit
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint CreateJobObjectW(nint attributes, nint name);

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int SetInformationJobObject(nint job, int infoClass, ExtendedLimit* info, uint length);

    [LibraryImport("kernel32.dll")]
    private static partial int AssignProcessToJobObject(nint job, nint process);
}
