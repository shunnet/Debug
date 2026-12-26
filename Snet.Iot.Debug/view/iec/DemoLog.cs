using Snet.PQDIF;
using Snet.Log;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Snet.Iot.Debug.view.iec;

/// <summary>Snet.Log 诊断入口；每条消息为单行 JSON，异常另由日志库保留完整堆栈。</summary>
public static class DemoLog
{
    private static readonly LogCore Logger = new();
    private static readonly object Gate = new();
    private static bool _initialized;
    /// <summary>本次进程会话标识，用于关联多个日志文件。</summary>
    public static string SessionId { get; } = Guid.NewGuid().ToString("N");
    /// <summary>用户可写的诊断根目录。</summary>
    public static string DirectoryPath { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Snet", "Snet.Iot.Debug", "IEC", "logs");

    /// <summary>配置 IEC 工作区的独立日志实例，并记录运行环境；可重复调用。</summary>
    public static void Initialize()
    {
        lock (Gate)
        {
            if (_initialized) return;
            Directory.CreateDirectory(DirectoryPath);
            Logger.Set(new LogModel
            {
                FileLocation = Path.GetDirectoryName(DirectoryPath)!,
                FolderName = "logs",
                GrassrootsDefaultFolderName = "IEC",
                ConsoleOut = false,
                HistoryTime = 0,
                Out = true
            });
            _initialized = true;
            Write("Startup", "Application", EnvironmentInfo());
        }
    }

    /// <summary>记录阶段、操作及完整类型化数据；外部文本通过 JSON 转义，不能伪造日志行。</summary>
    /// <param name="stage">Begin、End、Event、Status、Exception 等阶段。</param>
    /// <param name="operation">调用名或关联标识。</param>
    /// <param name="data">参数、结果、状态或原始帧。</param>
    /// <param name="exception">需要保留完整堆栈的异常。</param>
    /// <param name="success">false 使用 Error 级别。</param>
    public static void Write(string stage, string operation, object? data = null, Exception? exception = null, bool success = true)
    {
        try
        {
            Initialize();
            string message = JsonSerializer.Serialize(new
            {
                SessionId,
                ProcessId = Environment.ProcessId,
                ThreadId = Environment.CurrentManagedThreadId,
                Utc = DateTimeOffset.UtcNow,
                Stage = stage,
                Operation = operation,
                Data = DemoData.Format(data),
                Exception = exception?.ToString()
            });
            Logger.Records_String(message, success && exception is null ? Serilog.Events.LogEventLevel.Information : Serilog.Events.LogEventLevel.Error, "IEC", exception, false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException)
        {
            // 诊断目录不可用或数据无法序列化时，不让日志阻断连接、取消和关闭流程。
            System.Diagnostics.Trace.TraceError("IEC log {0}/{1}: {2}", stage, operation, error);
        }
    }

    /// <summary>诊断包中的环境信息。</summary>
    /// <returns>运行时、操作系统、程序集版本与会话标识。</returns>
    public static object EnvironmentInfo() => new
    {
        SessionId,
        ProcessId = Environment.ProcessId,
        RuntimeInformation.FrameworkDescription,
        RuntimeInformation.OSDescription,
        Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        Application = typeof(App).Assembly.FullName,
        Protocol = typeof(PQDIFOperate).Assembly.FullName,
        Executable = Environment.ProcessPath,
        LogDirectory = DirectoryPath
    };

    /// <summary>导出当天日志及环境信息，允许读取正在写入的日志文件。</summary>
    /// <param name="destination">用户选定的 ZIP 文件。</param>
    /// <param name="token">取消令牌；取消或失败删除未完成的诊断包。</param>
    /// <returns>打包完成任务。</returns>
    public static async Task ExportAsync(string destination, CancellationToken token)
    {
        Write("Export", "Diagnostics", new { destination });
        string today = Path.Combine(DirectoryPath, DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        await ExportArchiveAsync(today, destination, token);
    }

    /// <summary>排除旧诊断包、正在写入的临时文件及重解析点，允许用户导出到日志目录内。</summary>
    internal static Task ExportArchiveAsync(string directory, string destination, CancellationToken token)
    {
        string targetPath = Path.GetFullPath(destination);
        return DemoData.ExportFileAsync(targetPath, async output =>
        {
            using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
            var environment = zip.CreateEntry("environment.json");
            await using (var stream = environment.Open())
                await JsonSerializer.SerializeAsync(stream, EnvironmentInfo(), DemoData.JsonOptions, token);
            if (!Directory.Exists(directory)) return;

            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = false
            };
            foreach (string path in Directory.EnumerateFiles(directory, "*", options))
            {
                token.ThrowIfCancellationRequested();
                string file = Path.GetFullPath(path);
                if (file.Equals(targetPath, StringComparison.OrdinalIgnoreCase) ||
                    file.StartsWith(targetPath + ".part-", StringComparison.OrdinalIgnoreCase) ||
                    file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                await using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, true);
                var entry = zip.CreateEntry("logs/" + Path.GetRelativePath(directory, path).Replace('\\', '/'));
                await using var target = entry.Open();
                await source.CopyToAsync(target, token);
            }
        }, token);
    }
}
