using System.Diagnostics;
using System.IO;

namespace Snet.Iot.Debug.handler
{
    /// <summary>
    /// GIF 转换处理器，基于 FFmpeg 将视频文件转换为 GIF 格式。
    /// 使用线程安全的 Lazy 单例模式，实现 IDisposable 以释放资源。
    /// </summary>
    public sealed class GifHandler : IDisposable
    {
        /// <summary>
        /// 线程安全的延迟初始化单例实例
        /// </summary>
        private static readonly Lazy<GifHandler> _instance = new(() => new GifHandler(), true);

        /// <summary>
        /// 获取当前对象的单例实例（线程安全）。
        /// </summary>
        /// <returns>GifHandler 单例</returns>
        public static GifHandler Instance() => _instance.Value;

        /// <summary>
        /// 转换过程中每行输出的事件回调（用于显示 FFmpeg 输出信息）。
        /// </summary>
        public Func<string, Task>? OnResponse { get; set; }

        /// <summary>
        /// 转换结束事件回调，参数为 true 表示成功，false 表示失败。
        /// </summary>
        public Action<bool>? OnEnd { get; set; }

        /// <summary>
        /// FFmpeg 可执行文件的完整路径。
        /// </summary>
        public string FFmpegTool { get; set; } = Path.Combine(AppContext.BaseDirectory, "lib", "ffmpeg", "ffmpeg.exe");

        /// <summary>
        /// 运行 FFmpeg 转换，将指定视频文件转换为 GIF。
        /// 使用 palettegen + paletteuse 滤镜以获得高质量 GIF 输出。
        /// </summary>
        /// <param name="filePath">源视频文件路径</param>
        /// <param name="fileStoragePath">待创建的 GIF 路径，已有文件不会被覆盖</param>
        /// <param name="cancellationToken">用于取消转换并终止 FFmpeg 进程的令牌。</param>
        /// <returns>FFmpeg 正常退出且输出文件存在时为 <see langword="true"/>。</returns>
        public async Task<bool> RunConverterAsync(
            string filePath,
            string fileStoragePath,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            ArgumentException.ThrowIfNullOrWhiteSpace(fileStoragePath);

            cancellationToken.ThrowIfCancellationRequested();
            bool succeeded = false;
            try
            {
                if (!File.Exists(FFmpegTool) || !File.Exists(filePath) || File.Exists(fileStoragePath))
                    return false;

                string destination = Path.GetFullPath(fileStoragePath);
                string directory = Path.GetDirectoryName(destination)!;
                Directory.CreateDirectory(directory);
                string staging = Path.Combine(directory, $".{Guid.NewGuid():N}.gif");
                try
                {
                    if (!await ConvertAsync(Path.GetFullPath(filePath), staging, cancellationToken)) return false;
                    cancellationToken.ThrowIfCancellationRequested();
                    // 只发布本次转换的完整文件。两个页签选择同一目录也不能互相覆盖。
                    File.Move(staging, destination, overwrite: false);
                    succeeded = true;
                    return true;
                }
                finally
                {
                    if (!succeeded) File.Delete(staging);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception
                or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                if (OnResponse is { } report) await report(ex.Message);
                return false;
            }
            finally
            {
                OnEnd?.Invoke(succeeded);
            }
        }

        /// <summary>启动 FFmpeg，逐行转发诊断；取消或回调失败时回收本次启动的子进程。</summary>
        private async Task<bool> ConvertAsync(string source, string staging, CancellationToken token)
        {
            using var process = new Process();
            process.StartInfo.FileName = FFmpegTool;
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardError = true;
            process.StartInfo.CreateNoWindow = true;
            foreach (var argument in new[] { "-nostdin", "-n", "-i", source, "-filter_complex",
                "fps=25,split [a][b];[a] palettegen=stats_mode=diff [p];[b][p] paletteuse=dither=bayer", staging })
                process.StartInfo.ArgumentList.Add(argument);

            token.ThrowIfCancellationRequested();
            if (!process.Start()) return false;
            try
            {
                while (await process.StandardError.ReadLineAsync(token) is { } line)
                {
                    if (OnResponse is { } report) await report(line);
                }

                await process.WaitForExitAsync(token);
                return process.ExitCode == 0 && new FileInfo(staging) is { Exists: true, Length: > 0 };
            }
            finally
            {
                if (!process.HasExited)
                {
                    try { process.Kill(entireProcessTree: true); }
                    catch (InvalidOperationException) when (process.HasExited) { /* 已自行退出。 */ }
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                }
            }
        }

        /// <summary>
        /// 释放资源，清空事件回调引用。
        /// </summary>
        public void Dispose()
        {
            OnResponse = null;
            OnEnd = null;
            GC.SuppressFinalize(this);
        }
    }
}

