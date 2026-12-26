using CommunityToolkit.Mvvm.ComponentModel;
using Snet.PQDIF.iec60870;
using System.ComponentModel;

namespace Snet.Iot.Debug.view.iec;

/// <summary>向 WpfMUI 属性面板提供分组、只读的连接快照。</summary>
public sealed class IecLinkProperties : ObservableObject
{
    private Iec60870ConnectionStatus status = new();

    /// <summary>远端 TCP 地址或串口端点。</summary>
    [Description("连接端点"), DisplayName("Endpoint")]
    public string Endpoint => status.Endpoint;

    /// <summary>当前活动链路的 ASDU 公共地址。</summary>
    [Description("公共地址 CA"), DisplayName("Common address (CA)")]
    public int CommonAddress => status.CommonAddress;

    /// <summary>底层 TCP 或串口通道是否已经打开。</summary>
    [Description("传输已打开"), DisplayName("Transport open")]
    public bool TransportOpen => status.TransportOpen;

    /// <summary>主站链路初始化是否完成。</summary>
    [Description("链路就绪"), DisplayName("Link ready")]
    public bool LinkReady => status.LinkReady;

    /// <summary>后台主站任务是否在运行。</summary>
    [Description("任务运行"), DisplayName("Running")]
    public bool Running => status.Running;

    /// <summary>当前链路累计发送的帧数。</summary>
    [Description("发送帧"), DisplayName("Frames sent")]
    public long SentFrames => status.SentFrames;

    /// <summary>当前链路累计收到的帧数。</summary>
    [Description("接收帧"), DisplayName("Frames received")]
    public long ReceivedFrames => status.ReceivedFrames;

    /// <summary>累计收到的报告数量。</summary>
    [Description("报告数量"), DisplayName("Reports")]
    public long Reports => status.Reports;

    /// <summary>当前主站缓存的点位数量。</summary>
    [Description("缓存点数"), DisplayName("Cached points")]
    public int Points => status.Points;

    /// <summary>已发送且仍在等待确认的帧数。</summary>
    [Description("未确认帧"), DisplayName("Unacknowledged frames")]
    public int UnacknowledgedFrames => status.UnacknowledgedFrames;

    /// <summary>下一帧使用的发送序号。</summary>
    [Description("下一发送序号"), DisplayName("Next send sequence")]
    public int NextSendSequence => status.NextSendSequence;

    /// <summary>接收窗口期待的下一帧序号。</summary>
    [Description("期望接收序号"), DisplayName("Expected receive sequence")]
    public int ExpectedReceiveSequence => status.ExpectedReceiveSequence;

    /// <summary>依次显示发送窗口和接收确认阈值。</summary>
    [Description("K / W"), DisplayName("K / W")]
    public string WindowSizes => $"{status.K} / {status.W}";

    /// <summary>最近一次链路活动时间，尚无活动时显示短横线。</summary>
    [Description("最近活动"), DisplayName("Last activity")]
    public string LastActivity => status.LastActivity?.ToString() ?? "-";

    /// <summary>用于区分重连前后状态的连接代次。</summary>
    [Description("连接代次"), DisplayName("Connection generation")]
    public long Generation => status.Generation;

    /// <summary>底层事件队列累计丢弃的事件数量。</summary>
    [Description("底层事件丢弃"), DisplayName("Dropped events")]
    public long DroppedEvents => status.DroppedEvents;

    /// <summary>事件回调处理异常的累计次数。</summary>
    [Description("事件处理异常"), DisplayName("Event handler failures")]
    public long HandlerFailures => status.HandlerFailures;

    /// <summary>最近一次由驱动报告的错误消息。</summary>
    [Description("最近错误"), DisplayName("Last error")]
    public string LastError => status.LastError;

    /// <summary>快照变更时通知现有属性绑定，保留面板的滚动和分组状态。</summary>
    internal void Update(Iec60870ConnectionStatus value)
    {
        if (status == value) return;
        status = value;
        OnPropertyChanged(string.Empty);
    }
}
