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
            IecSettings,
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
        LastResult = $"正在执行：{ActionLabel(action)}…";
        try
        {
            if (HasInputErrors) throw new FormatException("输入存在无效数值，请先修正红色输入框。");
            await _statusRefresh;
            await ExecuteAsync(action, cancellation.Token);
        }
        catch (OperationCanceledException ex)
        { DemoLog.Write("Cancelled", action, new { OperationId = _operationId }, ex, false); ShowResult(ActionLabel(action), new(false, "操作已取消", Elapsed(started))); }
        catch (Exception ex)
        { DemoLog.Write("Exception", action, new { OperationId = _operationId }, ex, false); ShowResult(ActionLabel(action), new(false, ex.Message, Elapsed(started))); }
        finally
        {
            await RefreshStatusAsync();
            DemoLog.Write("Complete", action, new { OperationId = _operationId, TotalMilliseconds = Elapsed(started), LastResult });
            _operationCancellation = null;
            IsBusy = false;
        }
    }

    private static int Elapsed(long started) => (int)Math.Min(int.MaxValue, Stopwatch.GetElapsedTime(started).TotalMilliseconds);

    private static string ActionLabel(string action) => action switch
    {
        "Connect" => "连接设备",
        "Disconnect" => "断开连接",
        "Reconnect" => "重连通道",
        "Status" => "刷新连接状态",
        "Browse" => "在线模型浏览",
        "ImportModel" => "导入离线模型",
        "ExportModel" => "导出模型",
        "UseNode" => "送入节点读写",
        "Read" => "读取节点",
        "Write" => "写入节点",
        "SubscribeRcb" => "订阅 RCB",
        "UnsubscribeRcb" => "退订 RCB",
        "SubscribeGoose" => "订阅 GOOSE",
        "UnsubscribeGoose" => "退订 GOOSE",
        "Adapters" => "枚举抓包网卡",
        "Capture" => "二层抓包",
        "DataSetDirectory" => "数据集目录",
        "DataSetRead" => "读取数据集",
        "DataSetCreate" => "创建数据集",
        "DataSetDelete" => "删除数据集",
        "FileDirectory" => "设备文件目录",
        "Download" => "下载文件",
        "Rename" => "重命名文件",
        "Obtain" => "ObtainFile 上传",
        "DeleteFile" => "删除设备文件",
        "JournalNames" => "查询 Journal 名称",
        "JournalRead" => "查询 Journal",
        "JournalNext" => "续查 Journal",
        "ReadBlock" => "读取控制块",
        "OpenControl" => "查看控制模型",
        "ControlStatus" => "读取控制状态",
        "SelectControl" => "选择控制对象",
        "OperateControl" => "执行控制",
        "CancelControl" => "取消选择",
        "ExportSoe" => "导出 SOE",
        "SearchSoe" => "查询本地 SOE",
        "ClearEvents" => "清空本地事件",
        "OpenLogs" => "打开日志目录",
        "ExportLogs" => "导出诊断包",
        _ => action
    };

    private async Task ExecuteAsync(string action, CancellationToken token)
    {
        if (await ExecuteIec60870Async(action, token)) return;
        switch (action)
        {
            case "Connect":
            case "Reconnect":
                if (!IsSerial && (!IPAddress.TryParse(Host.Trim(), out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork))
                    throw new FormatException("请输入有效的 IPv4 地址。");
                if (Port is < 1 or > 65535 || ConnectTimeout <= 0 || RequestTimeout <= 0)
                    throw new FormatException("端口范围为 1–65535，超时须大于 0 毫秒。");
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
                if (browse.ResultData is Iec61850ModelBrowseResult model) ApplyModel(model.Model, "在线发现");
                ShowResult(ActionLabel(action), browse);
                break;
            case "ImportModel": await ImportModelAsync(token); break;
            case "ExportModel": await ExportModelAsync(token); break;
            case "UseNode":
                if (SelectedNode is not { Fc.Length: > 0 } node) throw new InvalidOperationException("请先选择一个 DA 节点。");
                NodeReference = node.Reference; NodeFc = Enum.Parse<Iec61850FunctionalConstraint>(node.Fc);
                if (node.Detail is LiveIedDataAttributeModel attribute)
                {
                    var type = attribute.MmsType.ToLowerInvariant();
                    NodeType = DemoData.ValueTypes.First(x => x.Name == (type.Contains("bool") ? "Boolean" :
                        type.Contains("unsigned") ? "UInt64" : type.Contains("integer") ? "Int64" :
                        type.Contains("string") ? "VisibleString" : type.Contains("octet") ? "OctetString" : "Double"));
                }
                PageIndex = 2;
                ShowResult(ActionLabel(action), new(true, "已填入引用与 FC，请核对数据类型。", 0, node.Detail));
                break;
            case "Read":
                ShowResult(ActionLabel(action), await ((IRead)_client).ReadAsync(
                    new Address(new AddressDetails(NodeAddress(), NodeType.DataType)), token));
                break;
            case "Write":
                var address = NodeAddress();
                var value = DemoData.ParseValue(NodeType.Name, WriteValue);
                if (!await ConfirmAsync($"将写入 {address}\n类型：{NodeType.Name}\n值：{WriteValue}")) return;
                ShowResult(ActionLabel(action), await ((IWrite)_client).WriteAsync(
                    new ConcurrentDictionary<string, object> { [address] = value }, token));
                break;
            case "SubscribeRcb":
            case "UnsubscribeRcb":
                var rcb = Required(RcbReference, "RCB 引用");
                var rcbResult = action == "SubscribeRcb" ? await _client.SubscribeIec61850RcbAsync(rcb, token)
                    : await _client.UnsubscribeIec61850RcbAsync(rcb, token);
                if (rcbResult.Status)
                { if (action == "SubscribeRcb") _rcbSubscriptions.Add(rcb); else _rcbSubscriptions.Remove(rcb); }
                RefreshSubscriptions(); ShowResult(ActionLabel(action), rcbResult);
                break;
            case "SubscribeGoose":
            case "UnsubscribeGoose":
                var goose = Required(GooseReference, "GoCB 引用");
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
                        $"{p.Decoded.Source} → {p.Decoded.Destination} · APPID {p.Decoded.AppId:X4} · 值 {p.Decoded.ValueCount} · {p.Decoded.Detail}", p));
                ShowResult(ActionLabel(action), capture);
                break;
            case "DataSetDirectory":
                var directory = await _client.GetIec61850DataSetDirectoryAsync(Required(DataSetReference, "数据集引用"), token);
                DataSetRows.Clear();
                if (directory.ResultData is MmsDataSetDirectoryResult ds)
                    foreach (var member in ds.Members) DataSetRows.Add(new(member.MmsReference, member.FunctionalConstraint, member));
                ShowResult(ActionLabel(action), directory);
                break;
            case "DataSetRead":
                var read = await _client.ReadIec61850DataSetAsync(Required(DataSetReference, "数据集引用"), token);
                DataSetRows.Clear();
                if (read.ResultData is IReadOnlyList<MmsReadResult> values)
                    for (int i = 0; i < values.Count; i++) DataSetRows.Add(new($"成员 {i + 1}", values[i].IsSuccess && values[i].Value is { } v
                        ? MmsDataValueRenderer.ToCompactString(v) : "失败：" + values[i].Message, values[i]));
                ShowResult(ActionLabel(action), read);
                break;
            case "DataSetCreate":
                var members = DataSetMembers.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(DemoData.ParseMember).ToArray();
                if (members.Length == 0) throw new FormatException("至少填写一个成员。");
                ShowResult(ActionLabel(action), await _client.CreateIec61850DataSetAsync(Required(DataSetReference, "数据集引用"), members, token));
                break;
            case "DataSetDelete":
                if (await ConfirmAsync($"删除远端数据集：{Required(DataSetReference, "数据集引用")}"))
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
                if (await ConfirmAsync($"重命名远端文件：{Required(CurrentFileName, "当前文件名")}\n新名称：{Required(NewFileName, "新文件名")}"))
                    ShowResult(ActionLabel(action), await _client.RenameIec61850FileAsync(CurrentFileName, NewFileName, token));
                break;
            case "Obtain":
                Required(ObtainDestination, "远端目标文件名");
                var uploadDialog = new OpenFileDialog { Title = "选择通过 ObtainFile 发送的本地文件" };
                if (uploadDialog.ShowDialog() == true && await ConfirmAsync($"上传本地文件：{uploadDialog.FileName}\n远端目标：{ObtainDestination}"))
                    ShowResult(ActionLabel(action), await _client.ObtainIec61850FileAsync(uploadDialog.FileName, ObtainDestination, token));
                break;
            case "DeleteFile":
                if (await ConfirmAsync($"删除远端文件：{Required(CurrentFileName, "当前文件名")}"))
                    ShowResult(ActionLabel(action), await _client.DeleteIec61850FileAsync(CurrentFileName, token));
                break;
            case "JournalNames":
                var names = await _client.GetIec61850JournalNamesAsync(Required(JournalDevice, "逻辑设备"), token);
                JournalNames.Clear();
                if (names.ResultData is MmsNameListResult list) foreach (var name in list.Names) JournalNames.Add(name);
                JournalName = JournalNames.FirstOrDefault() ?? "";
                ShowResult(ActionLabel(action), names);
                break;
            case "JournalRead": case "JournalNext": await ReadJournalAsync(action == "JournalNext", token); break;
            case "ReadBlock":
                ShowResult(ActionLabel(action), await _client.ReadIec61850ControlBlockAsync(Required(BlockDevice, "逻辑设备"),
                    Required(BlockNode, "逻辑节点"), BlockFc, Required(BlockName, "控制块名称"), token));
                break;
            case "OpenControl":
                if (_control is not null) { await _control.DisposeAsync(); _control = null; }
                ControlSummary = "尚未取得控制模型";
                var control = await _client.OpenIec61850ControlAsync(Required(ControlReference, "控制对象引用"), token);
                if (control.Status && control.ResultData is Iec61850ControlObjectSession session)
                {
                    _control = session; UpdateControlSummary();
                    ShowResult(ActionLabel(action), new(control.Status, control.Message ?? "", control.RunTime, session.Descriptor));
                }
                else ShowResult(ActionLabel(action), control);
                break;
            case "SelectControl":
            case "OperateControl":
            case "CancelControl":
            case "ControlStatus":
                await ControlAsync(action, token); break;
            case "SearchSoe": SoeEvents.Refresh(); ShowResult(ActionLabel(action), new(true, $"本地匹配 {SoeEvents.Cast<object>().Count()} 条", 0)); break;
            case "ExportSoe": await ExportSoeAsync(token); break;
            case "ClearEvents": Events.Clear(); ShowResult(ActionLabel(action), new(true, "已清空本地历史，不影响远端订阅。", 0)); break;
            case "OpenLogs":
                Process.Start(new ProcessStartInfo(DemoLog.DirectoryPath) { UseShellExecute = true });
                ShowResult("打开日志目录", new(true, DemoLog.DirectoryPath, 0));
                break;
            case "ExportLogs":
                var logDialog = new SaveFileDialog { Title = "导出当天全部诊断日志", FileName = $"IEC61850-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip", Filter = "诊断包|*.zip" };
                if (logDialog.ShowDialog() == true)
                {
                    var logStarted = Stopwatch.GetTimestamp();
                    await DemoLog.ExportAsync(logDialog.FileName, token);
                    ShowResult("导出诊断包", new(true, logDialog.FileName, Elapsed(logStarted)));
                }
                break;
            default: throw new ArgumentException("未知界面操作：" + action);
        }
        if (LastResult.StartsWith("正在执行：", StringComparison.Ordinal)) LastResult = "操作未执行";
    }

    private async Task<OperateResult> DisconnectAsync(CancellationToken token)
    {
        var result = await _client.OffAsync(true, token);
        _control = null;
        ControlSummary = "请先查看控制模型";
        _rcbSubscriptions.Clear(); _gooseSubscriptions.Clear(); _gooseObserved.Clear();
        RefreshSubscriptions();
        return result;
    }

    private string NodeAddress()
    {
        string reference = Required(NodeReference, "对象引用");
        if (reference.EndsWith(']')) return reference;
        if (!DemoData.FunctionalConstraints.Contains(NodeFc)) throw new FormatException("请选择有效 FC。");
        return $"{reference}[{NodeFc}]";
    }

    private string AdapterName() => SelectedAdapter?.Name ?? throw new InvalidOperationException("请先刷新网卡并明确选择抓包网卡。");
    private static string Required(string value, string name) => !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new FormatException($"请填写{name}。");
    private static Task<bool> ConfirmAsync(string message) => Snet.Windows.Controls.message.MessageBox.Show(
        message, "确认远端操作", Snet.Windows.Controls.@enum.MessageBoxButton.OKCancel, Snet.Windows.Controls.@enum.MessageBoxImage.Exclamation);

    private void ShowResult(string operation, OperateResult result)
    {
        DemoLog.Write("End", operation, new { OperationId = _operationId, result.Status, result.Message, result.RunTime, ResultData = result.ResultData }, success: result.Status);
        LastSuccess = result.Status;
        LastMilliseconds = result.RunTime;
        LastResult = $"{operation} · {(result.Status ? "成功" : "失败")} · 实际用时 {result.RunTime} ms · {result.Message}";
        ResultText = DemoData.Format(result.ResultData);
        Operations.Insert(0, new(DateTime.Now.ToString("HH:mm:ss.fff"), operation, result.Status ? "成功" : "失败", result.RunTime, result.Message ?? ""));
        if (Operations.Count > 500) Operations.RemoveAt(500);
    }

    private void ApplyModel(LiveIedModelDiscoveryDocument model, string source)
    {
        _model = model;
        ModelNodes.Clear(); foreach (var root in DemoData.BuildTree(model)) ModelNodes.Add(root);
        LogicalDevices.Clear(); foreach (var ld in model.LogicalDevices) LogicalDevices.Add(ld.MmsDomain);
        JournalDevice = LogicalDevices.FirstOrDefault() ?? "";
        ModelSummary = $"{source} · {model.Host}:{model.Port} · LD {model.Coverage.LogicalDeviceCount} / LN {model.Coverage.LogicalNodeCount} / DA {model.Coverage.DataAttributeCount} · 警告 {model.Warnings.Count}";
        RefreshSubscriptions();
    }

    private void RefreshSubscriptions()
    {
        RcbRows.Clear();
        foreach (var r in _model?.ReportControls ?? [])
            RcbRows.Add(new(r.Reference, r.ReportId, r.Buffered, r.EnabledState, _rcbSubscriptions.Contains(r.Reference) ? "已登记" : "未订阅",
                r.TriggerOptions, r.BufferTimeMs, r.IntegrityPeriodMs));
        foreach (var r in _rcbSubscriptions.Where(r => RcbRows.All(row => row.Reference != r)))
            RcbRows.Add(new(r, "", false, "未读回", "已登记", "", "", ""));
        GooseRows.Clear();
        foreach (var g in _model?.GooseControlBlocks ?? [])
            GooseRows.Add(new(g.Reference, "模型发现", _gooseSubscriptions.Contains(g.Reference) ? "已登记" : "未订阅",
                _gooseObserved.GetValueOrDefault(g.Reference, "未收到帧"), g.DataSetReference, g.ControlId));
        foreach (var g in _gooseSubscriptions.Where(g => GooseRows.All(row => row.Reference != g)))
            GooseRows.Add(new(g, "手动引用", "已登记", _gooseObserved.GetValueOrDefault(g, "未收到帧"), "", ""));
    }

    private async Task ImportModelAsync(CancellationToken token)
    {
        var dialog = new OpenFileDialog { Title = "导入本客户端导出的离线模型", Filter = "IEC61850 模型 (*.json)|*.json" };
        if (dialog.ShowDialog() != true) return;
        long started = Stopwatch.GetTimestamp();
        await using var file = File.OpenRead(dialog.FileName);
        var model = await JsonSerializer.DeserializeAsync<LiveIedModelDiscoveryDocument>(file, DemoData.JsonOptions, token)
            ?? throw new InvalidDataException("模型为空。");
        if (model.LogicalDevices.Count == 0) throw new InvalidDataException("文件不包含逻辑设备。");
        ApplyModel(model, "离线导入（不代表当前连接设备）");
        ShowResult("导入离线模型", new(true, "仅载入本地模型，未修改设备。", Elapsed(started), model.Coverage));
    }

    private async Task ExportModelAsync(CancellationToken token)
    {
        if (_model is null) throw new InvalidOperationException("请先在线浏览或导入模型。");
        var dialog = new SaveFileDialog { Title = "导出发现模型", FileName = "iec61850-model.json", Filter = "JSON 模型|*.json" };
        if (dialog.ShowDialog() != true) return;
        long started = Stopwatch.GetTimestamp();
        await File.WriteAllTextAsync(dialog.FileName, DemoData.Format(_model), new UTF8Encoding(false), token);
        ShowResult("导出模型", new(true, dialog.FileName, Elapsed(started)));
    }

    private async Task DownloadAsync(CancellationToken token)
    {
        var remote = Required(CurrentFileName, "当前远端文件名");
        var dialog = new SaveFileDialog { Title = "下载设备文件", FileName = Path.GetFileName(remote.Replace('\\', '/')), Filter = "全部文件|*.*" };
        if (dialog.ShowDialog() != true) return;
        string temporary = dialog.FileName + ".part-" + Guid.NewGuid().ToString("N");
        try
        {
            OperateResult result;
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                result = await _client.DownloadIec61850FileAsync(remote, stream, token);
            if (result.Status) File.Move(temporary, dialog.FileName, true);
            ShowResult("下载文件", result);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private async Task ReadJournalAsync(bool next, CancellationToken token)
    {
        string name = Required(JournalName, "Journal 名称");
        string reference = name.Contains('/') ? name : $"{Required(JournalDevice, "逻辑设备")}/{name}";
        var start = DateTimeOffset.ParseExact(JournalStart, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
        var end = DateTimeOffset.ParseExact(JournalEnd, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
        if (end < start) throw new FormatException("终点不能早于起点。");
        string query = $"{reference}|{start:O}|{end:O}";
        if (next && (_journalCursor is null || !JournalHasMore || query != _journalQuery))
            throw new InvalidOperationException("没有有效续查游标，或查询条件已改变；请重新查询。");
        if (!next) { JournalRows.Clear(); _journalCursor = null; JournalHasMore = false; _journalQuery = query; }
        var result = await _client.ReadIec61850JournalAsync(reference, start, end, next ? _journalCursor : null, token);
        if (result.ResultData is MmsJournalResult page)
        {
            foreach (var entry in page.Entries)
                JournalRows.Add(new(Convert.ToHexString(entry.EntryIdentifier),
                    $"{entry.OccurrenceTime.ToDisplayString()} · 变量 {entry.Variables.Count} · {entry.Annotation}", entry));
            _journalCursor = page.NextCursor;
            JournalHasMore = result.Status && page.MoreFollows && page.NextCursor is not null;
        }
        ShowResult(next ? "续查 Journal" : "查询 Journal", result);
    }

    private void UpdateControlSummary()
    {
        if (_control is { } c) ControlSummary = $"{c.Descriptor.ControlModel} · CDC {c.Descriptor.Cdc} · {(c.IsSelected ? "已选择" : "未选择")} · 模型证据：{c.Descriptor.DiscoveryEvidence}";
    }

    private async Task ControlAsync(string action, CancellationToken token)
    {
        var control = _control ?? throw new InvalidOperationException("请先查看控制模型。");
        if (control.Descriptor.ObjectReference != ControlReference.Trim()) throw new InvalidOperationException("控制对象已改变，请重新查看模型。");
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
                _ => throw new FormatException("请选择控制值类型。")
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
                if (!await ConfirmAsync($"执行设备控制：{ControlReference}\n值：{ControlKind} / {ControlValue}\n模型：{control.Descriptor.ControlModel}\nTest：{ControlTest}")) return;
                started = Stopwatch.GetTimestamp();
                result = await control.OperateAsync(request, token);
            }
        }
        UpdateControlSummary();
        ShowResult(ActionLabel(action), new(result.IsSuccess,
            $"状态 {result.CompletionState}；接受 {result.RequestAccepted}；终结 {result.CommandTerminationReceived}；正终结 {result.PositiveTermination}；{result.ClientError} {result.AddCause}",
            Elapsed(started), result));
    }

    private void AddEvent(Iec61850EventData data)
    {
        string signal = "", deviceTime = "未提供", reason = data.Message, value = "";
        switch (data.Data)
        {
            case Iec61850SoeEvent soe:
                signal = soe.Signal.Reference;
                deviceTime = soe.Signal.HasTimestamp ? soe.Signal.Timestamp : "未提供";
                reason = soe.Signal.Reason; value = soe.Signal.Value;
                break;
            case MmsReportFrame report:
                reason = data.Status ? "完整 RCB 报告" : data.Message;
                value = $"值 {report.Values.Count}";
                break;
            case GooseFrame goose:
                signal = goose.Pdu.DataSetReference;
                deviceTime = goose.Pdu.Timestamp.ToString();
                value = $"stNum={goose.Pdu.StateNumber}, sqNum={goose.Pdu.SequenceNumber}, 值 {goose.Pdu.Values.Count}";
                _gooseObserved[data.Reference] = data.ReceivedAt.ToLocalTime().ToString("HH:mm:ss.fff");
                RefreshSubscriptions();
                break;
            default: value = data.Data.ToString() ?? ""; break;
        }
        Events.Insert(0, new(++_eventSequence, data.EventType.ToString(), data.Reference, signal, deviceTime,
            data.ReceivedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz"), data.Status ? reason : "失败：" + reason, value, data));
        if (Events.Count > 2000) { Events.RemoveAt(2000); _trimmedHistory++; }
    }

    private async Task ExportSoeAsync(CancellationToken token)
    {
        var dialog = new SaveFileDialog { Title = "导出筛选后的本地 SOE", FileName = "soe.csv", Filter = "CSV 文件|*.csv" };
        if (dialog.ShowDialog() != true) return;
        long started = Stopwatch.GetTimestamp();
        var csv = new StringBuilder("序号,类别,RCB引用,变量引用,设备发生时间,客户端接收时间,包含原因,值\r\n");
        foreach (EventRow row in SoeEvents)
            csv.AppendLine(string.Join(",", new[] { row.Index.ToString(), row.Kind, row.Reference, row.Signal, row.DeviceTime, row.ReceivedAt, row.Reason, row.Value }.Select(DemoData.Csv)));
        await File.WriteAllTextAsync(dialog.FileName, csv.ToString(), new UTF8Encoding(true), token);
        ShowResult("导出 SOE", new(true, dialog.FileName, Elapsed(started)));
    }
}
