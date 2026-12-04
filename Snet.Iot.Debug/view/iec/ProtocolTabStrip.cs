using System.Windows;
using System.Windows.Controls;

namespace Snet.Iot.Debug.view.iec;

/// <summary>在单行协议页签中显示当前选项，同时允许用户自由滚动到其他页签。</summary>
public sealed class ProtocolTabStrip : ScrollViewer
{
    /// <summary>本次加载期间所属的页签控件，卸载时用于解除选择事件订阅。</summary>
    private TabControl? tabs;

    /// <summary>在模板加载后跟踪选中页签，并在卸载时解除订阅以支持换肤重载。</summary>
    public ProtocolTabStrip()
    {
        Loaded += (_, _) =>
        {
            tabs = TemplatedParent as TabControl;
            if (tabs is null) return;
            tabs.SelectionChanged += OnSelectionChanged;
            ShowSelectedHeader();
        };
        Unloaded += (_, _) =>
        {
            if (tabs is not null) tabs.SelectionChanged -= OnSelectionChanged;
            tabs = null;
        };
    }

    /// <summary>仅响应所属 TabControl 的选择变化，避免内部列表的冒泡事件拉动页签栏。</summary>
    private void OnSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (args.OriginalSource == sender) ShowSelectedHeader();
    }

    /// <summary>视口或内容宽度改变时重新定位选中标题；单纯移动滚动条时保留用户位置。</summary>
    protected override void OnScrollChanged(ScrollChangedEventArgs args)
    {
        base.OnScrollChanged(args);
        if (args.ViewportWidthChange != 0 || args.ExtentWidthChange != 0) ShowSelectedHeader();
    }

    /// <summary>确认选中标题属于当前滚动区域后，将它滚动到可见范围内。</summary>
    private void ShowSelectedHeader()
    {
        if (tabs?.SelectedItem is TabItem selected && IsAncestorOf(selected))
            selected.BringIntoView();
    }
}
