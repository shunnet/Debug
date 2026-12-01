using CommunityToolkit.Mvvm.ComponentModel;
using Snet.PQDIF.iec61850;
using System.ComponentModel;

namespace Snet.Iot.Debug.view.iec;

/// <summary>向 WpfMUI 属性面板提供分组、只读的连接快照。</summary>
public sealed class MmsConnectionProperties : ObservableObject
{
    private Iec61850ConnectionStatus status = new();

    [Description("主机地址")]
    public string Host => status.Host;

    [Description("端口")]
    public int Port => status.Port;

    [Description("连接超时（毫秒）")]
    public int ConnectTimeoutMilliseconds => status.ConnectTimeoutMilliseconds;

    [Description("请求超时（毫秒）")]
    public int RequestTimeoutMilliseconds => status.RequestTimeoutMilliseconds;

    [Description("TLS 加密")]
    public string TlsSupport => IecText.Get("IecUnsupportedByThisImplementation");

    [Description("Association 状态")]
    public string AssociationState => status.AssociationState.ToString();

    [Description("TCP 已连接")]
    public bool IsTcpConnected => status.IsTcpConnected;

    [Description("COTP 已连接")]
    public bool IsTransportConnected => status.IsTransportConnected;

    [Description("MMS 已初始化")]
    public bool IsMmsInitiated => status.IsMmsInitiated;

    [Description("接收任务运行")]
    public bool IsReceivePumpRunning => status.IsReceivePumpRunning;

    [Description("报告订阅数")]
    public int RcbSubscriptionCount => status.RcbSubscriptionCount;

    [Description("GOOSE 订阅数")]
    public int GooseSubscriptionCount => status.GooseSubscriptionCount;

    [Description("连接代次")]
    public long ConnectionGeneration => status.ConnectionGeneration;

    [Description("最大 MMS PDU")]
    public string MaxMmsPduSize => status.MaxMmsPduSize?.ToString() ?? IecText.Get("IecNotNegotiated");

    [Description("最大并发请求")]
    public string MaxOutstandingRequests => status.MaxOutstandingRequests?.ToString() ?? IecText.Get("IecNotNegotiated");

    [Description("待响应请求")]
    public int PendingRequests => status.PendingRequests;

    [Description("协议 PDU 丢弃")]
    public long DroppedProtocolPduCount => status.DroppedProtocolPduCount;

    [Description("事件队列丢弃")]
    public long DroppedEventCount => status.DroppedEventCount;

    [Description("事件处理异常")]
    public long EventHandlerFailureCount => status.EventHandlerFailureCount;

    [Description("最近诊断")]
    public string LastMessage => status.LastMessage;

    internal void RefreshLanguage() => OnPropertyChanged(string.Empty);

    /// <summary>快照变更时通知现有属性绑定，保留面板的滚动和分组状态。</summary>
    internal void Update(Iec61850ConnectionStatus value)
    {
        if (status == value) return;
        status = value;
        OnPropertyChanged(string.Empty);
    }
}
