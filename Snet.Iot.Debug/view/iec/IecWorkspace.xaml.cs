using Snet.PQDIF.iec61850.Mms;
using System.Windows;
using System.Windows.Controls;

namespace Snet.Iot.Debug.view.iec;

/// <summary>协议调试页；将表格选择和输入验证结果传给页签模型。</summary>
public partial class IecWorkspace : UserControl
{
    /// <summary>当前 IEC 页签独有的模型，接收验证状态和表格选中行。</summary>
    private readonly IecWorkspaceModel _model;
    /// <summary>保存仍有验证错误的输入来源，以便移除错误时判断是否还有其他无效输入。</summary>
    private readonly HashSet<object> _invalidInputs = [];

    /// <summary>创建页签与独立的视图模型，不在 Loaded 事件中重复初始化。</summary>
    public IecWorkspace()
    {
        InitializeComponent();
        StatusControlFactory.Apply(StatusGrid);
        DataContext = _model = new IecWorkspaceModel();
        _model.PropertyChanging += (_, args) =>
        {
            if (args.PropertyName != nameof(IecWorkspaceModel.LinkParameters)) return;
            // 属性面板会移除旧协议的编辑器，其验证移除事件可能已无法冒泡到工作区。
            _invalidInputs.RemoveWhere(input => input is FrameworkElement { DataContext: Iec60870Parameters });
            _model.HasInputErrors = _invalidInputs.Count > 0;
        };
    }

    /// <summary>跟踪输入框的验证错误，记录新增错误并更新工作区的命令可用状态。</summary>
    private void InputValidation_Error(object sender, ValidationErrorEventArgs e)
    {
        if (e.Action == ValidationErrorEventAction.Added)
        {
            _invalidInputs.Add(e.OriginalSource);
            DemoLog.Write("Validation", (e.OriginalSource as FrameworkElement)?.Name ?? "Input", e.Error.ErrorContent, e.Error.Exception, false);
        }
        else _invalidInputs.Remove(e.OriginalSource);
        _model.HasInputErrors = _invalidInputs.Count > 0;
    }

    /// <summary>将所选行的原始数据格式化到详情区；结果行和事件行从 Detail 属性取原始对象。</summary>
    private void Detail_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not DataGrid { SelectedItem: { } selected }) return;
        _model.ResultText = DemoData.Format(selected switch { ResultRow row => row.Detail, EventRow row => row.Detail, _ => selected });
    }

    /// <summary>将所选报告控制块的引用写入工作区，供后续订阅操作使用。</summary>
    private void Rcb_SelectionChanged(object sender, SelectionChangedEventArgs e)
    { if (RcbGrid.SelectedItem is RcbRow row) _model.RcbReference = row.Reference; }

    /// <summary>将列表中选中的 GOOSE 控制块引用同步到操作参数。</summary>
    private void Goose_SelectionChanged(object sender, SelectionChangedEventArgs e)
    { if (GooseGrid.SelectedItem is GooseRow row) _model.GooseReference = row.Reference; }

    /// <summary>从目录项选取协议原始文件名（缺失时使用路径），同时展示该目录项的详情。</summary>
    private void File_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FilesGrid.SelectedItem is not MmsFileDirectoryEntry row) return;
        _model.CurrentFileName = row.RawName.Length > 0 ? row.RawName : row.Path;
        _model.ResultText = DemoData.Format(row);
    }
}
