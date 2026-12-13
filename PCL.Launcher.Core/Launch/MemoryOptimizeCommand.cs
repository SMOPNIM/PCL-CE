using PCL.Core.Platform;
using PCL.Core.Utils.OS;

namespace PCL;

/// <summary><c>--memory</c> 的无界面处理入口。 提权子进程完成内存优化后以释放的 KiB 数退出，不创建窗口，也不参与单例检测。</summary>
public static class MemoryOptimizeCommand
{
    public const string Option = "--memory";

    /// <summary>当前命令行是否请求执行内存优化。</summary>
    public static bool IsRequested(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return Array.IndexOf(args, Option) >= 0;
    }

    /// <summary>执行内存优化并返回进程退出码：释放的 KiB 数，未释放任何内存时为 0，失败时为 -1。</summary>
    public static int Execute()
    {
        try
        {
            var freedKb = MemoryOptimizer.Optimize();
            return freedKb > 0 ? (int)Math.Min(freedKb, int.MaxValue) : 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"内存优化失败：{ex.Message}");
            return -1;
        }
    }

    /// <summary>
    ///     在当前进程或提权子进程中执行内存优化。
    /// </summary>
    /// <returns>释放的字节数；提权子进程失败时返回负数。</returns>
    /// <exception cref="UnauthorizedAccessException">无法启动提权进程，或用户取消了提权请求。</exception>
    public static async Task<long> RunAsync()
    {
        var elevation = ApplicationRuntime.GetService<IElevationService>();
        if (elevation?.IsElevated == true)
            return await Task.Run(() => MemoryOptimizer.Optimize() * 1024L).ConfigureAwait(false);

        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable) || elevation is null)
            throw new UnauthorizedAccessException("无法启动提权进程");

        using var process = elevation.StartElevated(executable, Option);
        if (process is null)
            throw new UnauthorizedAccessException("无法启动提权进程");

        await process.WaitForExitAsync().ConfigureAwait(false);
        var exitCode = process.ExitCode;
        return exitCode < 0 ? exitCode : exitCode * 1024L;
    }
}
