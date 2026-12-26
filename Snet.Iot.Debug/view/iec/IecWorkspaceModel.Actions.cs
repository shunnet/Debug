using Microsoft.Win32;
using Snet.Model.data;
using Snet.Model.@interface;
using Snet.PQDIF.iec61850;
using Snet.PQDIF.iec61850.Control;
using Snet.PQDIF.iec61850.Discovery;
using Snet.PQDIF.iec61850.Goose;
using Snet.PQDIF.iec61850.Mms;
using Snet.PQDIF.iec61850.Transports.Npcap;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Snet.Iot.Debug.view.iec;

public partial class IecWorkspaceModel
{
    /// <summary>独占执行工作区命令，等待已启动的轮询完成，异常与取消显示到操作记录。</summary>
    private async Task RunAsync(string? action)
    {
        if (_closing || IsBusy || action is null) return;
        IsBusy = true;
        using var cancellation = new CancellationTokenSource();
        _operationCancellation = cancellation;
        var started = Stopwatch.GetTimestamp();
        _operationId = Guid.NewGuid().ToString("N");
        DemoLog.Write("Begin", action, new
        {
            OperationId = _operationId,
            SelectedProtocol,
            // 诊断包只记录链路参数，避免把驱动的口令和其他无关配置写入文件。
            IecSettings = new
            {
                IecSettings.UseSimulator, IecSettings.SerialPortInfo, IecSettings.Station,
                IecSettings.CommonAddress, IecSettings.K, IecSettings.W,
                IecSettings.T1Milliseconds, IecSettings.T3Milliseconds
            },
            Host,
            Port,
            ConnectTimeout,
            RequestTimeout,
            IecCommandKind,
            IecCommandValue,
            IecQualifier,
            Ioa,
            FunctionType,
            InformationNumber,
            IecTime,
            TestCounter,
            ResetQualifier,
            DelayMilliseconds,
            NodeReference,
            NodeFc,
            NodeType.Name,
            WriteValue,
            RcbReference,
            GooseReference,
            Adapter = SelectedAdapter?.Name,
            CaptureMilliseconds,
            CaptureLimit,
            DataSetReference,
            DataSetMembers,
            FilePath,
            CurrentFileName,
            NewFileName,
            ObtainDestination,
            JournalDevice,
            JournalName,
            JournalStart,
            JournalEnd,
            BlockDevice,
            BlockNode,
            BlockFc,
            BlockName,
            ControlReference,
            ControlKind,
            ControlValue,
            ControlTest,
            InterlockCheck,
            SynchroCheck
        });
        lastAction = action;
        SetLastResult("IecRunning");
        try
        {
            if (HasInputErrors && action is not ("Disconnect" or "Status" or "OpenLogs" or "ExportLogs")) throw new FormatException(IecText.Get("IecCorrectTheHighlightedNumericInputs"));
            await _statusRefresh;
            cancellation.Token.ThrowIfCancellationRequested();
            await ExecuteAsync(action, cancellation.Token);
            if (lastResultKey == "IecRunning") SetLastResult("IecOperationSkipped");
        }
        catch (OperationCanceledException ex)
        { DemoLog.Write("Cancelled", action, new { OperationId = _operationId }, ex, false); ShowResult(ActionLabel(action), new(false, IecText.Get("IecOperationCancelled"), Elapsed(started))); }
        catch (Exception ex)
        { DemoLog.Write("Exception", action, new { OperationId = _operationId }, ex, false); ShowResult(ActionLabel(action), new(false, ex.Message, Elapsed(started))); }
        finally
        {
            try
            {
                if (!_closing) await RefreshStatusAsync();
                DemoLog.Write("Complete", action, new { OperationId = _operationId, TotalMilliseconds = Elapsed(started), LastResult });
            }
            finally
            {
                _operationCancellation = null;
                IsBusy = false;
            }
        }
    }

    /// <summary>将 Stopwatch 的起始时间戳转换为整数毫秒，超出显示范围时饱和。</summary>
    private static int Elapsed(long started) => (int)Math.Min(int.MaxValue, Stopwatch.GetElapsedTime(started).TotalMilliseconds);

    /// <summary>按界面当前语言生成操作名称，未注册的操作保留命令标识。</summary>
    private static string ActionLabel(string action) => action switch
    {
        "Connect" => IecText.Get("IecConnect"),
        "Disconnect" => IecText.Get("IecDisconnect"),
        "Reconnect" => IecText.Get("IecReconnectMessage"),
        "Status" => IecText.Get("IecRefreshConnectionStatus"),
        "Browse" => IecText.Get("IecBrowseOnlineModel"),
        "ImportModel" => IecText.Get("IecImportOfflineModel"),
        "ExportModel" => IecText.Get("IecExportModel"),
        "UseNode" => IecText.Get("IecUseForNodeAccess"),
        "Read" => IecText.Get("IecReadNode"),
        "Write" => IecText.Get("IecWriteNode"),
        "SubscribeRcb" => IecText.Get("IecSubscribeToRcb"),
        "UnsubscribeRcb" => IecText.Get("IecUnsubscribeFromRcb"),
        "SubscribeGoose" => IecText.Get("IecSubscribeToGoose"),
        "UnsubscribeGoose" => IecText.Get("IecUnsubscribeFromGoose"),
        "Adapters" => IecText.Get("IecListCaptureAdapters"),
        "Capture" => IecText.Get("IecLayerCapture"),
        "DataSetDirectory" => IecText.Get("IecDataSetDirectory"),
        "DataSetRead" => IecText.Get("IecReadDataSet"),
        "DataSetCreate" => IecText.Get("IecCreateDataSet"),
        "DataSetDelete" => IecText.Get("IecDeleteDataSet"),
        "FileDirectory" => IecText.Get("IecDeviceFileDirectory"),
        "Download" => IecText.Get("IecDownloadFile"),
        "Rename" => IecText.Get("IecRenameFile"),
        "Obtain" => IecText.Get("IecUploadWithObtainfile"),
        "DeleteFile" => IecText.Get("IecDeleteDeviceFile"),
        "JournalNames" => IecText.Get("IecListJournalNamesMessage"),
        "JournalRead" => IecText.Get("IecQueryJournal"),
        "JournalNext" => IecText.Get("IecContinueJournalQuery"),
        "ReadBlock" => IecText.Get("IecReadControlBlock"),
        "OpenControl" => IecText.Get("IecViewControlModel"),
        "ControlStatus" => IecText.Get("IecReadControlStatus"),
        "SelectControl" => IecText.Get("IecSelectControlObject"),
        "OperateControl" => IecText.Get("IecOperate"),
        "CancelControl" => IecText.Get("IecCancelSelection"),
        "ExportSoe" => IecText.Get("IecExportSoe"),
        "SearchSoe" => IecText.Get("IecSearchLocalSoe"),
        "ClearEvents" => IecText.Get("IecClearLocalEvents"),
        "OpenLogs" => IecText.Get("IecOpenLogFolder"),
        "ExportLogs" => IecText.Get("IecExportDiagnostics"),
        "IecLink" => IecText.Get("IecTestLink"),
        "IecGi" => IecText.Get("IecGeneralInterrogation"),
        "IecCounter" => IecText.Get("IecCounterInterrogation"),
        "IecRead" => IecText.Get("IecReadPointCRd"),
        "IecPoints" => IecText.Get("IecRefreshCachedPoints"),
        "IecSearchSoe" => IecText.Get("IecSearch"),
        "IecExportSoe" => IecText.Get("IecExportJson"),
        "IecSelect" => IecText.Get("IecSelectCommand"),
        "IecExecute" => IecText.Get("IecExecuteCommand"),
        "IecClock" => IecText.Get("IecClockSynchronization"),
        "IecTest" => IecText.Get("IecApplicationTest"),
        "IecReset" => IecText.Get("IecResetProcess"),
        "IecDelay" => IecText.Get("IecAcquireDelay"),
        "IecClearMessages" => IecText.Get("IecClearDisplay"),
        _ => action
    };

    /// <summary>分发协议、诊断与文件命令，切换协议后只允许本地操作和连接管理，避免误用原设备。</summary>
    private async Task ExecuteAsync(string action, CancellationToken token)
    {
        if (await ExecuteIec60870Async(action, token)) return;
        if (_activeProtocol != SelectedProtocol && action is not ("Connect" or "Reconnect" or "Disconnect" or "Status"
            or "OpenLogs" or "ExportLogs" or "ImportModel" or "ExportModel" or "UseNode" or "SearchSoe" or "ExportSoe" or "ClearEvents"))
            throw new InvalidOperationException(IecText.Get("IecProtocolSettingsChangedReconnectFirst"));
        switch (action)
        {
            case "Connect":
            case "Reconnect":
                if (!IsSerial && (!IPAddress.TryParse(Host?.Trim(), out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork))
                    throw new FormatException(IecText.Get("IecEnterAValidIpvAddress"));
                if (Port is < 1 or > 65535 || ConnectTimeout <= 0 || RequestTimeout <= 0)
                    throw new FormatException(IecText.Get("IecInvalidPortOrTimeout"));
                await DisconnectAsync(token);
                _client.OnDataEvent -= OnData;
                await _client.DisposeAsync();
                _client = CreateClient();
                _client.OnDataEvent += OnData;
                ShowResult(ActionLabel(action), await ((IOn)_client).OnAsync(token));
                break;
            case "Disconnect": ShowResult(ActionLabel(action), await DisconnectAsync(token)); break;
            case "Status": ShowResult(ActionLabel(action), await ((IStatus)_client).GetStatusAsync(token)); break;
            case "Browse":
                var browse = await _client.BrowseIec61850ModelAsync(token);
                if (browse.ResultData is Iec61850ModelBrowseResult model) ApplyModel(model.Model, "IecOnlineDiscovery");
                ShowResult(ActionLabel(action), browse);
                break;
            case "ImportModel": await ImportModelAsync(token); break;
            case "ExportModel": await ExportModelAsync(token); break;
            case "UseNode":
                if (SelectedNode is not { Fc.Length: > 0 } node) throw new InvalidOperationException(IecText.Get("IecSelectADaNodeFirst"));
                NodeReference = node.Reference; NodeFc = Enum.Parse<Iec61850FunctionalConstraint>(node.Fc);
                if (node.Detail is LiveIedDataAttributeModel attribute)
                {
                    NodeType = DemoData.ChooseNodeType(attribute.MmsType);
                }
                PageIndex = 2;
                ShowResult(ActionLabel(action), new(true, IecText.Get("IecNodeReferenceCopied"), 0, node.Detail));
                break;
            case "Read":
                ShowResult(ActionLabel(action), await ((IRead)_client).ReadAsync(
                    new Address(new AddressDetails(NodeAddress(), NodeType.DataType)), token));
                break;
            case "Write":
                var address = NodeAddress();
                var value = DemoData.ParseValue(NodeType.Name, WriteValue);
                if (!await ConfirmAsync(IecText.Get("IecConfirmNodeWrite", address, NodeType.Name, WriteValue))) return;
                ShowResult(ActionLabel(action), await ((IWrite)_client).WriteAsync(
                    new ConcurrentDictionary<string, object> { [address] = value }, token));
                break;
            case "SubscribeRcb":
            case "UnsubscribeRcb":
                var rcb = Required(RcbReference, IecText.Get("IecRcbReferenceMessage"));
                var rcbResult = action == "SubscribeRcb" ? await _client.SubscribeIec61850RcbAsync(rcb, token)
                    : await _client.UnsubscribeIec61850RcbAsync(rcb, token);
                if (rcbResult.Status)
                { if (action == "SubscribeRcb") _rcbSubscriptions.Add(rcb); else _rcbSubscriptions.Remove(rcb); }
                RefreshSubscriptions(); ShowResult(ActionLabel(action), rcbResult);
                break;
            case "SubscribeGoose":
            case "UnsubscribeGoose":
                var goose = Required(GooseReference, IecText.Get("IecGocbReferenceMessage"));
                var gooseResult = action == "SubscribeGoose" ? await _client.SubscribeIec61850GooseAsync(goose, AdapterName(), token)
                    : await _client.UnsubscribeIec61850GooseAsync(goose, token);
                if (gooseResult.Status)
                { if (action == "SubscribeGoose") _gooseSubscriptions.Add(goose); else _gooseSubscriptions.Remove(goose); }
                RefreshSubscriptions(); ShowResult(ActionLabel(action), gooseResult);
                break;
            case "Adapters":
                var adapters = await _client.GetIec61850CaptureAdaptersAsync(token);
                if (adapters.ResultData is IReadOnlyList<NpcapAdapterInfo> adapterList)
                {
                    var previous = SelectedAdapter?.Name;
                    Adapters.Clear(); foreach (var adapter in adapterList) Adapters.Add(adapter);
                    SelectedAdapter = Adapters.FirstOrDefault(x => x.Name == previous);
                }
                ShowResult(ActionLabel(action), adapters);
                break;
            case "Capture":
                var capture = await _client.CaptureIec61850FramesAsync(AdapterName(), TimeSpan.FromMilliseconds(CaptureMilliseconds), CaptureLimit, token);
                CaptureRows.Clear();
                if (capture.ResultData is IReadOnlyList<Iec61850CapturedPacket> packets)
                    foreach (var p in packets) CaptureRows.Add(new($"{p.Decoded.Timestamp:HH:mm:ss.fff}  {p.Decoded.Kind}  {p.Decoded.StreamId}",
                        IecText.Get("IecAppidXValues", p.Decoded.Source, p.Decoded.Destination, p.Decoded.AppId, p.Decoded.ValueCount, p.Decoded.Detail), p));
                ShowResult(ActionLabel(action), capture);
                break;
            case "DataSetDirectory":
                var directory = await _client.GetIec61850DataSetDirectoryAsync(Required(DataSetReference, IecText.Get("IecDataSetReference")), token);
                DataSetRows.Clear();
                if (directory.ResultData is MmsDataSetDirectoryResult ds)
                    foreach (var member in ds.Members) DataSetRows.Add(new(member.MmsReference, member.FunctionalConstraint, member));
                ShowResult(ActionLabel(action), directory);
                break;
            case "DataSetRead":
                var read = await _client.ReadIec61850DataSetAsync(Required(DataSetReference, IecText.Get("IecDataSetReference")), token);
                DataSetRows.Clear();
                if (read.ResultData is IReadOnlyList<MmsReadResult> values)
                    for (int i = 0; i < values.Count; i++) DataSetRows.Add(new(IecText.Get("IecMember", i + 1), values[i].IsSuccess && values[i].Value is { } v
                        ? MmsDataValueRenderer.ToCompactString(v) : IecText.Get("IecFailed") + values[i].Message, values[i]));
                ShowResult(ActionLabel(action), read);
                break;
            case "DataSetCreate":
                var members = DataSetMembers.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(DemoData.ParseMember).ToArray();
                if (members.Length == 0) throw new FormatException(IecText.Get("IecEnterAtLeastOneMember"));
                ShowResult(ActionLabel(action), await _client.CreateIec61850DataSetAsync(Required(DataSetReference, IecText.Get("IecDataSetReference")), members, token));
                break;
            case "DataSetDelete":
                if (await ConfirmAsync(IecText.Get("IecDeleteRemoteDataSet", Required(DataSetReference, IecText.Get("IecDataSetReference")))))
                    ShowResult(ActionLabel(action), await _client.DeleteIec61850DataSetAsync(DataSetReference, token));
                break;
            case "FileDirectory":
                var files = await _client.GetIec61850FileDirectoryAsync(FilePath, token);
                Files.Clear();
                if (files.ResultData is IReadOnlyList<MmsFileDirectoryResult> pages)
                    foreach (var file in pages.SelectMany(x => x.Entries)) Files.Add(file);
                ShowResult(ActionLabel(action), files);
                break;
            case "Download": await DownloadAsync(token); break;
            case "Rename":
                if (await ConfirmAsync(IecText.Get("IecConfirmFileRename", Required(CurrentFileName, IecText.Get("IecCurrentFilename")), Required(NewFileName, IecText.Get("IecNewFilename")))))
                    ShowResult(ActionLabel(action), await _client.RenameIec61850FileAsync(CurrentFileName, NewFileName, token));
                break;
            case "Obtain":
                Required(ObtainDestination, IecText.Get("IecRemoteDestinationFilename"));
                var uploadDialog = new OpenFileDialog { Title = IecText.Get("IecSelectALocalFileForObtainfileMessage") };
                if (uploadDialog.ShowDialog() == true && await ConfirmAsync(IecText.Get("IecConfirmFileUpload", uploadDialog.FileName, ObtainDestination)))
                    ShowResult(ActionLabel(action), await _client.ObtainIec61850FileAsync(uploadDialog.FileName, ObtainDestination, token));
                break;
            case "DeleteFile":
                if (await ConfirmAsync(IecText.Get("IecDeleteRemoteFile", Required(CurrentFileName, IecText.Get("IecCurrentFilename")))))
                    ShowResult(ActionLabel(action), await _client.DeleteIec61850FileAsync(CurrentFileName, token));
                break;
            case "JournalNames":
                var names = await _client.GetIec61850JournalNamesAsync(Required(JournalDevice, IecText.Get("IecLogicalDevice")), token);
                JournalNames.Clear();
                if (names.ResultData is MmsNameListResult list) foreach (var name in list.Names) JournalNames.Add(name);
                JournalName = JournalNames.FirstOrDefault() ?? "";
                ShowResult(ActionLabel(action), names);
                break;
            case "JournalRead": case "JournalNext": await ReadJournalAsync(action == "JournalNext", token); break;
            case "ReadBlock":
                ShowResult(ActionLabel(action), await _client.ReadIec61850ControlBlockAsync(Required(BlockDevice, IecText.Get("IecLogicalDevice")),
                    Required(BlockNode, IecText.Get("IecLogicalNode")), BlockFc, Required(BlockName, IecText.Get("IecControlBlockName")), token));
                break;
            case "OpenControl":
                await ReleaseControlAsync();
                controlPrompt = "IecControlModelUnavailable";
                OnPropertyChanged(nameof(ControlSummary));
                var control = await _client.OpenIec61850ControlAsync(Required(ControlReference, IecText.Get("IecControlObjectReference")), token);
                if (control.Status && control.ResultData is Iec61850ControlObjectSession session)
                {
                    _control = session; OnPropertyChanged(nameof(ControlSummary));
                    ShowResult(ActionLabel(action), new(control.Status, control.Message ?? "", control.RunTime, session.Descriptor));
                }
                else ShowResult(ActionLabel(action), control);
                break;
            case "SelectControl":
            case "OperateControl":
            case "CancelControl":
            case "ControlStatus":
                await ControlAsync(action, token); break;
            case "SearchSoe": SoeEvents.Refresh(); ShowResult(ActionLabel(action), new(true, IecText.Get("IecLocalMatches", SoeEvents.Cast<object>().Count()), 0)); break;
            case "ExportSoe": await ExportSoeAsync(token); break;
            case "ClearEvents": Events.Clear(); ShowResult(ActionLabel(action), new(true, IecText.Get("IecLocalHistoryClearedRemoteSubscriptionsRemainActive"), 0)); break;
            case "OpenLogs":
                Process.Start(new ProcessStartInfo(DemoLog.DirectoryPath) { UseShellExecute = true });
                ShowResult(IecText.Get("IecOpenLogFolder"), new(true, DemoLog.DirectoryPath, 0));
                break;
            case "ExportLogs":
                var logDialog = new SaveFileDialog { Title = IecText.Get("IecExportDiagnosticLogs"), FileName = $"IEC61850-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip", Filter = IecText.Get("IecDiagnosticsZip") };
                if (logDialog.ShowDialog() == true)
                {
                    var logStarted = Stopwatch.GetTimestamp();
                    await DemoLog.ExportAsync(logDialog.FileName, token);
                    ShowResult(IecText.Get("IecExportDiagnostics"), new(true, logDialog.FileName, Elapsed(logStarted)));
                }
                break;
            default: throw new ArgumentException(IecText.Get("IecUnknownAction") + action);
        }
    }

    /// <summary>关闭控制会话和设备链路，并丢弃该连接的订阅、观测时间和 Journal 游标。</summary>
    private async Task<OperateResult> DisconnectAsync(CancellationToken token)
    {
        await ReleaseControlAsync();
        var result = await _client.OffAsync(true, token);
        _journalCursor = null;
        JournalHasMore = false;
        _rcbSubscriptions.Clear(); _gooseSubscriptions.Clear(); _gooseObserved.Clear();
        RefreshSubscriptions();
        return result;
    }

    /// <summary>关闭当前对象的选择租约并重置控制面板；替换、断开及关闭页签共用此路径。</summary>
    private async ValueTask ReleaseControlAsync()
    {
        var session = _control;
        _control = null;
        controlPrompt = "IecViewTheControlModelFirst";
        OnPropertyChanged(nameof(ControlSummary));
        if (session != null) await session.DisposeAsync();
    }

    /// <summary>拼接节点引用和明确选择的 FC；已带 FC 的完整地址直接传递。</summary>
    private string NodeAddress()
    {
        string reference = Required(NodeReference, IecText.Get("IecObjectReference"));
        if (reference.EndsWith(']')) return reference;
        if (!DemoData.FunctionalConstraints.Contains(NodeFc)) throw new FormatException(IecText.Get("IecSelectAValidFc"));
        return $"{reference}[{NodeFc}]";
    }

    /// <summary>读取当前选中的捕获设备名称，未指定网卡时阻止启动。</summary>
    private string AdapterName() => SelectedAdapter?.Name ?? throw new InvalidOperationException(IecText.Get("IecRefreshTheAdaptersAndSelectOneForCapture"));
    /// <summary>去除输入两端空白，空输入时携带字段名报告错误。</summary>
    private static string Required(string value, string name) => !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new FormatException(IecText.Get("IecEnter", name));
    /// <summary>提交设备变更前使用 Snet 消息框请求用户确认。</summary>
    private static Task<bool> ConfirmAsync(string message) => Snet.Windows.Controls.message.MessageBox.Show(
        message, IecText.Get("IecConfirmRemoteOperation"), Snet.Windows.Controls.@enum.MessageBoxButton.OKCancel, Snet.Windows.Controls.@enum.MessageBoxImage.Exclamation);

    /// <summary>同步操作摘要、完整数据与最近 500 条操作历史。</summary>
    private void ShowResult(string operation, OperateResult result)
    {
        DemoLog.Write("End", operation, new { OperationId = _operationId, result.Status, result.Message, result.RunTime, ResultData = result.ResultData }, success: result.Status);
        LastSuccess = result.Status;
        LastMilliseconds = result.RunTime;
        lastMessage = result.Message;
        SetLastResult("IecOperationSummary");
        ResultText = DemoData.Format(result.ResultData);
        Operations.Insert(0, new(DateTime.Now.ToString("HH:mm:ss.fff"), operation, result.Status ? IecText.Get("IecSuccess") : IecText.Get("IecFailure"), result.RunTime, result.Message ?? ""));
        if (Operations.Count > 500) Operations.RemoveAt(500);
    }

    /// <summary>先构造模型树，再替换设备和节点，避免导入失败破坏当前选择。</summary>
    private void ApplyModel(LiveIedModelDiscoveryDocument model, string source)
    {
        var roots = DemoData.BuildTree(model);
        _model = model;
        SelectedNode = null;
        ModelNodes.Clear(); foreach (var root in roots) ModelNodes.Add(root);
        LogicalDevices.Clear(); foreach (var ld in model.LogicalDevices) LogicalDevices.Add(ld.MmsDomain);
        JournalDevice = LogicalDevices.FirstOrDefault() ?? "";
        modelSourceKey = source;
        OnPropertyChanged(nameof(ModelSummary));
        RefreshSubscriptions();
    }

    /// <summary>按模型、手动订阅及实时观测重新投影 RCB 和 GOOSE 清单。</summary>
    private void RefreshSubscriptions()
    {
        RcbRows.Clear();
        foreach (var r in _model?.ReportControls ?? [])
            RcbRows.Add(new(r.Reference, r.ReportId, r.Buffered, r.EnabledState, _rcbSubscriptions.Contains(r.Reference) ? IecText.Get("IecRegistered") : IecText.Get("IecUnsubscribed"),
                r.TriggerOptions, r.BufferTimeMs, r.IntegrityPeriodMs));
        foreach (var r in _rcbSubscriptions.Where(r => RcbRows.All(row => row.Reference != r)))
            RcbRows.Add(new(r, "", false, IecText.Get("IecNotRead"), IecText.Get("IecRegistered"), "", "", ""));
        GooseRows.Clear();
        foreach (var g in _model?.GooseControlBlocks ?? [])
            GooseRows.Add(new(g.Reference, IecText.Get("IecModelDiscovery"), _gooseSubscriptions.Contains(g.Reference) ? IecText.Get("IecRegistered") : IecText.Get("IecUnsubscribed"),
                _gooseObserved.GetValueOrDefault(g.Reference, IecText.Get("IecNoFramesReceived")), g.DataSetReference, g.ControlId));
        foreach (var g in _gooseSubscriptions.Where(g => GooseRows.All(row => row.Reference != g)))
            GooseRows.Add(new(g, IecText.Get("IecManualReference"), IecText.Get("IecRegistered"), _gooseObserved.GetValueOrDefault(g, IecText.Get("IecNoFramesReceived")), "", ""));
    }

    /// <summary>限量读取本地发现模型，离线查看时不改设备参数。</summary>
    private async Task ImportModelAsync(CancellationToken token)
    {
        var dialog = new OpenFileDialog { Title = IecText.Get("IecImportAModelExportedByThisClient"), Filter = IecText.Get("IecModelFileFilter") };
        if (dialog.ShowDialog() != true) return;
        long started = Stopwatch.GetTimestamp();
        await using var file = new FileStream(dialog.FileName, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        const int maxModelMiB = 64;
        if (file.Length > maxModelMiB * 1024L * 1024L)
            throw new InvalidDataException(IecText.Get("IecModelTooLarge", maxModelMiB));
        var model = await JsonSerializer.DeserializeAsync<LiveIedModelDiscoveryDocument>(file, DemoData.JsonOptions, token)
            ?? throw new InvalidDataException(IecText.Get("IecTheModelIsEmpty"));
        if (model.LogicalDevices.Count == 0) throw new InvalidDataException(IecText.Get("IecTheFileContainsNoLogicalDevices"));
        ApplyModel(model, "IecOfflineImportDeviceNotVerified");
        ShowResult(IecText.Get("IecImportOfflineModel"), new(true, IecText.Get("IecLocalModelLoadedDeviceSettingsAreUnchanged"), Elapsed(started), model.Coverage));
    }

    /// <summary>将当前模型以 JSON 格式安全替换到用户选择的路径。</summary>
    private async Task ExportModelAsync(CancellationToken token)
    {
        if (_model is null) throw new InvalidOperationException(IecText.Get("IecBrowseOnlineOrImportAModelFirst"));
        var dialog = new SaveFileDialog { Title = IecText.Get("IecExportDiscoveredModel"), FileName = "iec61850-model.json", Filter = IecText.Get("IecJsonModelJson") };
        if (dialog.ShowDialog() != true) return;
        long started = Stopwatch.GetTimestamp();
        await DemoData.ExportJsonAsync(dialog.FileName, _model, token);
        ShowResult(IecText.Get("IecExportModel"), new(true, dialog.FileName, Elapsed(started)));
    }

    /// <summary>流式下载远端文件，成功且未取消时才替换本地目标。</summary>
    private async Task DownloadAsync(CancellationToken token)
    {
        var remote = Required(CurrentFileName, IecText.Get("IecCurrentRemoteFilename"));
        var dialog = new SaveFileDialog { Title = IecText.Get("IecDownloadDeviceFile"), FileName = Path.GetFileName(remote.Replace('\\', '/')), Filter = IecText.Get("IecAllFiles") };
        if (dialog.ShowDialog() != true) return;
        string temporary = dialog.FileName + ".part-" + Guid.NewGuid().ToString("N");
        try
        {
            OperateResult result;
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                result = await _client.DownloadIec61850FileAsync(remote, stream, token);
            token.ThrowIfCancellationRequested();
            if (result.Status) File.Move(temporary, dialog.FileName, true);
            ShowResult(IecText.Get("IecDownloadFile"), result);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    /// <summary>按设备、名称和时间范围校验分页游标，再追加 Journal 记录。</summary>
    private async Task ReadJournalAsync(bool next, CancellationToken token)
    {
        string name = Required(JournalName, IecText.Get("IecJournalNameMessage"));
        string reference = name.Contains('/') ? name : $"{Required(JournalDevice, IecText.Get("IecLogicalDevice"))}/{name}";
        var start = DateTimeOffset.ParseExact(JournalStart, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
        var end = DateTimeOffset.ParseExact(JournalEnd, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
        if (end < start) throw new FormatException(IecText.Get("IecEndTimeMustBeOnOrAfterStart"));
        string query = $"{reference}|{start:O}|{end:O}";
        if (next && (_journalCursor is null || !JournalHasMore || query != _journalQuery))
            throw new InvalidOperationException(IecText.Get("IecTheCursorHasExpiredOrTheQueryChanged"));
        if (!next) { JournalRows.Clear(); _journalCursor = null; JournalHasMore = false; _journalQuery = query; }
        var result = await _client.ReadIec61850JournalAsync(reference, start, end, next ? _journalCursor : null, token);
        if (result.ResultData is MmsJournalResult page)
        {
            foreach (var entry in page.Entries)
                JournalRows.Add(new(Convert.ToHexString(entry.EntryIdentifier),
                    IecText.Get("IecVariables", entry.OccurrenceTime.ToDisplayString(), entry.Variables.Count, entry.Annotation), entry));
            _journalCursor = page.NextCursor;
            JournalHasMore = result.Status && page.MoreFollows && page.NextCursor is not null;
        }
        ShowResult(next ? IecText.Get("IecContinueJournalQuery") : IecText.Get("IecQueryJournal"), result);
    }

    /// <summary>核对控制对象和请求参数，操作前确认，将完成状态写入当前工作区。</summary>
    private async Task ControlAsync(string action, CancellationToken token)
    {
        var control = _control ?? throw new InvalidOperationException(IecText.Get("IecViewTheControlModelFirstMessage"));
        if (control.Descriptor.ObjectReference != ControlReference.Trim()) throw new InvalidOperationException(IecText.Get("IecTheControlObjectChangedViewTheModelAgain"));
        long started = Stopwatch.GetTimestamp();
        if (action == "ControlStatus")
        {
            var status = await control.ReadStatusAsync(token);
            ShowResult(ActionLabel(action), new(status.IsSuccess, status.Message, Elapsed(started), status));
            return;
        }
        Iec61850ControlActionResult result;
        if (action == "CancelControl") result = await control.CancelAsync(token);
        else
        {
            Iec61850ControlValue value = ControlKind switch
            {
                "Boolean" => Iec61850ControlValue.Boolean(bool.Parse(ControlValue)),
                "DoublePoint" => Iec61850ControlValue.DoublePoint(Enum.Parse<Iec61850DoublePointValue>(ControlValue, true)),
                "Integer" => Iec61850ControlValue.Integer(long.Parse(ControlValue, CultureInfo.InvariantCulture)),
                "Unsigned" => Iec61850ControlValue.Unsigned(ulong.Parse(ControlValue, CultureInfo.InvariantCulture)),
                "Analogue" => Iec61850ControlValue.Analogue(double.Parse(ControlValue, CultureInfo.InvariantCulture)),
                _ => throw new FormatException(IecText.Get("IecSelectAControlValueType"))
            };
            var request = new Iec61850ControlRequest
            {
                ControlValue = value,
                Origin = Iec61850Origin.FromText("Snet.PQDIF.Demo"),
                Test = ControlTest,
                InterlockCheck = InterlockCheck,
                SynchroCheck = SynchroCheck,
                AutoSelect = true,
                CommandTerminationTimeout = TimeSpan.FromMilliseconds(RequestTimeout)
            };
            if (action == "SelectControl")
            {
                result = control.Descriptor.IsEnhanced ? await control.SelectWithValueAsync(request, token) : await control.SelectAsync(request, token);
            }
            else
            {
                if (!await ConfirmAsync(IecText.Get("IecConfirmDeviceControl", ControlReference, ControlKind, ControlValue, control.Descriptor.ControlModel, ControlTest))) return;
                started = Stopwatch.GetTimestamp();
                result = await control.OperateAsync(request, token);
            }
        }
        OnPropertyChanged(nameof(ControlSummary));
        ShowResult(ActionLabel(action), new(result.IsSuccess,
            IecText.Get("IecStateAcceptedTerminatedPositiveTermination", result.CompletionState, result.RequestAccepted, result.CommandTerminationReceived, result.PositiveTermination, result.ClientError, result.AddCause),
            Elapsed(started), result));
    }

    /// <summary>将设备报告、SOE 与二层报文投影到最近两千条事件历史。</summary>
    private void AddEvent(Iec61850EventData data)
    {
        string signal = "", deviceTime = IecText.Get("IecUnavailable"), reason = data.Message, value = "";
        switch (data.Data)
        {
            case Iec61850SoeEvent soe:
                signal = soe.Signal.Reference;
                deviceTime = soe.Signal.HasTimestamp ? soe.Signal.Timestamp : IecText.Get("IecUnavailable");
                reason = soe.Signal.Reason; value = soe.Signal.Value;
                break;
            case MmsReportFrame report:
                reason = data.Status ? IecText.Get("IecCompleteRcbReport") : data.Message;
                value = IecText.Get("IecValues", report.Values.Count);
                break;
            case GooseFrame goose:
                signal = goose.Pdu.DataSetReference;
                deviceTime = goose.Pdu.Timestamp.ToString();
                value = IecText.Get("IecStnumSqnumValues", goose.Pdu.StateNumber, goose.Pdu.SequenceNumber, goose.Pdu.Values.Count);
                _gooseObserved[data.Reference] = data.ReceivedAt.ToLocalTime().ToString("HH:mm:ss.fff");
                RefreshSubscriptions();
                break;
            default: value = data.Data.ToString() ?? ""; break;
        }
        Events.Insert(0, new(++_eventSequence, data.EventType.ToString(), data.Reference, signal, deviceTime,
            data.ReceivedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz"), data.Status ? reason : IecText.Get("IecFailed") + reason, value, data));
        if (Events.Count > 2000) { Events.RemoveAt(2000); _trimmedHistory++; }
    }

    /// <summary>按当前筛选导出包含 BOM 的 UTF-8 CSV，失败保留旧文件。</summary>
    private async Task ExportSoeAsync(CancellationToken token)
    {
        var dialog = new SaveFileDialog { Title = IecText.Get("IecExportFilteredLocalSoeEvents"), FileName = "soe.csv", Filter = IecText.Get("IecCsvFilesCsv") };
        if (dialog.ShowDialog() != true) return;
        long started = Stopwatch.GetTimestamp();
        var csv = new StringBuilder(IecText.Get("IecSoeCsvHeader"));
        foreach (EventRow row in SoeEvents)
            csv.AppendLine(string.Join(",", new[] { row.Index.ToString(), row.Kind, row.Reference, row.Signal, row.DeviceTime, row.ReceivedAt, row.Reason, row.Value }.Select(DemoData.Csv)));
        await DemoData.ExportFileAsync(dialog.FileName, async stream =>
        {
            await using var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true);
            await writer.WriteAsync(csv.ToString().AsMemory(), token);
        }, token);
        ShowResult(IecText.Get("IecExportSoe"), new(true, dialog.FileName, Elapsed(started)));
    }
}
