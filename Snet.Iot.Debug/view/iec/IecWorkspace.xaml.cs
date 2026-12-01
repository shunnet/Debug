using Snet.PQDIF.iec61850.Mms;
using System.Windows;
using System.Windows.Controls;

namespace Snet.Iot.Debug.view.iec;

/// <summary>协议调试页；将表格选择和输入验证结果传给页签模型。</summary>
public partial class IecWorkspace : UserControl
{
    private readonly IecWorkspaceModel _model;
    private readonly HashSet<object> _invalidInputs = [];

    /// <summary>创建页签与独立的视图模型，不在 Loaded 事件中重复初始化。</summary>
    public IecWorkspace()
    {
        InitializeComponent();
        StatusControlFactory.Apply(StatusGrid);
        DataContext = _model = new IecWorkspaceModel();
    }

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

    private void Detail_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not DataGrid { SelectedItem: { } selected }) return;
        _model.ResultText = DemoData.Format(selected switch { ResultRow row => row.Detail, EventRow row => row.Detail, _ => selected });
    }

    private void Rcb_SelectionChanged(object sender, SelectionChangedEventArgs e)
    { if (RcbGrid.SelectedItem is RcbRow row) _model.RcbReference = row.Reference; }

    private void Goose_SelectionChanged(object sender, SelectionChangedEventArgs e)
    { if (GooseGrid.SelectedItem is GooseRow row) _model.GooseReference = row.Reference; }

    private void File_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FilesGrid.SelectedItem is not MmsFileDirectoryEntry row) return;
        _model.CurrentFileName = row.RawName.Length > 0 ? row.RawName : row.Path;
        _model.ResultText = DemoData.Format(row);
    }
}
