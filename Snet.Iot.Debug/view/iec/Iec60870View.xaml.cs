using System.Windows.Controls;

namespace Snet.Iot.Debug.view.iec;

/// <summary>101/103/104 的调试页面。</summary>
public partial class Iec60870View : UserControl
{
    /// <summary>创建界面，所有协议调用由 IecWorkspaceModel 发起。</summary>
    public Iec60870View()
    {
        InitializeComponent();
        StatusControlFactory.Apply(IecParametersGrid);
        StatusControlFactory.Apply(IecStatusGrid);
    }
    /// <summary>格式化当前表格的选中项；事件行展示其底层协议详情。</summary>
    private void Detail_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is IecWorkspaceModel model && sender is DataGrid { SelectedItem: { } row })
            model.ResultText = DemoData.Format(row is Iec60870EventRow item ? item.Detail : row);
    }
}
