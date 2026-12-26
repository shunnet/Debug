using Snet.Windows.Controls.handler;
using Snet.Windows.Core;

namespace Snet.Iot.Debug
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : WindowBase
    {
        private bool closing;
        private bool cleanupComplete;

        /// <summary>在 Dispatcher 退出前等候在途导航和页签释放，避免遗留监听器、转换进程和订阅。</summary>
        protected override async void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (cleanupComplete || e.Cancel) return;
            e.Cancel = true;
            if (closing) return;
            closing = true;
            IsEnabled = false;

            // 不在 WPF 首次 Closing 回调栈内再次调用 Close。
            await System.Windows.Threading.Dispatcher.Yield();
            try
            {
                if (DataContext is MainWindowModel model)
                {
                    var loaded = model.NavigationView_Loaded.ExecutionTask;
                    var navigation = model.NavigationView_SelectionChanged.ExecutionTask;
                    if (loaded is { IsCompleted: false } || navigation is { IsCompleted: false })
                        await Task.WhenAll(loaded ?? Task.CompletedTask, navigation ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(20));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Navigation shutdown: {0}", ex);
            }

            try
            {
                if (App.tabDeviceModel is { } tabs)
                    await tabs.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(20));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Tab shutdown: {0}", ex);
            }
            finally
            {
                App.tabDeviceModel = null;
                cleanupComplete = true;
                if (!Dispatcher.HasShutdownStarted) Close();
            }
        }

        /// <summary>初始化主窗口并选择默认导航项。</summary>
        public MainWindow()
        {
            InitializeComponent();
            NavigationViewControls.SelectNavigationViewDefaultItem(this, App.tabDeviceType, App.LanguageOperate, "mainGrid");
        }
    }
}
