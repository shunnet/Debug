using Microsoft.Extensions.DependencyInjection;
using Snet.Core.handler;
using Snet.Iot.Debug.model;
using Snet.Iot.Debug.view;
using Snet.Iot.Debug.view.iec;
using Snet.Iot.Debug.viewModel;
using Snet.PQDIF;
using Snet.Windows.Controls.button;
using Snet.Windows.Controls.textbox;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Snet.Windows.Core.handler;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Wpf.Ui.Controls;

namespace Snet.Iot.Debug.Tests;

/// <summary>导航重复加载时默认页签初始化的回归测试。</summary>
[TestClass]
public sealed class NavigationLoadedTests
{
    /// <summary>重复 Loaded 不干扰页签，实际窗口双向换肤后仍能导航。</summary>
    [STATestMethod]
    public void Loaded_InitializesAboutOnceAndPreservesSelection()
    {
        var application = new Application();
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(application.Dispatcher));
        var previousModel = App.tabDeviceModel;
        var tabs = new TabDeviceControlModel();
        try
        {
            InjectionWpf.AddService(services => services.AddSingleton<About>());
            var model = new MainWindowModel();
            var view = new NavigationView();
            var args = new RoutedEventArgs(FrameworkElement.LoadedEvent, view);

            // 首次未找到容器不能消耗初始化机会。
            App.tabDeviceModel = null;
            ExecuteLoaded(model, args);
            App.tabDeviceModel = tabs;
            ExecuteLoaded(model, args);
            Assert.HasCount(1, tabs.Devices);
            Assert.AreEqual("关于", tabs.SelectedDevicesItem!.NameKey);

            tabs.AddDevice("测试设备", new UserControl());
            var selectedDevice = tabs.SelectedDevicesItem;
            ExecuteLoaded(model, args);
            ExecuteLoaded(model, args);
            Assert.HasCount(2, tabs.Devices);
            Assert.AreSame(selectedDevice, tabs.SelectedDevicesItem);

            var aboutTab = tabs.Devices.Single(tab => tab.NameKey == "关于");
            tabs.Devices.Remove(aboutTab);
            aboutTab.Dispose();
            ExecuteLoaded(model, args);
            Assert.HasCount(1, tabs.Devices);
            Assert.AreSame(selectedDevice, tabs.SelectedDevicesItem);

            // 导航选中事件先创建关于页时，首次 Loaded 也不能重复添加或抢占选中页。
            tabs.AddDevice("关于", InjectionWpf.GetService<About>());
            tabs.SelectedDevicesItem = selectedDevice;
            ExecuteLoaded(new MainWindowModel(), args);
            Assert.HasCount(2, tabs.Devices);
            Assert.AreSame(selectedDevice, tabs.SelectedDevicesItem);

            VerifyTabLifetime();
            VerifyNavigationAfterThemeChange(application);
        }
        finally
        {
            foreach (var tab in tabs.Devices) tab.Dispose();
            App.tabDeviceModel = previousModel;
            application.Shutdown();
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    /// <summary>模拟异步断开设备，在等待期间继续开关页签。</summary>
    private sealed class DeferredRelease : IAsyncDisposable
    {
        /// <summary>由测试控制释放完成时机，避免依赖定时器或真实设备。</summary>
        internal readonly TaskCompletionSource Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>记录实际释放次数，验证重复关闭不重复释放。</summary>
        internal int Releases { get; private set; }

        /// <summary>记录本次释放并把完成权交还测试线程。</summary>
        public ValueTask DisposeAsync()
        {
            Releases++;
            return new ValueTask(Completion.Task);
        }
    }

    /// <summary>关闭命令只处理调用时的目标，后续打开的页签不被误删或抢焦点。</summary>
    private static void VerifyTabLifetime()
    {
        var root = new Grid();
        root.Children.Add(new Border());
        Assert.HasCount(1, Snet.Iot.Debug.handler.ControlFinder.FindControlsInLogicalTree<Border>(root).ToArray());

        foreach (bool keepCurrent in new[] { false, true })
        {
            var tabs = new TabDeviceControlModel();
            var release = new DeferredRelease();
            tabs.AddDevice("OpcDa", new UserControl { DataContext = release });
            var closingTab = tabs.SelectedDevicesItem;
            tabs.AddDevice("OpcUa", new UserControl());
            var keep = tabs.SelectedDevicesItem!;
            var pending = keepCurrent ? tabs.CloseOthersTabCommand.ExecuteAsync(keep) : tabs.CloseAllTabCommand.ExecuteAsync(null);
            Assert.IsFalse(pending.IsCompleted);
            tabs.AddDevice("Svg", new UserControl());
            var added = tabs.SelectedDevicesItem!;
            WaitFor(tabs.CloseTabCommand.ExecuteAsync(closingTab));
            release.Completion.SetResult();
            WaitFor(pending);
            Assert.AreEqual(1, release.Releases);
            Assert.AreSame(added, tabs.SelectedDevicesItem);
            Assert.Contains(added, tabs.Devices);
            Assert.AreEqual(keepCurrent, tabs.Devices.Contains(keep));
            WaitFor(tabs.CloseAllTabCommand.ExecuteAsync(null));
            Assert.IsEmpty(tabs.Devices);
            Assert.IsNull(tabs.SelectedDevicesItem);
            Assert.AreEqual(Visibility.Collapsed, tabs.TabControlVisibility);
        }
    }

    /// <summary>使用实际窗口验证换肤后的采集、工具、关于页和返回导航。</summary>
    private static void VerifyNavigationAfterThemeChange(Application application)
    {
        application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        application.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Snet.Windows.Core;component/themes/DarkTheme.xaml")
        });
        IconsHandler.Loading(App.IconResourcePath);
        InjectionWpf.AddService(services =>
        {
            services.AddTransient<Daq>();
            services.AddTransient<Svg>();
            services.AddTransient<Gif>();
            services.AddTransient<Communication>();
            services.AddTransient<CommunicationService>();
            services.AddTransient<Mq>();
            services.AddTransient<MqttService>();
            services.AddTransient<MqttWebSocketService>();
            services.AddTransient<NettyService>();
            services.AddTransient<OpcUaNodeBrowsing>();
            services.AddTransient<OpcUaService>();
            services.AddTransient<IecWorkspace>();
            services.AddTransient<DaHttpService>();
        });
        App.tabDeviceModel = null;

        var model = new MainWindowModel();
        var window = new MainWindow { DataContext = model, ShowInTaskbar = false };
        var initialSkin = SkinHandler.GetSkin();
        try
        {
            window.Show();
            DrainDispatcher();
            var navigation = (NavigationView)window.FindName("NavigationViewControls");
            var group = (NavigationViewItem)navigation.MenuItems[0]!;
            if (!group.IsExpanded) Click(group);
            DrainDispatcher();
            var opcUa = (NavigationViewItem)group.MenuItems[0]!;
            var opcDa = (NavigationViewItem)group.MenuItems[1]!;
            if (ReferenceEquals(navigation.SelectedItem, opcUa))
            {
                Click(opcDa);
                WaitFor(model.NavigationView_SelectionChanged.ExecutionTask!);
            }
            Click(opcUa);
            WaitFor(model.NavigationView_SelectionChanged.ExecutionTask!);
            DrainDispatcher();
            var opcUaTab = AssertShowing(navigation, "OpcUa");
            // 已选项单击不增加页签，第二次按下才创建独立页面。
            int before = App.tabDeviceModel!.Devices.Count;
            PressMenu(opcUa, 1);
            Click(opcUa);
            DrainDispatcher();
            Assert.HasCount(before, App.tabDeviceModel.Devices);
            Assert.AreSame(opcUaTab, AssertShowing(navigation, "OpcUa"));
            Assert.IsTrue(PressMenu(opcUa, 2));
            WaitFor(model.NavigationView_SelectionChanged.ExecutionTask!);
            DrainDispatcher();
            Assert.HasCount(before + 1, App.tabDeviceModel.Devices);
            var duplicate = AssertShowing(navigation, "OpcUa");
            Assert.AreNotSame(opcUaTab.Content, duplicate.Content);
            Assert.Contains(opcUaTab, App.tabDeviceModel.Devices);
            opcUaTab = duplicate;
            var initialBackground = ((System.Windows.Media.SolidColorBrush)window.Background).Color;

            WaitFor(window.SkinCommand.ExecuteAsync(null));
            DrainDispatcher();
            Assert.AreNotEqual(initialBackground, ((System.Windows.Media.SolidColorBrush)window.Background).Color);
            Assert.AreSame(opcUaTab, AssertShowing(navigation, "OpcUa"));
            Assert.IsTrue(navigation.CanGoBack, "换肤应保留已有导航历史。");
            Click(opcDa);
            WaitFor(model.NavigationView_SelectionChanged.ExecutionTask!);
            DrainDispatcher();
            Assert.AreSame(opcDa, navigation.SelectedItem);
            var opcDaTab = AssertShowing(navigation, "OpcDa");

            WaitFor(window.SkinCommand.ExecuteAsync(null));
            DrainDispatcher();
            Assert.AreEqual(initialSkin, SkinHandler.GetSkin());
            Assert.AreSame(opcDaTab, AssertShowing(navigation, "OpcDa"));
            Click(opcUa);
            WaitFor(model.NavigationView_SelectionChanged.ExecutionTask!);
            DrainDispatcher();
            AssertShowing(navigation, "OpcUa");
            Assert.AreEqual(1, App.tabDeviceModel!.Devices.Count(tab => tab.NameKey == "关于"));

            Click((ButtonBase)navigation.Template.FindName("PART_BackButton", navigation));
            WaitFor(model.NavigationView_SelectionChanged.ExecutionTask!);
            DrainDispatcher();
            AssertShowing(navigation, "OpcDa");

            var paneToggle = (ButtonBase)navigation.Template.FindName("PART_ToggleButton", navigation);
            var paneWasOpen = navigation.IsPaneOpen;
            Click(paneToggle);
            DrainDispatcher();
            Assert.AreNotEqual(paneWasOpen, navigation.IsPaneOpen);
            Click(paneToggle);
            DrainDispatcher();
            Assert.AreEqual(paneWasOpen, navigation.IsPaneOpen);

            var toolsGroup = navigation.MenuItems.OfType<NavigationViewItem>()
                .Single(item => item.ContentStringFormat == "工具");
            if (!toolsGroup.IsExpanded) Click(toolsGroup);
            DrainDispatcher();
            Click(toolsGroup.MenuItems.OfType<NavigationViewItem>().Single(item => item.TargetPageTag == "Svg"));
            WaitFor(model.NavigationView_SelectionChanged.ExecutionTask!);
            DrainDispatcher();
            AssertShowing(navigation, "Svg");

            Click((NavigationViewItem)navigation.FooterMenuItems[0]!);
            WaitFor(model.NavigationView_SelectionChanged.ExecutionTask!);
            DrainDispatcher();
            AssertShowing(navigation, "关于");
            Assert.AreEqual(1, App.tabDeviceModel!.Devices.Count(tab => tab.NameKey == "关于"));
            VerifyOtherPages(navigation, model);
            VerifyProtocolPages(navigation, model);
        }
        finally
        {
            try
            {
                // 直接关闭带有运行中服务的窗口，验证退出流程会等候页签资源释放。
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                window.Closed += (_, _) => closed.TrySetResult();
                window.Close();
                WaitFor(closed.Task);
                Assert.IsFalse(window.IsVisible);
                Assert.IsNull(App.tabDeviceModel);
            }
            finally { SkinHandler.SetSkin(initialSkin); }
        }
    }

    /// <summary>从真实菜单打开其它页面模板并关闭，验证可见性、绑定和页签隔离，不启动外部连接。</summary>
    private static void VerifyOtherPages(NavigationView navigation, MainWindowModel model)
    {
        var tabs = App.tabDeviceModel!;
        string[] examples = ["Sim", "OpcUaService", "Redis", "MqttService", "MqttWsService", "NettyService",
            "Tcp", "Ws", "Serial", "TcpService", "Gif", "OpcUaNodeBrowsing"];
        foreach (var group in navigation.MenuItems.OfType<NavigationViewItem>())
        {
            bool all = Environment.GetEnvironmentVariable("SNET_ALL_MENUS") == "1";
            var entries = group.MenuItems.OfType<NavigationViewItem>().Where(i => all
                ? i.TargetPageTag is not ("OpcUa" or "OpcDa" or "OpcDaHttp" or "DaHttpService" or "Svg" or "IecWorkspace")
                : examples.Contains(i.TargetPageTag)).ToArray();
            if (entries.Length == 0) continue;
            if (!group.IsExpanded) Click(group);
            DrainDispatcher();
            foreach (var entry in entries)
            {
                int count = tabs.Devices.Count;
                Click(entry);
                WaitFor(model.NavigationView_SelectionChanged.ExecutionTask!);
                DrainDispatcher();
                var opened = AssertShowing(navigation, entry.TargetPageTag);
                Assert.IsNotNull(opened.Content.DataContext, opened.NameKey);
                if (opened.Content.DataContext is DaqModel driver)
                {
                    Assert.IsNotNull(driver.BasicsData, opened.NameKey);
                    StringAssert.StartsWith(driver.ToolTitle, "[", opened.NameKey);
                }
                if (opened.NameKey == "Sim")
                {
                    var simulator = (DaqModel)opened.Content.DataContext;
                    simulator.Address = "test";
                    simulator.LengthText = "invalid";
                    WaitFor(simulator.ReadAsync());
                    Assert.AreEqual(0, simulator.Length);
                    Assert.AreEqual(1, simulator.TabSelectedIndex);
                    simulator.Length = 1;
                    WaitFor(simulator.OnAsync());
                    Assert.IsTrue(simulator.DeviceStatusFlashing);
                    WaitFor(simulator.OffAsync());
                    Assert.IsFalse(simulator.DeviceStatusFlashing);
                }
                if (opened.NameKey is "MqttService" or "MqttWsService" or "OpcUaService" or "Mqtt")
                {
                    var panel = Descendants<Snet.Windows.Controls.property.PropertyControl>(opened.Content).Single();
                    var masked = FindParameterEditor<Wpf.Ui.Controls.PasswordBox>(panel, Wpf.Ui.Controls.PasswordBox.PasswordProperty, "Password");
                    Assert.IsFalse(masked.RevealButtonEnabled);
                    masked.SetCurrentValue(Wpf.Ui.Controls.PasswordBox.PasswordProperty, "ui-test");
                    Assert.AreEqual("ui-test", System.ComponentModel.TypeDescriptor.GetProperties(panel.BasicsData)["Password"]!.GetValue(panel.BasicsData));
                }
                Assert.IsGreaterThan(0.0, opened.Content.ActualHeight, opened.NameKey);
                Assert.IsGreaterThan(0.0, opened.Content.ActualWidth, opened.NameKey);
                Assert.HasCount(count + 1, tabs.Devices);
                WaitFor(tabs.CloseTabCommand.ExecuteAsync(opened));
                DrainDispatcher();
                Assert.HasCount(count, tabs.Devices);
            }
        }
    }

    /// <summary>从三个菜单进入真实工作区，验证四种 IEC 协议、HTTP 请求及关闭服务后的端口复用。</summary>
    private static void VerifyProtocolPages(NavigationView navigation, MainWindowModel model)
    {
        // 在 STA 测试线程等待异步操作，同时处理 WPF 消息，再取回操作结果。
        static T WaitForResponse<T>(Task<T> pending)
        {
            WaitFor(pending);
            return pending.GetAwaiter().GetResult();
        }

        // 从指定菜单组进入目标页面并检查当前导航项，返回实际打开的设备页签。
        TabControlDeviceModel Open(string groupName, string tag)
        {
            var group = navigation.MenuItems.OfType<NavigationViewItem>().Single(g => g.ContentStringFormat == groupName);
            if (!group.IsExpanded) Click(group);
            DrainDispatcher();
            Click(group.MenuItems.OfType<NavigationViewItem>().Single(item => item.TargetPageTag == tag));
            WaitFor(model.NavigationView_SelectionChanged.ExecutionTask!);
            DrainDispatcher();
            return AssertShowing(navigation, tag);
        }

        var iecTab = Open("工具", "IecWorkspace");
        var workspace = (IecWorkspaceModel)iecTab.Content.DataContext;
        var selector = (Snet.Windows.Controls.combobox.ComboBoxControl)iecTab.Content.FindName("ProtocolSelector");
        var historyText = (Snet.Windows.Controls.property.wpf.TextBlockEx)iecTab.Content.FindName("HistoryLabel");
        var connectionLight = (Snet.Windows.Controls.ledgauge.LedGaugeControl)iecTab.Content.FindName("ConnectionIndicator");
        Assert.IsFalse(connectionLight.IsFlashing);
        Assert.AreEqual(workspace.ConnectionText, connectionLight.ToolTip);
        var window = (MainWindow)Window.GetWindow(navigation);
        var mmsTabs = (TabControl)iecTab.Content.FindName("ProtocolTabs");
        // 核对实际内容、单行标题的位置和选中指示条，并验证选中标题在滚动视口内。
        static void AssertSelectedTab(TabControl tabs, TabItem selected)
        {
            Assert.AreSame(selected.Content, tabs.SelectedContent);
            var scroller = (System.Windows.Controls.ScrollViewer)tabs.Template.FindName("HeaderScroller", tabs);
            double top = ((TabItem)tabs.Items[0]).TranslatePoint(default, scroller).Y;
            var position = selected.TranslatePoint(default, scroller);
            Assert.IsGreaterThanOrEqualTo(-1.0, position.X);
            Assert.IsLessThanOrEqualTo(scroller.ViewportWidth + 1, position.X + selected.ActualWidth);
            foreach (TabItem item in tabs.Items)
            {
                Assert.AreEqual(top, item.TranslatePoint(default, scroller).Y, 1.0);
                var mark = (Border)item.Template.FindName("SelectionMark", item);
                Assert.IsNotNull(mark);
                Assert.AreEqual(item == selected, mark.IsVisible);
                if (item == selected)
                    Assert.IsTrue(mark.Background is System.Windows.Media.SolidColorBrush brush && brush.Color.A > 0);
            }
        }
        // 验证 Snet 外层按钮为内部按钮应用了对应的主题样式和模板。
        static void CheckActionButtonTemplates(FrameworkElement page)
        {
            var actions = Descendants<ButtonControl>(page).ToArray();
            Assert.IsNotEmpty(actions);
            foreach (var action in actions)
            {
                var button = Descendants<System.Windows.Controls.Button>(action).Single();
                var styleKey = Equals(action.Style, action.FindResource("IecHeaderAction")) ? "PageAction" : "IecActionButton";
                Assert.AreSame(action.FindResource(styleKey), button.Style, action.Content);
                Assert.IsNotNull(button.Template, action.Content);
            }
        }
        // 在窗口坐标系中比较协议标题与工具栏按钮的垂直中心，允许一个 DIP 的布局误差。
        void CheckHeaderAlignment()
        {
            var names = new[] { "ProtocolHeading", "RefreshStatusButton", "ReconnectButton", "DisconnectButton", "CancelButton" };
            var centers = names.Select(name =>
            {
                var element = (FrameworkElement)iecTab.Content.FindName(name);
                Assert.IsTrue(element.IsVisible, name);
                return element.TranslatePoint(new Point(0, element.ActualHeight / 2), window).Y;
            }).ToArray();
            Assert.IsLessThanOrEqualTo(1.0, centers.Max() - centers.Min(), "标题与操作按钮应垂直居中。");
        }
        // 核对底部指示灯的位置，以及日志标签、按钮图标和文字的垂直对齐。
        void CheckLogToolbarAlignment()
        {
            var history = (FrameworkElement)iecTab.Content.FindName("HistoryLabel");
            var footer = (DockPanel)history.Parent;
            Assert.IsTrue(connectionLight.IsVisible);
            Assert.IsLessThan(12.0, connectionLight.TranslatePoint(default, footer).X);
            double center = footer.ActualHeight / 2;
            var buttons = Descendants<ButtonControl>(footer).ToArray();
            Assert.HasCount(2, buttons);
            foreach (var button in buttons)
            {
                double top = button.TranslatePoint(default, footer).Y;
                double bottom = footer.ActualHeight - top - button.ActualHeight;
                Assert.IsGreaterThanOrEqualTo(4.0, Math.Min(top, bottom), "日志按钮上下均需留白。");
                foreach (var part in new FrameworkElement[] { button, history, connectionLight,
                    Descendants<System.Windows.Controls.Image>(button).Single(image => image.Source == button.Icon),
                    Descendants<System.Windows.Controls.TextBlock>(button).Single(text => text.Text == button.Content) })
                    Assert.IsLessThanOrEqualTo(1.0, Math.Abs(part.TranslatePoint(new Point(0, part.ActualHeight / 2), footer).Y - center));
            }
        }

        CheckLogToolbarAlignment();
        CheckHeaderAlignment();
        var originalProtocolTitle = workspace.ProtocolTitle;
        var originalReady = workspace.LastResult;
        var refreshButton = (ButtonControl)iecTab.Content.FindName("RefreshStatusButton");
        CheckActionButtonTemplates(iecTab.Content);
        var originalRefresh = refreshButton.Content;
        WaitFor(window.LanguageCommand.ExecuteAsync(null));
        try
        {
            DrainDispatcher();
            Assert.AreNotEqual(originalProtocolTitle, workspace.ProtocolTitle);
            Assert.AreNotEqual(originalReady, workspace.LastResult);
            Assert.AreNotEqual(originalRefresh, refreshButton.Content);
            Assert.AreSame(iecTab, AssertShowing(navigation, "IecWorkspace"));
            CheckHeaderAlignment();
            CheckLogToolbarAlignment();
        }
        finally { WaitFor(window.LanguageCommand.ExecuteAsync(null)); }
        var firstTab = (TabItem)mmsTabs.Items[0];
        var lastTab = (TabItem)mmsTabs.Items[^1];
        mmsTabs.SetCurrentValue(TabControl.SelectedItemProperty, lastTab);
        DrainDispatcher();
        AssertSelectedTab(mmsTabs, lastTab);
        mmsTabs.MaxWidth = 640;
        DrainDispatcher();
        AssertSelectedTab(mmsTabs, lastTab);
        Assert.IsGreaterThan(0.0, ((System.Windows.Controls.ScrollViewer)mmsTabs.Template.FindName("HeaderScroller", mmsTabs)).ScrollableWidth);
        mmsTabs.ClearValue(FrameworkElement.MaxWidthProperty);
        DrainDispatcher();
        var originalTextColor = ((System.Windows.Media.SolidColorBrush)historyText.Foreground).Color;
        WaitFor(window.SkinCommand.ExecuteAsync(null));
        DrainDispatcher();
        Assert.AreSame(iecTab, AssertShowing(navigation, "IecWorkspace"));
        CheckHeaderAlignment();
        CheckLogToolbarAlignment();
        AssertSelectedTab(mmsTabs, lastTab);
        Assert.IsTrue(firstTab.Focus());
        Assert.IsTrue(firstTab.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.Right)));
        DrainDispatcher();
        AssertSelectedTab(mmsTabs, (TabItem)mmsTabs.Items[1]);
        mmsTabs.SetCurrentValue(TabControl.SelectedItemProperty, firstTab);
        Assert.AreNotEqual(originalTextColor, ((System.Windows.Media.SolidColorBrush)historyText.Foreground).Color);
        WaitFor(window.SkinCommand.ExecuteAsync(null));
        DrainDispatcher();
        var outerTabs = (TabControl)iecTab.Content.FindName("WorkspaceTabs");
        Assert.AreSame(iecTab, AssertShowing(navigation, "IecWorkspace"));
        Assert.AreEqual(3, outerTabs.SelectedIndex, "换肤后仍应显示协议调试页面。");
        Assert.IsTrue(selector.IsVisible, $"workspace={outerTabs.IsVisible}, protocol={mmsTabs.IsVisible}, loaded={selector.IsLoaded}, selected={mmsTabs.SelectedIndex}");
        Assert.IsNotNull(selector.Icon);
        Assert.IsTrue(Descendants<System.Windows.Controls.Image>(selector).Any(img => img.IsVisible && img.Source == selector.Icon));
        // 执行指定的 IEC 工作区命令，等待其异步操作结束。
        void RunIec(string action)
        {
            WaitFor(workspace.RunCommand.ExecuteAsync(action));
            Assert.IsTrue(workspace.LastSuccess, workspace.Operations[0].Message);
        }
        Assert.IsTrue(workspace.IsIec61850);
        var properties = (Snet.Windows.Controls.property.PropertyControl)iecTab.Content.FindName("StatusGrid");
        Assert.AreSame(workspace.MmsStatus, properties.BasicsData);
        // 限制连接状态区域高度，确认滚动条可见且最后一个属性可完整滚入视口。
        properties.MaxHeight = 220;
        DrainDispatcher();
        var statusScroll = Descendants<System.Windows.Controls.ScrollViewer>(properties).Single(v => v.Name == "PART_ScrollViewer");
        Assert.IsGreaterThan(0.0, statusScroll.ScrollableHeight);
        Assert.AreEqual(Visibility.Visible, statusScroll.ComputedVerticalScrollBarVisibility);
        var verticalBar = (ScrollBar)statusScroll.Template.FindName("PART_VerticalScrollBar", statusScroll);
        Assert.IsFalse(MaterialDesignThemes.Wpf.ScrollViewerAssist.GetIsAutoHideEnabled(statusScroll));
        Assert.IsTrue(verticalBar.IsVisible);
        var lastLabel = Descendants<System.Windows.Controls.Label>(properties).Last();
        statusScroll.ScrollToBottom();
        DrainDispatcher();
        double lastRowBottom = lastLabel.TranslatePoint(new Point(0, lastLabel.ActualHeight), statusScroll).Y;
        Assert.IsTrue(lastRowBottom >= lastLabel.ActualHeight && lastRowBottom <= statusScroll.ActualHeight);
        statusScroll.ScrollToTop();
        properties.ClearValue(FrameworkElement.MaxHeightProperty);
        DrainDispatcher();
        var writable = System.ComponentModel.TypeDescriptor.GetProperties(properties.BasicsData)
            .Cast<System.ComponentModel.PropertyDescriptor>().Where(p => !p.IsReadOnly).Select(p => p.Name).ToArray();
        CollectionAssert.AreEquivalent(new[] { "Host", "Port", "ConnectTimeoutMilliseconds", "RequestTimeoutMilliseconds" }, writable);
        // 找到连接属性编辑器并模拟修改文本，使测试覆盖实际的输入绑定。
        void EditConnection(string property, string value)
        {
            var editor = FindParameterEditor<TextBoxControl>(properties, TextBoxControl.TextProperty, property);
            Assert.IsNotNull(editor.Icon);
            Descendants<System.Windows.Controls.TextBox>(editor).Single().SetCurrentValue(System.Windows.Controls.TextBox.TextProperty, value);
            DrainDispatcher();
        }
        EditConnection("Port", "abc");
        Assert.IsTrue(workspace.HasInputErrors);
        EditConnection("Port", "8102");
        Assert.IsFalse(workspace.HasInputErrors);
        EditConnection("Host", "127.0.0.1");
        EditConnection("ConnectTimeoutMilliseconds", "1234");
        EditConnection("RequestTimeoutMilliseconds", "2345");
        Click(Descendants<System.Windows.Controls.Button>(refreshButton).Single());
        WaitFor(workspace.RunCommand.ExecutionTask!);
        Assert.AreEqual(8102, workspace.MmsStatus.Port);
        Assert.AreEqual(1234, workspace.MmsStatus.ConnectTimeoutMilliseconds);
        Assert.AreEqual(2345, workspace.MmsStatus.RequestTimeoutMilliseconds);
        using (var endpoint = new TcpListener(IPAddress.Parse("127.0.0.2"), 0))
        {
            endpoint.Start();
            var address = (IPEndPoint)endpoint.LocalEndpoint;
            EditConnection("Host", address.Address.ToString());
            EditConnection("Port", address.Port.ToString());
            var connect = (ButtonControl)iecTab.Content.FindName("ConnectButton");
            Click(Descendants<System.Windows.Controls.Button>(connect).Single());
            WaitForResponse(endpoint.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5))).Dispose();
            WaitFor(workspace.RunCommand.ExecutionTask!);
            Assert.AreEqual(address.Address.ToString(), workspace.IecSettings.IpAddress);
            Assert.AreEqual(address.Port, workspace.IecSettings.Port);
        }
        EditConnection("Host", "127.0.0.1");
        // 短超时已由上面的回环连接验证。为首次加载模拟器和调度留出余量，仍由 WaitFor 限时。
        Assert.AreEqual(1234, workspace.IecSettings.ConnectTimeOut);
        Assert.AreEqual(2345, workspace.IecSettings.ReceiveTimeOut);
        EditConnection("ConnectTimeoutMilliseconds", "10000");
        EditConnection("RequestTimeoutMilliseconds", "10000");
        foreach (var protocol in IecWorkspaceModel.Protocols.Where(p => p != PQDIFData.ProtocolType.IEC61850))
        {
            selector.SetCurrentValue(Snet.Windows.Controls.combobox.ComboBoxControl.SelectedItemProperty, protocol);
            DrainDispatcher();
            Assert.AreEqual(protocol, workspace.SelectedProtocol);
            Assert.IsFalse(workspace.HasInputErrors, "切换协议后已移除的输入框不应阻止连接。");
            var linkView = Descendants<Iec60870View>(iecTab.Content).Single();
            var panel = (Snet.Windows.Controls.property.PropertyControl)linkView.FindName("IecParametersGrid");
            var parameters = workspace.LinkParameters!;
            Assert.AreSame(parameters, panel.BasicsData);
            CheckActionButtonTemplates(linkView);
            var rows = Descendants<System.Windows.Controls.Label>(panel)
                .Where(label => label.IsVisible)
                .Select(label => label.GetBindingExpression(ContentControl.ContentProperty)?.ParentBinding.Source)
                .OfType<Snet.Windows.Controls.property.wpf.PropertyItem>().Select(item => item.PropertyName).ToArray();
            var expected = new List<string> { "UseSimulator", "ConnectTimeout", "RequestTimeout", "CommonAddress", "HandleInterval", "SleepTime", "GeneralInterrogationOnConnect" };
            if (workspace.IsSerial) expected.AddRange(["SerialPortInfo", "Station", "RtsEnable", "DtrEnable", "ResetLinkOnConnect"]);
            else expected.AddRange(["Host", "Port", "K", "W", "T1Milliseconds", "T3Milliseconds"]);
            if (protocol == PQDIFData.ProtocolType.IEC101) expected.Add("LinkAddressSize");
            if (workspace.IsIec10x) expected.AddRange(["CauseSize", "CommonAddressSize", "InformationObjectAddressSize"]);
            CollectionAssert.AreEquivalent(expected, rows);
            if (protocol == PQDIFData.ProtocolType.IEC104)
            {
                var last = FindParameterEditor<TextBoxControl>(panel, TextBoxControl.TextProperty, "T3Milliseconds");
                last.BringIntoView();
                DrainDispatcher();
                var center = last.TranslatePoint(new Point(last.ActualWidth / 2, last.ActualHeight / 2), panel);
                Assert.IsTrue(panel.InputHitTest(center) is DependencyObject hit && last.IsAncestorOf(hit));
                var label = Descendants<System.Windows.Controls.Label>(panel).Single(row =>
                    row.GetBindingExpression(ContentControl.ContentProperty)?.ParentBinding.Source is Snet.Windows.Controls.property.wpf.PropertyItem { PropertyName: "T3Milliseconds" });
                var original = label.Content;
                WaitFor(window.LanguageCommand.ExecuteAsync(null));
                try { DrainDispatcher(); Assert.AreNotEqual(original, label.Content); }
                finally { WaitFor(window.LanguageCommand.ExecuteAsync(null)); }
            }
            var addressEditor = FindParameterEditor<TextBoxControl>(panel, TextBoxControl.TextProperty, "CommonAddress");
            var input = Descendants<System.Windows.Controls.TextBox>(addressEditor).Single();
            input.SetCurrentValue(System.Windows.Controls.TextBox.TextProperty, "abc");
            Assert.IsTrue(workspace.HasInputErrors);
            input.SetCurrentValue(System.Windows.Controls.TextBox.TextProperty, "2");
            Assert.IsFalse(workspace.HasInputErrors);
            Assert.AreEqual(2, workspace.IecSettings.CommonAddress);
            var simulator = FindParameterEditor<System.Windows.Controls.CheckBox>(panel, ToggleButton.IsCheckedProperty, "UseSimulator");
            Assert.AreSame(simulator.FindResource("MaterialDesignSecondaryCheckBox"), simulator.Style);
            if (simulator.IsChecked == true) Click(simulator);
            Click(simulator);
            Assert.IsTrue(workspace.IecSettings.UseSimulator);
            var connect = Descendants<ButtonControl>(iecTab.Content).Single(button => button.Name == "IecConnectButton");
            Click(Descendants<System.Windows.Controls.Button>(connect).Single());
            WaitFor(workspace.RunCommand.ExecutionTask!);
            Assert.IsTrue(workspace.LastSuccess, $"{protocol} {workspace.LastResult}");
            Assert.AreEqual(10000, workspace.IecSettings.ConnectTimeOut);
            Assert.AreEqual(10000, workspace.IecSettings.ReceiveTimeOut);
            DrainDispatcher();
            Assert.IsTrue(connectionLight.IsFlashing);
            Assert.AreEqual(workspace.ConnectionText, connectionLight.ToolTip);
            RunIec("IecGi");
            RunIec("IecPoints");
            Assert.IsNotEmpty(workspace.IecPoints);
            var linkTabs = (TabControl)linkView.FindName("IecTabs");
            if (protocol == PQDIFData.ProtocolType.IEC101)
            {
                linkTabs.SelectedItem = linkView.FindName("IecSoeTab");
                DrainDispatcher();
                var grid = (System.Windows.Controls.DataGrid)linkView.FindName("IecSoeGrid");
                var row = new Iec60870EventRow(workspace.IecEvents.First().Detail with
                {
                    EventType = Snet.PQDIF.iec60870.Iec60870EventType.SOE
                });
                workspace.IecEvents.Add(row);
                Assert.IsTrue(grid.Items.Contains(row), $"SOE: {row.Kind}, items={grid.Items.Count}");
                grid.UpdateLayout();
                grid.ScrollIntoView(row);
                DrainDispatcher();
                Assert.IsTrue(grid.IsVisible, "SOE 表格未显示");
                var flagColumns = grid.Columns.Where(c => c.Header is ContentControl { Content: "OA" or "N" or "T" }).ToArray();
                Assert.HasCount(3, flagColumns);
                foreach (var column in flagColumns)
                {
                    grid.ScrollIntoView(row, column);
                    DrainDispatcher();
                    AssertFitsColumn((ContentControl)column.Header);
                    var cell = column.GetCellContent(row);
                    Assert.IsNotNull(cell, $"SOE {((ContentControl)column.Header).Content} / {grid.ActualWidth} × {grid.ActualHeight}, rows={grid.Items.Count}, in view={grid.Items.Contains(row)}");
                    AssertFitsColumn(cell);
                }
                RunIec("IecClearMessages");
                Assert.Contains(row, workspace.IecEvents);
                Assert.IsTrue(workspace.IecMessages.IsEmpty);
                workspace.IecEvents.Remove(row);
            }
            linkTabs.SelectedItem = linkView.FindName("IecLinkTab");
            DrainDispatcher();
            AssertSelectedTab(linkTabs, (TabItem)linkTabs.SelectedItem);
            var statusPanel = (Snet.Windows.Controls.property.PropertyControl)linkView.FindName("IecStatusGrid");
            Assert.IsTrue(statusPanel.IsVisible);
            Assert.AreSame(workspace.LinkStatus, statusPanel.BasicsData);
            Assert.IsTrue(workspace.LinkStatus.LinkReady);
            linkTabs.SelectedItem = linkView.FindName("IecParametersTab");
            DrainDispatcher();
            RunIec("Disconnect");
            DrainDispatcher();
            if (protocol == PQDIFData.ProtocolType.IEC101)
            {
                var width = FindParameterEditor<TextBoxControl>(panel, TextBoxControl.TextProperty, "LinkAddressSize");
                Descendants<System.Windows.Controls.TextBox>(width).Single().SetCurrentValue(System.Windows.Controls.TextBox.TextProperty, "invalid");
                Assert.IsTrue(workspace.HasInputErrors);
            }
            Assert.IsFalse(connectionLight.IsFlashing);
        }

        using var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        var port = ((IPEndPoint)reservation.LocalEndpoint).Port.ToString();
        reservation.Stop();
        var serviceTab = Open("DaqService", "DaHttpService");
        var service = (DaHttpServiceModel)serviceTab.Content.DataContext;
        var servicePanel = (Snet.Windows.Controls.property.PropertyControl)serviceTab.Content.FindName("ParametersPanel");
        var serviceTabs = (TabControl)serviceTab.Content.FindName("ServiceTabs");
        Assert.HasCount(2, serviceTabs.Items);
        Assert.AreEqual(0, serviceTabs.SelectedIndex);
        var indicator = (Snet.Windows.Controls.ledgauge.LedGaugeControl)serviceTab.Content.FindName("ListenerIndicator");
        Assert.IsTrue(indicator.IsVisible);
        Assert.IsFalse(indicator.IsFlashing);
        Assert.IsFalse(indicator.IsOn);
        Assert.AreEqual(service.Result, indicator.ToolTip);
        var pageCard = (GroupBox)((UserControl)serviceTab.Content).Content;
        var ledPosition = indicator.TranslatePoint(default, pageCard);
        Assert.IsLessThan(30.0, ledPosition.X);
        Assert.IsLessThan(12.0, pageCard.ActualHeight - ledPosition.Y - indicator.ActualHeight);
        Assert.AreSame(service.Settings, servicePanel.BasicsData);
        var crossDomain = FindParameterEditor<System.Windows.Controls.CheckBox>(servicePanel, ToggleButton.IsCheckedProperty, "CrossDomain");
        Assert.AreSame(crossDomain.FindResource("MaterialDesignSecondaryCheckBox"), crossDomain.Style);
        Click(crossDomain);
        Assert.IsTrue(service.Settings.HttpService.CrossDomain);
        Click(crossDomain);
        Assert.IsFalse(service.Settings.HttpService.CrossDomain);
        SetParameter(servicePanel, "Port", port);
        Assert.AreEqual(int.Parse(port), service.Settings.HttpService.Port);
        SetParameter(servicePanel, "Host", "localhost");
        SetParameter(servicePanel, "TaskNumber", "3");
        Assert.AreEqual(3, service.Settings.OpcDa.TaskNumber);
        SetParameter(servicePanel, "AllowedOrigins", "http://localhost\nhttp://127.0.0.1");
        CollectionAssert.AreEqual(new[] { "http://localhost", "http://127.0.0.1" }, service.Settings.HttpService.AllowedOrigins);
        var routes = FindParameterEditor<System.Windows.Controls.TextBox>(servicePanel, System.Windows.Controls.TextBox.TextProperty, "AbsolutePaths");
        foreach (var method in Enum.GetNames<Snet.Opc.da.http.client.OpcDaHttpClientData.RequestMethod>())
            StringAssert.Contains(routes.Text, "POST /" + method);
        var heading = (ContentControl)serviceTab.Content.FindName("Heading");

        var labels = Descendants<System.Windows.Controls.Label>(servicePanel)
            .Select(label => (label, item: label.GetBindingExpression(ContentControl.ContentProperty)?.ParentBinding.Source as Snet.Windows.Controls.property.wpf.PropertyItem))
            .Where(row => row.item != null).ToArray();
        // 每个对象只显示一个跨列分组；继承字段与对象自身的字段共用该分组。
        Assert.IsFalse(labels.Any(row => ReferenceEquals(row.label.DataContext, service.Settings)));
        var sections = Descendants<Snet.Windows.Controls.property.PropertyControl>(servicePanel).ToArray();
        Assert.HasCount(2, sections);
        CollectionAssert.AreEquivalent(new object[] { service.Settings.HttpService, service.Settings.OpcDa }, sections.Select(section => section.BasicsData).ToArray());
        var sectionHeaders = sections.Select(section =>
        {
            Assert.AreEqual(2, Grid.GetColumnSpan(section));
            var group = Descendants<GroupBox>(section).Single();
            var header = Descendants<ContentPresenter>(group).Single(presenter => presenter.Name == "SectionHeader");
            return Descendants<System.Windows.Controls.TextBlock>(header).Single();
        }).ToArray();
        var sectionTitles = sectionHeaders.Select(header => header.Text).ToArray();
        Assert.IsTrue(sectionTitles.All(title => !string.IsNullOrWhiteSpace(title)));
        Assert.AreNotEqual(sectionTitles[0], sectionTitles[1]);
        foreach (var settingsObject in new object[] { service.Settings.HttpService, service.Settings.OpcDa })
        {
            var expected = System.ComponentModel.TypeDescriptor.GetProperties(settingsObject).Cast<System.ComponentModel.PropertyDescriptor>()
                .Where(property => property.IsBrowsable).Select(property => property.Name).ToArray();
            var displayed = labels.Where(row => ReferenceEquals(row.label.DataContext, settingsObject)).Select(row => row.item!.PropertyName).ToArray();
            CollectionAssert.AreEquivalent(expected, displayed);
        }
        var taskLabel = labels.Single(row => row.item!.PropertyName == "TaskNumber").label;
        var firstPropertyName = taskLabel.Content;
        var serverName = FindParameterEditor<ContentControl>(servicePanel, ContentControl.ContentProperty, "SName");
        var nameField = Descendants<Snet.Windows.Controls.property.wpf.TextBoxEx>(serverName).Single();
        Assert.IsTrue(nameField.IsReadOnly);
        Assert.AreEqual(service.Settings.OpcDa.SName, nameField.Text);
        Assert.AreEqual(nameField.ActualHeight, serverName.ActualHeight, 1);

        var password = FindParameterEditor<Wpf.Ui.Controls.PasswordBox>(servicePanel, Wpf.Ui.Controls.PasswordBox.PasswordProperty, "Password");
        var username = FindParameterEditor<System.Windows.Controls.TextBox>(servicePanel, System.Windows.Controls.TextBox.TextProperty, "UserName");
        var usernameBorder = (Border)username.Template.FindName("ContentBorder", username);
        var passwordBorder = (Border)password.Template.FindName("ContentBorder", password);
        Assert.AreEqual(usernameBorder.ActualHeight, passwordBorder.ActualHeight);
        Assert.AreEqual(username.ActualWidth, password.ActualWidth, 1);
        Assert.IsFalse(password.IsPasswordRevealed);
        password.SetCurrentValue(Wpf.Ui.Controls.PasswordBox.PasswordProperty, "layout-test");
        Assert.AreEqual("layout-test", service.Settings.OpcDa.Password);
        Assert.AreEqual(new string(password.PasswordChar, password.Password.Length), password.Text);
        password.SetCurrentValue(Wpf.Ui.Controls.PasswordBox.PasswordProperty, string.Empty);
        var firstTitle = heading.Content.ToString();
        var firstStatus = service.Result;
        WaitFor(window.LanguageCommand.ExecuteAsync(null));
        try
        {
            DrainDispatcher();

            Assert.AreNotEqual(firstTitle, heading.Content.ToString());
            Assert.AreNotEqual(firstStatus, service.Result);
            Assert.AreNotEqual(firstPropertyName, taskLabel.Content);
            var switchedTitles = sectionHeaders.Select(header => header.Text).ToArray();
            var httpDescription = System.ComponentModel.TypeDescriptor.GetProperties(service.Settings)["HttpService"]!.Description;
            var daDescription = System.ComponentModel.TypeDescriptor.GetProperties(service.Settings)["OpcDa"]!.Description;
            CollectionAssert.IsSubsetOf(new[] { httpDescription, daDescription }, sectionTitles.Concat(switchedTitles).ToArray());
            for (int index = 0; index < sections.Length; index++)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(switchedTitles[index]));
                Assert.AreNotEqual(sectionTitles[index], switchedTitles[index]);
            }
            Assert.AreEqual(service.Settings.OpcDa.SName, nameField.Text);
            Assert.AreEqual(heading.Content, serviceTab.Header);
            StringAssert.StartsWith(heading.Content.ToString()!, "[");
        }
        finally { WaitFor(window.LanguageCommand.ExecuteAsync(null)); }
        SetParameter(servicePanel, "Port", "0");
        WaitFor(service.RunCommand.ExecuteAsync("Start"));
        Assert.IsTrue(service.CanConfigure);
        Assert.IsFalse(indicator.IsFlashing);
        Assert.AreEqual(service.Result, indicator.ToolTip);
        Assert.AreEqual(0, serviceTabs.SelectedIndex);
        var invalidEndpoint = service.Result;
        SetParameter(servicePanel, "Port", port);
        Click(FindParameterEditor<System.Windows.Controls.CheckBox>(servicePanel, ToggleButton.IsCheckedProperty, "CrossDomain"));
        WaitFor(service.RunCommand.ExecuteAsync("Start"));
        Assert.IsFalse(service.CanConfigure, service.Result);
        DrainDispatcher();
        Assert.AreEqual(1, serviceTabs.SelectedIndex);
        var editor = (Snet.Windows.Controls.edit.TextEditorControl)serviceTab.Content.FindName("RequestEditor");
        Assert.IsTrue(editor.IsVisible);
        Assert.IsTrue(indicator.IsVisible && indicator.IsFlashing);
        var infoCard = (GroupBox)editor.Parent;
        var serviceCard = (GroupBox)((UserControl)serviceTab.Content).Content;
        foreach (var card in new[] { serviceCard, infoCard })
        {
            var header = (FrameworkElement)card.Header;
            var edgeButton = Descendants<Wpf.Ui.Controls.Button>(header).Last();
            var rightTop = edgeButton.TranslatePoint(new Point(edgeButton.ActualWidth, 0), card);
            Assert.AreEqual(card.ActualWidth, rightTop.X, 0.5, "按钮应贴齐卡片右边缘。");
            Assert.AreEqual(0, rightTop.Y, 0.5, "按钮应贴齐标题栏顶边。");
            Assert.AreEqual(header.ActualHeight, edgeButton.ActualHeight, 0.5);
            Assert.AreEqual(new CornerRadius(0, 5, 0, 0), MaterialDesignThemes.Wpf.ButtonAssist.GetCornerRadius(edgeButton));
        }
        Assert.AreSame(service.RequestLog, editor.Document);
        Assert.IsFalse(servicePanel.IsEnabled);
        var clientTab = Open("Daq", "OpcDaHttp");
        Assert.IsInstanceOfType<Daq>(clientTab.Content);
        var daq = (DaqModel)clientTab.Content.DataContext;
        Assert.IsInstanceOfType<Snet.Opc.da.http.client.OpcDaHttpClientData.Basics>(daq.BasicsData);
        var settings = (Snet.Opc.da.http.client.OpcDaHttpClientData.Basics)daq.BasicsData;
        settings.Port = int.Parse(port);

        var originalDaqTitle = daq.ToolTitle;
        WaitFor(window.LanguageCommand.ExecuteAsync(null));
        try
        {
            DrainDispatcher();
            Assert.AreNotEqual(originalDaqTitle, daq.ToolTitle);
            StringAssert.StartsWith(daq.ToolTitle, "[");
            Assert.AreSame(clientTab, AssertShowing(navigation, "OpcDaHttp"));
        }
        finally { WaitFor(window.LanguageCommand.ExecuteAsync(null)); }
        using var http = new System.Net.Http.HttpClient();
        // 用浏览器预检验证属性面板中的端口、跨域开关和允许来源已传给实际监听器。
        using var preflight = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Options, $"http://127.0.0.1:{port}/ReqGetConnectStatusOfOPC");
        preflight.Headers.Add("Origin", "http://localhost");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        using var cors = WaitForResponse(http.SendAsync(preflight));
        Assert.AreEqual(HttpStatusCode.NoContent, cors.StatusCode);
        Assert.AreEqual("http://localhost", cors.Headers.GetValues("Access-Control-Allow-Origin").Single());
        var reply = WaitForResponse(http.PostAsync($"http://127.0.0.1:{port}/ReqGetConnectStatusOfOPC",
            System.Net.Http.Json.JsonContent.Create(new { opcname = settings.ServerName })));
        using var response = JsonDocument.Parse(WaitForResponse(reply.Content.ReadAsStringAsync()));
        Assert.AreEqual("disconnected", response.RootElement.GetProperty("connectstatus").GetString());
        reply.Dispose();
        var rejectedLogged = new TaskCompletionSource();
        editor.Document.TextChanged += (_, _) =>
        {
            if (editor.Text.Contains("GET /unknown  HTTP 400")) rejectedLogged.TrySetResult();
        };
        using var bad = WaitForResponse(http.GetAsync($"http://127.0.0.1:{port}/unknown"));
        Assert.AreEqual(HttpStatusCode.BadRequest, bad.StatusCode);
        WaitFor(rejectedLogged.Task);
        App.tabDeviceModel!.SelectedDevicesItem = serviceTab;
        DrainDispatcher();
        Assert.IsTrue(editor.IsVisible);
        StringAssert.Contains(editor.Text, "POST /ReqGetConnectStatusOfOPC  HTTP 200");
        StringAssert.Contains(editor.Text, settings.ServerName);
        StringAssert.Contains(editor.Text, "disconnected");
        StringAssert.Contains(editor.Text, "GET /unknown  HTTP 400");
        Assert.IsTrue(editor.ShowLineNumbers);
        Assert.IsTrue(editor.TextArea.TextView.LineTransformers.Any(t => t.GetType().Name == "KeywordColorizer"));
        StringAssert.Contains(editor.Text, "[ Info ]");
        StringAssert.Contains(editor.Text, "[ Error ]");
        StringAssert.Contains(editor.Text, invalidEndpoint);
        WaitFor(service.ClearLogCommand.ExecuteAsync(null));
        Assert.AreEqual("", editor.Text);

        var paths = Enumerable.Range(1, 6).Select(i => $"/ReqGetConnectStatusOfOPC?batch={i}").ToArray();
        var batchDisplayed = new TaskCompletionSource();
        EventHandler onBatchChanged = (_, _) =>
        {
            if (paths.All(path => editor.Text.Contains($"POST {path}  HTTP 200"))) batchDisplayed.TrySetResult();
        };
        editor.Document.TextChanged += onBatchChanged;
        try
        {
            WaitFor(Task.WhenAll(paths.Select(async path =>
            {
                using var content = System.Net.Http.Json.JsonContent.Create(new { opcname = settings.ServerName });
                using var result = await http.PostAsync($"http://127.0.0.1:{port}{path}", content);
                result.EnsureSuccessStatusCode();
            })));
            WaitFor(batchDisplayed.Task.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.DoesNotContain("GET /unknown", editor.Text);
        }
        finally { editor.Document.TextChanged -= onBatchChanged; }
        WaitFor(service.RunCommand.ExecuteAsync("Status"));
        Assert.IsTrue(indicator.IsFlashing);
        WaitFor(service.RunCommand.ExecuteAsync("Stop"));
        Assert.IsFalse(indicator.IsFlashing);
        Assert.AreEqual(service.Result, indicator.ToolTip);
        WaitFor(service.RunCommand.ExecuteAsync("Start"));
        Assert.IsTrue(indicator.IsFlashing);
        WaitFor(App.tabDeviceModel!.CloseTabCommand.ExecuteAsync(serviceTab));
        var reopened = (DaHttpServiceModel)Open("DaqService", "DaHttpService").Content.DataContext;
        reopened.Settings.HttpService.Port = int.Parse(port);
        WaitFor(reopened.RunCommand.ExecuteAsync("Start"));
        Assert.IsFalse(reopened.CanConfigure, reopened.Result);
    }

    /// <summary>通过属性面板实际生成的编辑器输入，验证命令收到用户刚填写的内容。</summary>
    private static void SetParameter(FrameworkElement panel, string property, string value)
    {
        var input = FindParameterEditor<System.Windows.Controls.TextBox>(panel, System.Windows.Controls.TextBox.TextProperty, property);
        if (value.Contains('\n')) Assert.IsTrue(input.AcceptsReturn);
        input.SetCurrentValue(System.Windows.Controls.TextBox.TextProperty, value);
        DrainDispatcher();
    }

    /// <summary>按绑定路径和控件类型定位唯一的属性编辑器，避免测试依赖界面语言或字段顺序。</summary>
    private static T FindParameterEditor<T>(FrameworkElement panel, DependencyProperty bindingProperty, string property) where T : FrameworkElement
    {
        return Descendants<T>(panel).Single(e => e.GetBindingExpression(bindingProperty)?.ParentBinding.Path.Path == property);
    }

    /// <summary>比较实际分配宽度与内容按自然尺寸测量的宽度，检测表头或单元格被裁切。</summary>
    private static void AssertFitsColumn(FrameworkElement element)
    {
        Assert.IsNotNull(element);
        var available = element.ActualWidth + element.Margin.Left + element.Margin.Right;
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Assert.IsGreaterThanOrEqualTo(element.DesiredSize.Width, available + 1,
            $"{element.GetType().Name} 需要 {element.DesiredSize.Width} DIP，列仅分配了 {available} DIP。");
        element.InvalidateMeasure();
    }

    /// <summary>深度遍历 WPF 可视树，依次返回指定类型的后代，不包含传入的根节点。</summary>
    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : FrameworkElement
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T element) yield return element;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    /// <summary>检查右侧显示的真实 WPF 页签与模型选中项一致。</summary>
    private static TabControlDeviceModel AssertShowing(NavigationView navigation, string expectedTag)
    {
        var presenter = (NavigationViewContentPresenter)navigation.Template.FindName("PART_NavigationViewContentPresenter", navigation);
        var tabHost = (TabDeviceControl)presenter.Content;
        var tabControl = (TabControl)tabHost.FindName("DeviceTabs");
        var tab = (TabControlDeviceModel)tabControl.SelectedContent;
        Assert.AreEqual(expectedTag, tab.NameKey);
        Assert.AreSame(App.tabDeviceModel?.SelectedDevicesItem, tab);
        Assert.IsTrue(tab.Content.IsVisible);
        if (Environment.GetEnvironmentVariable("SNET_UI_CAPTURE") is { Length: > 0 } capture)
        {
            System.IO.Directory.CreateDirectory(capture);
            var page = tab.Content;
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)page.ActualWidth, (int)page.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(page);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = System.IO.File.Create(System.IO.Path.Combine(capture, expectedTag + ".png"));
            encoder.Save(file);
        }
        return tab;
    }

    /// <summary>通过实际预览事件路由模拟 WPF 识别出的鼠标点击次数。</summary>
    private static bool PressMenu(NavigationViewItem item, int count)
    {
        var args = new System.Windows.Input.MouseButtonEventArgs(
            System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left)
        {
            RoutedEvent = UIElement.PreviewMouseDownEvent
        };
        typeof(System.Windows.Input.MouseButtonEventArgs).GetProperty("ClickCount")!.SetValue(args, count);
        item.RaiseEvent(args);
        return args.Handled;
    }

    /// <summary>调用导航按钮实际用于鼠标和键盘输入的 Click 入口。</summary>
    private static void Click(ButtonBase button) =>
        typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, null);

    /// <summary>等待已排队的模板和导航事件完成。</summary>
    private static void DrainDispatcher() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>处理 Dispatcher 队列，等待 Loaded 命令的异步初始化完成。</summary>
    private static void ExecuteLoaded(MainWindowModel model, RoutedEventArgs args) =>
        WaitFor(model.NavigationView_Loaded.ExecuteAsync(args));

    /// <summary>在 STA 线程等待命令时继续处理 WPF 消息。</summary>
    private static void WaitFor(Task task)
    {
        var frame = new DispatcherFrame();
        var dispatcher = Dispatcher.CurrentDispatcher;
        _ = task.WaitAsync(TimeSpan.FromSeconds(15)).ContinueWith(_ =>
            dispatcher.BeginInvoke(new Action(() => frame.Continue = false)),
            TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        Assert.IsTrue(task.IsCompleted, "等待 WPF 命令超时。");
        task.GetAwaiter().GetResult();
    }
}
