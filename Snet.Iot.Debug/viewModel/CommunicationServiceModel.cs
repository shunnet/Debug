using CommunityToolkit.Mvvm.Input;
using Snet.Core.communication.net.core;
using Snet.Core.communication.net.@enum;
using Snet.Core.communication.net.tcp.service;
using Snet.Core.communication.net.udp.unicast.service;
using Snet.Core.communication.net.ws.service;
using Snet.Core.handler;
using Snet.Model.data;
using Snet.Model.@enum;
using Snet.Model.@interface;
using Snet.Utility;
using Snet.Windows.Controls.handler;
using Snet.Windows.Core.mvvm;
using System.Collections.ObjectModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Snet.Iot.Debug.viewModel
{
    public class CommunicationServiceModel : BindNotify, IDisposable, IAsyncDisposable
    {

        #region 属性
        /// <summary>
        /// 对象
        /// 外部设置好传进来
        /// </summary>
        private ICommunicationService? communication;

        /// <summary>
        /// 标识符
        /// </summary>
        private string tag = string.Empty;
        private int disposed;

        /// <summary>
        /// ui信息处理器
        /// </summary>
        private UiMessageHandler uiMessage_InfoEvent = new UiMessageHandler($"InfoEvent·{Guid.NewGuid().ToString()}");
        private UiMessageHandler uiMessage_DataEvent = new UiMessageHandler($"DataEvent·{Guid.NewGuid().ToString()}");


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
        /// 工具标题
        /// </summary>
        public string ToolTitle
        {
            get => GetProperty(() => ToolTitle);
            set => SetProperty(() => ToolTitle, value);
        }

        /// <summary>
        /// 基础数据
        /// </summary>
        public object BasicsData
        {
            get => GetProperty(() => BasicsData);
            set => SetProperty(() => BasicsData, value);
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

        /// <summary>
        /// 发送数据格式
        /// 0 ASCII
        /// 1 HEX
        /// </summary>
        public int DataFormat
        {
            get => GetProperty(() => DataFormat);
            set => SetProperty(() => DataFormat, value);
        }

        /// <summary>
        /// 发送的数据
        /// </summary>
        public string Data
        {
            get => GetProperty(() => Data);
            set => SetProperty(() => Data, value);
        }

        /// <summary>
        /// 群发
        /// </summary>
        public bool MassSend
        {
            get => GetProperty(() => MassSend);
            set => SetProperty(() => MassSend, value);
        }

        /// <summary>
        /// 表格数据
        /// </summary>
        public ObservableCollection<DataGridStructuralBody> DataGridItemsSource
        {
            get => dataGridItemsSource;
            set => SetProperty(ref dataGridItemsSource, value);
        }
        private ObservableCollection<DataGridStructuralBody> dataGridItemsSource = new ObservableCollection<DataGridStructuralBody>();
        /// <summary>
        /// 选中的行数据
        /// </summary>
        public DataGridStructuralBody? DataGridSelectionItem;

        /// <summary>
        /// DataGrid结构体
        /// </summary>
        public class DataGridStructuralBody : BindNotify
        {
            /// <summary>不含端口及方括号的远端 IP 地址。</summary>
            public string IpAddress
            {
                get => GetProperty(() => IpAddress);
                set => SetProperty(() => IpAddress, value);
            }

            /// <summary>连接使用的远端端口。</summary>
            public int Port
            {
                get => GetProperty(() => Port);
                set => SetProperty(() => Port, value);
            }

            /// <summary>
            /// 地址与端口
            /// </summary>
            public string IPENDPORT { get; set; } = string.Empty;
        }
        #endregion

        #region 命令

        /// <summary>
        /// 表格数据选中触发
        /// </summary>
        public IAsyncRelayCommand GridDataSelectionChanged => p_GridDataSelectionChanged ??= new AsyncRelayCommand<SelectionChangedEventArgs>(GridDataSelectionChangedAsync);
        IAsyncRelayCommand? p_GridDataSelectionChanged;
        /// <summary>
        /// 触发事件
        /// </summary>
        /// <param name="e"></param>
        private Task GridDataSelectionChangedAsync(SelectionChangedEventArgs? e)
        {
            DataGridSelectionItem = (e?.Source as DataGrid)?.SelectedItem as DataGridStructuralBody;
            return Task.CompletedTask;
        }

        /// <summary>
        /// 打开
        /// </summary>
        public IAsyncRelayCommand On => p_On ??= new AsyncRelayCommand(OnAsync);
        IAsyncRelayCommand? p_On;
        /// <summary>启动本页实例，成功后挂接数据和信息事件并更新指示灯。</summary>
        public async Task OnAsync()
        {
            ICommunicationService instance = communication ?? throw new InvalidOperationException("Communication service has not been initialized.");
            var result = await instance.OnAsync();
            if (Volatile.Read(ref disposed) != 0) return;
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);
            if (result.Status)
            {
                instance.OnInfoEventAsync -= Communication_OnInfoEventAsync;
                instance.OnInfoEventAsync += Communication_OnInfoEventAsync;
                instance.OnDataEventAsync -= Communication_OnDataEventAsync;
                instance.OnDataEventAsync += Communication_OnDataEventAsync;
            }

            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 关闭
        /// </summary>
        public IAsyncRelayCommand Off => p_Off ??= new AsyncRelayCommand(OffAsync);
        IAsyncRelayCommand? p_Off;
        /// <summary>停止本页实例，成功后解除事件并刷新状态。</summary>
        public async Task OffAsync()
        {
            if (communication == null)
            {
                return;  // 未启动，无需关闭
            }
            var result = await communication.OffAsync();
            if (Volatile.Read(ref disposed) != 0) return;
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);
            if (result.Status)
            {
                DetachEvents();
                DataGridSelectionItem = null;
                DataGridItemsSource.Clear();
            }

            DeviceStatusFlashing = (await communication.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 发送
        /// </summary>
        public IAsyncRelayCommand Send => p_Send ??= new AsyncRelayCommand(SendAsync);
        IAsyncRelayCommand? p_Send;
        /// <summary>校验 ASCII 或十六进制输入并发送，在信息页显示结果。</summary>
        public async Task SendAsync()
        {
            string data = Data ?? string.Empty;
            if (data.IsNullOrWhiteSpace())
            {
                TabSelectedIndex = 1;
                await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue("数据不能为空") ?? "数据不能为空");
                return;
            }
            //发送的数据
            byte[] sendData;
            if (DataFormat.Equals(0))
            {
                sendData = Encoding.ASCII.GetBytes(data);
            }
            else
            {
                if (data.IsHexadecimal())
                {
                    sendData = data.ToHex(false);
                }
                else
                {
                    TabSelectedIndex = 1;
                    await uiMessage_InfoEvent.ShowAsync($"“{Data}”{App.LanguageOperate.GetLanguageValue("不是有效的 Hex 数据") ?? "不是有效的 Hex 数据"}");
                    return;
                }
            }

            ICommunicationService instance = communication ?? throw new InvalidOperationException("Communication service has not been initialized.");
            if (MassSend)
            {
                OperateResult result = await instance.SendAsync(sendData);
                await uiMessage_InfoEvent.ShowAsync(result.ToJson(true));
            }
            else
            {
                if (DataGridSelectionItem != null && !string.IsNullOrEmpty(DataGridSelectionItem.IPENDPORT))
                {
                    OperateResult operateResult = await instance.SendAsync(sendData, DataGridSelectionItem.IPENDPORT);
                    await uiMessage_InfoEvent.ShowAsync(operateResult.ToJson(true));
                }
                else
                {
                    await uiMessage_InfoEvent.ShowAsync(App.LanguageOperate.GetLanguageValue("请选择一个已连接的客户端") ?? "请选择一个已连接的客户端");
                }
            }

            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 信息清空
        /// </summary>
        public IAsyncRelayCommand InfoClear => p_InfoClear ??= new AsyncRelayCommand(InfoClearAsync);
        IAsyncRelayCommand? p_InfoClear;
        /// <summary>清空本页信息日志及尚未显示的消息。</summary>
        public async Task InfoClearAsync()
        {
            await uiMessage_InfoEvent.ClearAsync();
        }

        /// <summary>
        /// 数据清空
        /// </summary>
        public IAsyncRelayCommand DataClear => p_DataClear ??= new AsyncRelayCommand(DataClearAsync);
        IAsyncRelayCommand? p_DataClear;
        /// <summary>清空本页数据日志及尚未显示的消息。</summary>
        public async Task DataClearAsync()
        {
            await uiMessage_DataEvent.ClearAsync();
        }
        #endregion

        #region 事件
        /// <summary>在 UI 线程按协议原始地址更新连接列表，保留定向发送所需的原始键。</summary>
        internal void UpdateClient(string endpoint, bool connected)
        {
            if (Volatile.Read(ref disposed) != 0) return;
            var existing = DataGridItemsSource.FirstOrDefault(row => row.IPENDPORT == endpoint);
            if (!connected)
            {
                if (existing == null) return;
                if (ReferenceEquals(DataGridSelectionItem, existing)) DataGridSelectionItem = null;
                DataGridItemsSource.Remove(existing);
                return;
            }

            if (existing != null || !System.Net.IPEndPoint.TryParse(endpoint, out var remote) || remote.Port == 0)
                return;
            DataGridItemsSource.Add(new DataGridStructuralBody
            {
                IpAddress = remote.Address.ToString(),
                Port = remote.Port,
                IPENDPORT = endpoint
            });
        }

        /// <summary>按连接事件更新在线列表，按接收事件追加数据日志。</summary>
        private async Task Communication_OnDataEventAsync(object? sender, EventDataResult e)
        {
            await uiMessage_DataEvent.ShowAsync((e.Message ?? string.Empty).Replace("[", "[ ").Replace("]", " ] "));

            ClientMessage? message = e.GetSource<ClientMessage>();
            if (message == null)
            {
                return;
            }
            switch (message.Step)
            {
                case Steps.客户端连接:
                case Steps.客户端断开:
                    if (Application.Current?.Dispatcher is { HasShutdownStarted: false } dispatcher)
                        await dispatcher.InvokeAsync(() => UpdateClient(message.IpPort, message.Step == Steps.客户端连接));
                    break;
                case Steps.消息接收:
                    if (message.Bytes != null)
                    {
                        if (DataFormat == 0)
                        {
                            await uiMessage_DataEvent.ShowAsync($"[ {message.IpPort} ] -> {Encoding.ASCII.GetString(message.Bytes)}");
                        }
                        else
                        {
                            await uiMessage_DataEvent.ShowAsync($"[ {message.IpPort} ] -> {message.Bytes.ToHexString()}");
                        }
                    }
                    break;
            }

        }

        /// <summary>将通信层状态事件追加到当前信息页。</summary>
        private async Task Communication_OnInfoEventAsync(object? sender, EventInfoResult e)
        {
            await uiMessage_InfoEvent.ShowAsync(e.ToJson(true));
        }
        #endregion

        #region 方法
        /// <summary>
        /// 设置对象
        /// </summary>
        public async Task SetObjectAsync(string tag)
        {
            InitBasicsData(tag);
            this.tag = tag;

            await LanguageHandler_OnLanguageEventAsync(null, null);

            // 界面消息处理
            uiMessage_DataEvent.OnInfoEventAsync += (object? sender, Model.data.EventInfoResult e) => { DataEvent = e.Message ?? string.Empty; return Task.CompletedTask; };
            await uiMessage_DataEvent.StartAsync();
            uiMessage_InfoEvent.OnInfoEventAsync += (object? sender, Model.data.EventInfoResult e) => { InfoEvent = e.Message ?? string.Empty; return Task.CompletedTask; };
            await uiMessage_InfoEvent.StartAsync();

            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            Core.handler.LanguageHandler.OnLanguageEventAsync += LanguageHandler_OnLanguageEventAsync;
        }

        /// <summary>在切换界面语言时更新当前导航项的标题。</summary>
        private async Task LanguageHandler_OnLanguageEventAsync(object? sender, EventLanguageResult? e)
        {
            string title = (await Core.handler.LanguageHandler.GetLanguageAsync()) == LanguageType.zh ? " 调试工具" : " Debug Tool";
            ToolTitle = (await App.LanguageOperate.GetLanguageValueAsync(tag)) + title;
        }

        /// <summary>
        /// 初始化实例参数
        /// </summary>
        /// <param name="tag">名称</param>
        /// <returns></returns>
        private void InitBasicsData(string tag)
        {
            switch (tag)
            {
                case "TcpService":
                    {
                        var obj = new TcpServiceData.Basics();
                        communication = new TcpServiceOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "WsService":
                    {
                        var obj = new WsServiceData.Basics();
                        communication = new WsServiceOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "UdpService":
                    {
                        var obj = new UdpServiceData.Basics();
                        communication = new UdpServiceOperate(obj);
                        BasicsData = obj;
                        break;
                    }
            }
        }
        /// <summary>停止或关闭页面时解绑当前实例，避免在清理消息队列后再接收回调。</summary>
        private void DetachEvents()
        {
            if (communication == null) return;
            communication.OnInfoEventAsync -= Communication_OnInfoEventAsync;
            communication.OnDataEventAsync -= Communication_OnDataEventAsync;
        }

        /// <summary>释放当前页实例和日志资源，重复调用无副作用。</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            DetachEvents();
            using (uiMessage_InfoEvent)
            using (uiMessage_DataEvent)
                communication?.Dispose();
            GC.SuppressFinalize(this);
        }

        /// <summary>解除静态语言订阅并等待本页持有的服务和日志处理器释放。</summary>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            DetachEvents();
            try
            {
                if (communication != null) await communication.DisposeAsync();
            }
            finally
            {
                await Task.WhenAll(uiMessage_DataEvent.DisposeAsync().AsTask(), uiMessage_InfoEvent.DisposeAsync().AsTask());
            }
            GC.SuppressFinalize(this);
        }
        #endregion
    }
}
