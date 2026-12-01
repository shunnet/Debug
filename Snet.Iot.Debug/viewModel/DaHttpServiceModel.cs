using System.ComponentModel;
using Snet.Model.data;
using Snet.Core.communication.net.http.service;
using Snet.Core.handler;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Snet.Opc.da.http.service;

namespace Snet.Iot.Debug.viewModel;

/// <summary>拥有此页签启动的 HTTP 监听器及其 OPC DA 会话。</summary>
public partial class DaHttpServiceModel : ObservableObject, IAsyncDisposable
{
    /// <summary>属性面板与当前页签的监听器共用驱动配置，包括嵌套的 DA 会话配置。</summary>
    public ServiceSettings Settings { get; } = new();

    /// <summary>驱动和 HTTP 基类各自声明了 SN；为被隐藏的监听器标识提供独立的属性行。</summary>
    public sealed class ServiceSettings : OpcDaHttpServiceData.Basics
    {
        [Description("HTTP 监听器标识"), DisplayName("HTTP listener ID")]
        public string ListenerId
        {
            get => ((HttpServiceData.Basics)this).SN;
            set => ((HttpServiceData.Basics)this).SN = value;
        }
    }

    private string resultKey = "未启动";
    private string detail = "";

    /// <summary>按当前界面语言显示运行状态，保留驱动返回的诊断原文。</summary>
    public string Result => string.Format(App.LanguageOperate.GetLanguageValue(resultKey) ?? resultKey, detail);

    public DaHttpServiceModel() => Core.handler.LanguageHandler.OnLanguageEvent += OnLanguageChanged;

    private void OnLanguageChanged(object? sender, EventLanguageResult e) => OnPropertyChanged(nameof(Result));

    private void SetResult(string key, string value = "")
    {
        resultKey = key;
        detail = value;
        OnPropertyChanged(nameof(Result));
    }

    [property: Browsable(false)]
    [ObservableProperty] private bool _canConfigure = true;
    private OpcDaHttpServiceOperate? service;
    private bool closed;

    /// <summary>串行执行启停和状态检查，启动失败后允许更正参数重试。</summary>
    [property: Browsable(false)]
    [RelayCommand]
    private async Task RunAsync(string? action, CancellationToken token)
    {
        if (closed) return;
        try
        {
            if (action == "Start" && service == null)
            {
                if (Settings.Port is < 1 or > 65535 || string.IsNullOrWhiteSpace(Settings.IpAddress) || string.IsNullOrWhiteSpace(Settings.OpcDa.Host))
                {
                    SetResult("DaInvalidEndpoint");
                    return;
                }
                service = new(Settings);
                CanConfigure = false;
                var result = await service.OnAsync(token);
                if (result.Status) SetResult("DaListening", $"http://{Settings.IpAddress}:{Settings.Port}/");
                else
                {
                    SetResult("DaFailed", result.Message ?? "");
                    await ReleaseAsync();
                }
            }
            else if (action == "Stop")
            {
                await ReleaseAsync();
                SetResult("DaStopped");
            }
            else if (action == "Status")
            {
                if (service == null) SetResult("未启动");
                else if ((await service.GetStatusAsync(token)).Status)
                    SetResult("DaListening", $"http://{Settings.IpAddress}:{Settings.Port}/");
                else SetResult("DaStopped");
            }
        }
        catch (Exception ex)
        {
            if (action == "Start") await ReleaseAsync();
            SetResult("DaFailed", ex.Message);
        }
    }

    private async ValueTask ReleaseAsync()
    {
        if (service != null) await service.DisposeAsync();
        service = null;
        CanConfigure = true;
    }

    /// <summary>等待在途启停结束后释放监听端口和桥上的连接。</summary>
    public async ValueTask DisposeAsync()
    {
        closed = true;
        Core.handler.LanguageHandler.OnLanguageEvent -= OnLanguageChanged;
        RunCommand.Cancel();
        if (RunCommand.ExecutionTask is { } pending) await pending;
        await ReleaseAsync();
    }
}
