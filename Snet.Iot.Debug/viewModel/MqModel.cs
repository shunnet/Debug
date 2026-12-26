using CommunityToolkit.Mvvm.Input;
using Snet.Core.handler;
using Snet.Kafka;
using Snet.Model.data;
using Snet.Model.@enum;
using Snet.Model.@interface;
using Snet.Mqtt.client;
using Snet.NetMQ;
using Snet.Netty.client;
using Snet.RabbitMQ;
using Snet.Redis;
using Snet.RocketMQ;
using Snet.Utility;
using Snet.Windows.Controls.handler;
using Snet.Windows.Core.mvvm;

namespace Snet.Iot.Debug.viewModel
{
    public class MqModel : BindNotify, IDisposable, IAsyncDisposable
    {
        #region 属性
        /// <summary>
        /// 仅在需要通信时创建当前页的传输实例，关闭未启动页签时不调用驱动停止逻辑。
        /// </summary>
        private IMq? mq;
        private Func<IMq>? createClient;

        /// <summary>从本页已编辑的参数实例构造客户端，后续命令复用它。</summary>
        private IMq GetClient()
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
            return mq ??= createClient?.Invoke() ?? throw new InvalidOperationException("Message queue has not been initialized.");
        }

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
        /// 主题
        /// </summary>
        public string Topic
        {
            get => GetProperty(() => Topic);
            set => SetProperty(() => Topic, value);
        }
        /// <summary>
        /// 内容
        /// </summary>
        public string Content
        {
            get => GetProperty(() => Content);
            set => SetProperty(() => Content, value);
        }
        #endregion

        #region 命令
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


        /// <summary>
        /// 打开
        /// </summary>
        public IAsyncRelayCommand On => p_On ??= new AsyncRelayCommand(OnAsync);
        IAsyncRelayCommand? p_On;
        /// <summary>启动本页实例，成功后挂接数据和信息事件并更新指示灯。</summary>
        public async Task OnAsync()
        {
            IMq instance = GetClient();
            var result = await instance.OnAsync();
            if (Volatile.Read(ref disposed) != 0) return;
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);
            if (result.Status)
            {
                instance.OnInfoEventAsync -= Mq_OnInfoEventAsync;
                instance.OnInfoEventAsync += Mq_OnInfoEventAsync;
                instance.OnDataEventAsync -= Mq_OnDataEventAsync;
                instance.OnDataEventAsync += Mq_OnDataEventAsync;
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
            if (mq == null)
            {
                return;  // 未启动，无需关闭
            }
            var result = await mq.OffAsync();
            if (Volatile.Read(ref disposed) != 0) return;
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);
            if (result.Status)
            {
                DetachEvents();
            }

            DeviceStatusFlashing = (await mq.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 发布
        /// </summary>
        public IAsyncRelayCommand Issue => p_Issue ??= new AsyncRelayCommand(IssueAsync);
        IAsyncRelayCommand? p_Issue;
        /// <summary>按当前主题发布输入内容，并在信息页反馈结果。</summary>
        public async Task IssueAsync()
        {
            IMq instance = GetClient();
            await uiMessage_InfoEvent.ShowAsync((await instance.ProduceAsync(Topic, Content)).Message ?? string.Empty);
            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }

        /// <summary>
        /// 订阅
        /// </summary>
        public IAsyncRelayCommand Subscribe => p_Subscribe ??= new AsyncRelayCommand(SubscribeAsync);
        IAsyncRelayCommand? p_Subscribe;
        /// <summary>订阅当前目标，成功后切换到数据页，失败时显示原因。</summary>
        public async Task SubscribeAsync()
        {
            IMq instance = GetClient();
            var result = await instance.ConsumeAsync(Topic);
            await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);
            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = result.Status ? 2 : 1;
        }

        /// <summary>
        /// 取消订阅
        /// </summary>
        public IAsyncRelayCommand UnSubscribe => p_UnSubscribe ??= new AsyncRelayCommand(UnSubscribeAsync);
        IAsyncRelayCommand? p_UnSubscribe;
        /// <summary>取消当前目标的订阅并刷新状态。</summary>
        public async Task UnSubscribeAsync()
        {
            IMq instance = GetClient();
            await uiMessage_InfoEvent.ShowAsync((await instance.UnConsumeAsync(Topic)).Message ?? string.Empty);
            DeviceStatusFlashing = (await instance.GetStatusAsync()).Status;
            TabSelectedIndex = 1;
        }
        #endregion

        #region 事件
        /// <summary>将消息队列数据序列化后交给当前页日志管道。</summary>
        private async Task Mq_OnDataEventAsync(object? sender, EventDataResult e)
        {
            string msg = e.ToJson(true);
            if (msg.IsNullOrWhiteSpace())
                return;
            await uiMessage_DataEvent.ShowAsync(msg);
        }

        /// <summary>记录消息服务的状态变化和错误信息。</summary>
        private async Task Mq_OnInfoEventAsync(object? sender, EventInfoResult e)
        {
            string msg = e.ToJson(true);
            if (msg.IsNullOrWhiteSpace())
                return;
            await uiMessage_InfoEvent.ShowAsync(msg);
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
                case "Mqtt":
                    {
                        var obj = new MqttClientData.Basics();
                        createClient = () => new MqttClientOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "Netty":
                    {
                        var obj = new NettyClientData.Basics();
                        createClient = () => new NettyClientOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "RabbitMQ":
                    {
                        var obj = new RabbitMQData.Basics();
                        createClient = () => new RabbitMQOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "Kafka":
                    {
                        var obj = new KafkaData.Basics();
                        createClient = () => new KafkaOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "NetMQ":
                    {
                        var obj = new NetMQData.Basics();
                        createClient = () => new NetMQOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "RocketMQ":
                    {
                        var obj = new RocketMQData.Basics();
                        createClient = () => new RocketMQOperate(obj);
                        BasicsData = obj;
                        break;
                    }
                case "Redis":
                    {
                        var obj = new RedisData.Basics();
                        createClient = () => new RedisOperate(obj);
                        BasicsData = obj;
                        break;
                    }
            }
        }
        /// <summary>停止或关闭页面时解绑当前实例，避免在清理消息队列后再接收回调。</summary>
        private void DetachEvents()
        {
            if (mq == null) return;
            mq.OnInfoEventAsync -= Mq_OnInfoEventAsync;
            mq.OnDataEventAsync -= Mq_OnDataEventAsync;
        }

        /// <summary>释放当前页实例和日志资源，重复调用无副作用。</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            createClient = null;
            DetachEvents();
            using (uiMessage_InfoEvent)
            using (uiMessage_DataEvent)
                mq?.Dispose();
            GC.SuppressFinalize(this);
        }

        /// <summary>解除静态语言订阅并等待本页持有的服务和日志处理器释放。</summary>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            createClient = null;
            DetachEvents();
            try
            {
                if (mq != null) await mq.DisposeAsync();
            }
            finally
            {
                // 驱动释放失败时也要关闭本页的两条消息队列。
                await Task.WhenAll(uiMessage_DataEvent.DisposeAsync().AsTask(), uiMessage_InfoEvent.DisposeAsync().AsTask());
            }
            GC.SuppressFinalize(this);
        }
        #endregion
    }
}
