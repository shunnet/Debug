using Snet.Core.communication.net.http.service;
using Snet.Iot.Debug.viewModel;
using Snet.Opc.da.client;
using Snet.Opc.da.http.service;
using Snet.Windows.Controls.handler;
using System.Windows.Controls;

namespace Snet.Iot.Debug.view;

/// <summary>绑定驱动自身的配置，嵌套 OPC DA 参数也使用同一套属性控件。</summary>
public partial class DaHttpService : UserControl
{
    /// <summary>信息编辑器的语法着色处理器，编辑器卸载时释放，重新加载时重建。</summary>
    private EditHandler? requestEditorHandler;

    /// <summary>配置嵌套 DA 属性的编辑方式，连接信息编辑器的着色生命周期，并创建页签模型。</summary>
    public DaHttpService()
    {
        InitializeComponent();
        ParametersPanel.ConfigureEditors(editors =>
        {
            editors.AutoUpdateText = true;
            editors.Nested(nameof(OpcDaHttpServiceData.Basics.HttpService), http =>
            {
                http.StringLines(nameof(HttpServiceData.Basics.AllowedOrigins), 60);
                http.ReadOnlyLines<HttpServiceData.AbsolutePathsModel>(nameof(HttpServiceData.Basics.AbsolutePaths), 104,
                    route => $"{route.Method} {route.Path}");
            });
            editors.Nested(nameof(OpcDaHttpServiceData.Basics.OpcDa), da =>
            {
                da.Template(nameof(OpcDaClientData.Basics.SName), "OpcServerNameTemplate");
                da.Password(nameof(OpcDaClientData.Basics.Password));
            });
        });
        RequestEditor.Loaded += (_, _) => requestEditorHandler ??= new EditHandler(RequestEditor, App.EditModels, color: ("#454545", "#FEFEFE"));
        RequestEditor.Unloaded += (_, _) =>
        {
            requestEditorHandler?.Dispose();
            requestEditorHandler = null;
        };
        DataContext = new DaHttpServiceModel();
    }

    /// <summary>日志文档更新后将触发事件的编辑器滚动到末尾，显示最新消息。</summary>
    private void RequestEditor_TextChanged(object sender, EventArgs e) =>
        ((Snet.Windows.Controls.edit.TextEditorControl)sender).ScrollToEnd();
}
