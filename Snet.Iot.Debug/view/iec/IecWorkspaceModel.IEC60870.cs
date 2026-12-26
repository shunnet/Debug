using Snet.PQDIF;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Win32;
using Snet.PQDIF.iec60870;
using Snet.PQDIF.iec60870.Master.Model;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using static Snet.PQDIF.iec60870.Master.Model.Iec60870ControlCommandKind;

namespace Snet.Iot.Debug.view.iec;

public partial class IecWorkspaceModel
{
    /// <summary>属性面板的稳定数据源，轮询仅更新值。</summary>
    public IecLinkProperties LinkStatus { get; } = new();

    /// <summary>所选 IEC60870 协议的可编辑参数，直接写回当前工作区配置。</summary>
    [ObservableProperty] private Iec60870Parameters? _linkParameters;

    private PQDIFData.ProtocolType _activeProtocol;
    /// <summary>可选择的协议；配置改变后通过连接或重连生效。</summary>
    public static IReadOnlyList<PQDIFData.ProtocolType> Protocols { get; } =
        [PQDIFData.ProtocolType.IEC61850, PQDIFData.ProtocolType.IEC101, PQDIFData.ProtocolType.IEC103, PQDIFData.ProtocolType.IEC104];
    /// <summary>下一次连接使用的协议。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIec61850), nameof(IsIec60870), nameof(IsIec103), nameof(IsIec10x), nameof(IsSerial), nameof(ProtocolTitle))]
    private PQDIFData.ProtocolType _selectedProtocol = PQDIFData.ProtocolType.IEC61850;
    /// <summary>是否显示 IEC61850 页面。</summary>
    public bool IsIec61850 => SelectedProtocol == PQDIFData.ProtocolType.IEC61850;
    /// <summary>是否显示 IEC60870 页面。</summary>
    public bool IsIec60870 => !IsIec61850;
    /// <summary>103 使用 FUN/INF 与通用命令。</summary>
    public bool IsIec103 => SelectedProtocol == PQDIFData.ProtocolType.IEC103;
    /// <summary>101/104 的应用服务。</summary>
    public bool IsIec10x => SelectedProtocol is PQDIFData.ProtocolType.IEC101 or PQDIFData.ProtocolType.IEC104;
    /// <summary>101/103 使用串口连接。</summary>
    public bool IsSerial => SelectedProtocol is PQDIFData.ProtocolType.IEC101 or PQDIFData.ProtocolType.IEC103;
    /// <summary>当前选择的调试标题。</summary>
    public string ProtocolTitle => IecText.Get("IecDeviceDiagnostics", SelectedProtocol);
    /// <summary>60870 配置直接使用库的 Basics，串口格式和通用参数只有一份。</summary>
    public PQDIFData.Basics IecSettings { get; } = new() { HandleInterval = 100, CommonAddress = 1 };
    /// <summary>缓存点值。</summary>
    public ObservableCollection<Iec60870Point> IecPoints { get; } = [];
    /// <summary>最近 2000 条遥控协议事件，原始证据同时写入 Snet.Log。</summary>
    public ObservableCollection<Iec60870EventRow> IecEvents { get; } = [];
    /// <summary>接收报告视图。</summary>
    public ICollectionView IecReports { get; private set; } = null!;
    /// <summary>SOE 筛选视图。</summary>
    public ICollectionView IecSoe { get; private set; } = null!;
    /// <summary>原始消息与状态视图。</summary>
    public ICollectionView IecMessages { get; private set; } = null!;
    /// <summary>召唤限定词 QOI，20 为站召唤。</summary>
    [ObservableProperty] private int _interrogationQualifier = 20;
    /// <summary>累计量限定词 QCC，含请求组与冻结位。</summary>
    [ObservableProperty] private int _counterQualifier = 1;
    /// <summary>读取与控制的信息对象地址。</summary>
    [ObservableProperty] private int _ioa = 1001;
    /// <summary>103 功能类型 FUN。</summary>
    [ObservableProperty] private byte _functionType = 255;
    /// <summary>103 信息序号 INF。</summary>
    [ObservableProperty] private byte _informationNumber = 19;
    /// <summary>控制命令类型。</summary>
    [ObservableProperty] private Iec60870ControlCommandKind _iecCommandKind = SingleCommand;
    /// <summary>103 通用命令以外支持的遥控类型。</summary>
    public static IReadOnlyList<Iec60870ControlCommandKind> IecCommandKinds { get; } =
        [SingleCommand, DoubleCommand, RegulatingStepCommand, SetpointNormalizedCommand];
    /// <summary>控制值；单点 0/1，双点和步调 1/2，归一化设点 [-1,1)。</summary>
    [ObservableProperty] private string _iecCommandValue = "0";
    /// <summary>控制限定词或 103 CQ 字节。</summary>
    [ObservableProperty] private int _iecQualifier;
    /// <summary>时钟同步和测试使用的本地时间。</summary>
    [ObservableProperty] private string _iecTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    /// <summary>应用测试序号。</summary>
    [ObservableProperty] private int _testCounter = 1;
    /// <summary>复位进程限定词。</summary>
    [ObservableProperty] private int _resetQualifier = 1;
    /// <summary>延时获得的毫秒值。</summary>
    [ObservableProperty] private int _delayMilliseconds;
    /// <summary>SOE 本地历史筛选文字。</summary>
    [ObservableProperty] private string _iecSoeFilter = "";
    /// <summary>暂停消息显示；底层接收与文件日志仍继续。</summary>
    [ObservableProperty] private bool _pauseMessages;
    private long _pausedMessages;

    /// <summary>在 UI 线程重新应用本地 SOE 查询。</summary>
    partial void OnIecSoeFilterChanged(string value) => IecSoe.Refresh();
    /// <summary>切换协议后重置默认端口，替换参数面板并清空旧事件和点位，提示用户重新连接。</summary>
    partial void OnSelectedProtocolChanged(PQDIFData.ProtocolType value)
    {
        Port = value == PQDIFData.ProtocolType.IEC61850 ? 102 : 2404;
        LinkParameters = IsIec60870 ? new Iec60870Parameters(this, value) : null;
        IecEvents.Clear(); IecPoints.Clear();
        LinkStatus.Update(new());
        MmsStatus.Update(new());
        IsConnected = false;
        SetConnection("IecProtocolSettingsChangedReconnectFirst");
        SetLastResult("IecReconnectAfterChange");
    }

    /// <summary>为同一事件历史建立报告、报文和 SOE 三个独立视图。</summary>
    private void InitializeIecViews()
    {
        IecReports = new ListCollectionView(IecEvents) { Filter = x => ((Iec60870EventRow)x).Kind == "Report" };
        IecMessages = new ListCollectionView(IecEvents) { Filter = x => ((Iec60870EventRow)x).Kind is "Message" or "Status" };
        IecSoe = new ListCollectionView(IecEvents)
        {
            Filter = x => x is Iec60870EventRow { Kind: "SOE" } row &&
            Matches($"{row.Address} {row.Value} {row.Type} {row.Cause}", IecSoeFilter)
        };
    }

    /// <summary>按暂停规则记录设备事件，超出历史上限时淘汰最早行。</summary>
    private void AddIecEvent(Iec60870EventData data)
    {
        if (PauseMessages && data.EventType is Iec60870EventType.Message or Iec60870EventType.Status)
        { _pausedMessages++; return; }
        IecEvents.Add(new(data));
        if (IecEvents.Count > 2000) { IecEvents.RemoveAt(0); _trimmedHistory++; }
    }

    /// <summary>仅在查询返回时仍显示本链路且未关闭页签的情况下替换点位。</summary>
    private async Task RefreshIecPointsAsync()
    {
        var result = await _client.GetIec60870PointsAsync();
        if (!_closing && SelectedProtocol == _activeProtocol && result.ResultData is IReadOnlyList<Iec60870Point> points)
        { IecPoints.Clear(); foreach (var p in points) IecPoints.Add(p); }
    }

    /// <summary>刷新链路状态灯、悬浮提示和只读属性面板。</summary>
    private void ApplyIecStatus(Iec60870ConnectionStatus status)
    {
        IsConnected = status.IsConnected;
        SetConnection(status.IsConnected ? "IecProtocolLinkReady" : "IecProtocolState", status.IsConnected ? "" : status.State.ToString());
        LinkStatus.Update(status);
    }

    /// <summary>处理 101、103、104 的本地历史与设备操作；其他命令返回 false 继续分发。</summary>
    private async Task<bool> ExecuteIec60870Async(string action, CancellationToken token)
    {
        if (!action.StartsWith("Iec", StringComparison.Ordinal)) return false;

        if (action == "IecSearchSoe") { IecSoe.Refresh(); ShowResult(IecText.Get("IecSearchSoe"), new(true, IecText.Get("IecLocalHistoryFiltered"), 0, IecSoe.Cast<object>().ToArray())); return true; }
        if (action == "IecClearMessages")
        {
            // 消息、报告和 SOE 共用集合。仅删除当前消息视图中的行。
            foreach (var message in IecMessages.Cast<Iec60870EventRow>().ToArray())
                IecEvents.Remove(message);
            ShowResult(IecText.Get("IecClearDisplay"), new(true, IecText.Get("IecLocalHistoryClearedFileLogsAreRetained"), 0));
            return true;
        }
        if (action == "IecExportSoe")
        {
            var dialog = new SaveFileDialog { Filter = "JSON|*.json", FileName = $"{SelectedProtocol}-soe.json" };
            if (dialog.ShowDialog() == true)
            {
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                await DemoData.ExportJsonAsync(dialog.FileName, IecSoe.Cast<object>().ToArray(), token);
                ShowResult(ActionLabel(action), new(true, dialog.FileName, Elapsed(started)));
            }
            return true;
        }
        if (_activeProtocol != SelectedProtocol) throw new InvalidOperationException(IecText.Get("IecProtocolSettingsChangedReconnectFirst"));
        if (action == "IecPoints")
        {
            var result = await _client.GetIec60870PointsAsync(token);
            if (result.ResultData is IReadOnlyList<Iec60870Point> points)
            { IecPoints.Clear(); foreach (var p in points) IecPoints.Add(p); }
            ShowResult(IecText.Get("IecRefreshCachedPoints"), result); return true;
        }
        var kind = action switch
        {
            "IecGi" => GeneralInterrogation,
            "IecCounter" => CounterInterrogation,
            "IecRead" => Read,
            "IecClock" => ClockSync,
            "IecTest" => Test,
            "IecReset" => ResetProcess,
            "IecDelay" => DelayAcquisition,
            "IecLink" => LinkTest,
            "IecSelect" or "IecExecute" => IsIec103 ? GeneralCommand103 : IecCommandKind,
            _ => throw new InvalidOperationException(IecText.Get("IecUnknownControlOperation"))
        };
        if (IsIec103 && action == "IecSelect") throw new InvalidOperationException(IecText.Get("Iec103SelectUnsupported"));
        var numeric = kind is SingleCommand or DoubleCommand or RegulatingStepCommand or SetpointNormalizedCommand
            ? double.Parse(IecCommandValue, CultureInfo.InvariantCulture) : 0;
        if ((kind is SingleCommand or DoubleCommand or RegulatingStepCommand) && numeric != Math.Truncate(numeric))
            throw new FormatException(IecText.Get("IecThisControlTypeRequiresAnInteger"));
        var request = new Iec60870ControlCommandRequest
        {
            Kind = kind,
            CommonAddress = IecSettings.CommonAddress,
            InformationObjectAddress = Ioa,
            FunctionType = FunctionType,
            InformationNumber = InformationNumber,
            Value = kind == Test ? TestCounter : kind == DelayAcquisition ? DelayMilliseconds : checked((int)numeric),
            NumericValue = numeric,
            SelectBeforeOperate = action == "IecSelect",
            Qualifier = kind == GeneralInterrogation ? InterrogationQualifier : kind == CounterInterrogation ? CounterQualifier :
                kind == ResetProcess ? ResetQualifier : IecQualifier,
            RequestedUtc = kind is ClockSync or Test
                ? DateTime.ParseExact(IecTime, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal).ToUniversalTime()
                : DateTime.UtcNow
        };
        if (action is "IecSelect" or "IecExecute" or "IecReset")
            if (!await ConfirmAsync(IecText.Get("IecConfirmTelecontrol", SelectedProtocol, request.Summary, request.CommonAddress, Ioa, FunctionType, InformationNumber, request.Qualifier))) return true;
        ShowResult(request.Summary, await _client.SendIec60870CommandAsync(request, token));
        // RunAsync 的 finally 会刷新状态及点位，避免每次命令都重复拉取。
        return true;
    }
}
