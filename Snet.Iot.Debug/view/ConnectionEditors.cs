using Snet.Windows.Controls.property;
using System.Windows;

namespace Snet.Iot.Debug.view;

/// <summary>连接参数面板沿用 Snet 的属性分组和绑定，在生成编辑器前为密码字段启用遮蔽。</summary>
public static class ConnectionEditors
{
    /// <summary>为标记过的属性面板启用连接凭据编辑器。</summary>
    public static readonly DependencyProperty MaskPasswordsProperty = DependencyProperty.RegisterAttached(
        "MaskPasswords", typeof(bool), typeof(ConnectionEditors), new PropertyMetadata(false, Configure));

    /// <summary>读取当前面板的密码遮蔽配置。</summary>
    public static bool GetMaskPasswords(PropertyControl panel) => (bool)panel.GetValue(MaskPasswordsProperty);

    /// <summary>在 XAML 设置数据源之前注册字段编辑器。</summary>
    public static void SetMaskPasswords(PropertyControl panel, bool value) => panel.SetValue(MaskPasswordsProperty, value);

    /// <summary>仅遮蔽密码与可能携带口令的连接串，不改变普通属性的更新时机。</summary>
    private static void Configure(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        ((PropertyControl)target).ConfigureEditors(editors =>
        {
            if (!(bool)args.NewValue) return;
            editors.Password("Password");
            editors.Password("PassWord");
            editors.Password("Pwd");
            editors.Password("ConnectStr");
        });
    }
}
