using Snet.Model.@enum;
using Snet.PQDIF.iec61850;
using Snet.PQDIF.iec61850.Discovery;
using Snet.PQDIF.iec61850.Mms;
using System.IO;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Snet.Iot.Debug.view.iec;

/// <summary>可选择的数据类型；与 IRead 的目标转换类型保持一致。</summary>
/// <param name="Name">界面名称。</param>
/// <param name="DataType">IRead 目标类型。</param>
public sealed record ValueTypeChoice(string Name, DataType DataType);

/// <summary>树节点；叶子携带引用、FC 与实际发现的类型信息。</summary>
/// <param name="Label">显示名称。</param>
/// <param name="Reference">完整对象引用。</param>
/// <param name="Fc">功能约束，非叶子可为空。</param>
/// <param name="Detail">模型证据。</param>
/// <param name="Children">下级节点。</param>
public sealed record ModelNode(string Label, string Reference, string Fc, object Detail, IReadOnlyList<ModelNode> Children);

/// <summary>通用结果表行；详细数据始终保留供右侧查看。</summary>
/// <param name="Name">引用或标识。</param>
/// <param name="Value">值或状态。</param>
/// <param name="Detail">原始类型化数据。</param>
public sealed record ResultRow(string Name, string Value, object Detail);

/// <summary>连接详情行。</summary>
/// <param name="Name">字段名称。</param>
/// <param name="Value">字段显示值。</param>
public sealed record StatusRow(string Name, string Value);

/// <summary>有限长的操作记录。</summary>
/// <param name="Time">本地记录时间。</param>
/// <param name="Operation">调用名称。</param>
/// <param name="Status">成功或失败。</param>
/// <param name="Milliseconds">实际执行毫秒数。</param>
/// <param name="Message">诊断。</param>
public sealed record OperationRow(string Time, string Operation, string Status, int Milliseconds, string Message);

/// <summary>RCB 订阅清单；远端使能与本地登记状态分开。</summary>
/// <param name="Reference">RCB 引用。</param>
/// <param name="ReportId">RptID。</param>
/// <param name="Buffered">是否缓冲。</param>
/// <param name="Enabled">IED 读回使能状态。</param>
/// <param name="LocalState">本地订阅状态。</param>
/// <param name="Trigger">触发选项。</param>
/// <param name="BufferTime">缓存时间毫秒。</param>
/// <param name="IntegrityPeriod">完整性周期毫秒。</param>
public sealed record RcbRow(string Reference, string ReportId, bool Buffered, string Enabled, string LocalState,
    string Trigger, string BufferTime, string IntegrityPeriod);

/// <summary>GOOSE 清单；收到帧之前不会标记为实时观测。</summary>
/// <param name="Reference">GoCB 引用。</param>
/// <param name="Source">模型来源。</param>
/// <param name="LocalState">本地订阅状态。</param>
/// <param name="Observed">最近收到报文的时间。</param>
/// <param name="DataSet">数据集引用。</param>
/// <param name="GooseId">GoID。</param>
public sealed record GooseRow(string Reference, string Source, string LocalState, string Observed, string DataSet, string GooseId);

/// <summary>事件记录；设备时间与客户端接收时间分别显示。</summary>
/// <param name="Index">本客户端递增序号。</param>
/// <param name="Kind">RCB、GOOSE 或 SOE。</param>
/// <param name="Reference">RCB 或 GoCB 引用。</param>
/// <param name="Signal">变量引用。</param>
/// <param name="DeviceTime">设备时间，未提供时明确显示。</param>
/// <param name="ReceivedAt">客户端接收时间。</param>
/// <param name="Reason">包含原因或诊断。</param>
/// <param name="Value">显示值。</param>
/// <param name="Detail">完整事件。</param>
public sealed record EventRow(long Index, string Kind, string Reference, string Signal, string DeviceTime,
    string ReceivedAt, string Reason, string Value, object Detail);

/// <summary>界面值转换、模型投影和导出辅助；不进行网络调用。</summary>
public static class DemoData
{
    /// <summary>可用的显式值类型。</summary>
    public static IReadOnlyList<ValueTypeChoice> ValueTypes { get; } =
    [new("Double", DataType.Double), new("Float", DataType.Float), new("Boolean", DataType.Bool),
     new("Int64", DataType.Long), new("UInt64", DataType.Ulong), new("VisibleString", DataType.String),
     new("MmsString", DataType.String), new("OctetString", DataType.ByteArray)];

    /// <summary>优先匹配二进制和 MMS 字符串，避免二者都被通用 String 条件映射成 VisibleString。</summary>
    internal static ValueTypeChoice ChooseNodeType(string mmsType)
    {
        string type = mmsType.ToLowerInvariant().Replace("-", "").Replace("_", "");
        string name = type.Contains("bool") ? "Boolean" :
            type.Contains("unsigned") ? "UInt64" : type.Contains("integer") ? "Int64" :
            type.Contains("octet") ? "OctetString" : type.Contains("mmsstring") ? "MmsString" :
            type.Contains("string") ? "VisibleString" : "Double";
        return ValueTypes.First(x => x.Name == name);
    }

    /// <summary>JSON 序列化选项；模型和字节数据均可导出。</summary>
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        WriteIndented = true,
        MaxDepth = 128,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>将显式输入类型转换为 MMS 值；不根据文本猜测类型。</summary>
    /// <param name="type">ValueTypes 中的名称。</param>
    /// <param name="text">不变区域格式数值、布尔文字或原始字符串。</param>
    /// <returns>明确类型的 MMS 数据。</returns>
    public static MmsDataValue ParseValue(string type, string text) => type switch
    {
        "Double" => MmsDataValue.FloatingPoint(double.Parse(text, CultureInfo.InvariantCulture)),
        "Float" => MmsDataValue.FloatingPoint(float.Parse(text, CultureInfo.InvariantCulture)),
        "Boolean" => MmsDataValue.Boolean(bool.Parse(text)),
        "Int64" => MmsDataValue.Integer(long.Parse(text, CultureInfo.InvariantCulture)),
        "UInt64" => MmsDataValue.Unsigned(ulong.Parse(text, CultureInfo.InvariantCulture)),
        "VisibleString" => MmsDataValue.VisibleString(text),
        "MmsString" => MmsDataValue.MmsString(text),
        "OctetString" => MmsDataValue.OctetString(Convert.FromHexString(text.Replace(" ", ""))),
        _ => throw new ArgumentException(IecText.Get("IecChooseADataType"))
    };

    /// <summary>解析数据集成员的一行输入。</summary>
    /// <param name="text">对象引用；必须显式包含 [FC] 或 LN$FC$ 路径。</param>
    /// <returns>保留功能约束的 MMS 引用。</returns>
    public static MmsObjectReference ParseMember(string text)
    {
        text = text.Trim();
        int bracket = text.LastIndexOf('[');
        string fc;
        if (bracket > 0 && text.EndsWith(']'))
        {
            fc = text[(bracket + 1)..^1].Trim();
            text = text[..bracket].Trim();
        }
        else
        {
            var parts = text.Split('/').Last().Split('$', '.');
            fc = parts.Length >= 3 ? parts[1] : "";
        }
        if (!Enum.TryParse<Iec61850FunctionalConstraint>(fc, out var constraint) || !Enum.IsDefined(constraint) || fc != constraint.ToString() || !text.Contains('/'))
            throw new FormatException(IecText.Get("IecInvalidMemberReference"));
        return MmsObjectReference.Parse(text, fc);
    }

    /// <summary>常用及协议定义的功能约束。</summary>
    public static IReadOnlyList<Iec61850FunctionalConstraint> FunctionalConstraints { get; } = Enum.GetValues<Iec61850FunctionalConstraint>();

    /// <summary>界面支持的控制值类型。</summary>
    public static IReadOnlyList<string> ControlKinds { get; } = ["Boolean", "DoublePoint", "Integer", "Unsigned", "Analogue"];

    /// <summary>把规范化模型投影为 LD/LN/DO/DA 树。</summary>
    /// <param name="model">在线或导入的模型。</param>
    /// <returns>可绑定的树根。</returns>
    public static IReadOnlyList<ModelNode> BuildTree(LiveIedModelDiscoveryDocument model)
        => model.LogicalDevices.Select(ld => new ModelNode($"LD  {ld.MmsDomain}", ld.MmsDomain, "", ld,
            ld.LogicalNodes.Select(ln => new ModelNode($"LN  {ln.Name}", $"{ld.MmsDomain}/{ln.Name}", "", ln,
                ln.DataObjects.Select(obj => new ModelNode($"DO  {obj.Name}", obj.Reference, "", obj,
                    obj.Attributes.Select(da => new ModelNode($"DA  {da.AttributePath}   [{da.FunctionalConstraint}]   {da.MmsType}",
                        da.ObjectReference, da.FunctionalConstraint, da, Array.Empty<ModelNode>())).ToArray())).ToArray())).ToArray())).ToArray();

    /// <summary>显示完整结果，遇到非 JSON 对象时保留诊断文字。</summary>
    /// <param name="data">类型化数据。</param>
    /// <returns>供只读文本框显示的文本。</returns>
    public static string Format(object? data)
    {
        if (data is null) return IecText.Get("IecNoDataReturned");
        try { return JsonSerializer.Serialize(data, data.GetType(), JsonOptions); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        { return IecText.Get("IecNcouldNotSerializeDetails", data, ex.Message); }
    }

    /// <summary>流式序列化模型或事件行，序列化失败时不将诊断字符串误存为 JSON。</summary>
    internal static Task ExportJsonAsync<T>(string destination, T data, CancellationToken token) =>
        ExportFileAsync(destination, stream => JsonSerializer.SerializeAsync(stream, data, JsonOptions, token), token);

    /// <summary>在目标同目录独占创建临时文件，写入完全成功且未取消时才替换目标。</summary>
    /// <param name="destination">用户确认的输出路径。</param>
    /// <param name="write">异步写入回调，流由本方法关闭。</param>
    /// <param name="token">在创建文件前和最终替换前检查取消请求。</param>
    internal static async Task ExportFileAsync(string destination, Func<Stream, Task> write, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string temporary = destination + ".part-" + Guid.NewGuid().ToString("N");
        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        try
        {
            await using (output) await write(output);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, destination, true);
        }
        finally { File.Delete(temporary); }
    }

    /// <summary>CSV 单元格转义并阻止电子表格公式解释。</summary>
    /// <param name="value">原始显示值。</param>
    /// <returns>带引号的安全 CSV 单元格。</returns>
    public static string Csv(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
