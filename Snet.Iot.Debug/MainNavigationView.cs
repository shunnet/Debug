using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Wpf.Ui.Controls;

namespace Snet.Iot.Debug
{
    /// <summary>在主窗口换肤时保留导航索引、返回历史及事件订阅。</summary>
    public sealed class MainNavigationView : NavigationView
    {
        /// <summary>同一子菜单被左键双击时，请求为选中项再建一个页签。</summary>
        public static readonly RoutedEvent RepeatItemRequestedEvent = EventManager.RegisterRoutedEvent(
            nameof(RepeatItemRequested), RoutingStrategy.Direct, typeof(RoutedEventHandler), typeof(MainNavigationView));

        /// <summary>供主窗口绑定现有的页面打开命令。</summary>
        public event RoutedEventHandler RepeatItemRequested
        {
            add => AddHandler(RepeatItemRequestedEvent, value);
            remove => RemoveHandler(RepeatItemRequestedEvent, value);
        }

        // 双击计数由系统提供，额外校验两次命中同一项，避免相邻菜单误触。
        private NavigationViewItem? firstPressedItem;

        /// <summary>仅处理导航子项，保留分组、底部单例页和内容区原有交互。</summary>
        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            if (e.ChangedButton != MouseButton.Left) return;

            var previous = firstPressedItem;
            firstPressedItem = null;
            for (var source = e.OriginalSource as Visual; source != null; source = VisualTreeHelper.GetParent(source) as Visual)
            {
                if (source is not NavigationViewItem item) continue;
                if (!item.IsEnabled || !MenuItems.OfType<NavigationViewItem>().Any(group => group.MenuItems.Contains(item)))
                    return;

                if (e.ClickCount == 1)
                    firstPressedItem = item;
                else if (e.ClickCount == 2 && ReferenceEquals(previous, item) && ReferenceEquals(SelectedItem, item))
                {
                    e.Handled = true;
                    RaiseEvent(new RoutedEventArgs(RepeatItemRequestedEvent, this));
                }
                return;
            }
        }

        /// <summary>等模板和加载事件处理完，再确认导航控件是否真正离开窗口。</summary>
        protected override void OnUnloaded(object sender, RoutedEventArgs e)
        {
            // WPF-UI 4.3 在 Unloaded 中永久解绑事件并清空导航索引，
            // 但换肤重建窗口模板时，同一个导航控件会重新加载。
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (!IsLoaded)
                {
                    base.OnUnloaded(sender, e);
                }
            }, DispatcherPriority.Background);
        }
    }
}
