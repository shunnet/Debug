using Snet.Iot.Debug.handler;
using Snet.Windows.Controls.edit;
using Snet.Windows.Controls.handler;
using System.Windows;
using System.Windows.Controls;

namespace Snet.Iot.Debug.view
{
    /// <summary>
    /// MqttWebSocketServiceView.xaml 的交互逻辑
    /// </summary>
    public partial class MqttWebSocketService : UserControl
    {
        private readonly List<EditHandler> editHandlers = [];

        /// <summary>初始化 MqttWebSocketService 页面，随控件加载和卸载管理两个日志编辑器。</summary>
        public MqttWebSocketService()
        {
            InitializeComponent();
            this.Loaded += OnLoaded;
            this.Unloaded += OnUnloaded;
        }

        /// <summary>从服务模板定位信息与数据编辑器，每次挂载只注册一次着色处理器。</summary>
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (editHandlers.Count != 0)
                return;
            var presenter = ControlFinder.FindVisualChild<ContentPresenter>(template);
            if (presenter != null && template.ContentTemplate != null)
            {
                if (template.ContentTemplate.FindName("edit1", presenter) is TextEditor edit1)
                    editHandlers.Add(new EditHandler(edit1, App.EditModels, color: ("#454545", "#FEFEFE")));
                if (template.ContentTemplate.FindName("edit2", presenter) is TextEditor edit2)
                    editHandlers.Add(new EditHandler(edit2, App.EditModels, color: ("#454545", "#FEFEFE")));
            }
        }

        /// <summary>解除编辑器与主题事件的关联，换肤重新加载后可再次注册。</summary>
        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            foreach (EditHandler handler in editHandlers)
                handler.Dispose();
            editHandlers.Clear();
        }
    }
}
