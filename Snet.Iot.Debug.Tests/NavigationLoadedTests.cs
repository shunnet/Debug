using Microsoft.Extensions.DependencyInjection;
using Snet.Iot.Debug.model;
using Snet.Iot.Debug.view;
using Snet.Iot.Debug.view.iec;
using Snet.Iot.Debug.viewModel;
using Snet.PQDIF;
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
            Assert.AreEqual("关于", tabs.SelectedDevicesItem.NameKey);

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
            VerifyProtocolPages(navigation, model);
        }
        finally
        {
            if (App.tabDeviceModel is { } windowTabs)
                WaitFor(windowTabs.CloseAllTabCommand.ExecuteAsync(null));
            window.Close();
            SkinHandler.SetSkin(initialSkin);
        }
    }

    /// <summary>从三个菜单进入真实工作区，验证四种 IEC 协议、HTTP 请求及关闭服务后的端口复用。</summary>
    private static void VerifyProtocolPages(NavigationView navigation, MainWindowModel model)
    {
        static T WaitForResponse<T>(Task<T> pending)
        {
            WaitFor(pending);
            return pending.GetAwaiter().GetResult();
        }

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
        var badge = (Snet.Windows.Controls.property.wpf.TextBlockEx)iecTab.Content.FindName("ConnectionBadge");
        var connectionIcon = (MaterialDesignThemes.Wpf.PackIcon)iecTab.Content.FindName("ConnectionIcon");
        Assert.AreEqual(MaterialDesignThemes.Wpf.PackIconKind.LinkVariantOff, connectionIcon.Kind);
        var window = (MainWindow)Window.GetWindow(navigation);
        void CheckHeaderAlignment()
        {
            var names = new[] { "ProtocolHeading", "ConnectionIcon", "ConnectionBadge", "RefreshStatusButton", "ReconnectButton", "DisconnectButton", "CancelButton" };
            var centers = names.Select(name =>
            {
                var element = (FrameworkElement)iecTab.Content.FindName(name);
                Assert.IsTrue(element.IsVisible, name);
                return element.TranslatePoint(new Point(0, element.ActualHeight / 2), window).Y;
            }).ToArray();
            Assert.IsLessThanOrEqualTo(1.0, centers.Max() - centers.Min(), "标题、连接状态与操作按钮应垂直居中。");
        }
        void CheckLogToolbarAlignment()
        {
            var history = (FrameworkElement)iecTab.Content.FindName("HistoryLabel");
            var footer = (DockPanel)history.Parent;
            double center = footer.ActualHeight / 2;
            var buttons = Descendants<Wpf.Ui.Controls.Button>(footer).ToArray();
            Assert.HasCount(2, buttons);
            foreach (var button in buttons)
            {
                double top = button.TranslatePoint(default, footer).Y;
                double bottom = footer.ActualHeight - top - button.ActualHeight;
                Assert.IsGreaterThanOrEqualTo(4.0, Math.Min(top, bottom), "日志按钮上下均需留白。");
                foreach (var part in new FrameworkElement[] { button, history,
                    Descendants<MaterialDesignThemes.Wpf.PackIcon>((FrameworkElement)button.Content).Single(),
                    Descendants<Snet.Windows.Controls.property.wpf.TextBlockEx>((FrameworkElement)button.Content).Single() })
                    Assert.IsLessThanOrEqualTo(1.0, Math.Abs(part.TranslatePoint(new Point(0, part.ActualHeight / 2), footer).Y - center));
            }
        }

        CheckLogToolbarAlignment();
        CheckHeaderAlignment();
        var originalProtocolTitle = workspace.ProtocolTitle;
        var originalReady = workspace.LastResult;
        var refreshButton = (Wpf.Ui.Controls.Button)iecTab.Content.FindName("RefreshStatusButton");
        var refreshLabel = (ContentControl)refreshButton.Content;
        var originalRefresh = refreshLabel.Content.ToString();
        WaitFor(window.LanguageCommand.ExecuteAsync(null));
        try
        {
            DrainDispatcher();
            Assert.AreNotEqual(originalProtocolTitle, workspace.ProtocolTitle);
            Assert.AreNotEqual(originalReady, workspace.LastResult);
            Assert.AreNotEqual(originalRefresh, refreshLabel.Content.ToString());
            Assert.AreSame(iecTab, AssertShowing(navigation, "IecWorkspace"));
            CheckHeaderAlignment();
            CheckLogToolbarAlignment();
        }
        finally { WaitFor(window.LanguageCommand.ExecuteAsync(null)); }
        var originalTextColor = ((System.Windows.Media.SolidColorBrush)badge.Foreground).Color;
        WaitFor(window.SkinCommand.ExecuteAsync(null));
        DrainDispatcher();
        Assert.AreSame(iecTab, AssertShowing(navigation, "IecWorkspace"));
        CheckHeaderAlignment();
        CheckLogToolbarAlignment();
        Assert.AreNotEqual(originalTextColor, ((System.Windows.Media.SolidColorBrush)badge.Foreground).Color);
        WaitFor(window.SkinCommand.ExecuteAsync(null));
        DrainDispatcher();
        Assert.IsTrue(selector.IsVisible);
        var portInput = (Snet.Windows.Controls.property.wpf.TextBoxEx)iecTab.Content.FindName("PortInput");
        portInput.SetCurrentValue(System.Windows.Controls.TextBox.TextProperty, "abc");
        Assert.IsTrue(workspace.HasInputErrors);
        portInput.SetCurrentValue(System.Windows.Controls.TextBox.TextProperty, "102");
        Assert.IsFalse(workspace.HasInputErrors);
        void RunIec(string action)
        {
            WaitFor(workspace.RunCommand.ExecuteAsync(action));
            Assert.IsTrue(workspace.LastSuccess, workspace.Operations[0].Message);
        }
        Assert.IsTrue(workspace.IsIec61850);
        var properties = (Snet.Windows.Controls.property.PropertyControl)iecTab.Content.FindName("StatusGrid");
        Assert.AreSame(workspace.MmsStatus, properties.BasicsData);
        Assert.AreEqual(workspace.Host, workspace.MmsStatus.Host);
        Assert.AreEqual(workspace.Port, workspace.MmsStatus.Port);
        Assert.IsTrue(System.ComponentModel.TypeDescriptor.GetProperties(properties.BasicsData).Cast<System.ComponentModel.PropertyDescriptor>().All(p => p.IsReadOnly));
        foreach (var protocol in IecWorkspaceModel.Protocols.Where(p => p != PQDIFData.ProtocolType.IEC61850))
        {
            selector.SetCurrentValue(Snet.Windows.Controls.combobox.ComboBoxControl.SelectedItemProperty, protocol);
            DrainDispatcher();
            Assert.AreEqual(protocol, workspace.SelectedProtocol);
            workspace.IecSettings.UseSimulator = true;
            RunIec("Connect");
            DrainDispatcher();
            Assert.AreEqual(MaterialDesignThemes.Wpf.PackIconKind.LinkVariant, connectionIcon.Kind);
            RunIec("IecGi");
            RunIec("IecPoints");
            Assert.IsNotEmpty(workspace.IecPoints);
            RunIec("Disconnect");
            DrainDispatcher();
            Assert.AreEqual(MaterialDesignThemes.Wpf.PackIconKind.LinkVariantOff, connectionIcon.Kind);
        }

        using var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        var port = ((IPEndPoint)reservation.LocalEndpoint).Port.ToString();
        reservation.Stop();
        var serviceTab = Open("DaqService", "DaHttpService");
        var service = (DaHttpServiceModel)serviceTab.Content.DataContext;
        var servicePanel = (Snet.Windows.Controls.property.PropertyControl)serviceTab.Content.FindName("ParametersPanel");
        Assert.AreSame(service.Settings, servicePanel.BasicsData);
        SetParameter(servicePanel, "Port", port);
        Assert.AreEqual(int.Parse(port), service.Settings.Port);
        SetParameter(servicePanel, "Host", "localhost");
        SetParameter(servicePanel, "TaskNumber", "3");
        Assert.AreEqual(3, service.Settings.OpcDa.TaskNumber);
        SetParameter(servicePanel, "AllowedOrigins", "http://localhost\nhttp://127.0.0.1");
        CollectionAssert.AreEqual(new[] { "http://localhost", "http://127.0.0.1" }, service.Settings.AllowedOrigins);
        var routes = FindParameterEditor<System.Windows.Controls.TextBox>(servicePanel, System.Windows.Controls.TextBox.TextProperty, "AbsolutePaths");
        foreach (var method in Enum.GetNames<Snet.Opc.da.http.client.OpcDaHttpClientData.RequestMethod>())
            StringAssert.Contains(routes.Text, "POST /" + method);
        var heading = (ContentControl)serviceTab.Content.FindName("Heading");

        var labels = Descendants<System.Windows.Controls.Label>(servicePanel)
            .Select(label => (label, item: label.GetBindingExpression(ContentControl.ContentProperty)?.ParentBinding.Source as Snet.Windows.Controls.property.wpf.PropertyItem))
            .Where(row => row.item != null).ToArray();
        foreach (var settingsObject in new object[] { service.Settings, service.Settings.OpcDa })
        {
            var expected = System.ComponentModel.TypeDescriptor.GetProperties(settingsObject).Cast<System.ComponentModel.PropertyDescriptor>()
                .Where(property => property.IsBrowsable).Select(property => property.Name).ToArray();
            var displayed = labels.Where(row => ReferenceEquals(row.label.DataContext, settingsObject)).Select(row => row.item!.PropertyName).ToArray();
            CollectionAssert.AreEquivalent(expected, displayed);
        }
        var taskLabel = labels.Single(row => row.item!.PropertyName == "TaskNumber").label;
        var firstPropertyName = taskLabel.Content;
        var firstTitle = heading.Content.ToString();
        var firstStatus = service.Result;
        WaitFor(window.LanguageCommand.ExecuteAsync(null));
        try
        {
            DrainDispatcher();

            Assert.AreNotEqual(firstTitle, heading.Content.ToString());
            Assert.AreNotEqual(firstStatus, service.Result);
            Assert.AreNotEqual(firstPropertyName, taskLabel.Content);
            Assert.AreEqual(heading.Content, serviceTab.Header);
            StringAssert.StartsWith(heading.Content.ToString()!, "[");
        }
        finally { WaitFor(window.LanguageCommand.ExecuteAsync(null)); }
        WaitFor(service.RunCommand.ExecuteAsync("Start"));
        Assert.IsFalse(service.CanConfigure, service.Result);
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
        var reply = WaitForResponse(http.PostAsync($"http://127.0.0.1:{port}/ReqGetConnectStatusOfOPC",
            System.Net.Http.Json.JsonContent.Create(new { opcname = settings.ServerName })));
        using var response = JsonDocument.Parse(WaitForResponse(reply.Content.ReadAsStringAsync()));
        Assert.AreEqual("disconnected", response.RootElement.GetProperty("connectstatus").GetString());
        reply.Dispose();
        WaitFor(App.tabDeviceModel!.CloseTabCommand.ExecuteAsync(serviceTab));
        var reopened = (DaHttpServiceModel)Open("DaqService", "DaHttpService").Content.DataContext;
        reopened.Settings.Port = int.Parse(port);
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

    private static T FindParameterEditor<T>(FrameworkElement panel, DependencyProperty bindingProperty, string property) where T : FrameworkElement
    {
        return Descendants<T>(panel).Single(e => e.GetBindingExpression(bindingProperty)?.ParentBinding.Path.Path == property);
    }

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
        return tab;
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
