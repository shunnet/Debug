using CommunityToolkit.Mvvm.Input;
using Snet.Core.communication.net.http.service;
using Snet.Core.handler;
using Snet.Model.data;
using Snet.Opc.da.http.service;
using Snet.Utility;
using Snet.Windows.Controls.edit.Document;
using Snet.Windows.Controls.handler;
using Snet.Windows.Core.mvvm;
using System.ComponentModel;
using System.Text.Json;
using System.Windows.Threading;

namespace Snet.Iot.Debug.viewModel;

/// <summary>拥有此页签启动的 HTTP 监听器及其 OPC DA 会话。</summary>
public class DaHttpServiceModel : BindNotify, IAsyncDisposable
{
    /// <summary>属性面板编辑的 HTTP 监听和 OPC DA 会话配置，启动时交给当前页签的转发服务。</summary>
    public OpcDaHttpServiceData.Basics Settings { get; } = new();

    /// <summary>当前服务状态的资源键，切换界面语言时用它重新生成状态提示。</summary>
    private string resultKey = "未启动";
    /// <summary>代入状态消息的监听地址或驱动错误原文。</summary>
    private string detail = "";

    /// <summary>按当前界面语言显示运行状态，保留驱动返回的诊断原文。</summary>
    public string Result => string.Format(App.LanguageOperate.GetLanguageValue(resultKey) ?? resultKey, detail);

    /// <summary>当前选中的参数或信息页签。</summary>
    public int TabSelectedIndex
    {
        get => GetProperty(() => TabSelectedIndex);
        set => SetProperty(() => TabSelectedIndex, value);
    }

    /// <summary>当前页签的服务与请求日志，由消息处理器分批刷新到编辑器。</summary>
    public TextDocument RequestLog { get; } = new();
    /// <summary>本页签独享的消息队列，合并服务状态和请求记录后再刷新日志。</summary>
    private readonly UiMessageHandler messages = new($"DaHttpService·{Guid.NewGuid()}");
    /// <summary>创建日志文档的 UI 调度器，负责将后台通知切回文档所属线程。</summary>
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    /// <summary>消息处理器的启动任务，执行服务命令前等待它完成。</summary>
    private readonly Task messagesStarted;

    /// <summary>初始化本页签的日志文档，启动消息处理器并订阅界面语言变更。</summary>
    public DaHttpServiceModel()
    {
        RequestLog.UndoStack.SizeLimit = 0;
        messages.OnInfoEventAsync += OnMessagesChangedAsync;
        messagesStarted = messages.StartAsync();
        Core.handler.LanguageHandler.OnLanguageEvent += OnLanguageChanged;
    }

    /// <summary>清空当前页签显示的请求日志。</summary>
    public IAsyncRelayCommand ClearLogCommand => clearLogCommand ??= new AsyncRelayCommand(messages.ClearAsync);
    /// <summary>缓存清空命令，使重复绑定使用同一个异步命令实例。</summary>
    private IAsyncRelayCommand? clearLogCommand;

    /// <summary>将处理器的整批日志同步到文档；回调来自其他线程时，将写入投递到所属调度器。</summary>
    /// <returns>文档更新完成时结束的任务。</returns>
    private Task OnMessagesChangedAsync(object? sender, EventInfoResult e)
    {
        // 读取最新的日志快照；页签开始关闭后跳过写入。
        void UpdateDocument()
        {
            if (!closed) RequestLog.Text = messages.Info;
        }

        if (!dispatcher.CheckAccess()) return dispatcher.InvokeAsync(UpdateDocument).Task;
        UpdateDocument();
        return Task.CompletedTask;
    }

    /// <summary>将请求快照排入日志；HTTP 错误或 OPC 业务返回码非 1 时标为错误，仅附上已取得的正文和响应。</summary>
    /// <param name="sender">发出请求完成通知的转发服务。</param>
    /// <param name="trace">该次请求的时间、对端、HTTP 结果和可用的业务数据。</param>
    private void OnRequestCompleted(object? sender, HttpServiceData.RequestTrace trace)
    {
        if (closed) return;
        JsonElement? response = trace.ResponseData == null ? null : JsonSerializer.SerializeToElement(trace.ResponseData);
        bool failed = trace.StatusCode >= 400 || (response is { ValueKind: JsonValueKind.Object } json &&
            json.TryGetProperty("ret", out var ret) && ret.ToString() != "1");
        string level = failed ? "[ Error ]" : "[ Info ]";
        string entry = $"{trace.ReceivedAt:yyyy-MM-dd HH:mm:ss.fff}  {level}  {trace.RemoteEndPoint}  {trace.Method} {trace.Path}  HTTP {trace.StatusCode}";
        if (trace.RequestBody is { Length: > 0 }) entry += Environment.NewLine + "> " + trace.RequestBody;
        if (response.HasValue) entry += Environment.NewLine + "< " + response.Value.GetRawText();
        _ = messages.ShowAsync(entry + Environment.NewLine, withTime: false);
    }

    /// <summary>通知界面重新读取当前语言的状态文本，保留已有日志的原文。</summary>
    private void OnLanguageChanged(object? sender, EventLanguageResult e) => OnPropertyChanged(nameof(Result));

    /// <summary>保存状态键及诊断详情，刷新绑定并将当时的状态文本排入信息或错误日志。</summary>
    /// <param name="key">用于生成状态文本的资源键。</param>
    /// <param name="value">代入状态文本的地址或诊断详情。</param>
    /// <param name="failed">是否将此条状态记为错误。</param>
    /// <returns>消息入队操作的任务。</returns>
    private Task SetResultAsync(string key, string value = "", bool failed = false)
    {
        resultKey = key;
        detail = value;
        OnPropertyChanged(nameof(Result));
        return messages.ShowAsync($"{(failed ? "[ Error ]" : "[ Info ]")}  {Result}");
    }

    /// <summary>服务停止时允许编辑配置。</summary>
    [Browsable(false)]
    public bool CanConfigure
    {
        get => canConfigure;
        set => SetProperty(ref canConfigure, value);
    }
    /// <summary>配置面板的可编辑状态，首次启动监听前允许编辑。</summary>
    private bool canConfigure = true;

    /// <summary>HTTP 监听器启动成功后驱动状态灯闪烁。</summary>
    public bool IsListening
    {
        get => GetProperty(() => IsListening);
        set => SetProperty(() => IsListening, value);
    }

    /// <summary>当前页签拥有的转发服务实例，停止监听或关闭页签时释放。</summary>
    private OpcDaHttpServiceOperate? service;
    /// <summary>标记页签已进入关闭流程，阻止新操作与延迟到达的界面更新。</summary>
    private volatile bool closed;

    /// <summary>串行执行启停和状态检查，启动失败后允许更正参数重试。</summary>
    [Browsable(false)]
    public IAsyncRelayCommand<string?> RunCommand => runCommand ??= new AsyncRelayCommand<string?>(RunAsync);
    /// <summary>缓存启停与状态查询共用的命令，供页签关闭时取消并等待在途操作。</summary>
    private IAsyncRelayCommand<string?>? runCommand;

    /// <summary>按命令参数启动、停止或查询本页签的服务。启动成功后切到信息页，启动失败时释放实例并恢复配置编辑。</summary>
    /// <param name="action">按钮传入的 Start、Stop 或 Status。</param>
    /// <param name="token">传递给启动和状态查询操作的命令取消令牌。</param>
    private async Task RunAsync(string? action, CancellationToken token)
    {
        if (closed) return;
        try
        {
            await messagesStarted;
            token.ThrowIfCancellationRequested();
            if (action == "Start" && service == null)
            {
                if (Settings.HttpService.Port is < 1 or > 65535 || string.IsNullOrWhiteSpace(Settings.HttpService.IpAddress) || string.IsNullOrWhiteSpace(Settings.OpcDa.Host))
                {
                    await SetResultAsync("DaInvalidEndpoint", failed: true);
                    return;
                }
                service = new(Settings);
                service.RequestCompleted += OnRequestCompleted;
                CanConfigure = false;
                var result = await service.OnAsync(token);
                await messages.ShowAsync(result.ToJson(true));
                IsListening = result.Status;
                if (IsListening)
                {
                    await SetResultAsync("DaListening", $"http://{Settings.HttpService.IpAddress}:{Settings.HttpService.Port}/");
                    TabSelectedIndex = 1;
                }
                else
                {
                    await SetResultAsync("DaFailed", result.Message ?? "", failed: true);
                    await ReleaseAsync();
                }
            }
            else if (action == "Stop")
            {
                await ReleaseAsync();
                await SetResultAsync("DaStopped");
            }
            else if (action == "Status")
            {
                IsListening = service != null && (await service.GetStatusAsync(token)).Status;
                if (service == null) await SetResultAsync("未启动");
                else if (IsListening)
                    await SetResultAsync("DaListening", $"http://{Settings.HttpService.IpAddress}:{Settings.HttpService.Port}/");
                else
                {
                    // 监听器意外停止后释放旧实例，让用户能更正参数并重新启动。
                    await ReleaseAsync();
                    await SetResultAsync("DaStopped");
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (action == "Start") await ReleaseAsync();
        }
        catch (Exception ex)
        {
            if (action == "Start") await ReleaseAsync();
            await SetResultAsync("DaFailed", ex.Message, failed: true);
        }
    }

    /// <summary>等待当前转发服务异步释放并退订请求事件；释放完成后熄灭状态灯并恢复配置编辑。</summary>
    private async ValueTask ReleaseAsync()
    {
        var active = service;
        service = null;
        try
        {
            if (active == null) return;
            active.RequestCompleted -= OnRequestCompleted;
            await active.DisposeAsync();
        }
        finally
        {
            IsListening = false;
            CanConfigure = true;
        }
    }

    /// <summary>等待在途启停结束后释放监听端口和桥上的连接。</summary>
    public async ValueTask DisposeAsync()
    {
        if (closed) return;
        closed = true;
        Core.handler.LanguageHandler.OnLanguageEvent -= OnLanguageChanged;
        try
        {
            RunCommand.Cancel();
            if (RunCommand.ExecutionTask is { } pending) await pending;
        }
        finally
        {
            try { await ReleaseAsync(); }
            finally
            {
                messages.OnInfoEventAsync -= OnMessagesChangedAsync;
                await messages.DisposeAsync();
            }
        }
    }
}
