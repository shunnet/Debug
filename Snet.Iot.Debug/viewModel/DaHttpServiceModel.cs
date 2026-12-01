using System.ComponentModel;
using AutoUpdateText = Snet.Windows.Controls.property.core.DataAnnotations.AutoUpdateTextAttribute;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Snet.Opc.da.client;
using Snet.Opc.da.http.service;

namespace Snet.Iot.Debug.viewModel;

/// <summary>拥有此页签启动的 HTTP 监听器及其 OPC DA 会话。</summary>
public partial class DaHttpServiceModel : ObservableObject, IAsyncDisposable
{
    [Description("监听地址"), AutoUpdateText]
    public string Host { get; set; } = "127.0.0.1";
    [Description("端口"), AutoUpdateText]
    public string Port { get; set; } = "6688";
    [Description("OPC DA 主机"), AutoUpdateText]
    public string OpcHost { get; set; } = "localhost";
    [Description("DA 接口版本")]
    public OpcDaClientData.ApiVerType Version { get; set; } = OpcDaClientData.ApiVerType.COM_DA_20;
    [property: Browsable(false)]
    [ObservableProperty] private string _result = "未启动";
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
                if (!int.TryParse(Port, out int port) || port is < 1 or > 65535 || string.IsNullOrWhiteSpace(Host) || string.IsNullOrWhiteSpace(OpcHost))
                    throw new FormatException("请输入监听地址、有效端口（1–65535）和 OPC DA 主机。");
                service = new(new() { IpAddress = Host.Trim(), Port = port, OpcDa = new() { Host = OpcHost.Trim(), ApiVerType = Version } });
                CanConfigure = false;
                var result = await service.OnAsync(token);
                Result = result.Status ? $"正在监听 http://{Host.Trim()}:{port}/" : result.Message ?? "启动失败";
                if (!result.Status) await ReleaseAsync();
            }
            else if (action == "Stop")
            {
                await ReleaseAsync();
                Result = "已停止";
            }
            else Result = service == null ? "未启动" : (await service.GetStatusAsync(token)).Message ?? "";
        }
        catch (Exception ex) { Result = ex.Message; }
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
        RunCommand.Cancel();
        if (RunCommand.ExecutionTask is { } pending) await pending;
        await ReleaseAsync();
    }
}
