using CommunityToolkit.Mvvm.ComponentModel;
using Snet.PQDIF.iec61850;
using System.ComponentModel;

namespace Snet.Iot.Debug.view.iec;

/// <summary>向 WpfMUI 属性面板提供可编辑的连接参数与只读的实时状态。</summary>
public sealed class MmsConnectionProperties : ObservableObject
{
    /// <summary>拥有连接设置的工作区，面板的可编辑属性读写同一份配置。</summary>
    private readonly IecWorkspaceModel workspace;

    /// <summary>绑定工作区并转发地址、端口和超时的变更通知，使属性面板与连接命令读取相同的值。</summary>
    internal MmsConnectionProperties(IecWorkspaceModel workspace)
    {
        this.workspace = workspace;
        workspace.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(workspace.Host): OnPropertyChanged(nameof(Host)); break;
                case nameof(workspace.Port): OnPropertyChanged(nameof(Port)); break;
                case nameof(workspace.ConnectTimeout): OnPropertyChanged(nameof(ConnectTimeoutMilliseconds)); break;
                case nameof(workspace.RequestTimeout): OnPropertyChanged(nameof(RequestTimeoutMilliseconds)); break;
            }
        };
    }

    /// <summary>最近一次从 IEC 61850 客户端取得的连接状态快照。</summary>
    private Iec61850ConnectionStatus status = new();

    /// <summary>建立 MMS 连接时使用的远端主机地址。</summary>
    [Description("主机地址"), DisplayName("Host address")]
    public string Host { get => workspace.Host; set => workspace.Host = value; }

    /// <summary>建立 MMS 连接时使用的远端 TCP 端口。</summary>
    [Description("端口"), DisplayName("Port")]
    public int Port { get => workspace.Port; set => workspace.Port = value; }

    /// <summary>建立连接的超时时间，单位为毫秒，修改后写回工作区。</summary>
    [Description("连接超时（毫秒）"), DisplayName("Connection timeout (ms)")]
    public int ConnectTimeoutMilliseconds { get => workspace.ConnectTimeout; set => workspace.ConnectTimeout = value; }

    /// <summary>等待 MMS 请求响应的超时时间，单位为毫秒。</summary>
    [Description("请求超时（毫秒）"), DisplayName("Request timeout (ms)")]
    public int RequestTimeoutMilliseconds { get => workspace.RequestTimeout; set => workspace.RequestTimeout = value; }

    /// <summary>随界面语言显示当前实现对 TLS 的支持情况。</summary>
    [Description("TLS 加密"), DisplayName("TLS encryption")]
    public string TlsSupport => IecText.Get("IecUnsupportedByThisImplementation");

    /// <summary>最近一次快照中的 MMS 关联状态名称。</summary>
    [Description("Association 状态"), DisplayName("Association state")]
    public string AssociationState => status.AssociationState.ToString();

    /// <summary>底层 TCP 连接在快照采集时是否已建立。</summary>
    [Description("TCP 已连接"), DisplayName("TCP connected")]
    public bool IsTcpConnected => status.IsTcpConnected;

    /// <summary>快照中的 COTP 传输连接是否已建立。</summary>
    [Description("COTP 已连接"), DisplayName("COTP connected")]
    public bool IsTransportConnected => status.IsTransportConnected;

    /// <summary>MMS 会话是否已完成初始化协商。</summary>
    [Description("MMS 已初始化"), DisplayName("MMS initialized")]
    public bool IsMmsInitiated => status.IsMmsInitiated;

    /// <summary>负责接收协议消息的后台任务是否正在运行。</summary>
    [Description("接收任务运行"), DisplayName("Receive task running")]
    public bool IsReceivePumpRunning => status.IsReceivePumpRunning;

    /// <summary>快照中登记的报告控制块（RCB）订阅数量。</summary>
    [Description("报告订阅数"), DisplayName("Report subscriptions")]
    public int RcbSubscriptionCount => status.RcbSubscriptionCount;

    /// <summary>快照中登记的 GOOSE 订阅数量。</summary>
    [Description("GOOSE 订阅数"), DisplayName("GOOSE subscriptions")]
    public int GooseSubscriptionCount => status.GooseSubscriptionCount;

    /// <summary>连接代次，供界面区分不同连接周期的状态。</summary>
    [Description("连接代次"), DisplayName("Connection generation")]
    public long ConnectionGeneration => status.ConnectionGeneration;

    /// <summary>协商得到的 MMS PDU 最大长度；尚无协商值时显示本地化提示。</summary>
    [Description("最大 MMS PDU"), DisplayName("Max MMS PDU")]
    public string MaxMmsPduSize => status.MaxMmsPduSize?.ToString() ?? IecText.Get("IecNotNegotiated");

    /// <summary>协商允许的最大并发请求数；尚无协商值时显示本地化提示。</summary>
    [Description("最大并发请求"), DisplayName("Max concurrent requests")]
    public string MaxOutstandingRequests => status.MaxOutstandingRequests?.ToString() ?? IecText.Get("IecNotNegotiated");

    /// <summary>已发出且仍在等待响应的请求数。</summary>
    [Description("待响应请求"), DisplayName("Pending requests")]
    public int PendingRequests => status.PendingRequests;

    /// <summary>协议层报告的累计 PDU 丢弃数量。</summary>
    [Description("协议 PDU 丢弃"), DisplayName("Dropped protocol PDUs")]
    public long DroppedProtocolPduCount => status.DroppedProtocolPduCount;

    /// <summary>事件队列报告的累计丢弃数量。</summary>
    [Description("事件队列丢弃"), DisplayName("Dropped events")]
    public long DroppedEventCount => status.DroppedEventCount;

    /// <summary>事件处理回调累计发生异常的次数。</summary>
    [Description("事件处理异常"), DisplayName("Event handler failures")]
    public long EventHandlerFailureCount => status.EventHandlerFailureCount;

    /// <summary>快照中记录的最近一条连接诊断消息。</summary>
    [Description("最近诊断"), DisplayName("Last diagnostic")]
    public string LastMessage => status.LastMessage;

    /// <summary>从类型描述符提取的只读属性名，替换快照时用来逐项通知界面。</summary>
    private static readonly string[] StatusNames = TypeDescriptor.GetProperties(typeof(MmsConnectionProperties))
        .Cast<PropertyDescriptor>().Where(property => property.IsReadOnly).Select(property => property.Name).ToArray();

    /// <summary>重新通知依赖本地化文本的状态行，使 TLS 说明及未协商提示随语言切换刷新。</summary>
    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(TlsSupport));
        OnPropertyChanged(nameof(MaxMmsPduSize));
        OnPropertyChanged(nameof(MaxOutstandingRequests));
    }

    /// <summary>快照变更时通知现有属性绑定，保留面板的滚动和分组状态。</summary>
    internal void Update(Iec61850ConnectionStatus value)
    {
        if (status == value) return;
        status = value;
        foreach (var name in StatusNames) OnPropertyChanged(name);
    }
}
