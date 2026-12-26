using System.IO;
using Snet.Iot.Debug.handler;

namespace Snet.Iot.Debug.Tests;

/// <summary>验证 GIF 转换对现有文件的保护、取消清理以及 FFmpeg 实际输出。</summary>
[TestClass]
public sealed class GifConversionTests
{
    /// <summary>使用已有输入作为目标时必须在启动进程前拒绝，不能改写原文件。</summary>
    [TestMethod]
    public async Task ExistingDestinationIsPreserved()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "original");
            using var converter = new GifHandler { FFmpegTool = path };
            Assert.IsFalse(await converter.RunConverterAsync(path, path));
            Assert.AreEqual("original", await File.ReadAllTextAsync(path));
            using var canceled = new CancellationTokenSource();
            canceled.Cancel();
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => converter.RunConverterAsync(path, path, canceled.Token));
        }
        finally { File.Delete(path); }
    }

    /// <summary>用本地测试所指定的 FFmpeg 转换生成的小图片，取消时不保留临时文件。</summary>
    [TestMethod]
    public async Task ConvertAndCancelWithLocalFfmpeg()
    {
        var tool = Environment.GetEnvironmentVariable("SNET_TEST_FFMPEG");
        if (string.IsNullOrEmpty(tool))
            Assert.Inconclusive("Set SNET_TEST_FFMPEG to run this integration test.");

        var directory = Directory.CreateTempSubdirectory();
        var input = Path.Combine(directory.FullName, "sample image.ppm");
        var output = Path.Combine(directory.FullName, "converted image.gif");
        try
        {
            await File.WriteAllBytesAsync(input, "P6\n1 1\n255\nABC"u8.ToArray());
            using var converter = new GifHandler { FFmpegTool = tool };
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            Assert.IsTrue(await converter.RunConverterAsync(input, output, timeout.Token));
            Assert.IsTrue((await File.ReadAllBytesAsync(output)).AsSpan().StartsWith("GIF"u8));
            File.Delete(output);
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            converter.OnResponse = _ => { cancel.Cancel(); return Task.CompletedTask; };
            await Assert.ThrowsAsync<OperationCanceledException>(() => converter.RunConverterAsync(input, output, cancel.Token));
            Assert.HasCount(1, directory.GetFiles());
        }
        finally
        {
            File.Delete(input);
            File.Delete(output);
            directory.Delete();
        }
    }
}
