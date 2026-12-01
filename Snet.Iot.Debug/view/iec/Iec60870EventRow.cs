using Snet.PQDIF.iec60870;

namespace Snet.Iot.Debug.view.iec;

/// <summary>遥控事件显示投影；完整类型化证据保留在 Detail。</summary>
public sealed class Iec60870EventRow
{
    /// <summary>构造一条报告、SOE 或原始消息。</summary>
    public Iec60870EventRow(Iec60870EventData data)
    {
        Detail = data;
        var e = data.Evidence;
        Kind = data.EventType.ToString(); ReceivedAt = data.ReceivedAt.ToString("HH:mm:ss.fff zzz");
        DeviceTime = string.IsNullOrEmpty(e.RelayTimestampText) ? IecText.Get("IecUnavailable") : e.RelayTimestampText;
        Type = e.AsduType ?? "-"; Cause = e.Cot ?? "-"; Direction = e.DirectionText;
        Address = e.InformationObjectAddress is { } ioa ? $"{e.CommonAddressNumber}/{ioa}" : $"{e.Frame?.Asdu?.CommonAddress}/{e.FunctionType}/{e.InformationNumber}";
        Value = e.SignalDisplayValue; Quality = e.QualityText;
        Summary = e.Summary; RawHex = e.RawHex; Count = e.ObjectCount;
        Originator = e.OriginatorAddress; Negative = e.CauseDetails?.Negative; Test = e.CauseDetails?.Test;
    }
    /// <summary>类别。</summary>
    public string Kind { get; }
    /// <summary>客户端收到时间。</summary>
    public string ReceivedAt { get; }
    /// <summary>设备时间；未携带时明确标记。</summary>
    public string DeviceTime { get; }
    /// <summary>ASDU 类型。</summary>
    public string Type { get; }
    /// <summary>传送原因。</summary>
    public string Cause { get; }
    /// <summary>CA/IOA 或 CA/FUN/INF。</summary>
    public string Address { get; }
    /// <summary>显示值。</summary>
    public string Value { get; }
    /// <summary>品质。</summary>
    public string Quality { get; }
    /// <summary>TX/RX/STATE。</summary>
    public string Direction { get; }
    /// <summary>消息摘要。</summary>
    public string Summary { get; }
    /// <summary>原始帧。</summary>
    public string RawHex { get; }
    /// <summary>报告对象数。</summary>
    public int? Count { get; }
    /// <summary>源发地址 OA。</summary>
    public int? Originator { get; }
    /// <summary>否定确认标志。</summary>
    public bool? Negative { get; }
    /// <summary>测试标志。</summary>
    public bool? Test { get; }
    /// <summary>完整证据。</summary>
    public Iec60870EventData Detail { get; }
}
