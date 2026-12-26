using Snet.PQDIF;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Snet.Model.data;
using Snet.PQDIF.iec61850;
using Snet.PQDIF.iec61850.Control;
using Snet.PQDIF.iec61850.Discovery;
using Snet.PQDIF.iec61850.Mms;
using Snet.PQDIF.iec61850.Transports.Npcap;
using Snet.Windows.Core.mvvm;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Channels;
using System.Windows.Data;
using System.Windows.Threading;

namespace Snet.Iot.Debug.view.iec;

/// <summary>十二个协议页的状态与命令；界面操作串行执行，事件通过有限队列切回 UI 线程。</summary>
public partial class IecWorkspaceModel : BindNotify, IAsyncDisposable
{
    /// <summary>属性面板的稳定数据源，轮询仅更新值。</summary>
    public MmsConnectionProperties MmsStatus { get; }

    private PQDIFOperate _client;
    private readonly DispatcherTimer _timer;
    private readonly Channel<(object? Sender, object Data)> _events;
    private readonly HashSet<string> _rcbSubscriptions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _gooseSubscriptions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _gooseObserved = new(StringComparer.Ordinal);
    private CancellationTokenSource? _operationCancellation;
    private Iec61850ControlObjectSession? _control;
    private MmsJournalCursor? _journalCursor;
    private string _journalQuery = "";
    private LiveIedModelDiscoveryDocument? _model;
    private long _eventSequence;
    private long _droppedEvents;
    private long _trimmedHistory;
    private volatile bool _closing;
    private Task _statusRefresh = Task.CompletedTask;
    private int _ticks;
    private string _operationId = "";
    private string _lastStatusLog = "";

    /// <summary>初始化离线界面；不发起网络请求。</summary>
    public IecWorkspaceModel()
    {
        MmsStatus = new(this);
        DemoLog.Write("Open", "Workspace");
        InitializeIecViews();
        _client = CreateClient();
        _client.OnDataEvent += OnData;
        _events = Channel.CreateBounded<(object?, object)>(new BoundedChannelOptions(2000)
        { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            _ => Interlocked.Increment(ref _droppedEvents));
        RunCommand = new AsyncRelayCommand<string>(RunAsync, _ => !IsBusy && !_closing);
        CancelCommand = new RelayCommand(() => _operationCancellation?.Cancel(), () => IsBusy);
        RcbView = new ListCollectionView(RcbRows) { Filter = row => Matches(((RcbRow)row).Reference, RcbFilter) };
        GooseView = new ListCollectionView(GooseRows) { Filter = row => Matches(((GooseRow)row).Reference, GooseFilter) };
        RcbEvents = new ListCollectionView(Events) { Filter = row => ((EventRow)row).Kind == "RCB" };
        GooseEvents = new ListCollectionView(Events) { Filter = row => ((EventRow)row).Kind == "GOOSE" };
        SoeEvents = new ListCollectionView(Events)
        { Filter = row => row is EventRow { Kind: "SOE" } e && Matches($"{e.Reference} {e.Signal} {e.Value}", SoeFilter) };
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, OnTick, Dispatcher.CurrentDispatcher);
        Core.handler.LanguageHandler.OnLanguageEvent += OnLanguageChanged;
        _timer.Start();
        ApplyStatus(new() { Host = Host, Port = Port, ConnectTimeoutMilliseconds = ConnectTimeout, RequestTimeoutMilliseconds = RequestTimeout });
    }

    /// <summary>执行界面动作；CommandParameter 是本项目定义的动作名称。</summary>
    public IAsyncRelayCommand<string> RunCommand { get; }
    /// <summary>取消在途调用，保留当前页签。</summary>
    public IRelayCommand CancelCommand { get; }

    /// <summary>设备模型树。</summary>
    public ObservableCollection<ModelNode> ModelNodes { get; } = [];
    /// <summary>逻辑设备名称，供 Journal 选择。</summary>
    public ObservableCollection<string> LogicalDevices { get; } = [];
    /// <summary>Journal 名称。</summary>
    public ObservableCollection<string> JournalNames { get; } = [];
    /// <summary>可选 Npcap 网卡；不自动挑选网卡。</summary>
    public ObservableCollection<NpcapAdapterInfo> Adapters { get; } = [];
    /// <summary>RCB 清单。</summary>
    public ObservableCollection<RcbRow> RcbRows { get; } = [];
    /// <summary>GOOSE 清单。</summary>
    public ObservableCollection<GooseRow> GooseRows { get; } = [];
    /// <summary>数据集目录或读取结果，保持服务器顺序。</summary>
    public ObservableCollection<ResultRow> DataSetRows { get; } = [];
    /// <summary>设备文件目录。</summary>
    public ObservableCollection<MmsFileDirectoryEntry> Files { get; } = [];
    /// <summary>Journal 当前查询累计结果。</summary>
    public ObservableCollection<ResultRow> JournalRows { get; } = [];
    /// <summary>本次抓包结果；原始帧保留在 Detail。</summary>
    public ObservableCollection<ResultRow> CaptureRows { get; } = [];
    /// <summary>最近 2000 条数据事件。</summary>
    public ObservableCollection<EventRow> Events { get; } = [];
    /// <summary>最近 500 条操作日志。</summary>
    public ObservableCollection<OperationRow> Operations { get; } = [];
    /// <summary>RCB 清单筛选视图。</summary>
    public ICollectionView RcbView { get; }
    /// <summary>GOOSE 清单筛选视图。</summary>
    public ICollectionView GooseView { get; }
    /// <summary>完整 RCB 事件视图。</summary>
    public ICollectionView RcbEvents { get; }
    /// <summary>GOOSE 事件视图。</summary>
    public ICollectionView GooseEvents { get; }
    /// <summary>SOE 事件筛选视图。</summary>
    public ICollectionView SoeEvents { get; }

    /// <summary>目标 IPv4 地址；修改后在下次连接生效。</summary>
    [ObservableProperty] private string _host = "127.0.0.1";
    /// <summary>MMS TCP 端口。</summary>
    [ObservableProperty] private int _port = 102;
    /// <summary>建立 association 的超时，毫秒。</summary>
    [ObservableProperty] private int _connectTimeout = 3000;
    /// <summary>单次服务超时，毫秒。</summary>
    [ObservableProperty] private int _requestTimeout = 50000;
    /// <summary>正在执行用户操作。</summary>
    [ObservableProperty][NotifyPropertyChangedFor(nameof(CanEdit))] private bool _isBusy;
    /// <summary>是否可以编辑并发起下一个操作。</summary>
    public bool CanEdit => !IsBusy && !_closing;
    /// <summary>视图存在数值转换错误；阻止使用转换前的旧值发起操作。</summary>
    public bool HasInputErrors { get; set; }
    /// <summary>当前通道状态，驱动工具栏连接图标。</summary>
    [ObservableProperty] private bool _isConnected;
    /// <summary>完整协议连接状态，而非单独的 TCP 状态。</summary>
    private string connectionKey = "IecDisconnected";
    private string connectionDetail = "";
    /// <summary>按当前语言组合连接状态和底层诊断详情。</summary>
    public string ConnectionText => IecText.Get(connectionKey, _activeProtocol) + connectionDetail;

    /// <summary>保留状态资源键和设备详情，切换语言时可重建连接提示。</summary>
    private void SetConnection(string key, string detail = "")
    {
        connectionKey = key;
        connectionDetail = detail;
        OnPropertyChanged(nameof(ConnectionText));
    }
    /// <summary>最近一次操作结果与实际用时。</summary>
    private string lastResultKey = "IecReadyHint";
    private string lastAction = "";
    private string? lastMessage;
    /// <summary>用当前语言显示最近操作的名称、状态、耗时和原始结果。</summary>
    public string LastResult => lastResultKey switch
    {
        "IecRunning" => IecText.Get(lastResultKey, ActionLabel(lastAction)),
        "IecOperationSummary" => IecText.Get(lastResultKey, ActionLabel(lastAction),
            IecText.Get(LastSuccess ? "IecSuccess" : "IecFailure"), LastMilliseconds, lastMessage),
        _ => IecText.Get(lastResultKey)
    };

    /// <summary>按本地化资源键变更最近操作的显示状态。</summary>
    private void SetLastResult(string key)
    {
        lastResultKey = key;
        OnPropertyChanged(nameof(LastResult));
    }

    /// <summary>最近操作的实际毫秒数；API 调用直接采用 OperateResult.RunTime。</summary>
    [ObservableProperty] private int _lastMilliseconds;
    /// <summary>最近操作是否成功。</summary>
    [ObservableProperty] private bool _lastSuccess = true;
    /// <summary>完整返回数据或所选行详情。</summary>
    private string? _resultText;
    /// <summary>显示选中记录的完整内容，尚未选择时使用本地化提示。</summary>
    public string ResultText
    {
        get => _resultText ?? IecText.Get("IecSelectDetailsHint");
        set => SetProperty(ref _resultText, value);
    }
    /// <summary>队列丢弃和历史淘汰计数。</summary>
    [ObservableProperty] private string _historyText = IecText.Get("IecEvents");
    /// <summary>协议页面索引。</summary>
    [ObservableProperty] private int _pageIndex;
    /// <summary>在线/离线模型来源和覆盖摘要。</summary>
    private string modelSourceKey = "";
    /// <summary>显示已加载模型的来源、端点和各类对象数量。</summary>
    public string ModelSummary => _model is { } model
        ? IecText.Get("IecModelSummary", IecText.Get(modelSourceKey), model.Host, model.Port, model.Coverage.LogicalDeviceCount,
            model.Coverage.LogicalNodeCount, model.Coverage.DataAttributeCount, model.Warnings.Count)
        : IecText.Get("IecNoModelLoaded");
    /// <summary>模型树选中项，由视图转发。</summary>
    [ObservableProperty] private ModelNode? _selectedNode;
    /// <summary>对象引用，不含 FC 后缀时使用右侧 FC。</summary>
    [ObservableProperty] private string _nodeReference = "IED1LD0/MMXU1.PhV.phsA.cVal.mag.f";
    /// <summary>节点功能约束。</summary>
    [ObservableProperty] private Iec61850FunctionalConstraint _nodeFc = Iec61850FunctionalConstraint.MX;
    /// <summary>IRead 的目标类型及写入时明确的 MMS 类型。</summary>
    [ObservableProperty] private ValueTypeChoice _nodeType = DemoData.ValueTypes[0];
    /// <summary>写入值；数值使用不变区域小数点。</summary>
    [ObservableProperty] private string _writeValue = "0";
    /// <summary>RCB 引用；可以手填或选中清单行。</summary>
    [ObservableProperty] private string _rcbReference = "";
    /// <summary>RCB 搜索文字。</summary>
    [ObservableProperty] private string _rcbFilter = "";
    /// <summary>GOOSE 引用；可以手填或选中清单行。</summary>
    [ObservableProperty] private string _gooseReference = "";
    /// <summary>GOOSE 搜索文字。</summary>
    [ObservableProperty] private string _gooseFilter = "";
    /// <summary>二层服务所选网卡；为空时拒绝抓包和订阅。</summary>
    [ObservableProperty] private NpcapAdapterInfo? _selectedAdapter;
    /// <summary>抓包持续时间，毫秒。</summary>
    [ObservableProperty] private int _captureMilliseconds = 5000;
    /// <summary>最多返回帧数。</summary>
    [ObservableProperty] private int _captureLimit = 100;
    /// <summary>完整数据集引用。</summary>
    [ObservableProperty] private string _dataSetReference = "IED1LD0/LLN0$dsMeas";
    /// <summary>创建数据集的成员，每行一个，显式包含 FC。</summary>
    [ObservableProperty] private string _dataSetMembers = "IED1LD0/MMXU1.PhV.phsA.cVal.mag.f[MX]";
    /// <summary>远端目录。</summary>
    [ObservableProperty] private string _filePath = "/";
    /// <summary>当前远端文件名。</summary>
    [ObservableProperty] private string _currentFileName = "";
    /// <summary>重命名的新文件名。</summary>
    [ObservableProperty] private string _newFileName = "";
    /// <summary>ObtainFile 的远端目标名。</summary>
    [ObservableProperty] private string _obtainDestination = "";
    /// <summary>Journal 所属逻辑设备。</summary>
    [ObservableProperty] private string _journalDevice = "";
    /// <summary>Journal 名称或完整引用。</summary>
    [ObservableProperty] private string _journalName = "";
    /// <summary>本地时间查询起点，含明确格式提示。</summary>
    [ObservableProperty] private string _journalStart = DateTime.Now.AddHours(-1).ToString("yyyy-MM-dd HH:mm:ss");
    /// <summary>本地时间查询终点。</summary>
    [ObservableProperty] private string _journalEnd = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    /// <summary>有可用服务器游标时为 true。</summary>
    [ObservableProperty] private bool _journalHasMore;
    /// <summary>控制块所属逻辑设备。</summary>
    [ObservableProperty] private string _blockDevice = "IED1LD0";
    /// <summary>控制块所属逻辑节点。</summary>
    [ObservableProperty] private string _blockNode = "LLN0";
    /// <summary>控制块 FC，例如 BR、RP、GO、SV。</summary>
    [ObservableProperty] private Iec61850FunctionalConstraint _blockFc = Iec61850FunctionalConstraint.BR;
    /// <summary>控制块名称。</summary>
    [ObservableProperty] private string _blockName = "brcb01";
    /// <summary>控制对象引用；每次更换对象须重新查看模型。</summary>
    [ObservableProperty] private string _controlReference = "IED1LD0/CSWI1.Pos";
    /// <summary>控制值的显式类型。</summary>
    [ObservableProperty] private string _controlKind = "Boolean";
    /// <summary>控制值；双点使用 Off/On，布尔使用 true/false。</summary>
    [ObservableProperty] private string _controlValue = "false";
    /// <summary>是否发送 Test 标志。</summary>
    [ObservableProperty] private bool _controlTest;
    /// <summary>是否执行联锁检查。</summary>
    [ObservableProperty] private bool _interlockCheck;
    /// <summary>是否执行同期检查。</summary>
    [ObservableProperty] private bool _synchroCheck;
    /// <summary>控制模型及选择状态。</summary>
    private string controlPrompt = "IecViewTheControlModelFirst";
    /// <summary>显示当前控制对象的模型、类型和可用操作。</summary>
    public string ControlSummary => _control is { } control
        ? IecText.Get("IecControlModelSummary", control.Descriptor.ControlModel, control.Descriptor.Cdc,
            IecText.Get(control.IsSelected ? "IecSelected" : "IecNotSelected"), control.Descriptor.DiscoveryEvidence)
        : IecText.Get(controlPrompt);
    /// <summary>SOE 本地历史筛选。</summary>
    [ObservableProperty] private string _soeFilter = "";

    /// <summary>串行操作开始或结束时刷新执行及取消按钮。</summary>
    partial void OnIsBusyChanged(bool value)
    { RunCommand.NotifyCanExecuteChanged(); CancelCommand.NotifyCanExecuteChanged(); }
    /// <summary>按报告引用重新筛选当前订阅视图。</summary>
    partial void OnRcbFilterChanged(string value) => RcbView.Refresh();
    /// <summary>按 GOOSE 引用重新筛选当前订阅视图。</summary>
    partial void OnGooseFilterChanged(string value) => GooseView.Refresh();
    /// <summary>按关键字重新筛选 MMS 事件历史。</summary>
    partial void OnSoeFilterChanged(string value) => SoeEvents.Refresh();
    /// <summary>选择模型节点后显示其原始发现详情。</summary>
    partial void OnSelectedNodeChanged(ModelNode? value) { if (value is not null) ResultText = DemoData.Format(value.Detail); }

    /// <summary>使用与区域无关的大小写规则匹配协议关键字。</summary>
    private static bool Matches(string value, string filter) => value.Contains(filter, StringComparison.OrdinalIgnoreCase);
    /// <summary>按工作区当前协议和连接参数创建本页签独享的客户端。</summary>
    private PQDIFOperate CreateClient()
    {
        _activeProtocol = SelectedProtocol;
        var config = IecSettings;
        config.ProtocolType = SelectedProtocol;
        config.IpAddress = Host; config.Port = Port;
        config.ConnectTimeOut = ConnectTimeout; config.ReceiveTimeOut = RequestTimeout;
        config.Iec61850LogPackets = true;
        return new PQDIFOperate(config);
    }

    /// <summary>协议回调线程只记录事件并入队，由 UI 定时器消费。</summary>
    private void OnData(object? sender, EventDataResult e)
    {
        if (e.ResultData is Snet.PQDIF.iec60870.Iec60870EventData native)
        {
            DemoLog.Write("Event", native.EventType.ToString(), native, success: e.Status);
            if (!_closing) _events.Writer.TryWrite((sender, native));
        }
        if (e.ResultData is Iec61850EventData data)
        {
            DemoLog.Write("Event", data.EventType.ToString(), data, success: data.Status);
            if (!_closing) _events.Writer.TryWrite((sender, data));
        }
    }

    /// <summary>在页签所属的界面线程刷新可见文字，保留编辑内容和设备返回的历史记录。</summary>
    private void OnLanguageChanged(object? sender, EventLanguageResult e)
    {
        _timer.Dispatcher.InvokeAsync(() =>
        {
            if (_closing) return;
            OnPropertyChanged(nameof(ProtocolTitle));
            OnPropertyChanged(nameof(LastResult));
            OnPropertyChanged(nameof(ResultText));
            OnPropertyChanged(nameof(ControlSummary));
            OnPropertyChanged(nameof(ModelSummary));
            OnPropertyChanged(nameof(ConnectionText));
            MmsStatus.RefreshLanguage();
            RefreshSubscriptions();
        });
    }

    /// <summary>每次最多消费一百条当前客户端事件，空闲时每两秒启动一次轮询。</summary>
    private void OnTick(object? sender, EventArgs e)
    {
        for (int i = 0; i < 100 && _events.Reader.TryRead(out var entry); i++)
            if (ReferenceEquals(entry.Sender, _client) && SelectedProtocol == _activeProtocol)
            {
                if (entry.Data is Iec61850EventData mms) AddEvent(mms);
                else if (entry.Data is Snet.PQDIF.iec60870.Iec60870EventData native) AddIecEvent(native);
            }
        HistoryText = IecText.Get("IecHistoryCounts", (IsIec61850 ? Events.Count : IecEvents.Count), Interlocked.Read(ref _droppedEvents), _trimmedHistory, _pausedMessages);
        if (++_ticks % 10 == 0 && !IsBusy && !_closing && _statusRefresh.IsCompleted)
            _statusRefresh = RefreshStatusAsync();
    }

    /// <summary>异步读取当前协议状态并刷新链路缓存，跳过切换或关闭后的结果。</summary>
    private async Task RefreshStatusAsync()
    {
        try
        {
            // 选择协议时仍允许用户断开旧连接，但不得把上一条链路的状态回填到新协议。
            if (_closing || SelectedProtocol != _activeProtocol) return;
            var result = await _client.GetStatusAsync();
            if (_closing || SelectedProtocol != _activeProtocol) return;
            if (result.ResultData is Iec61850ConnectionStatus status) ApplyStatus(status);
            else if (result.ResultData is Snet.PQDIF.iec60870.Iec60870ConnectionStatus native)
            {
                ApplyIecStatus(native);
                if (native.IsConnected) await RefreshIecPointsAsync();
            }
        }
        catch (Exception ex) { IsConnected = false; SetConnection("IecStatusQueryFailed", ex.Message); DemoLog.Write("Exception", "Status", exception: ex, success: false); }
    }

    /// <summary>仅在连接状态变化时记录日志，同时更新 MMS 面板和指示灯。</summary>
    private void ApplyStatus(Iec61850ConnectionStatus status)
    {
        string signature = DemoData.Format(status);
        if (signature != _lastStatusLog) { DemoLog.Write("Status", "Connection", status); _lastStatusLog = signature; }
        IsConnected = status.IsConnected;
        SetConnection(status.IsConnected ? "IecConnectedMmsAvailable" : "IecDisconnectedMessage", status.IsConnected ? "" : status.AssociationState.ToString());
        MmsStatus.Update(status);
    }

    /// <summary>取消并等待在途操作，然后释放所有客户端资源；由页签关闭流程调用。</summary>
    /// <returns>等待在途操作和客户端清理完成。</returns>
    public async ValueTask DisposeAsync()
    {
        if (_closing) return;
        DemoLog.Write("Begin", "Shutdown", new { ConnectionText, QueueDropped = Interlocked.Read(ref _droppedEvents), HistoryTrimmed = _trimmedHistory });
        _closing = true;
        Core.handler.LanguageHandler.OnLanguageEvent -= OnLanguageChanged;
        _timer.Stop();
        try
        {
            _operationCancellation?.Cancel();
            await Task.WhenAll(RunCommand.ExecutionTask ?? Task.CompletedTask, _statusRefresh);
        }
        finally
        {
            // 即使在途命令失败，也要先释放控制会话，再关闭 MMS 关联及事件队列。
            try { await ReleaseControlAsync(); }
            finally
            {
                _client.OnDataEvent -= OnData;
                _events.Writer.TryComplete();
                await _client.DisposeAsync();
            }
        }
        DemoLog.Write("End", "Shutdown");
    }
}
