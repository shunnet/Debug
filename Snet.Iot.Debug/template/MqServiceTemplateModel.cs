using CommunityToolkit.Mvvm.Input;
using Snet.Core.handler;
using Snet.Model.data;
using Snet.Model.@interface;
using Snet.Model.@enum;
using Snet.Utility;
using Snet.Windows.Controls.edit;
using Snet.Windows.Controls.handler;
using Snet.Windows.Core.data;
using Snet.Windows.Core.mvvm;
using System.Windows.Input;

namespace Snet.Iot.Debug.template
{
    /// <summary>提供消息服务调试页的公共状态、日志管道和可释放生命周期。</summary>
    public class MqServiceTemplateModel<T> : BindNotify, IDisposable, IAsyncDisposable
    {
        private readonly SemaphoreSlim initializationGate = new(1, 1);
        private bool initialized;
        private int disposed;

        /// <summary>为本页绑定独立的信息、数据处理器与语言切换通知。</summary>
        public MqServiceTemplateModel()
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

            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            Core.handler.LanguageHandler.OnLanguageEventAsync += LanguageHandler_OnLanguageEventAsync;

        }

        /// <summary>异步启动两个界面日志处理器并刷新本地化标题；重复调用无副作用。</summary>
        /// <returns>初始化完成时结束的任务。</returns>
        public async Task InitializeAsync()
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
            await initializationGate.WaitAsync();
            try
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
                if (initialized)
                {
                    return;
                }
                await uiMessage_DataEvent.StartAsync();
                await uiMessage_InfoEvent.StartAsync();
                await LanguageHandler_OnLanguageEventAsync(null, new EventLanguageResult());
                initialized = true;
            }
            finally
            {
                initializationGate.Release();
            }
        }

        /// <summary>语言变化时刷新服务名称和标题后缀。</summary>
        public async Task LanguageHandler_OnLanguageEventAsync(object? sender, EventLanguageResult e)
        {
            string title = (await Core.handler.LanguageHandler.GetLanguageAsync()) == LanguageType.zh ? " 调试工具" : " Debug Tool";
            ToolTitle = (await App.LanguageOperate.GetLanguageValueAsync(Key)) + title;
        }


        /// <summary>
        /// Mq服务端对象
        /// </summary>
        public object? MqService { get; set; }

        /// <summary>仅在首次启动时构造服务，防止关闭参数预览页时停止尚未初始化的驱动。</summary>
        protected Func<T, object>? CreateService { get; init; }

        /// <summary>
        /// 服务入口对应的多语言资源键
        /// </summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>
        /// 基础数据
        /// </summary>
        public T BasicsData
        {
            get => GetProperty(() => BasicsData);
            set => SetProperty(() => BasicsData, value);
        }

        /// <summary>
        /// ui信息处理器
        /// </summary>
        protected UiMessageHandler uiMessage_InfoEvent = new UiMessageHandler($"InfoEvent·{Guid.NewGuid().ToString()}");
        protected UiMessageHandler uiMessage_DataEvent = new UiMessageHandler($"DataEvent·{Guid.NewGuid().ToString()}");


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
        /// <summary>启动本页创建的服务，重复点击不会替换已绑定的运行实例。</summary>
        public virtual Task OnAsync() => ChangeStateAsync(true);

        /// <summary>
        /// 关闭
        /// </summary>
        public IAsyncRelayCommand Off => p_Off ??= new AsyncRelayCommand(OffAsync);
        IAsyncRelayCommand? p_Off;
        /// <summary>停止本页服务，等待状态刷新后切换到信息页。</summary>
        public virtual Task OffAsync() => ChangeStateAsync(false);

        /// <summary>启停共用异步门，防止设备启动和页签释放交叉。服务就绪前注册消息回调。</summary>
        private async Task ChangeStateAsync(bool start)
        {
            if (Volatile.Read(ref disposed) != 0) return;
            await InitializeAsync();
            await initializationGate.WaitAsync();
            try
            {
                if (Volatile.Read(ref disposed) != 0) return;
                if (start) MqService ??= CreateService?.Invoke(BasicsData);
                if (MqService is not IOn on || MqService is not IOff off ||
                    MqService is not IStatus status || MqService is not IEvent events) return;

                if (start)
                {
                    DetachEvents();
                    events.OnInfoEventAsync += Mq_OnInfoEventAsync;
                    events.OnDataEventAsync += Mq_OnDataEventAsync;
                }

                var result = start ? await on.OnAsync() : await off.OffAsync();
                await uiMessage_InfoEvent.ShowAsync(result.Message ?? string.Empty);
                DeviceStatusFlashing = (await status.GetStatusAsync()).Status;
                if (!DeviceStatusFlashing) DetachEvents();
                TabSelectedIndex = 1;
            }
            finally
            {
                initializationGate.Release();
            }
        }

        /// <summary>停止服务或关闭页签时解除服务到本页日志管道的引用。</summary>
        private void DetachEvents()
        {
            if (MqService is not IEvent events) return;
            events.OnInfoEventAsync -= Mq_OnInfoEventAsync;
            events.OnDataEventAsync -= Mq_OnDataEventAsync;
        }

        #region 事件

        /// <summary>
        /// 拦截键盘按键，阻止粘贴（Ctrl+V）、删除和退格操作
        /// </summary>
        public IAsyncRelayCommand TextEditor_PreviewKeyDown => p_TextEditor_PreviewKeyDown ??= new AsyncRelayCommand<EventCommandArgs>(TextEditor_PreviewKeyDownAsync);
        IAsyncRelayCommand? p_TextEditor_PreviewKeyDown;
        /// <summary>阻止日志编辑器的删除、退格和粘贴快捷键。</summary>
        public Task TextEditor_PreviewKeyDownAsync(EventCommandArgs? e)
        {
            if (e?.EventArgs is not KeyEventArgs keyEvent)
            {
                return Task.CompletedTask;
            }
            if ((keyEvent.Key == System.Windows.Input.Key.V && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) || keyEvent.Key == System.Windows.Input.Key.Delete || keyEvent.Key == System.Windows.Input.Key.Back)
            {
                keyEvent.Handled = true;
            }
            return Task.CompletedTask;
        }

        /// <summary>
        /// 拦截文本输入，防止用户手动编辑日志内容
        /// </summary>
        public IAsyncRelayCommand TextEditor_PreviewTextInput => p_TextEditor_PreviewTextInput ??= new AsyncRelayCommand<EventCommandArgs>(TextEditor_PreviewTextInputAsync);
        IAsyncRelayCommand? p_TextEditor_PreviewTextInput;
        /// <summary>拒绝日志编辑器的文本输入，保留选中复制功能。</summary>
        public Task TextEditor_PreviewTextInputAsync(EventCommandArgs? e)
        {
            if (e?.EventArgs is TextCompositionEventArgs eventArgs)
            {
                eventArgs.Handled = true;
            }
            return Task.CompletedTask;
        }


        /// <summary>
        /// 文本内容变化时自动滚动到末尾，保持最新日志可见
        /// </summary>
        public IAsyncRelayCommand TextEditor_TextChanged => p_TextEditor_TextChanged ??= new AsyncRelayCommand<EventCommandArgs>(TextEditor_TextChangedAsync);
        IAsyncRelayCommand? p_TextEditor_TextChanged;
        /// <summary>仅在用户未选择文本时自动滚动到日志末尾。</summary>
        public Task TextEditor_TextChangedAsync(EventCommandArgs? e)
        {
            if (e?.Source is not TextEditor text)
            {
                return Task.CompletedTask;
            }
            if (text.Document == null || text.SelectionLength != 0) return Task.CompletedTask;
            text.SelectionStart = text.Document.TextLength;
            text.SelectionLength = 0;
            text.ScrollToEnd();
            return Task.CompletedTask;
        }



        /// <summary>将消息队列数据序列化后交给当前页日志管道。</summary>
        public async Task Mq_OnDataEventAsync(object? sender, EventDataResult e)
        {
            string msg = e.ToJson(true);
            if (msg.IsNullOrWhiteSpace())
                return;
            await uiMessage_DataEvent.ShowAsync(msg);
        }

        /// <summary>记录消息服务的状态变化和错误信息。</summary>
        public async Task Mq_OnInfoEventAsync(object? sender, EventInfoResult e)
        {
            string msg = e.ToJson(true);
            if (msg.IsNullOrWhiteSpace())
                return;
            await uiMessage_InfoEvent.ShowAsync(msg);
        }

        #endregion





        /// <summary>
        /// 释放
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }
            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            // 同步释放不等待可能正在 UI 线程续接的异步初始化。
            try
            {
                DetachEvents();
                (MqService as IDisposable)?.Dispose();
            }
            finally
            {
                // 驱动释放失败时也要关闭本页的两条消息队列。
                try { uiMessage_DataEvent.Dispose(); }
                finally { uiMessage_InfoEvent.Dispose(); }
            }
            GC.SuppressFinalize(this);
        }
        /// <summary>
        /// 异步释放
        /// </summary>
        /// <returns></returns>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }
            Core.handler.LanguageHandler.OnLanguageEventAsync -= LanguageHandler_OnLanguageEventAsync;
            await initializationGate.WaitAsync();
            initializationGate.Release();
            try
            {
                DetachEvents();
                if (MqService is IAsyncDisposable asyncDisposable)
                {
                    await asyncDisposable.DisposeAsync();
                }
                else
                {
                    (MqService as IDisposable)?.Dispose();
                }
            }
            finally
            {
                // 驱动释放失败时也要关闭本页的两条消息队列。
                await Task.WhenAll(uiMessage_DataEvent.DisposeAsync().AsTask(), uiMessage_InfoEvent.DisposeAsync().AsTask());
            }
            // 异步门可能仍有已排队的命令；由 GC 回收，避免并发 Release 抛出异常。
            GC.SuppressFinalize(this);
        }







    }
}
