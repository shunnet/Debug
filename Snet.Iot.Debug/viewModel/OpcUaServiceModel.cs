using CommunityToolkit.Mvvm.Input;
using Opc.Ua;
using Snet.Core.handler;
using Snet.Model.data;
using Snet.Opc.core;
using Snet.Opc.ua.service;
using Snet.Utility;
using Snet.Windows.Controls.data;
using Snet.Windows.Controls.handler;
using Snet.Windows.Core.mvvm;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;

namespace Snet.Iot.Debug.viewModel
{
    /// <summary>OPC UA 服务端调试、节点管理及导入模型。</summary>
    public sealed class OpcUaServiceModel : BindNotify, IDisposable, IAsyncDisposable
    {
        private readonly Task initializationTask;
        private int disposed;

        /// <summary>启动本页独立的数据与诊断队列，所有命令等待初始化完成。</summary>
        public OpcUaServiceModel()
        {
            // 界面消息处理
            uiMessage_DataEvent.OnInfoEventAsync += (object? sender, Model.data.EventInfoResult e) =>
            {
                DataEvent = e.Message ?? string.Empty;
                return Task.CompletedTask;
            };
            uiMessage_InfoEvent.OnInfoEventAsync += (object? sender, Model.data.EventInfoResult e) =>
            {
                InfoEvent = e.Message ?? string.Empty;
                return Task.CompletedTask;
            };
            initializationTask = InitializeMessageHandlersAsync();
        }

        /// <summary>依次启动消息队列，避免页面关闭时遗留启动任务。</summary>
        private async Task InitializeMessageHandlersAsync()
        {
            await uiMessage_DataEvent.StartAsync();
            await uiMessage_InfoEvent.StartAsync();
        }

        /// <summary>
        /// ui信息处理器
        /// </summary>
        private readonly UiMessageHandler uiMessage_InfoEvent = new($"InfoEvent·{Guid.NewGuid()}");
        private readonly UiMessageHandler uiMessage_DataEvent = new($"DataEvent·{Guid.NewGuid()}");
        /// <summary>
        /// DAQ对象
        /// </summary>
        public OpcUaServiceOperate? Communication { get; set; }
        /// <summary>
        /// 导出的文件名
        /// </summary>
        public string FileName { get; set; } = string.Empty;

        /// <summary>
        /// 选中的下标
        /// </summary>
        public int TabSelectedIndex
        {
            get => GetProperty(() => TabSelectedIndex);
            set => SetProperty(() => TabSelectedIndex, value);
        }

        /// <summary>
        /// 是否闪烁
        /// </summary>
        public bool DeviceStatusFlashing
        {
            get => GetProperty(() => DeviceStatusFlashing);
            set => SetProperty(() => DeviceStatusFlashing, value);
        }

        /// <summary>
        /// 设备状态常亮 绿色代表正常
        /// </summary>
        public bool DeviceStatusChangLiang
        {
            get => GetProperty(() => DeviceStatusChangLiang);
            set => SetProperty(() => DeviceStatusChangLiang, value);
        }

        /// <summary>
        /// LED 颜色
        /// </summary>
        public System.Windows.Media.Color LedColor
        {
            get => ledColor;
            set => SetProperty(ref ledColor, value);
        }
        private System.Windows.Media.Color ledColor = System.Windows.Media.Colors.Green;

        /// <summary>
        /// 基础数据
        /// </summary>
        public OpcUaServiceData.Basics BasicsData
        {
            get => basicsData;
            set => SetProperty(ref basicsData, value);
        }
        private OpcUaServiceData.Basics basicsData = new();

        /// <summary>
        /// 数据类型
        /// </summary>
        public int DataType
        {
            get => dataType;
            set => SetProperty(ref dataType, value);
        }
        private int dataType = 21;

        /// <summary>
        /// 节点地址
        /// </summary>
        public string DotAddress
        {
            get => GetProperty(() => DotAddress);
            set => SetProperty(() => DotAddress, value);
        }
        /// <summary>
        /// 写入数据
        /// </summary>
        public string WriteInData
        {
            get => GetProperty(() => WriteInData);
            set => SetProperty(() => WriteInData, value);
        }

        /// <summary>
        /// 文件夹名称
        /// </summary>
        public string FolderName
        {
            get => GetProperty(() => FolderName);
            set => SetProperty(() => FolderName, value);
        }
        /// <summary>
        /// 下拉框数据源
        /// </summary>
        public ObservableCollection<ComboBoxModel> ComboBoxItemsSource
        {
            get => _ComboBoxItemsSource;
            set => SetProperty(ref _ComboBoxItemsSource, value);
        }
        private ObservableCollection<ComboBoxModel> _ComboBoxItemsSource = new ObservableCollection<ComboBoxModel>();

        /// <summary>
        /// 下拉框数选中的数据
        /// </summary>
        public ComboBoxModel? ComboBoxSelectedItem
        {
            get => GetProperty(() => ComboBoxSelectedItem);
            set => SetProperty(() => ComboBoxSelectedItem, value);
        }
        /// <summary>
        /// 信息事件
        /// </summary>
        public string InfoEvent
        {
            get => GetProperty(() => InfoEvent);
            set => SetProperty(() => InfoEvent, value);
        }

        /// <summary>
        /// 数据事件
        /// </summary>
        public string DataEvent
        {
            get => GetProperty(() => DataEvent);
            set => SetProperty(() => DataEvent, value);
        }



        /// <summary>将单组或多组节点变化送入数据页，字节数组使用十六进制。</summary>
        private async Task Daq_OnDataEventAsync(object? sender, EventDataResult e)
        {
            if (e.GetDetails(out string? message, out ConcurrentDictionary<string, AddressValue>? data) && data is not null)
            {
                foreach (var item in data)
                {
                    switch (item.Value.AddressDataType)
                    {
                        case Model.@enum.DataType.ByteArray when item.Value.ResultValue is byte[] bytes:
                            await uiMessage_DataEvent.ShowAsync($"{e.Message}\r\n键：{item.Key}\r\n值：{ByteHandler.ByteToHexString(bytes, ' ')}\r\n消息：{item.Value.Message}\r\n");
                            break;
                        default:
                            if (item.Value.AddressDataType.ToString().Contains("Array"))
                            {
                                await uiMessage_DataEvent.ShowAsync($"{e.Message}\r\n键：{item.Key}\r\n值：{item.Value.ResultValue.ToJson()}\r\n消息：{item.Value.Message}\r\n");
                            }
                            else
                            {
                                await uiMessage_DataEvent.ShowAsync($"{e.Message}\r\n键：{item.Key}\r\n值：{item.Value.ResultValue}\r\n消息：{item.Value.Message}\r\n");
                            }
                            break;
                    }
                }
            }
            else if (e.GetDetails(out message, out List<ConcurrentDictionary<string, AddressValue>>? datas) && datas is not null)
            {
                foreach (var items in datas)
                {
                    foreach (var item in items)
                    {
                        switch (item.Value.AddressDataType)
                        {
                            case Model.@enum.DataType.ByteArray when item.Value.ResultValue is byte[] bytes:
                                await uiMessage_DataEvent.ShowAsync($"{e.Message}\r\n键：{item.Key}\r\n值：{ByteHandler.ByteToHexString(bytes)}\r\n消息：{item.Value.Message}\r\n");
                                break;
                            default:
                                if (item.Value.AddressDataType.ToString().Contains("Array"))
                                {
                                    await uiMessage_DataEvent.ShowAsync($"{e.Message}\r\n键：{item.Key}\r\n值：{item.Value.ResultValue.ToJson()}\r\n消息：{item.Value.Message}\r\n");
                                }
                                else
                                {
                                    await uiMessage_DataEvent.ShowAsync($"{e.Message}\r\n键：{item.Key}\r\n值：{item.Value.ResultValue}\r\n消息：{item.Value.Message}\r\n");
                                }
                                break;
                        }
                    }
                }
            }
        }

        /// <summary>服务状态与异常进入信息页，不与节点数据混排。</summary>
        private async Task Daq_OnInfoEventAsync(object? sender, EventInfoResult e)
        {
            await uiMessage_InfoEvent.ShowAsync(e.ToJson(true));
        }



        // 同一页签的命令共用服务和文件夹状态。关闭时先禁止新命令，再等待在途操作。
        private readonly SemaphoreSlim operationGate = new(1, 1);

        /// <summary>串行执行服务命令，在界面显示前置条件和驱动错误，避免异步命令异常逃逸。</summary>
        private async Task RunCommandAsync(Func<Task> operation, bool requiresService = true, bool requiresAddress = false)
        {
            if (disposed != 0 || !await operationGate.WaitAsync(0)) return;
            try
            {
                await initializationTask;
                if (disposed != 0) return;
                if (requiresService && (Communication == null || !(await Communication.GetStatusAsync()).Status))
                {
                    TabSelectedIndex = 1;
                    await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue("请先打开连接") ?? "请先打开连接");
                    return;
                }
                if (requiresAddress && string.IsNullOrWhiteSpace(DotAddress))
                {
                    TabSelectedIndex = 1;
                    await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue("地址不能为空") ?? "地址不能为空");
                    return;
                }
                await operation();
            }
            catch (Exception ex)
            {
                TabSelectedIndex = 1;
                await uiMessage_InfoEvent.ShowAsync($"[ Error ] {ex.Message}");
            }
            finally
            {
                operationGate.Release();
            }
        }

        /// <summary>
        /// 打开
        /// </summary>
        public IAsyncRelayCommand On => p_On ??= new AsyncRelayCommand(OnAsync);
        IAsyncRelayCommand? p_On;
        /// <summary>启动服务并注册事件，重复打开不会重复订阅。</summary>
        public Task OnAsync() => RunCommandAsync(OnCoreAsync, requiresService: false);

        /// <summary>持有操作门时启动服务并注册事件，重复打开不会重复订阅。</summary>
        private async Task OnCoreAsync()
        {
            if (Communication == null)
            {
                Communication = new OpcUaServiceOperate(BasicsData);
            }

            OpcUaServiceOperate instance = Communication;
            instance.OnInfoEventAsync -= Daq_OnInfoEventAsync;
            instance.OnInfoEventAsync += Daq_OnInfoEventAsync;
            instance.OnDataEventAsync -= Daq_OnDataEventAsync;
            instance.OnDataEventAsync += Daq_OnDataEventAsync;
            var result = await instance.OnAsync();
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);

            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 关闭
        /// </summary>
        public IAsyncRelayCommand Off => p_Off ??= new AsyncRelayCommand(OffAsync);
        IAsyncRelayCommand? p_Off;
        /// <summary>停止服务，成功后清除失效的父级引用。</summary>
        public Task OffAsync() => RunCommandAsync(OffCoreAsync, requiresService: false);

        /// <summary>持有操作门时停止服务，成功后清除失效的父级引用。</summary>
        private async Task OffCoreAsync()
        {
            if (Communication == null)
            {
                return;  // 未启动，无需关闭
            }
            var result = await Communication.OffAsync();
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);
            if (result.Status)
            {
                ComboBoxSelectedItem = null;
                ComboBoxItemsSource.Clear();
                Communication.OnInfoEventAsync -= Daq_OnInfoEventAsync;
                Communication.OnDataEventAsync -= Daq_OnDataEventAsync;
            }

            DeviceStatusFlashing = (await Communication.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 读取
        /// </summary>
        public IAsyncRelayCommand Read => p_Read ??= new AsyncRelayCommand(ReadAsync);
        IAsyncRelayCommand? p_Read;
        /// <summary>读取指定地址并显示数据或失败原因。</summary>
        public Task ReadAsync() => RunCommandAsync(ReadCoreAsync, requiresAddress: true);

        /// <summary>持有操作门时读取指定地址并显示数据或失败原因。</summary>
        private async Task ReadCoreAsync()
        {
            OpcUaServiceOperate instance = GetCommunication();
            var result = await instance.ReadAsync(OrganizationAddress());
            await uiMessage_InfoEvent.ShowAsync(result.Status ? result.ResultData.ToJson(true) : result.Message ?? string.Empty);

            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 写入
        /// </summary>
        public IAsyncRelayCommand Write => p_Write ??= new AsyncRelayCommand(WriteAsync);
        IAsyncRelayCommand? p_Write;
        /// <summary>按选中的类型向当前地址写入值。</summary>
        public Task WriteAsync() => RunCommandAsync(WriteCoreAsync, requiresAddress: true);

        /// <summary>持有操作门时按选中的类型向当前地址写入值。</summary>
        private async Task WriteCoreAsync()
        {
            OpcUaServiceOperate instance = GetCommunication();
            ConcurrentDictionary<string, WriteModel> pairs = new ConcurrentDictionary<string, WriteModel>();
            Model.@enum.DataType dataType = (Model.@enum.DataType)DataType + 1;
            pairs.TryAdd(DotAddress, new WriteModel(WriteInData, dataType));
            await uiMessage_InfoEvent.ShowAsync((await instance.WriteAsync(pairs)).Message ?? string.Empty);

            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 创建
        /// </summary>
        public IAsyncRelayCommand Add => p_Add ??= new AsyncRelayCommand(AddAsync);
        IAsyncRelayCommand? p_Add;
        /// <summary>根据当前类型解析初始值并创建节点。</summary>
        public Task AddAsync() => RunCommandAsync(AddCoreAsync, requiresAddress: true);

        /// <summary>持有操作门时根据当前类型解析初始值并创建节点。</summary>
        private async Task AddCoreAsync()
        {
            OpcUaServiceOperate instance = GetCommunication();
            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;

            Model.@enum.DataType dataType = (Model.@enum.DataType)DataType + 1;
            BuiltInType type = new BuiltInType();
            object? value = null;

            try
            {
                switch (dataType)
                {
                    case Model.@enum.DataType.Bool:
                        type = BuiltInType.Boolean;
                        value = bool.Parse(WriteInData);
                        break;
                    case Model.@enum.DataType.Double:
                        type = BuiltInType.Double;
                        value = double.Parse(WriteInData, CultureInfo.InvariantCulture);
                        break;
                    case Model.@enum.DataType.Float:
                    case Model.@enum.DataType.Single:
                        type = BuiltInType.Float;
                        value = float.Parse(WriteInData, CultureInfo.InvariantCulture);
                        break;
                    case Model.@enum.DataType.Short:
                    case Model.@enum.DataType.Int16:
                        type = BuiltInType.Int16;
                        value = Int16.Parse(WriteInData, CultureInfo.InvariantCulture);
                        break;
                    case Model.@enum.DataType.Ushort:
                    case Model.@enum.DataType.UInt16:
                        type = BuiltInType.UInt16;
                        value = UInt16.Parse(WriteInData, CultureInfo.InvariantCulture);
                        break;
                    case Model.@enum.DataType.Int:
                    case Model.@enum.DataType.Int32:
                        type = BuiltInType.Int32;
                        value = Int32.Parse(WriteInData, CultureInfo.InvariantCulture);
                        break;
                    case Model.@enum.DataType.Uint:
                    case Model.@enum.DataType.UInt32:
                        type = BuiltInType.UInt32;
                        value = UInt32.Parse(WriteInData, CultureInfo.InvariantCulture);
                        break;
                    case Model.@enum.DataType.Long:
                    case Model.@enum.DataType.Int64:
                        type = BuiltInType.Int64;
                        value = Int64.Parse(WriteInData, CultureInfo.InvariantCulture);
                        break;
                    case Model.@enum.DataType.Ulong:
                    case Model.@enum.DataType.UInt64:
                        type = BuiltInType.UInt64;
                        value = UInt64.Parse(WriteInData, CultureInfo.InvariantCulture);
                        break;
                    case Model.@enum.DataType.String:
                    case Model.@enum.DataType.Char:
                        type = BuiltInType.String;
                        value = WriteInData ?? string.Empty;
                        break;
                }
            }
            catch (Exception ex)
            {
                await uiMessage_InfoEvent.ShowAsync($"{App.LanguageOperate.GetLanguageValue("数据格式不正确")}：{ex.Message}");
                return;
            }
            if (value == null)
            {
                await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue("默认值不能为空") ?? "默认值不能为空");
                return;
            }
            OperateResult operateResult = instance.CreateAddress(new List<Opc.core.AddressBody> { new Opc.core.AddressBody
                            {
                                AddressName=DotAddress,
                                Dynamic=false,
                                DefaultValue=value,
                                DataType=type,
                                AccessLevel=3,
                            } }, ComboBoxSelectedItem?.Value as FolderState);
            await uiMessage_InfoEvent.ShowAsync(operateResult.Message ?? string.Empty);
        }

        /// <summary>
        /// 移除
        /// </summary>
        public IAsyncRelayCommand Remove => p_Remove ??= new AsyncRelayCommand(RemoveAsync);
        IAsyncRelayCommand? p_Remove;
        /// <summary>从服务移除指定地址。</summary>
        public Task RemoveAsync() => RunCommandAsync(RemoveCoreAsync, requiresAddress: true);

        /// <summary>持有操作门时从服务移除指定地址。</summary>
        private async Task RemoveCoreAsync()
        {
            OpcUaServiceOperate instance = GetCommunication();
            OperateResult operateResult = instance.RemoveAddress(new List<Opc.core.AddressBody> { new Opc.core.AddressBody { AddressName = DotAddress, Dynamic = false } });
            await uiMessage_InfoEvent.ShowAsync(operateResult.Message ?? string.Empty);

            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 创建文件夹
        /// </summary>
        public IAsyncRelayCommand CreateFolder => p_CreateFolder ??= new AsyncRelayCommand(CreateFolderAsync);
        IAsyncRelayCommand? p_CreateFolder;
        /// <summary>创建子文件夹并在父级列表中选中它。</summary>
        public Task CreateFolderAsync() => RunCommandAsync(CreateFolderCoreAsync);

        /// <summary>持有操作门时创建子文件夹并在父级列表中选中它。</summary>
        private async Task CreateFolderCoreAsync()
        {
            OpcUaServiceOperate instance = GetCommunication();
            if (FolderName.IsNullOrEmpty())
            {
                await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue("父级名称不能为空") ?? "父级名称不能为空");
            }
            else
            {
                OperateResult operateResult = instance.CreateFolder(FolderName, ComboBoxSelectedItem?.Value as FolderState);
                if (operateResult.Status)
                {
                    Application? application = Application.Current;
                    if (application == null || operateResult.ResultData is not FolderState folder)
                        return;
                    await application.Dispatcher.InvokeAsync(delegate ()
                    {
                        // 首次创建（无选中父级）时 ComboBoxSelectedItem 为 null，键直接取 FolderName
                        string folderKey = ComboBoxSelectedItem is null
                            ? FolderName
                            : $"{ComboBoxSelectedItem.Key}.{FolderName}";
                        ComboBoxModel comboBox = new ComboBoxModel(folderKey, folder);
                        ComboBoxItemsSource.Add(comboBox);
                        ComboBoxSelectedItem = comboBox;
                    });

                    await uiMessage_InfoEvent.ShowAsync($"[ {FolderName} ] {App.LanguageOperate.GetLanguageValue("父级创建成功") ?? "父级创建成功"}");
                }
                else
                {
                    await uiMessage_InfoEvent.ShowAsync($"[ {FolderName} ] {App.LanguageOperate.GetLanguageValue("父级创建失败") ?? "父级创建失败"}，{operateResult.Message ?? string.Empty}");
                }
            }

            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 导入节点
        /// </summary>
        public IAsyncRelayCommand IncDot => p_IncDot ??= new AsyncRelayCommand(IncDotAsync);
        IAsyncRelayCommand? p_IncDot;
        /// <summary>读取受大小限制的节点文件并导入到选中的父级。</summary>
        public Task IncDotAsync() => RunCommandAsync(IncDotCoreAsync);

        /// <summary>持有操作门时读取受大小限制的节点文件并导入到选中的父级。</summary>
        private async Task IncDotCoreAsync()
        {
            OpcUaServiceOperate instance = GetCommunication();
            string file = SelectFiles("json");
            if (!string.IsNullOrEmpty(file))
            {
                const long maxImportBytes = 10 * 1024 * 1024;
                await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
                if (stream.Length > maxImportBytes)
                {
                    TabSelectedIndex = 1;
                    await uiMessage_InfoEvent.ShowAsync($"{App.LanguageOperate.GetLanguageValue("导入失败")} (> 10 MB)");
                    return;
                }
                using var reader = new StreamReader(stream);
                NodeBody? structuralBody = (await reader.ReadToEndAsync()).ToJsonEntity<NodeBody>();
                if (structuralBody == null)
                {
                    await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue("导入失败") ?? "导入失败");
                }
                else
                {
                    OperateResult operateResult = instance.IncAddress(structuralBody, ComboBoxSelectedItem?.Value as FolderState);
                    if (operateResult.Status)
                    {
                        await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue("导入成功") ?? "导入成功");
                    }
                    else
                    {
                        await uiMessage_InfoEvent.ShowAsync($"{App.LanguageOperate.GetLanguageValue("导入失败") ?? "导入失败"}，{operateResult.Message ?? string.Empty}");
                    }
                }
            }

            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }


        /// <summary>
        /// 获取地址集合
        /// </summary>
        public IAsyncRelayCommand GetAddressArray => p_GetAddressArray ??= new AsyncRelayCommand(GetAddressArrayAsync);
        IAsyncRelayCommand? p_GetAddressArray;
        /// <summary>显示当前服务的全部节点地址。</summary>
        public Task GetAddressArrayAsync() => RunCommandAsync(GetAddressArrayCoreAsync);

        /// <summary>持有操作门时显示当前服务的全部节点地址。</summary>
        private async Task GetAddressArrayCoreAsync()
        {
            OpcUaServiceOperate instance = GetCommunication();
            OperateResult operateResult = instance.GetAddressArray();
            await uiMessage_InfoEvent.ShowAsync(operateResult.Message ?? string.Empty);
            await uiMessage_InfoEvent.ShowAsync(operateResult.ResultData.ToJson(true));
            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 移除文件夹
        /// </summary>
        public IAsyncRelayCommand RemoveFolder => p_RemoveFolder ??= new AsyncRelayCommand(RemoveFolderAsync);
        IAsyncRelayCommand? p_RemoveFolder;
        /// <summary>移除选定文件夹并同步移除子项。</summary>
        public Task RemoveFolderAsync() => RunCommandAsync(RemoveFolderCoreAsync);

        /// <summary>持有操作门时移除选定文件夹并同步移除子项。</summary>
        private async Task RemoveFolderCoreAsync()
        {
            OpcUaServiceOperate instance = GetCommunication();
            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;

            if (ComboBoxSelectedItem?.Value is not FolderState selectedFolder)
            {
                await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue("不允许移除") ?? "不允许移除");
                return;
            }
            OperateResult operateResult = instance.RemoveFolder(new List<NodeId> { selectedFolder.NodeId });
            if (operateResult.Status)
            {
                string selectedKey = ComboBoxSelectedItem.Key;
                List<ComboBoxModel> cbs = ComboBoxItemsSource
                    .Where(c => c.Key.Equals(selectedKey, StringComparison.Ordinal) ||
                                c.Key.StartsWith(selectedKey + ".", StringComparison.Ordinal))
                    .ToList();
                foreach (var item in cbs)
                {
                    ComboBoxItemsSource.Remove(item);
                }
                // 移除最后一个/全部文件夹后集合可能为空，避免索引越界
                ComboBoxSelectedItem = ComboBoxItemsSource.Count > 0 ? ComboBoxItemsSource[^1] : null;
                await uiMessage_InfoEvent.ShowAsync($"[ {FolderName} ] {App.LanguageOperate.GetLanguageValue("父级移除成功") ?? "父级移除成功"}");
            }
            else
            {
                await uiMessage_InfoEvent.ShowAsync($"[ {FolderName} ] {App.LanguageOperate.GetLanguageValue("父级移除失败") ?? "父级移除失败"}，{operateResult.Message ?? string.Empty}");
            }
        }

        /// <summary>
        /// 信息清空
        /// </summary>
        public IAsyncRelayCommand InfoClear => p_InfoClear ??= new AsyncRelayCommand(InfoClearAsync);
        IAsyncRelayCommand? p_InfoClear;
        /// <summary>清空服务诊断队列与信息页。</summary>
        public async Task InfoClearAsync()
        {
            await uiMessage_InfoEvent.ClearAsync();
        }

        /// <summary>
        /// 数据清空
        /// </summary>
        public IAsyncRelayCommand DataClear => p_DataClear ??= new AsyncRelayCommand(DataClearAsync);
        IAsyncRelayCommand? p_DataClear;
        /// <summary>清空节点值队列与数据页。</summary>
        public async Task DataClearAsync()
        {
            await uiMessage_DataEvent.ClearAsync();
        }


        /// <summary>
        /// 组织地址
        /// </summary>
        /// <returns></returns>
        private Address OrganizationAddress()
        {
            Model.@enum.DataType dataType = (Model.@enum.DataType)DataType + 1;
            Address address = new Address();
            address.AddressArray = new List<AddressDetails>()
            {
                new AddressDetails()
                {
                    AddressName = DotAddress,
                    AddressDataType=dataType,
                    EncodingType=Model.@enum.EncodingType.ANSI,
                }
            };
            return address;
        }

        /// <summary>
        /// 选中文件
        /// </summary>
        /// <param name="fileExt">文件格式</param>
        /// <returns></returns>
        public string SelectFiles(string fileExt)
        {
            // Snet 文件对话框只接受 Dictionary，筛选器仅在本次同步调用内使用。
            var filters = new Dictionary<string, string>
            {
                { $"(*.{fileExt})", $"*.{fileExt}" },
            };
            return Win32Handler.Select(App.LanguageOperate.GetLanguageValue("请选择文件") ?? "请选择文件", false, filters);
        }


        /// <summary>显示目录选择对话框，取消时返回空字符串。</summary>
        public static string SelectFolder()
        {
            return Win32Handler.Select(App.LanguageOperate.GetLanguageValue("请选择文件夹") ?? "请选择文件夹", true);
        }

        /// <summary>同步释放本页服务与消息处理器。正常关闭页签使用异步释放。</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            using (uiMessage_InfoEvent)
            using (uiMessage_DataEvent)
            {
                if (Communication != null)
                {
                    Communication.OnInfoEventAsync -= Daq_OnInfoEventAsync;
                    Communication.OnDataEventAsync -= Daq_OnDataEventAsync;
                    Communication.Dispose();
                }
            }
            GC.SuppressFinalize(this);
        }

        /// <summary>等待命令结束，解除事件并释放服务。即使服务释放失败也清理消息队列。</summary>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            await operationGate.WaitAsync();
            try
            {
                await initializationTask;
                if (Communication != null)
                {
                    Communication.OnInfoEventAsync -= Daq_OnInfoEventAsync;
                    Communication.OnDataEventAsync -= Daq_OnDataEventAsync;
                    await Communication.DisposeAsync();
                }
            }
            finally
            {
                operationGate.Release();
                try { await uiMessage_DataEvent.DisposeAsync(); }
                finally { await uiMessage_InfoEvent.DisposeAsync(); }
                GC.SuppressFinalize(this);
            }
        }

        /// <summary>取得已启动的 OPC UA 服务实例。</summary>
        private OpcUaServiceOperate GetCommunication()
        {
            return Communication ?? throw new InvalidOperationException("OPC UA service has not been started.");
        }
    }
}
