using Snet.Windows.Controls.button;
using Snet.Windows.Controls.textbox;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Snet.Iot.Debug.view.iec;

/// <summary>将 IEC 操作名和实时输入验证接入 Snet 控件内部的按钮与文本框。</summary>
public static class IecControls
{
    /// <summary>将操作样式应用到 Snet 控件内部实际接收鼠标和命令的按钮。</summary>
    public static readonly DependencyProperty InnerButtonStyleProperty = DependencyProperty.RegisterAttached(
        "InnerButtonStyle", typeof(Style), typeof(IecControls), new PropertyMetadata(null, OnInnerButtonStyleChanged));

    /// <summary>读取应用于 Snet 内部按钮的附加样式。</summary>
    public static Style GetInnerButtonStyle(ButtonControl control) => (Style)control.GetValue(InnerButtonStyleProperty);
    /// <summary>设置内部按钮的附加样式，供标题栏和普通操作使用各自的悬浮效果。</summary>
    public static void SetInnerButtonStyle(ButtonControl control, Style value) => control.SetValue(InnerButtonStyleProperty, value);

    /// <summary>把新样式传给实际接收指针事件的按钮，用 SetCurrentValue 保留原有值来源。</summary>
    private static void OnInnerButtonStyleChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        var content = (ContentControl)target;
        ((Button)content.Content).SetCurrentValue(FrameworkElement.StyleProperty, args.NewValue);
    }

    /// <summary>保存 IEC 操作名，并在值改变时转发给实际执行命令的按钮。</summary>
    public static readonly DependencyProperty CommandParameterProperty = DependencyProperty.RegisterAttached(
        "CommandParameter", typeof(string), typeof(IecControls), new PropertyMetadata(null, OnParameterChanged));

    /// <summary>读取该按钮传给 IEC 命令的操作名。</summary>
    public static string GetCommandParameter(ButtonControl control) => (string)control.GetValue(CommandParameterProperty);
    /// <summary>设置按钮的操作名，供共用命令分派到对应协议操作。</summary>
    public static void SetCommandParameter(ButtonControl control, string value) => control.SetValue(CommandParameterProperty, value);

    /// <summary>将外层控件收到的附加属性值同步到内部按钮的 CommandParameter。</summary>
    private static void OnParameterChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        var content = (ContentControl)target;
        ((Button)content.Content).CommandParameter = args.NewValue;
    }

    /// <summary>决定内部文本框是在输入时还是失去焦点时向外层控件提交内容。</summary>
    public static readonly DependencyProperty UpdateTextOnChangeProperty = DependencyProperty.RegisterAttached(
        "UpdateTextOnChange", typeof(bool), typeof(IecControls), new PropertyMetadata(false, OnUpdateTextChanged));

    /// <summary>读取内部文本框是否逐次提交文本变化。</summary>
    public static bool GetUpdateTextOnChange(TextBoxControl control) => (bool)control.GetValue(UpdateTextOnChangeProperty);
    /// <summary>设置提交时机；启用后，用户不必移开焦点即可校验刚输入的参数。</summary>
    public static void SetUpdateTextOnChange(TextBoxControl control, bool value) => control.SetValue(UpdateTextOnChangeProperty, value);

    /// <summary>重新绑定内部输入框与外层 Text 属性，按附加属性选择即时提交或失焦提交。</summary>
    private static void OnUpdateTextChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        var control = (TextBoxControl)target;
        var input = ((Grid)control.Content).Children.OfType<TextBox>().Single();
        input.SetBinding(TextBox.TextProperty, new Binding(nameof(control.Text))
        {
            Source = control,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = (bool)args.NewValue ? UpdateSourceTrigger.PropertyChanged : UpdateSourceTrigger.LostFocus
        });
    }
}
