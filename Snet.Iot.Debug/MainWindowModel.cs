using CommunityToolkit.Mvvm.Input;
using Snet.Iot.Debug.handler;
using Snet.Iot.Debug.view;
using Snet.Iot.Debug.viewModel;
using Snet.Model.data;
using Snet.Utility;
using Snet.Windows.Controls.handler;
using Snet.Windows.Core.handler;
using Snet.Windows.Core.mvvm;
using System.Collections.ObjectModel;
using System.Windows;
using Wpf.Ui.Controls;

namespace Snet.Iot.Debug
{
    public class MainWindowModel : BindNotify
    {
        /// <summary>创建当前窗口的分组菜单及底部单例入口。</summary>
        public MainWindowModel()
        {
            // 初始化菜单项数据源
            MenuItemsSource = MenuItemsOperate(App.LanguageOperate);   //给菜单项赋值
            FooterMenuItemsSource = FooterMenuItemsOperate(App.LanguageOperate);  //给底部菜单项赋值
        }
        /// <summary>
        /// 界面加载
        /// </summary>
        public IAsyncRelayCommand NavigationView_Loaded => navigationView_Loaded ??= new AsyncRelayCommand<object>(NavigationView_LoadedAsync);
        private IAsyncRelayCommand? navigationView_Loaded;
        // 主题切换会再次触发 Loaded，默认页只在首次成功加载时打开。
        private bool navigationInitialized;
        /// <summary>等待宿主控件就绪，换肤重新加载时不再创建默认页。</summary>
        private async Task NavigationView_LoadedAsync(object? sender)
        {
            if (sender is not RoutedEventArgs routedEvent || routedEvent.Source is not NavigationView view)
            {
                return;
            }
            await Application.Current.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                if (navigationInitialized) return;
                if (App.tabDeviceModel == null)
                {
                    var tabDevice = ControlFinder.FindControlsInLogicalTree<Snet.Iot.Debug.TabDeviceControl>(view).FirstOrDefault();
                    App.tabDeviceModel = tabDevice?.DataContext.GetSource<TabDeviceControlModel>();
                }
                if (App.tabDeviceModel != null)
                {
                    if (!App.tabDeviceModel.Devices.Any(device => device.NameKey == "关于"))
                    {
                        App.tabDeviceModel.AddDevice("关于", InjectionWpf.GetService<About>());
                    }
                    navigationInitialized = true;
                }
            }));
        }


        /// <summary>
        /// 选中触发
        /// </summary>
        public IAsyncRelayCommand NavigationView_SelectionChanged => navigationView_SelectionChanged ??= new AsyncRelayCommand<object>(NavigationView_SelectionChangedAsync);
        private IAsyncRelayCommand? navigationView_SelectionChanged;
        /// <summary>依据实际菜单分组路由；初始化完成前不将页面交给页签容器。</summary>
        private async Task NavigationView_SelectionChangedAsync(object? sender)
        {
            if (sender is not RoutedEventArgs routedEvent || routedEvent.Source is not NavigationView view)
            {
                return;
            }
            if (App.tabDeviceModel == null)
            {
                var tabDevice = ControlFinder.FindControlsInLogicalTree<Snet.Iot.Debug.TabDeviceControl>(view).FirstOrDefault();
                App.tabDeviceModel = tabDevice?.DataContext.GetSource<TabDeviceControlModel>();
            }
            if (App.tabDeviceModel != null)
            {
                if (view.SelectedItem is not { } selectedItem)
                {
                    return; // 选择被清空（如导航重建）时无目标项
                }
                if (selectedItem.TargetPageTag == "关于")
                {
                    App.tabDeviceModel.SetSelected(selectedItem.TargetPageTag, InjectionWpf.GetService<About>());
                }
                else
                {
                    string sTag = selectedItem.TargetPageTag;
                    // 换肤或收起菜单会卸载菜单项，WPF-UI 会清空其父级引用。
                    // 直接从菜单分组查找，避免路由依赖控件的加载状态。
                    string? parentTag = view.MenuItems.OfType<NavigationViewItem>()
                        .FirstOrDefault(group => group.MenuItems.Contains(selectedItem))?.ContentStringFormat;
                    if (parentTag is null)
                    {
                        return;
                    }
                    System.Windows.Controls.UserControl? page = (parentTag, sTag) switch
                    {
                        ("Daq", _) => InjectionWpf.GetService<Daq>(),
                        ("DaqService", "OpcUaService") => InjectionWpf.GetService<OpcUaService>(),
                        ("DaqService", "DaHttpService") => InjectionWpf.GetService<DaHttpService>(),
                        ("Mq", _) => InjectionWpf.GetService<Mq>(),
                        ("MqService", "MqttService") => InjectionWpf.GetService<MqttService>(),
                        ("MqService", "MqttWsService") => InjectionWpf.GetService<MqttWebSocketService>(),
                        ("MqService", "NettyService") => InjectionWpf.GetService<NettyService>(),
                        ("通信", _) => InjectionWpf.GetService<Communication>(),
                        ("通信服务端", _) => InjectionWpf.GetService<CommunicationService>(),
                        ("工具", "IecWorkspace") => InjectionWpf.GetService<view.iec.IecWorkspace>(),
                        ("工具", "Svg") => InjectionWpf.GetService<Svg>(),
                        ("工具", "Gif") => InjectionWpf.GetService<Gif>(),
                        ("工具", "OpcUaNodeBrowsing") => InjectionWpf.GetService<OpcUaNodeBrowsing>(),
                        _ => null
                    };
                    if (page is null) return;

                    try
                    {
                        // 模板初始化会创建消息队列和订阅；失败时页面尚未归页签管理。
                        await ((page, page.DataContext) switch
                        {
                            (Daq, DaqModel model) => model.SetObjectAsync(sTag),
                            (Mq, MqModel model) => model.SetObjectAsync(sTag),
                            (Communication, CommunicationModel model) => model.SetObjectAsync(sTag),
                            (CommunicationService, CommunicationServiceModel model) => model.SetObjectAsync(sTag),
                            (Daq or Mq or Communication or CommunicationService, _) =>
                                throw new InvalidOperationException($"{page.GetType().Name}: invalid DataContext"),
                            _ => Task.CompletedTask
                        });
                    }
                    catch
                    {
                        if (page.DataContext is IAsyncDisposable resource) await resource.DisposeAsync();
                        else if (page.DataContext is IDisposable disposable) disposable.Dispose();
                        throw;
                    }
                    App.tabDeviceModel.AddDevice(sTag, page);
                }
            }
        }

        /// <summary>
        /// 菜单项数据源
        /// </summary>
        public ICollection<object> MenuItemsSource
        {
            get => GetProperty(() => MenuItemsSource);
            set => SetProperty(() => MenuItemsSource, value);
        }
        /// <summary>
        /// 底部菜单项数据源
        /// </summary>
        public ICollection<object> FooterMenuItemsSource
        {
            get => GetProperty(() => FooterMenuItemsSource);
            set => SetProperty(() => FooterMenuItemsSource, value);
        }

        /// <summary>
        /// 菜单项操作
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        public ObservableCollection<object> MenuItemsOperate(LanguageModel model)
        {
            // 1. 定义菜单结构
            var menuData = new[]
            {
                new
                {
                    Title = "Daq",
                    ContentStringFormat ="Daq",
                    Icon = SymbolRegular.CatchUp24,
                    SubIcon = SymbolRegular.Molecule28,
                    SubNames = new[] { "OpcUa","OpcDa","OpcDaHttp", "TEP", "Sim", "DB", "性能测试", "Modbus", "西门子","三菱", "欧姆龙", "罗克韦尔", "汇川", "倍福", "电力通讯规约",
                        "台达","西蒙", "永宏", "富士", "通用电气", "英威腾", "基恩士", "LSis", "麦格米特", "松下", "丰田", "丰炜",
                        "维控", "信捷", "山武", "安川", "横河", "图尔克", "理化", "自由协议", "发那科",
                        "科伺", "东方马达", "宇电" }
                },
                new
                {
                    Title = "DaqService",
                    ContentStringFormat ="DaqService",
                    Icon = SymbolRegular.CatchUp24,
                    SubIcon = SymbolRegular.Molecule28,
                    SubNames = new[] { "OpcUaService", "DaHttpService" }
                },
                new
                {
                    Title = "Mq",
                    ContentStringFormat ="Mq",
                    Icon = SymbolRegular.Flowchart24,
                    SubIcon = SymbolRegular.PlayMultiple16,
                    SubNames = new[] { "Mqtt", "Netty", "RabbitMQ", "Kafka", "NetMQ", "RocketMQ","Redis" }
                },
                new
                {
                    Title = "MqService",
                    ContentStringFormat ="MqService",
                    Icon = SymbolRegular.Flowchart24,
                    SubIcon = SymbolRegular.PlayMultiple16,
                    SubNames = new[] { "MqttService", "MqttWsService", "NettyService" }
                },
                new
                {
                    Title = "通信",
                    ContentStringFormat ="通信",
                    Icon = SymbolRegular.Communication16,
                    SubIcon = SymbolRegular.ArrowTrendingSparkle24,
                    SubNames = new[] { "Tcp", "Ws", "UdpClient", "UdpBroadcast", "UdpMulticast", "Serial" }
                },
                new
                {
                    Title = "通信服务端",
                    ContentStringFormat ="通信服务端",
                    Icon = SymbolRegular.Communication16,
                    SubIcon = SymbolRegular.ArrowTrendingSparkle24,
                    SubNames = new[] { "TcpService", "WsService", "UdpService" }
                },
                new
                {
                    Title = "工具",
                    ContentStringFormat ="工具",
                    Icon = SymbolRegular.Toolbox28,
                    SubIcon = SymbolRegular.SplitVertical20,
                    SubNames = new[] { "OpcUaNodeBrowsing", "IecWorkspace", "Svg", "Gif" }
                }
            };


            var collection = new ObservableCollection<object>();

            foreach (var menu in menuData)
            {
                // 3. 生成子菜单项
                var subItems = menu.SubNames
                    .Select(name => WpfUiHandler.CreationControl(name, menu.SubIcon, App.tabDeviceType, true, model))
                    .Cast<object>()
                    .ToArray();

                // 4. 构建顶级导航项
                var navItem = new NavigationViewItem
                {
                    NavigationCacheMode = NavigationCacheMode.Required,
                    Content = menu.Title,
                    ContentStringFormat = menu.ContentStringFormat,
                    Icon = new SymbolIcon { Symbol = menu.Icon },
                    MenuItemsSource = subItems
                };

                collection.Add(navItem);
            }

            return collection;
        }

        /// <summary>
        /// 底部菜单项操作
        /// </summary>
        /// <returns>返回新的菜单项</returns>
        public ObservableCollection<object> FooterMenuItemsOperate(LanguageModel model) => new ObservableCollection<object> { WpfUiHandler.CreationControl("关于", SymbolRegular.Info28, App.tabDeviceType, true, model) };
    }
}
