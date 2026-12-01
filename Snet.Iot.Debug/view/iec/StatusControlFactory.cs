using Snet.Windows.Controls.property.wpf;
using System.Windows;
using System.Windows.Controls;

namespace Snet.Iot.Debug.view.iec;

/// <summary>沿用属性面板的编辑器和只读绑定，让状态文本跟随宿主的主题色。</summary>
public sealed class StatusControlFactory : PropertyGridControlFactory
{
    /// <summary>在绑定状态快照前，为 PropertyControl 内部的命名属性网格设置只读显示工厂。</summary>
    public static void Apply(Snet.Windows.Controls.property.PropertyControl panel)
    {
        var grid = (PropertyGrid)panel.FindName("propertyGrid");
        grid.ControlFactory = new StatusControlFactory();
    }

    protected override FrameworkElement CreateDefaultControl(PropertyItem property)
    {
        var control = base.CreateDefaultControl(property);
        // 库默认给只读文本设置本地 RoyalBlue，会覆盖样式中的主题画刷。
        control.SetResourceReference(Control.ForegroundProperty, "TextFillColorPrimaryBrush");
        return control;
    }
}
