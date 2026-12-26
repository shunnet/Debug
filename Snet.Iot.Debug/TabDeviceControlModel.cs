using CommunityToolkit.Mvvm.Input;
using Snet.Iot.Debug.model;
using Snet.Windows.Core.mvvm;
using System.Collections.ObjectModel;
using System.Windows;

namespace Snet.Iot.Debug
{
    public class TabDeviceControlModel : BindNotify
    {
        /// <summary>初始化空页签集合，首次添加页面前隐藏容器。</summary>
        public TabDeviceControlModel()
        {
            AutoCheckTabControlVisibility();
        }

        /// <summary>
        /// 设备点位
        /// </summary>
        public ObservableCollection<TabControlDeviceModel> Devices
        {
            get => devices;
            set => SetProperty(ref devices, value);
        }
        private ObservableCollection<TabControlDeviceModel> devices = new ObservableCollection<TabControlDeviceModel>();

        /// <summary>
        /// 添加设备
        /// </summary>
        /// <param name="nameKey">名称的Key</param>
        /// <param name="control">用户控件</param>
        public void AddDevice(string nameKey, System.Windows.Controls.UserControl control)
        {
            var tab = new TabControlDeviceModel(nameKey, control);
            Devices.Insert(0, tab);
            SelectedDevicesItem = tab;
            AutoCheckTabControlVisibility();
        }

        /// <summary>
        /// 设置已存在的项选中,移动到最前方
        /// </summary>
        /// <param name="nameKey">名称的Key</param>
        /// <param name="control">未找到对应页签时使用的控件。</param>
        public void SetSelected(string nameKey, System.Windows.Controls.UserControl control)
        {
            TabControlDeviceModel? device = devices.FirstOrDefault(s => s.NameKey == nameKey);
            if (device == null)
            {
                AddDevice(nameKey, control);
                return;
            }
            int index = Devices.IndexOf(device);
            if (index > 0) Devices.Move(index, 0);
            SelectedDevicesItem = device;
        }

        /// <summary>
        /// 选中的设备项
        /// </summary>
        public TabControlDeviceModel? SelectedDevicesItem
        {
            get => GetProperty(() => SelectedDevicesItem);
            set => SetProperty(() => SelectedDevicesItem, value);
        }

        /// <summary>
        /// 显示隐藏
        /// </summary>
        public Visibility TabControlVisibility
        {
            get => GetProperty(() => TabControlVisibility);
            set => SetProperty(() => TabControlVisibility, value);
        }

        /// <summary>
        /// 自动检查tab控件是否显示隐藏
        /// </summary>
        public void AutoCheckTabControlVisibility()
        {
            if (Devices.Count > 0)
            {
                TabControlVisibility = Visibility.Visible;
            }
            else
            {
                TabControlVisibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// 关闭 tab 项
        /// </summary>
        public IAsyncRelayCommand CloseTabCommand => closeTabCommand ??= new AsyncRelayCommand<TabControlDeviceModel>(CloseTabCommandAsync);
        private IAsyncRelayCommand? closeTabCommand;
        /// <summary>仅关闭命令指定且仍在集合内的实例，避免重复释放。</summary>
        private Task CloseTabCommandAsync(TabControlDeviceModel? tab) =>
            tab is not null && Devices.Contains(tab) ? CloseAsync([tab]) : Task.CompletedTask;

        /// <summary>保留右键命中的页签，关闭其余已有页面。</summary>
        public IAsyncRelayCommand CloseOthersTabCommand => closeOthersTabCommand ??= new AsyncRelayCommand<TabControlDeviceModel>(CloseOthersTabCommandAsync);
        private IAsyncRelayCommand? closeOthersTabCommand;

        /// <summary>只处理当前快照。若菜单打开后目标已被关闭，则忽略过期命令。</summary>
        private Task CloseOthersTabCommandAsync(TabControlDeviceModel? tab)
        {
            if (tab is null || !Devices.Contains(tab)) return Task.CompletedTask;
            SelectedDevicesItem = tab;
            return CloseAsync(Devices.Where(item => item != tab).ToArray());
        }

        /// <summary>关闭发出命令时已打开的所有页签。</summary>
        public IAsyncRelayCommand CloseAllTabCommand => closeAllTabCommand ??= new AsyncRelayCommand(CloseAllTabCommandAsync);
        private IAsyncRelayCommand? closeAllTabCommand;

        /// <summary>在 UI 线程同步取得快照，新创建的页面不参与本轮释放。</summary>
        private Task CloseAllTabCommandAsync() => CloseAsync(Devices.ToArray());

        /// <summary>先从界面移除目标再等待清理，异步期间不再使用索引或改写新的选中项。</summary>
        private Task CloseAsync(TabControlDeviceModel[] closing)
        {
            foreach (var page in closing) Devices.Remove(page);
            if (SelectedDevicesItem is null || !Devices.Contains(SelectedDevicesItem))
                SelectedDevicesItem = Devices.FirstOrDefault();
            AutoCheckTabControlVisibility();
            return Task.WhenAll(closing.Select(page => page.DisposeAsync().AsTask()));
        }

        /// <summary>窗口退出时同时等待用户先前发起、仍在后台释放资源的关闭命令。</summary>
        internal Task ShutdownAsync() => Task.WhenAll(
            closeTabCommand?.ExecutionTask is { IsCompleted: false } single ? single : Task.CompletedTask,
            closeOthersTabCommand?.ExecutionTask is { IsCompleted: false } others ? others : Task.CompletedTask,
            closeAllTabCommand?.ExecutionTask is { IsCompleted: false } all ? all : Task.CompletedTask,
            CloseAllTabCommandAsync());

        /// <summary>
        /// 鼠标右键点击触发
        /// </summary>
        public IAsyncRelayCommand TabControl_PreviewMouseRightButtonDown => tabControl_PreviewMouseRightButtonDown ??= new AsyncRelayCommand<TabControlDeviceModel>(TabControl_PreviewMouseRightButtonDownAsync);
        private IAsyncRelayCommand? tabControl_PreviewMouseRightButtonDown;
        /// <summary>在弹出上下文菜单前选中仍属于本窗口的页签。</summary>
        private Task TabControl_PreviewMouseRightButtonDownAsync(TabControlDeviceModel? device)
        {
            if (device == null || !Devices.Contains(device))
                return Task.CompletedTask;

            // 选中当前 Tab
            SelectedDevicesItem = device;

            return Task.CompletedTask;
        }


    }
}
