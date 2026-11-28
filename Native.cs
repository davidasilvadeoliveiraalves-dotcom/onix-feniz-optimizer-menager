using System;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Diagnostics;

namespace Onix;

internal sealed class Native : IDisposable
{
    [DllImport("kernel32", SetLastError=true)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [StructLayout(LayoutKind.Sequential)]
    private struct Memory { public uint Length, Load; public ulong Total, Available, Page, PageFree, Virtual, VirtualFree, Extended; }
    [DllImport("kernel32", SetLastError=true)]
    private static extern bool GlobalMemoryStatusEx(ref Memory memory);
    [DllImport("pdh", CharSet=CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string source, IntPtr data, out IntPtr query);
    [DllImport("pdh", CharSet=CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr data, out IntPtr counter);
    [DllImport("pdh")] private static extern uint PdhCollectQueryData(IntPtr query);
    [StructLayout(LayoutKind.Explicit)]
    private struct Value { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public long Bytes; }
    [DllImport("pdh")] private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out Value value);
    [DllImport("pdh")] private static extern uint PdhCloseQuery(IntPtr query);
    private IntPtr query;
    private readonly IntPtr[] counters = new IntPtr[3];
    private long lastIdle, lastTotal;
    public Native()
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) return;
        string[] lists = { "Core", "Normal Priority", "Reserve" };
        for (int i=0; i<lists.Length; i++)
            PdhAddEnglishCounter(query, @"\Memory\Standby Cache " + lists[i] + " Bytes", IntPtr.Zero, out counters[i]);
    }
    public (long available, long standby) ReadMemory()
    {
        var m = new Memory { Length=(uint)Marshal.SizeOf<Memory>() };
        long available = GlobalMemoryStatusEx(ref m) ? (long)m.Available : -1;
        if (query == IntPtr.Zero || PdhCollectQueryData(query)!=0) return (available,-1);
        long sum=0;
        foreach (var counter in counters)
        {
            if (counter==IntPtr.Zero || PdhGetFormattedCounterValue(counter,0x400,IntPtr.Zero,out var v)!=0 || v.Status>1)
                return (available,-1);
            sum+=v.Bytes;
        }
        return (available,sum);
    }
    public double Cpu()
    {
        if (!GetSystemTimes(out var idle,out var kernel,out var user)) return -1;
        long total=kernel+user, delta=total-lastTotal;
        double result=lastTotal==0 || delta<=0 ? -1 : Math.Clamp(100d*(1-(double)(idle-lastIdle)/delta),0,100);
        lastTotal=total; lastIdle=idle;
        return result;
    }
    public void Dispose() { if (query!=IntPtr.Zero) PdhCloseQuery(query); query=IntPtr.Zero; }

    [StructLayout(LayoutKind.Sequential)] private struct Privilege { public uint Count, Low; public int High; public uint Attributes; }
    [DllImport("advapi32", SetLastError=true)] private static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [DllImport("advapi32", CharSet=CharSet.Unicode, SetLastError=true)] private static extern bool LookupPrivilegeValue(string system,string name,out long luid);
    [DllImport("advapi32", SetLastError=true)] private static extern bool AdjustTokenPrivileges(IntPtr token,bool disable,ref Privilege state,uint length,IntPtr previous,IntPtr returned);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("ntdll")] private static extern int NtSetSystemInformation(int info,ref int command,int length);
    [DllImport("ntdll")] private static extern uint RtlNtStatusToDosError(int status);
    public static int Purge()
    {
        using var self=Process.GetCurrentProcess();
        if (!OpenProcessToken(self.Handle,0x28,out var token)) return Marshal.GetLastWin32Error();
        try
        {
            if (!LookupPrivilegeValue(null,"SeProfileSingleProcessPrivilege",out long id)) return Marshal.GetLastWin32Error();
            var privilege=new Privilege {Count=1,Low=(uint)id,High=(int)(id>>32),Attributes=2};
            bool ok=AdjustTokenPrivileges(token,false,ref privilege,0,IntPtr.Zero,IntPtr.Zero);
            int error=Marshal.GetLastWin32Error();
            if (!ok || error!=0) return error==0 ? 5 : error;
            int purgeStandby=4;
            int status=NtSetSystemInformation(80, ref purgeStandby, sizeof(int));
            return status==0 ? 0 : (int)RtlNtStatusToDosError(status);
        }
        finally { CloseHandle(token); }
    }
}
