using CommunityToolkit.Mvvm.ComponentModel;
using Snet.PQDIF.iec60870;
using System.ComponentModel;

namespace Snet.Iot.Debug.view.iec;

/// <summary>向 WpfMUI 属性面板提供分组、只读的连接快照。</summary>
public sealed class IecLinkProperties : ObservableObject
{
    private Iec60870ConnectionStatus status = new();

    [Description("连接端点")]
    public string Endpoint => status.Endpoint;

    [Description("公共地址 CA")]
    public int CommonAddress => status.CommonAddress;

    [Description("传输已打开")]
    public bool TransportOpen => status.TransportOpen;

    [Description("链路就绪")]
    public bool LinkReady => status.LinkReady;

    [Description("任务运行")]
    public bool Running => status.Running;

    [Description("发送帧")]
    public long SentFrames => status.SentFrames;

    [Description("接收帧")]
    public long ReceivedFrames => status.ReceivedFrames;

    [Description("报告数量")]
    public long Reports => status.Reports;

    [Description("缓存点数")]
    public int Points => status.Points;

    [Description("未确认帧")]
    public int UnacknowledgedFrames => status.UnacknowledgedFrames;

    [Description("下一发送序号")]
    public int NextSendSequence => status.NextSendSequence;

    [Description("期望接收序号")]
    public int ExpectedReceiveSequence => status.ExpectedReceiveSequence;

    [Description("K / W")]
    public string WindowSizes => $"{status.K} / {status.W}";

    [Description("最近活动")]
    public string LastActivity => status.LastActivity?.ToString() ?? "-";

    [Description("连接代次")]
    public long Generation => status.Generation;

    [Description("底层事件丢弃")]
    public long DroppedEvents => status.DroppedEvents;

    [Description("事件处理异常")]
    public long HandlerFailures => status.HandlerFailures;

    [Description("最近错误")]
    public string LastError => status.LastError;

    /// <summary>快照变更时通知现有属性绑定，保留面板的滚动和分组状态。</summary>
    internal void Update(Iec60870ConnectionStatus value)
    {
        if (status == value) return;
        status = value;
        OnPropertyChanged(string.Empty);
    }
}
