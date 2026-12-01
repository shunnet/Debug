using Snet.Iot.Debug.viewModel;
using Snet.Windows.Controls.property;
using Snet.Windows.Controls.property.wpf;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Globalization;
using Snet.Core.communication.net.http.service;
using Snet.Opc.da.client;
using Snet.Opc.da.http.service;

namespace Snet.Iot.Debug.view;

/// <summary>绑定驱动自身的配置，嵌套 OPC DA 参数也使用同一套属性控件。</summary>
public partial class DaHttpService : UserControl
{
    public DaHttpService()
    {
        InitializeComponent();
        ((PropertyGrid)ParametersPanel.FindName("propertyGrid")).ControlFactory = new SettingsControlFactory();
        DataContext = new DaHttpServiceModel();
    }

    private sealed class SettingsControlFactory : PropertyGridControlFactory
    {
        public override FrameworkElement CreateControl(PropertyItem property, PropertyControlFactoryOptions options)
        {
            switch (property.PropertyName)
            {
                case nameof(OpcDaHttpServiceData.Basics.OpcDa):
                    var nested = new PropertyControl();
                    ((PropertyGrid)nested.FindName("propertyGrid")).ControlFactory = this;
                    nested.SetBinding(PropertyControl.BasicsDataProperty, property.CreateBinding());
                    return nested;
                case nameof(OpcDaClientData.Basics.SName):
                    var serverName = new ContentControl();
                    serverName.SetResourceReference(ContentControl.ContentTemplateProperty, "OpcServerNameTemplate");
                    serverName.SetBinding(ContentControl.ContentProperty, property.CreateBinding());
                    return serverName;
                case nameof(OpcDaClientData.Basics.Password):
                    return CreatePasswordControl(property);
                case nameof(HttpServiceData.Basics.AllowedOrigins):
                case nameof(HttpServiceData.Basics.AbsolutePaths):
                    bool routes = property.PropertyName == nameof(HttpServiceData.Basics.AbsolutePaths);
                    var editor = new TextBoxEx
                    {
                        AcceptsReturn = true,
                        IsReadOnly = routes,
                        Height = routes ? 104 : 60,
                        VerticalContentAlignment = VerticalAlignment.Top,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                    };
                    var binding = property.CreateBinding(UpdateSourceTrigger.PropertyChanged);
                    binding.Mode = routes ? BindingMode.OneWay : BindingMode.TwoWay;
                    binding.Converter = new LinesConverter();
                    editor.SetBinding(TextBox.TextProperty, binding);
                    return editor;
                default:
                    property.AutoUpdateText = true;
                    return base.CreateControl(property, options);
            }
        }
    }

    /// <summary>每行编辑一个允许来源；驱动定义的接口按请求方法和实际路径展示。</summary>
    private sealed class LinesConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
        {
            IEnumerable<string> origins => string.Join(Environment.NewLine, origins),
            IEnumerable<HttpServiceData.AbsolutePathsModel> paths => string.Join(Environment.NewLine, paths.Select(p => $"{p.Method} {p.Path}")),
            _ => ""
        };

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            ((string)value).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }
}
