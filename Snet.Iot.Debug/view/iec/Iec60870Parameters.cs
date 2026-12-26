using CommunityToolkit.Mvvm.ComponentModel;
using Snet.PQDIF;
using System.ComponentModel;
using VisibleBy = Snet.Windows.Controls.property.core.DataAnnotations.VisibleByAttribute;

namespace Snet.Iot.Debug.view.iec;

/// <summary>为主站属性面板提供双语字段，并按协议显示串口、TCP 及 ASDU 配置。</summary>
/// <param name="workspace">持有连接设置且实际执行协议操作的工作区。</param>
/// <param name="protocol">创建面板时选定的协议，用于决定可见字段。</param>
public sealed class Iec60870Parameters(IecWorkspaceModel workspace, PQDIFData.ProtocolType protocol) : ObservableObject
{
    /// <summary>当前工作区的主站配置，属性面板的修改直接写回此实例。</summary>
    private PQDIFData.Basics Settings => workspace.IecSettings;

    /// <summary>当前协议是否为 IEC 101，用于控制链路地址宽度的显示。</summary>
    [Browsable(false)] public bool Is101 => protocol == PQDIFData.ProtocolType.IEC101;
    /// <summary>当前协议是否为 IEC 104，用于显示 TCP 地址、窗口和定时参数。</summary>
    [Browsable(false)] public bool IsTcp => protocol == PQDIFData.ProtocolType.IEC104;
    /// <summary>当前主站是否使用串口链路，用于显示串口和链路复位参数。</summary>
    [Browsable(false)] public bool IsSerial => !IsTcp;
    /// <summary>IEC 101 和 104 支持在面板中设置 COT、CA 和 IOA 的编码宽度。</summary>
    [Browsable(false)] public bool HasAsduWidths => Is101 || IsTcp;

    /// <summary>指定主站是否使用内置模拟器进行调试。</summary>
    [Description("使用内置模拟器"), DisplayName("Use built-in simulator")]
    public bool UseSimulator { get => Settings.UseSimulator; set => Settings.UseSimulator = value; }

    /// <summary>IEC 104 连接的远端主机地址，修改后写回工作区。</summary>
    [Description("主机地址"), DisplayName("Host address"), VisibleBy(nameof(IsTcp))]
    public string Host { get => workspace.Host; set => workspace.Host = value; }

    /// <summary>IEC 104 连接的远端 TCP 端口。</summary>
    [Description("端口"), DisplayName("Port"), VisibleBy(nameof(IsTcp))]
    public int Port { get => workspace.Port; set => workspace.Port = value; }

    /// <summary>IEC 101/103 使用的串口配置串，包含端口及其通信参数。</summary>
    [Description("串口配置"), DisplayName("Serial port configuration"), VisibleBy(nameof(IsSerial))]
    public string? SerialPortInfo { get => Settings.SerialPortInfo; set => Settings.SerialPortInfo = value; }

    /// <summary>串口链路的对端站地址，与 ASDU 公共地址分别配置。</summary>
    [Description("链路地址"), DisplayName("Link address"), VisibleBy(nameof(IsSerial))]
    public int Station { get => Settings.Station; set => Settings.Station = value; }

    /// <summary>IEC 101 链路帧中站地址占用的字节数。</summary>
    [Description("链路地址字节数"), DisplayName("Link address size (bytes)"), VisibleBy(nameof(Is101))]
    public int LinkAddressSize { get => Settings.LinkAddressSize; set => Settings.LinkAddressSize = value; }

    /// <summary>是否在串口上启用请求发送（RTS）控制线。</summary>
    [Description("启用 RTS"), DisplayName("Enable RTS"), VisibleBy(nameof(IsSerial))]
    public bool RtsEnable { get => Settings.RtsEnable; set => Settings.RtsEnable = value; }

    /// <summary>是否在串口上启用数据终端就绪（DTR）控制线。</summary>
    [Description("启用 DTR"), DisplayName("Enable DTR"), VisibleBy(nameof(IsSerial))]
    public bool DtrEnable { get => Settings.DtrEnable; set => Settings.DtrEnable = value; }

    /// <summary>建立主站连接时允许等待的毫秒数。</summary>
    [Description("连接超时（毫秒）"), DisplayName("Connection timeout (ms)")]
    public int ConnectTimeout { get => workspace.ConnectTimeout; set => workspace.ConnectTimeout = value; }

    /// <summary>主站发出请求后等待响应的超时时间，单位为毫秒。</summary>
    [Description("请求超时（毫秒）"), DisplayName("Request timeout (ms)")]
    public int RequestTimeout { get => workspace.RequestTimeout; set => workspace.RequestTimeout = value; }

    /// <summary>主站访问的 ASDU 公共地址（CA）。</summary>
    [Description("公共地址 CA"), DisplayName("Common address (CA)")]
    public int CommonAddress
    {
        get => Settings.CommonAddress;
        set
        {
            // 参数、召唤、遥控和系统命令共享 CA，任一入口修改后其他入口须同步显示实际发送值。
            if (Settings.CommonAddress == value) return;
            Settings.CommonAddress = value;
            OnPropertyChanged();
        }
    }

    /// <summary>主站处理链路的轮询间隔，单位为毫秒。</summary>
    [Description("轮询间隔（毫秒）"), DisplayName("Polling interval (ms)")]
    public int HandleInterval { get => Settings.HandleInterval; set => Settings.HandleInterval = value; }

    /// <summary>主站配置中的启动等待时间，单位为毫秒。</summary>
    [Description("启动等待（毫秒）"), DisplayName("Startup delay (ms)")]
    public int SleepTime { get => Settings.SleepTime; set => Settings.SleepTime = value; }

    /// <summary>是否在连接建立后发起总召唤以读取站内数据。</summary>
    [Description("连接后总召唤"), DisplayName("Interrogate on connect")]
    public bool GeneralInterrogationOnConnect { get => Settings.GeneralInterrogationOnConnect; set => Settings.GeneralInterrogationOnConnect = value; }

    /// <summary>IEC 101/103 建立串口连接时是否执行链路复位。</summary>
    [Description("连接后复位链路"), DisplayName("Reset link on connect"), VisibleBy(nameof(IsSerial))]
    public bool ResetLinkOnConnect { get => Settings.ResetLinkOnConnect; set => Settings.ResetLinkOnConnect = value; }

    /// <summary>IEC 101/104 的 ASDU 传送原因（COT）字段宽度，单位为字节。</summary>
    [Description("传送原因 COT 字节数"), DisplayName("Cause of transmission size (bytes)"), VisibleBy(nameof(HasAsduWidths))]
    public int CauseSize { get => Settings.CauseSize; set => Settings.CauseSize = value; }

    /// <summary>IEC 101/104 的 ASDU 公共地址（CA）字段宽度，单位为字节。</summary>
    [Description("公共地址 CA 字节数"), DisplayName("Common address size (bytes)"), VisibleBy(nameof(HasAsduWidths))]
    public int CommonAddressSize { get => Settings.CommonAddressSize; set => Settings.CommonAddressSize = value; }

    /// <summary>IEC 101/104 的信息对象地址（IOA）字段宽度，单位为字节。</summary>
    [Description("信息对象地址 IOA 字节数"), DisplayName("Information object address size (bytes)"), VisibleBy(nameof(HasAsduWidths))]
    public int InformationObjectAddressSize { get => Settings.InformationObjectAddressSize; set => Settings.InformationObjectAddressSize = value; }

    /// <summary>IEC 104 发送窗口大小，即可连续发送而未获确认的 I 帧数上限。</summary>
    [Description("发送窗口 K"), DisplayName("Send window (K)"), VisibleBy(nameof(IsTcp))]
    public int K { get => Settings.K; set => Settings.K = value; }

    /// <summary>IEC 104 接收窗口的确认阈值，以已接收的 I 帧数计。</summary>
    [Description("接收窗口 W"), DisplayName("Receive window (W)"), VisibleBy(nameof(IsTcp))]
    public int W { get => Settings.W; set => Settings.W = value; }

    /// <summary>IEC 104 等待对端确认的 t1 超时时间，单位为毫秒。</summary>
    [Description("确认超时 t1（毫秒）"), DisplayName("Acknowledgement timeout t1 (ms)"), VisibleBy(nameof(IsTcp))]
    public int T1Milliseconds { get => Settings.T1Milliseconds; set => Settings.T1Milliseconds = value; }

    /// <summary>IEC 104 链路空闲后触发测试帧的 t3 时间，单位为毫秒。</summary>
    [Description("空闲测试周期 t3（毫秒）"), DisplayName("Idle test interval t3 (ms)"), VisibleBy(nameof(IsTcp))]
    public int T3Milliseconds { get => Settings.T3Milliseconds; set => Settings.T3Milliseconds = value; }
}
