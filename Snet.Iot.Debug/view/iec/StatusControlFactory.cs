using Snet.Windows.Controls.property.wpf;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Snet.Windows.Controls.textbox;

namespace Snet.Iot.Debug.view.iec;

/// <summary>为连接参数创建带图标的 Snet 输入框，并使只读状态跟随主题色。</summary>
public sealed class StatusControlFactory : PropertyGridControlFactory
{
    /// <summary>在绑定状态快照前，为 PropertyControl 内部的命名属性网格设置参数与状态的显示工厂。</summary>
    public static void Apply(Snet.Windows.Controls.property.PropertyControl panel)
    {
        var grid = (PropertyGrid)panel.FindName("propertyGrid");
        grid.ControlFactory = new StatusControlFactory();
    }

    /// <summary>沿用属性网格的布尔编辑器，仅为可编辑的复选框绑定 Material Design 主题样式。</summary>
    protected override FrameworkElement CreateBoolControl(PropertyItem property)
    {
        var control = base.CreateBoolControl(property);
        if (control is CheckBox checkbox && !property.IsReadOnly)
            checkbox.SetResourceReference(FrameworkElement.StyleProperty, "MaterialDesignSecondaryCheckBox");
        return control;
    }

    /// <summary>按参数用途为可编辑字段选择图标并即时校验；只读状态沿用基础编辑器并跟随主题文字色。</summary>
    protected override FrameworkElement CreateDefaultControl(PropertyItem property)
    {
        if (!property.IsReadOnly)
        {
            var icon = property.PropertyName switch
            {
                nameof(MmsConnectionProperties.Host) => "Address",
                nameof(MmsConnectionProperties.Port) => "Port",
                nameof(Iec60870Parameters.SerialPortInfo) => "SerialPort",
                nameof(Iec60870Parameters.Station) or nameof(Iec60870Parameters.CommonAddress) => "Address",
                nameof(Iec60870Parameters.LinkAddressSize) or nameof(Iec60870Parameters.CauseSize)
                    or nameof(Iec60870Parameters.CommonAddressSize) or nameof(Iec60870Parameters.InformationObjectAddressSize) => "Length",
                nameof(Iec60870Parameters.K) or nameof(Iec60870Parameters.W) => "Count",
                nameof(Iec60870Parameters.HandleInterval) or nameof(Iec60870Parameters.SleepTime) => "Interval",
                _ => "TimeOut"
            };
            var editor = new TextBoxControl { Margin = new Thickness(0), ClearButtonEnabled = false };
            if (property.PropertyName == nameof(Iec60870Parameters.SerialPortInfo))
                editor.Hint = "COM3-9600-8-E-1";
            editor.SetResourceReference(TextBoxControl.IconProperty, icon);
            var binding = property.CreateBinding(UpdateSourceTrigger.PropertyChanged);
            binding.NotifyOnValidationError = true;
            editor.SetBinding(TextBoxControl.TextProperty, binding);
            return editor;
        }
        var control = base.CreateDefaultControl(property);
        // 库默认给只读文本设置本地 RoyalBlue，会覆盖样式中的主题画刷。
        control.SetResourceReference(Control.ForegroundProperty, "TextFillColorPrimaryBrush");
        return control;
    }
}
