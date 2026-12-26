using CommunityToolkit.Mvvm.Input;
using MaterialDesignThemes.Wpf;
using Newtonsoft.Json;
using Opc.Ua;
using Snet.Core.handler;
using Snet.Iot.Debug.handler;
using Snet.Iot.Debug.model;
using Snet.Model.data;
using Snet.Opc.core;
using Snet.Opc.ua.client;
using Snet.Utility;
using Snet.Windows.Controls.handler;
using Snet.Windows.Controls.property;
using Snet.Windows.Core.mvvm;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Snet.Iot.Debug.viewModel
{
    /// <summary>管理单个 OPC UA 浏览会话、节点树、选中项详情和本地导出。</summary>
    public class OpcUaNodeBrowsingModel : BindNotify, IDisposable, IAsyncDisposable
    {
        /// <summary>用与采集页一致的密码编辑器构造本页独立的 OPC UA 连接弹窗。</summary>
        public OpcUaNodeBrowsingModel() => view.ConnectionEditors.SetMaskPasswords(param, true);

        /// <summary>
        /// DAQ对象
        /// </summary>
        public OpcUaClientOperate? Daq;

        /// <summary>
        /// 属性弹窗
        /// </summary>
        public PropertyControl param = new PropertyControl() { ButtonVisibility = Visibility.Visible };

        /// <summary>
        /// 树节点集合
        /// </summary>
        public ObservableCollection<OpcUaNodeBrowseStructuralBody> Node
        {
            get => GetProperty(() => Node);
            set => SetProperty(() => Node, value);
        }

        /// <summary>
        /// 树节点选中集合
        /// </summary>
        public OpcUaNodeBrowseStructuralBody? NodeSelectedItem
        {
            get => GetProperty(() => NodeSelectedItem);
            set => SetProperty(() => NodeSelectedItem, value);
        }
        /// <summary>
        /// 节点信息集合
        /// </summary>
        public ObservableCollection<OpcUaNodeBrowseMessageStructuralBody> NodeMessage
        {
            get => GetProperty(() => NodeMessage);
            set => SetProperty(() => NodeMessage, value);
        }

        /// <summary>
        /// 选中的节点信息
        /// </summary>
        public OpcUaNodeBrowseMessageStructuralBody? NodeMessageSelectedItem
        {
            get => GetProperty(() => NodeMessageSelectedItem);
            set => SetProperty(() => NodeMessageSelectedItem, value);
        }

        /// <summary>
        /// 地址
        /// </summary>
        public string Address
        {
            get => GetProperty(() => Address);
            set => SetProperty(() => Address, value);
        }

        /// <summary>
        /// 内容菜单打开触发
        /// </summary>
        public IAsyncRelayCommand DataGrid_ContextMenuOpening => dataGrid_ContextMenuOpening ??= new AsyncRelayCommand<ContextMenuEventArgs>(DataGrid_ContextMenuOpeningAsync);
        private IAsyncRelayCommand? dataGrid_ContextMenuOpening;
        /// <summary>未选中有效数据行时阻止打开复制菜单。</summary>
        private Task DataGrid_ContextMenuOpeningAsync(ContextMenuEventArgs? e)
        {
            if (e?.OriginalSource is not DependencyObject target || VisualUpwardSearch<DataGrid>(target) is not DataGrid dataGrid)
                return Task.CompletedTask;

            // 最终裁决：
            // 只要当前不是“行右键”，就禁止弹出
            if (dataGrid.SelectedItem == null)
            {
                e.Handled = true;
            }
            return Task.CompletedTask;
        }

        /// <summary>
        /// 鼠标右键点击触发
        /// </summary>
        public IAsyncRelayCommand DataGrid_PreviewMouseRightButtonDown => dataGrid_PreviewMouseRightButtonDown ??= new AsyncRelayCommand<MouseButtonEventArgs>(DataGrid_PreviewMouseRightButtonDownAsync);
        private IAsyncRelayCommand? dataGrid_PreviewMouseRightButtonDown;
        /// <summary>右键命中行时同步选中项，空白处清除旧选择。</summary>
        private Task DataGrid_PreviewMouseRightButtonDownAsync(MouseButtonEventArgs? e)
        {
            if (e?.OriginalSource is not DependencyObject target || VisualUpwardSearch<DataGrid>(target) is not DataGrid dataGrid)
                return Task.CompletedTask;

            var dep = VisualUpwardSearch<DataGridRow>(target);
            if (dep is DataGridRow row)
            {
                // 右键在行上
                dataGrid.SelectedItem = row.Item;
                row.IsSelected = true;
                row.Focus();
            }
            else
            {
                // 右键空白：清空选择
                dataGrid.SelectedItem = null;
                e.Handled = true; // 阻止默认右键
            }
            return Task.CompletedTask;
        }

        /// <summary>
        /// 复制
        /// </summary>
        public IRelayCommand Copy => p_Copy ??= new RelayCommand(CopyValue);
        private IRelayCommand? p_Copy;

        /// <summary>复制当前节点地址。</summary>
        private void CopyValue()
        {
            if (NodeMessageSelectedItem == null)
                return;
            System.Windows.Clipboard.SetDataObject(NodeMessageSelectedItem.Address);
        }

        /// <summary>
        /// 打开
        /// </summary>
        public IAsyncRelayCommand On => p_On ??= new AsyncRelayCommand(OnAsync);
        IAsyncRelayCommand? p_On;
        /// <summary>捕获浏览和文件操作异常，关闭触发的取消不显示错误对话框。</summary>
        private async Task ExecuteAsync(Func<Task> operation)
        {
            if (disposed != 0) return;
            var session = browseToken;
            try { await operation(); }
            catch (Exception ex)
            {
                if (disposed != 0 || session?.IsCancellationRequested == true || ex is OperationCanceledException) return;
                await Snet.Windows.Controls.message.MessageBox.Show($"{App.LanguageOperate.GetLanguageValue("节点加载失败")}：{ex.Message}");
            }
        }

        /// <summary>打开参数窗口，确认后连接并加载根节点。</summary>
        public Task OnAsync() => ExecuteAsync(OpenSessionAsync);

        /// <summary>使用独立取消源标记连接所有权，防止关闭后异步创建的连接重新生效。</summary>
        private async Task OpenSessionAsync()
        {
            if (Daq == null)
            {
                param.SetBasics(new OpcUaClientData.Basics());
                var accepted = await DialogHost.Show(param, "DialogHost");
                if (disposed != 0) return;
                if (accepted is true)
                {
                    OpcUaClientData.Basics basics = param.GetBasics() as OpcUaClientData.Basics
                        ?? throw new InvalidOperationException("The OPC UA connection settings are invalid.");
                    var owner = browseToken = new CancellationTokenSource();
                    var token = owner.Token;
                    try
                    {
                        var client = await OpcUaClientOperate.InstanceAsync(basics);
                        if (token.IsCancellationRequested)
                        {
                            await client.DisposeAsync();
                            return;
                        }
                        Daq = client;
                        OperateResult result = await client.OnAsync(token);
                        if (token.IsCancellationRequested) return;
                        if (result.Status)
                        {
                            Node = new ObservableCollection<OpcUaNodeBrowseStructuralBody>();
                            await GetNodeInformAsync(token);
                        }
                        else
                        {
                            await OffAsync();
                            await Snet.Windows.Controls.message.MessageBox.Show(result.Message ?? string.Empty);
                        }
                    }
                    catch
                    {
                        if (ReferenceEquals(owner, browseToken)) await OffAsync();
                        throw;
                    }
                }
                else
                {
                    await Snet.Windows.Controls.message.MessageBox.Show(App.LanguageOperate.GetLanguageValue("已取消") ?? "已取消");
                }
            }
            else
            {
                await Snet.Windows.Controls.message.MessageBox.Show(App.LanguageOperate.GetLanguageValue("连接已经打开，如需更换请先关闭此连接") ?? "连接已经打开，如需更换请先关闭此连接");
            }
        }

        /// <summary>
        /// 关闭
        /// </summary>
        public IAsyncRelayCommand Off => p_Off ??= new AsyncRelayCommand(() => ExecuteAsync(OffAsync));
        IAsyncRelayCommand? p_Off;
        /// <summary>取消旧请求并立即清空对应节点，释放旧会话时不再修改新会话。</summary>
        public async Task OffAsync()
        {
            CancellationTokenSource? cancellation = browseToken;
            browseToken = null;
            cancellation?.Cancel();

            OpcUaClientOperate? daq = Daq;
            Daq = null;
            DisposeNodes();
            cancellation?.Dispose();
            if (daq != null)
            {
                try { await daq.OffAsync(); }
                finally { await daq.DisposeAsync(); }
            }
        }

        #region 节点浏览
        /// <summary>
        /// 生命周期：浏览节点
        /// </summary>
        CancellationTokenSource? browseToken;
        /// <summary>
        /// 选中的项
        /// </summary>
        private OpcUaNodeBrowseStructuralBody? IsSelectItem;
        /// <summary>树节点选中后触发：显示当前节点及子节点的详细信息。</summary>
        public IAsyncRelayCommand TreeView_SelectedItemChanged => p_TreeView_SelectedItemChanged ??= new AsyncRelayCommand<RoutedPropertyChangedEventArgs<object>>(e => ExecuteAsync(() => TreeView_SelectedItemChangedAsync(e)), AsyncRelayCommandOptions.AllowConcurrentExecutions);
        IAsyncRelayCommand? p_TreeView_SelectedItemChanged;
        /// <summary>读取当前节点或已加载的直接子节点，切换选择后丢弃旧请求结果。</summary>
        public async Task TreeView_SelectedItemChangedAsync(RoutedPropertyChangedEventArgs<object>? e)
        {
            if (e?.NewValue is not OpcUaNodeBrowseStructuralBody selectedNode) return;

            if (selectedNode.NodeID is not ReferenceDescription reference) return;
            if (Daq is not OpcUaClientOperate client || browseToken is null) return;

            IsSelectItem = selectedNode;
            var token = browseToken.Token;
            NodeMessage?.Clear();

            NodeId nodeId = (NodeId)reference.NodeId;

            if (selectedNode.Children.Count == 1 && selectedNode.Children[0].NodeID == null)
            {
                await GetNodeInformAsync(nodeId, selectedNode, token);
                if (token.IsCancellationRequested || selectedNode != IsSelectItem) return;
            }

            Address = nodeId.ToString();
            var nodeIds = new List<NodeId>();

            if (selectedNode.Children.Count > 0)
            {
                foreach (var child in selectedNode.Children)
                {
                    if (child?.NodeID is ReferenceDescription childRef)
                        nodeIds.Add((NodeId)childRef.NodeId);
                }
            }
            else
            {
                nodeIds.Add(nodeId);
            }

            if (nodeIds.Count == 0) return;
            DataValue[] dataValues = await client.DetailedReadAllNodeDataAsync(nodeIds, token);
            if (token.IsCancellationRequested || selectedNode != IsSelectItem) return;
            await ShowDetailedMessageAsync(client, selectedNode, dataValues, nodeIds, token);
        }

        /// <summary>表格被选中时更新地址绑定。</summary>
        public IAsyncRelayCommand DataGrid_SelectedCellsChanged => p_DataGrid_SelectedCellsChanged ??= new AsyncRelayCommand<object>(DataGrid_SelectedCellsChangedAsync);
        IAsyncRelayCommand? p_DataGrid_SelectedCellsChanged;
        /// <summary>表格选中项变化后更新可复制的节点地址。</summary>
        public Task DataGrid_SelectedCellsChangedAsync(object? e)
        {
            if (!string.IsNullOrWhiteSpace(NodeMessageSelectedItem?.Name))
                Address = NodeMessageSelectedItem.Address;

            return Task.CompletedTask;
        }

        /// <summary>TreeView 节点展开时触发动态加载。</summary>
        public IAsyncRelayCommand TreeViewItem_Expanded => p_TreeViewItem_Expanded ??= new AsyncRelayCommand<RoutedEventArgs>(e => ExecuteAsync(() => TreeViewItem_ExpandedAsync(e)));
        IAsyncRelayCommand? p_TreeViewItem_Expanded;
        /// <summary>首次展开时加载第一页子节点，已展开项保持已有结果。</summary>
        private async Task TreeViewItem_ExpandedAsync(RoutedEventArgs? e)
        {
            if (e?.OriginalSource is TreeViewItem item && item.DataContext is OpcUaNodeBrowseStructuralBody node)
            {
                if (node.PageIndex > 1) return;
                if (node.NodeID is ReferenceDescription reference && node.Children.Count == 1 && node.Children[0].NodeID == null)
                {
                    IsSelectItem = node;
                    if (browseToken == null) return;
                    await GetNodeInformAsync((NodeId)reference.NodeId, node, browseToken.Token);
                }
            }
        }

        /// <summary>使用本次批量读取的五个属性构建详情，避免每行再次联网读取类型或重用过期值。</summary>
        private async Task ShowDetailedMessageAsync(OpcUaClientOperate client, OpcUaNodeBrowseStructuralBody selected,
            DataValue[] values, List<NodeId> nodeIds, CancellationToken token)
        {
            if (values.Length != nodeIds.Count * 5) throw new InvalidDataException("Incomplete OPC UA response.");
            var rows = new ObservableCollection<OpcUaNodeBrowseMessageStructuralBody>();
            for (int i = 0; i < nodeIds.Count; i++)
            {
                int offset = i * 5;
                var value = values[offset + 1].WrappedValue;
                rows.Add(new OpcUaNodeBrowseMessageStructuralBody
                {
                    Index = i + 1,
                    Name = nodeIds[i].IdentifierAsString ?? string.Empty,
                    Address = nodeIds[i].ToString(),
                    Value = value.AsBoxedObject()?.ToString() ?? string.Empty,
                    Type = value.TypeInfo.BuiltInType.ToString(),
                    Description = values[offset + 4].WrappedValue.AsBoxedObject()?.ToString() ?? string.Empty,
                    AccessLevel = await client.GetAccessLevelAsync(values[offset + 2], token)
                });
            }
            if (!token.IsCancellationRequested && selected == IsSelectItem) NodeMessage = rows;
        }

        /// <summary>读取当前主题中的节点图标，缺失时使用默认图标或空图像。</summary>
        public Task<DrawingImage> GetIcon(string iconKey, string defaultKey = "Default") =>
            Task.FromResult(Application.Current?.TryFindResource(iconKey) as DrawingImage
                ?? Application.Current?.TryFindResource(defaultKey) as DrawingImage ?? new DrawingImage());

        /// <summary>查找指定类型的可视父控件，未匹配时返回空。</summary>
        public T? FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            DependencyObject? parentObject = VisualTreeHelper.GetParent(child);

            while (parentObject != null)
            {
                if (parentObject is T parent)
                    return parent;

                parentObject = VisualTreeHelper.GetParent(parentObject);
            }

            return null;
        }
        /// <summary>
        /// 滚动条到底部时加载更多节点
        /// </summary>
        public IAsyncRelayCommand ScrollViewer_ScrollChanged => p_ScrollViewer_ScrollChanged ??= new AsyncRelayCommand<ScrollChangedEventArgs>(e => ExecuteAsync(() => ScrollViewer_ScrollChangedAsync(e)));
        IAsyncRelayCommand? p_ScrollViewer_ScrollChanged;
        /// <summary>向下滚动接近末尾时请求下一页，忽略纯布局变化。</summary>
        private async Task ScrollViewer_ScrollChangedAsync(ScrollChangedEventArgs? e)
        {
            if (e == null) return;

            // 若未发生滚动变化（如 TreeViewItem 展开引起的），则跳过
            if (e.VerticalChange <= 0)
                return;

            if (e.VerticalOffset >= e.ExtentHeight - e.ViewportHeight - 50)
            {
                if (IsSelectItem?.NodeID is not ReferenceDescription reference || browseToken is null) return;
                await GetNodeInformAsync((NodeId)reference.NodeId, IsSelectItem, browseToken.Token);
            }
        }

        /// <summary>
        /// 第一次加载
        /// </summary>
        private async Task GetNodeInformAsync(CancellationToken token)
        {
            OpcUaClientOperate client = Daq ?? throw new InvalidOperationException("OPC UA client is not connected.");
            NodeId id = (NodeId)ObjectIds.ObjectsFolder;
            List<ReferenceDescription> references = await client.GetAllNodeAsync(id, token);
            foreach (var reference in references)
            {
                if (token.IsCancellationRequested) return; // 取消操作

                List<ReferenceDescription> childRefs = await client.GetAllNodeAsync((NodeId)reference.NodeId, token);

                if (token.IsCancellationRequested)
                    return;

                var iconName = await client.GetNodeIconTypeAsync(reference, id, token);

                var body = new OpcUaNodeBrowseStructuralBody
                {
                    Name = reference.BrowseName.Name ?? reference.DisplayName.Text ?? string.Empty,
                    NodeID = reference,
                    Icon = await GetIcon(iconName),
                    IconKey = iconName,
                    Count = childRefs.Count > 0 ? $"( {childRefs.Count} )" : string.Empty
                };
                if (childRefs.Count > 0)
                    body.Children.Add(new());
                if (token.IsCancellationRequested) { body.Dispose(); return; }
                Node.Add(body);
            }
        }

        /// <summary>UI 线程复用同一节点尚未完成的分页，不重复请求或跳页。</summary>
        private Task GetNodeInformAsync(NodeId nodeId, OpcUaNodeBrowseStructuralBody parent, CancellationToken token)
        {
            if (parent.IsFetching) return parent.PendingPage!;
            if (parent.IsLoading || token.IsCancellationRequested) return Task.CompletedTask;
            return parent.PendingPage = LoadPageAsync(nodeId, parent, token);
        }

        /// <summary>整页加载成功后替换占位项并推进页码，失败或取消时释放本页新建的节点。</summary>
        private async Task LoadPageAsync(NodeId nodeId, OpcUaNodeBrowseStructuralBody parent, CancellationToken token)
        {
            var pending = new List<OpcUaNodeBrowseStructuralBody>();
            try
            {
                OpcUaClientOperate client = Daq ?? throw new InvalidOperationException("OPC UA client is not connected.");
                if (parent.IsLoading || token.IsCancellationRequested) return;
                NodeId id = (NodeId)ObjectIds.ObjectsFolder;
                List<ReferenceDescription> references = await client.GetAllNodeAsync(nodeId, token);
                PagedResult<ReferenceDescription> result = PageHandler.ToPagedResult(references, parent.PageIndex);
                foreach (var reference in result.Items)
                {
                    if (token.IsCancellationRequested) return; // 取消操作

                    List<ReferenceDescription> childRefs = await client.GetAllNodeAsync((NodeId)reference.NodeId, token);

                    var iconName = await client.GetNodeIconTypeAsync(reference, id, token);

                    var body = new OpcUaNodeBrowseStructuralBody
                    {
                        Name = reference.BrowseName.Name ?? reference.DisplayName.Text ?? string.Empty,
                        NodeID = reference,
                        Icon = await GetIcon(iconName),
                        IconKey = iconName,
                        Count = childRefs.Count > 0 ? $"( {childRefs.Count} )" : string.Empty
                    };
                    if (childRefs.Count > 0)
                        body.Children.Add(new());
                    pending.Add(body);
                }
                if (token.IsCancellationRequested) return;
                if (parent.Children.Count == 1 && parent.Children[0].NodeID == null)
                {
                    parent.Children[0].Dispose();
                    parent.Children.Clear();
                }
                foreach (var child in pending) parent.Children.Add(child);
                pending.Clear();
                parent.PageIndex = result.PageIndex + 1;
                parent.IsLoading = result.IsLastPage;
            }
            finally
            {
                foreach (var child in pending) child.Dispose();
            }
        }

        /// <summary>鼠标右键 TreeView 上点击，确保节点被选中。</summary>
        public IAsyncRelayCommand TreeView_PreviewMouseRightButtonDown => p_TreeView_PreviewMouseRightButtonDown ??= new AsyncRelayCommand<MouseButtonEventArgs>(TreeView_PreviewMouseRightButtonDownAsync);
        IAsyncRelayCommand? p_TreeView_PreviewMouseRightButtonDown;
        /// <summary>按鼠标命中目标设置右键操作对象，避免复用上一次选择。</summary>
        public Task TreeView_PreviewMouseRightButtonDownAsync(MouseButtonEventArgs? e)
        {
            if (e?.OriginalSource is DependencyObject dep)
            {
                var treeItem = VisualUpwardSearch<TreeViewItem>(dep) as TreeViewItem;
                NodeSelectedItem = treeItem?.DataContext as OpcUaNodeBrowseStructuralBody;
            }
            return Task.CompletedTask;
        }

        /// <summary>递归查找指定类型的父控件。</summary>
        private DependencyObject? VisualUpwardSearch<T>(DependencyObject source)
        {
            while (source != null && source is not T)
                source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
            return source;
        }

        /// <summary>导出当前节点及其子节点结构到 json。</summary>
        public IAsyncRelayCommand ContextMenu_ExpNode => p_ContextMenu_ExpNode ??= new AsyncRelayCommand<object>(e => ExecuteAsync(() => ContextMenu_ExpNodeAsync(e)));
        IAsyncRelayCommand? p_ContextMenu_ExpNode;
        /// <summary>拒绝占位节点、未加载完的分页及在途子树，防止不完整的导出被报告为成功。</summary>
        internal static bool CanExport(OpcUaNodeBrowseStructuralBody node) =>
            node.NodeID is ReferenceDescription && !node.IsFetching &&
            (node.Children.Count == 0 || node.IsLoading && node.Children.All(CanExport));

        /// <summary>将完整节点树和地址清单写到用户选择的目录。</summary>
        public async Task ContextMenu_ExpNodeAsync(object? e)
        {
            if (NodeSelectedItem == null)
            {
                await Snet.Windows.Controls.message.MessageBox.Show(App.LanguageOperate.GetLanguageValue("请选中节点后操作") ?? "请选中节点后操作");
                return;
            }

            OpcUaClientOperate client = Daq ?? throw new InvalidOperationException("OPC UA client is not connected.");
            if (!CanExport(NodeSelectedItem) || browseToken == null)
            {
                await Snet.Windows.Controls.message.MessageBox.Show(App.LanguageOperate.GetLanguageValue("请把所有子节点都展开在进行导出操作") ?? "请把所有子节点都展开在进行导出操作");
                return;
            }
            var token = browseToken.Token;
            var selected = NodeSelectedItem;
            string path = Win32Handler.Select(App.LanguageOperate.GetLanguageValue("请选择文件夹") ?? "请选择文件夹", true);
            if (string.IsNullOrEmpty(path))
            {
                await Snet.Windows.Controls.message.MessageBox.Show(App.LanguageOperate.GetLanguageValue("取消节点导出，未选择存储路径") ?? "取消节点导出，未选择存储路径");
                return;
            }

            token.ThrowIfCancellationRequested();
            var jsonRoot = await ExpNodesAsync(selected, client, token);
            if (jsonRoot == null)
            {
                await Snet.Windows.Controls.message.MessageBox.Show(App.LanguageOperate.GetLanguageValue("请把所有子节点都展开在进行导出操作") ?? "请把所有子节点都展开在进行导出操作");
                return;
            }

            string baseName = SanitizeFileName(jsonRoot.Name ?? "Node");
            string timeStamp = DateTime.Now.ToString("yyyyMMddHHmmssffffff");

            string pathTree = System.IO.Path.Combine(path, $"[{baseName}]Node {timeStamp}.json");


            var exportedNodes = new List<NodeBody>();
            CollectLeafNodes(jsonRoot, exportedNodes);

            Address addressList = new() { AddressArray = [] };
            foreach (NodeBody exportedNode in exportedNodes)
            {
                if (Enum.TryParse(exportedNode.DataType, out BuiltInType builtInType))
                {
                    addressList.AddressArray.Add(new AddressDetails
                    {
                        AddressName = exportedNode.Address,
                        AddressDescribe = exportedNode.Description,
                        AddressDataType = client.TypeConvert(builtInType)
                    });
                }
            }

            string pathAddress = System.IO.Path.Combine(path, $"[{baseName}]Node_Address {timeStamp}.json");
            await ExportPairAsync(pathTree, JsonConvert.SerializeObject(jsonRoot, Formatting.Indented),
                pathAddress, addressList.ToJson(true), token);

            await Snet.Windows.Controls.message.MessageBox.Show($"{App.LanguageOperate.GetLanguageValue("节点成功导出至") ?? "节点成功导出至"}：{pathAddress}");
        }

        /// <summary>在目标目录暂存两个 JSON。发布失败时撤回本次新建的文件，不覆盖已有导出。</summary>
        internal static async Task ExportPairAsync(string treePath, string tree, string addressPath, string addresses, CancellationToken token)
        {
            string suffix = $".{Guid.NewGuid():N}.tmp";
            try
            {
                await File.WriteAllTextAsync(treePath + suffix, tree, token);
                await File.WriteAllTextAsync(addressPath + suffix, addresses, token);
                token.ThrowIfCancellationRequested();
                File.Move(treePath + suffix, treePath);
                try { File.Move(addressPath + suffix, addressPath); }
                catch
                {
                    File.Delete(treePath);
                    throw;
                }
            }
            finally
            {
                File.Delete(treePath + suffix);
                File.Delete(addressPath + suffix);
            }
        }

        /// <summary>辅助递归导出子节点数据结构。</summary>
        private static async Task<NodeBody?> ExpNodesAsync(OpcUaNodeBrowseStructuralBody node, OpcUaClientOperate daq, CancellationToken token)
        {
            if (node.NodeID is not ReferenceDescription refDesc) return null;

            token.ThrowIfCancellationRequested();
            var nodeJson = new NodeBody();
            NodeId nodeId = (NodeId)refDesc.NodeId;

            DataValue[] values = await daq.DetailedReadAllNodeDataAsync([nodeId], token);
            if (values.Length < 5)
            {
                throw new InvalidDataException($"节点 {nodeId} 的详细数据不完整。");
            }

            token.ThrowIfCancellationRequested();
            nodeJson.DataType = values[1].WrappedValue.TypeInfo.BuiltInType.ToString();
            nodeJson.Name = values[3].WrappedValue.AsBoxedObject()?.ToString() ?? string.Empty;
            nodeJson.Description = values[4].WrappedValue.AsBoxedObject()?.ToString() ?? string.Empty;

            if (node.Children.Count > 0)
            {
                nodeJson.Nodes = new();
                foreach (var child in node.Children)
                {
                    var childJson = await ExpNodesAsync(child, daq, token);
                    if (childJson == null) return null;
                    nodeJson.Nodes.Add(childJson);
                }
            }
            else
            {
                nodeJson.Address = nodeId.ToString();
                nodeJson.Name = refDesc.ToString();
            }
            return nodeJson;
        }

        /// <summary>按树顺序将末端地址追加到目标集合。</summary>
        internal static void CollectLeafNodes(NodeBody node, List<NodeBody> destination)
        {
            if (node.Nodes is { Count: > 0 })
            {
                foreach (var sub in node.Nodes)
                    CollectLeafNodes(sub, destination);
            }
            else
            {
                destination.Add(node);
            }
        }

        /// <summary>替换 Windows 文件名非法字符，名称为空时回退到 Node。</summary>
        internal static string SanitizeFileName(string value)
        {
            char[] invalid = System.IO.Path.GetInvalidFileNameChars();
            string sanitized = string.Concat(value.Select(c => invalid.Contains(c) ? '_' : c)).Trim();
            return string.IsNullOrEmpty(sanitized) ? "Node" : sanitized;
        }

        /// <summary>订阅选中节点。</summary>
        public IAsyncRelayCommand ContextMenu_Subscribe => p_ContextMenu_Subscribe ??= new AsyncRelayCommand<object>(e => ExecuteAsync(() => ContextMenu_SubscribeAsync(e)));
        IAsyncRelayCommand? p_ContextMenu_Subscribe;
        /// <summary>订阅右键目标下已加载的叶节点并显示驱动结果。</summary>
        public async Task ContextMenu_SubscribeAsync(object? e)
        {
            if (NodeSelectedItem == null)
            {
                await Snet.Windows.Controls.message.MessageBox.Show(App.LanguageOperate.GetLanguageValue("请选中节点后操作") ?? "请选中节点后操作");
                return;
            }

            OpcUaClientOperate client = Daq ?? throw new InvalidOperationException("OPC UA client is not connected.");
            var address = new Address
            {
                AddressArray = SubscribeNodes(NodeSelectedItem).ConvertAll(a => new AddressDetails { AddressName = a })
            };

            var result = await client.SubscribeAsync(address);
            await Snet.Windows.Controls.message.MessageBox.Show(result.ToJson(true));
        }

        /// <summary>取消订阅。</summary>
        public IAsyncRelayCommand ContextMenu_UnSubscribe => p_ContextMenu_UnSubscribe ??= new AsyncRelayCommand<object>(e => ExecuteAsync(() => ContextMenu_UnSubscribeAsync(e)));
        IAsyncRelayCommand? p_ContextMenu_UnSubscribe;
        /// <summary>取消已加载叶节点订阅并显示驱动结果。</summary>
        public async Task ContextMenu_UnSubscribeAsync(object? e)
        {
            if (NodeSelectedItem == null)
            {
                await Snet.Windows.Controls.message.MessageBox.Show(App.LanguageOperate.GetLanguageValue("请选中节点后操作") ?? "请选中节点后操作");
                return;
            }

            OpcUaClientOperate client = Daq ?? throw new InvalidOperationException("OPC UA client is not connected.");
            var address = new Address
            {
                AddressArray = SubscribeNodes(NodeSelectedItem)
                    .ConvertAll(a => new AddressDetails { AddressName = a })
            };

            var result = await client.UnSubscribeAsync(address);
            await Snet.Windows.Controls.message.MessageBox.Show(result.ToJson(true));
        }

        /// <summary>获取节点中所有末端节点地址。</summary>
        internal static List<string> SubscribeNodes(OpcUaNodeBrowseStructuralBody node, List<string>? result = null)
        {
            result ??= new();
            if (node.Children.Count == 0)
            {
                var value = (node.NodeID as ReferenceDescription)?.NodeId.ToString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    result.Add(value);
                }
            }
            else
            {
                foreach (var child in node.Children)
                {
                    SubscribeNodes(child, result);
                }
            }
            return result;
        }
        #endregion


        private int disposed;

        /// <summary>同步取消浏览并释放节点及客户端。</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }
            browseToken?.Cancel();
            browseToken?.Dispose();
            browseToken = null;
            Daq?.Dispose();
            Daq = null;
            DisposeNodes();
            GC.SuppressFinalize(this);
        }

        /// <summary>关闭页签时取消浏览并异步释放客户端，重复调用无副作用。</summary>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }
            await OffAsync();
            GC.SuppressFinalize(this);
        }

        /// <summary>解除整棵树的主题订阅，清空表格、地址和右键菜单目标。</summary>
        private void DisposeNodes()
        {
            if (Node is not null)
            {
                foreach (OpcUaNodeBrowseStructuralBody node in Node)
                {
                    node.Dispose();
                }
                Node.Clear();
            }
            NodeMessage?.Clear();
            NodeSelectedItem = null;
            NodeMessageSelectedItem = null;
            IsSelectItem = null;
            Address = string.Empty;
        }
    }
}
