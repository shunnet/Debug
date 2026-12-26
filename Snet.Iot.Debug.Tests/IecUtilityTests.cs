using System.IO;
using Snet.Iot.Debug.view.iec;

namespace Snet.Iot.Debug.Tests;

/// <summary>不访问设备的 IEC 工作区转换与导出回归。</summary>
[TestClass]
public sealed class IecUtilityTests
{
    /// <summary>发现模型中的字节串及不同字符串编码不能共用文本写入类型。</summary>
    [TestMethod]
    [DataRow("OctetString", "OctetString")]
    [DataRow("MMS_STRING", "MmsString")]
    [DataRow("visible-string", "VisibleString")]
    public void ChooseNodeType_PreservesSpecializedTypes(string discovered, string expected) =>
        Assert.AreEqual(expected, DemoData.ChooseNodeType(discovered).Name);

    /// <summary>写入后取消或抛异常均保留原文件，成功时替换且不留下临时文件。</summary>
    [TestMethod]
    public async Task ExportFileAsync_ReplacesOnlySuccessfulWrites()
    {
        var directory = Directory.CreateTempSubdirectory();
        string path = Path.Combine(directory.FullName, "events.json");
        try
        {
            await File.WriteAllTextAsync(path, "old");
            using var cancel = new CancellationTokenSource();
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
                DemoData.ExportFileAsync(path, async stream =>
                {
                    await stream.WriteAsync(new byte[] { 1 }, cancel.Token);
                    cancel.Cancel();
                }, cancel.Token));
            Assert.AreEqual("old", await File.ReadAllTextAsync(path));
            await Assert.ThrowsExactlyAsync<IOException>(() =>
                DemoData.ExportFileAsync(path, _ => throw new IOException(), CancellationToken.None));
            Assert.AreEqual("old", await File.ReadAllTextAsync(path));
            await DemoData.ExportJsonAsync(path, 42, CancellationToken.None);
            Assert.AreEqual("42", await File.ReadAllTextAsync(path));
            Assert.HasCount(1, directory.GetFiles());
        }
        finally
        {
            File.Delete(path);
            directory.Delete();
        }
    }

    /// <summary>在日志目录内生成诊断包时不包含自己、临时文件或旧包。</summary>
    [TestMethod]
    public async Task ExportArchiveAsync_ExcludesOutputAndPreviousArchives()
    {
        var directory = Directory.CreateTempSubdirectory();
        string log = Path.Combine(directory.FullName, "events.log");
        string archive = Path.Combine(directory.FullName, "diagnostics.zip");
        try
        {
            await File.WriteAllTextAsync(log, "event");
            await File.WriteAllTextAsync(archive, "old");
            await DemoLog.ExportArchiveAsync(directory.FullName, archive, CancellationToken.None);
            using var zip = System.IO.Compression.ZipFile.OpenRead(archive);
            CollectionAssert.AreEquivalent(new[] { "environment.json", "logs/events.log" },
                zip.Entries.Select(entry => entry.FullName).ToArray());
            Assert.HasCount(2, directory.GetFiles());
        }
        finally
        {
            File.Delete(log);
            File.Delete(archive);
            directory.Delete();
        }
    }
}
