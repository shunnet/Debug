using System.ComponentModel;
using Height = Snet.Windows.Controls.property.core.DataAnnotations.HeightAttribute;
using AutoUpdateText = Snet.Windows.Controls.property.core.DataAnnotations.AutoUpdateTextAttribute;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Snet.Opc.da.http.client;
using Snet.Utility;
using static Snet.Opc.da.http.client.OpcDaHttpClientData;

namespace Snet.Iot.Debug.viewModel;

/// <summary>直接操作 DA HTTP 桥的接口，OPC 连接和组由服务端按名称保存。</summary>
public partial class DaHttpClientModel : ObservableObject, IAsyncDisposable
{
    [Description("协议")]
    public RequestType Scheme { get; set; }
    [Description("HTTP 主机"), AutoUpdateText]
    public string Host { get; set; } = "127.0.0.1";
    [Description("端口"), AutoUpdateText]
    public string Port { get; set; } = "6688";
    [Description("OPC 服务名"), AutoUpdateText]
    public string Server { get; set; } = "Knight.OPC.Server.Demo";
    [Description("组名"), AutoUpdateText]
    public string Group { get; set; } = "Snet";
    [Description("请求接口")]
    public RequestMethod Method { get; set; }
    [Description("点位（每行一个，写入时填写一个）"), AutoUpdateText, Height(60)]
    public string Items { get; set; } = "";
    [Description("写入值"), AutoUpdateText]
    public string Value { get; set; } = "";
    [property: Browsable(false)]
    [ObservableProperty] private string _result = "";
    private readonly Basics settings = new();
    private readonly OpcDaHttpClientOperate client;
    private bool closed;

    public DaHttpClientModel() => client = new(settings);

    /// <summary>按所选接口提交参数，显示桥返回的业务结果或传输错误。</summary>
    [property: Browsable(false)]
    [RelayCommand]
    private async Task SendAsync(CancellationToken token)
    {
        if (closed) return;
        try
        {
            if (!int.TryParse(Port, out int port) || port is < 1 or > 65535 || Uri.CheckHostName(Host.Trim()) == UriHostNameType.Unknown)
                throw new FormatException("请输入有效的主机和端口（1–65535）。");
            var opcname = Server.Trim();
            var groupname = Group.Trim();
            var items = Items.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            object body = Method switch
            {
                RequestMethod.ReqOPCServerNameList => new { },
                RequestMethod.ReqAddItemsOfGroup or RequestMethod.ReqDelItemsOfGroup when items.Length > 0
                    => new { opcname, groupname, itemlist = items.Select(itemname => new { itemname }).ToArray() },
                RequestMethod.ReqAddItemsOfGroup or RequestMethod.ReqDelItemsOfGroup => throw new FormatException("请至少输入一个点位。"),
                RequestMethod.ReqWriteItemValue when items.Length == 1 => new { opcname, groupname, itemname = items[0], itemvalue = Value },
                RequestMethod.ReqWriteItemValue => throw new FormatException("写入时请输入一个点位。"),
                RequestMethod.ReqAddGroupOfOPC or RequestMethod.ReqDelGroupOfOPC or RequestMethod.ReqGetItemsOfGroup
                    or RequestMethod.ReqReadItemsValueOfGroup => new { opcname, groupname },
                _ => new { opcname }
            };
            settings.IpAddress = Host.Trim();
            settings.Port = port;
            settings.RequestType = Scheme;
            var response = await client.RequestAsync(Method, body, token);
            Result = response.Status ? response.ResultData.ToJson(true) ?? response.Message ?? "" : response.Message ?? "请求失败";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { Result = ex.Message; }
    }

    /// <summary>关闭页签时取消在途请求并等待客户端释放。</summary>
    public async ValueTask DisposeAsync()
    {
        if (closed) return;
        closed = true;
        SendCommand.Cancel();
        if (SendCommand.ExecutionTask is { } pending) await pending;
        await client.DisposeAsync();
    }
}
