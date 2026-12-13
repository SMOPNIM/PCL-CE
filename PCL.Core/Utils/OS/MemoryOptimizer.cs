using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace PCL.Core.Utils.OS;

/// <summary>
///     Windows 物理内存优化。通过 <c>NtSetSystemInformation</c> 的内存列表命令回收工作集，
///     需要管理员权限并启用 <c>SeProfileSingleProcessPrivilege</c>。
/// </summary>
public static partial class MemoryOptimizer
{
    private const int MemoryListInformationClass = 80;

    /// <summary>
    ///     执行一次内存优化，并返回优化前后可用物理内存的变化量（KiB）。
    ///     没有可用内存增加时返回 0 或负数。
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">当前平台不是 Windows。</exception>
    /// <exception cref="UnauthorizedAccessException">当前进程没有管理员权限。</exception>
    public static long Optimize()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("内存优化仅支持 Windows。");

        var before = KernelInterop.GetAvailablePhysicalMemoryBytes();
        OptimizeInternal();
        var after = KernelInterop.GetAvailablePhysicalMemoryBytes();
        return (long)(after - before) / 1024;
    }

    /// <summary>
    ///     执行内存优化所需的特权与系统调用。调用方必须已经具有管理员权限。
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">当前进程没有管理员权限。</exception>
    /// <exception cref="Win32Exception">启用特权或执行系统调用失败。</exception>
    public static void OptimizeInternal()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("内存优化仅支持 Windows。");

        if (!ProcessInterop.IsAdmin())
            throw new UnauthorizedAccessException("内存优化功能需要管理员权限！");

        EnableProfileSingleProcessPrivilege();

        for (var action = 2; action <= 4; action++)
        {
            var handle = GCHandle.Alloc(action, GCHandleType.Pinned);
            try
            {
                var status = unchecked((int)_NtSetSystemInformation(
                    MemoryListInformationClass,
                    handle.AddrOfPinnedObject(),
                    sizeof(int)));
                if (status != 0)
                    throw new Win32Exception(status, $"内存优化操作 {action} 失败");
            }
            finally
            {
                handle.Free();
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private static void EnableProfileSingleProcessPrivilege()
    {
        using var identity = WindowsIdentity.GetCurrent(
            TokenAccessLevels.Query | TokenAccessLevels.AdjustPrivileges);
        if (!_LookupPrivilegeValue(null, "SeProfileSingleProcessPrivilege", out var luid))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "获取内存优化权限失败");

        var privileges = new TokenPrivileges
        {
            PrivilegeCount = 1,
            Luid = luid,
            Attributes = SePrivilegeEnabled
        };

        Marshal.SetLastPInvokeError(0);
        if (!_AdjustTokenPrivileges(
                identity.Token,
                false,
                ref privileges,
                (uint)Marshal.SizeOf<TokenPrivileges>(),
                IntPtr.Zero,
                out _)
            || Marshal.GetLastPInvokeError() != 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "获取内存优化权限失败");
    }

    private const uint SePrivilegeEnabled = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges
    {
        public uint PrivilegeCount;
        public Luid Luid;
        public uint Attributes;
    }

    [LibraryImport(
        "advapi32.dll",
        EntryPoint = "LookupPrivilegeValueW",
        StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool _LookupPrivilegeValue(
        string? systemName,
        string name,
        out Luid luid);

    [LibraryImport("advapi32.dll", EntryPoint = "AdjustTokenPrivileges", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool _AdjustTokenPrivileges(
        IntPtr tokenHandle,
        [MarshalAs(UnmanagedType.Bool)] bool disableAllPrivileges,
        ref TokenPrivileges newState,
        uint bufferLength,
        IntPtr previousState,
        out uint returnLength);

    [LibraryImport("ntdll.dll", EntryPoint = "NtSetSystemInformation", SetLastError = true)]
    private static partial uint _NtSetSystemInformation(
        int systemInformationClass,
        IntPtr systemInformation,
        int systemInformationLength);
}
