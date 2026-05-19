using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VRBeatrice.Core;

/// <summary>
/// Puts this process and assigned children in a job that terminates them when the job handle is closed
/// (e.g. WristOverlay killed because SteamVR exited without calling <see cref="IDisposable.Dispose"/>).
/// </summary>
internal static class ProcessJobScope
{
    private static IntPtr _jobHandle;

    internal static void EnableKillOnClose()
    {
        if (_jobHandle != IntPtr.Zero)
            return;

        _jobHandle = CreateJobObjectW(IntPtr.Zero, null);
        if (_jobHandle == IntPtr.Zero)
        {
            Trace.WriteLine($"ProcessJobScope: CreateJobObject failed ({Marshal.GetLastWin32Error()}).");
            return;
        }

        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION
            {
                LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE,
            },
        };

        var length = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        var ptr = Marshal.AllocHGlobal(length);
        try
        {
            Marshal.StructureToPtr(info, ptr, false);
            if (!SetInformationJobObject(_jobHandle, JobObjectInfoClass.ExtendedLimitInformation, ptr, (uint)length))
                Trace.WriteLine($"ProcessJobScope: SetInformationJobObject failed ({Marshal.GetLastWin32Error()}).");
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }

        TryAssignProcess(Process.GetCurrentProcess());
    }

    internal static void TryAssignProcess(Process process)
    {
        if (_jobHandle == IntPtr.Zero)
            return;

        try
        {
            if (!AssignProcessToJobObject(_jobHandle, process.Handle))
            {
                var err = Marshal.GetLastWin32Error();
                // 5 = access denied, 87 = already in a job — benign on some SteamVR launches
                if (err is not 5 and not 87)
                    Trace.WriteLine($"ProcessJobScope: AssignProcessToJobObject PID {process.Id} failed ({err}).");
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"ProcessJobScope: AssignProcessToJobObject: {ex.Message}");
        }
    }

    private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;

    private enum JobObjectInfoClass
    {
        ExtendedLimitInformation = 9,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(
        IntPtr hJob,
        JobObjectInfoClass infoClass,
        IntPtr lpJobObjectInfo,
        uint cbJobObjectInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);
}
