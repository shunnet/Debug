using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Snet.Log;
using System.Windows.Controls;

namespace Snet.Iot.Debug.view
{
    /// <summary>
    /// AboutUs.xaml 的交互逻辑
    /// </summary>
    public partial class About : UserControl, IDisposable
    {
        private bool disposed;

        /// <summary>在第一次显示时加载关于页；切换页签时保留浏览器状态。</summary>
        public About()
        {
            InitializeComponent();
            Loaded += OnLoaded;
        }

        /// <summary>首次加载控件时初始化 WebView2；异常由初始化边界记录。</summary>
        private async void OnLoaded(object sender, System.Windows.RoutedEventArgs e)
        {
            Loaded -= OnLoaded;
            string cacheFolder = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Snet.Iot.Debug",
                "WebView2");
            await InitWebViewAsync(webView, cacheFolder, "https://snet.cn");
        }

        /// <summary>
        /// 初始化 WebView2 控件
        /// </summary>
        /// <param name="webView">WebView2 控件</param>
        /// <param name="cacheFolder">缓存目录，建议绝对路径</param>
        /// <param name="url">要加载的网页地址</param>
        private async Task InitWebViewAsync(WebView2 webView, string cacheFolder, string url)
        {
            try
            {
                var env = await CoreWebView2Environment.CreateAsync(null, cacheFolder);

                if (disposed) return;
                await webView.EnsureCoreWebView2Async(env);
                if (disposed) return;

                if (!string.IsNullOrWhiteSpace(url))
                {
                    webView.Source = new Uri(url);
                }
            }
            catch (Exception ex)
            {
                if (disposed) return;
                try { await LogHelper.ErrorAsync($"WebView2 初始化失败: {ex.Message}", foldername: "About", exception: ex); }
                catch (Exception error) { System.Diagnostics.Trace.TraceError("WebView2: {0}; log: {1}", ex, error); }
            }
        }

        /// <summary>应用容器退出时释放单例浏览器，关闭普通页签时不销毁共享控件。</summary>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Loaded -= OnLoaded;
            webView.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
