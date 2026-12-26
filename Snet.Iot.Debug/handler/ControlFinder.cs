using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Snet.Iot.Debug.handler
{
    public static class ControlFinder
    {
        /// <summary>深度优先查找第一个指定类型的视觉子元素。</summary>
        /// <typeparam name="T">要查找的依赖对象类型。</typeparam>
        /// <param name="parent">搜索根对象。</param>
        /// <returns>第一个匹配项；不存在时为 <see langword="null"/>。</returns>
        public static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t)
                    return t;
                var result = FindVisualChild<T>(child);
                if (result != null)
                    return result;
            }
            return null;
        }
        /// <summary>查找根对象及逻辑树、模板视觉树中的匹配项。同一对象只返回一次。</summary>
        public static IEnumerable<T> FindControlsInLogicalTree<T>(DependencyObject parent) where T : DependencyObject
        {
            return Enumerate<T>(parent, new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance));
        }

        /// <summary>每次遍历独立维护访问记录，避免对同时存在于两棵树中的子树重复递归。</summary>
        private static IEnumerable<T> Enumerate<T>(DependencyObject parent, HashSet<DependencyObject> visited) where T : DependencyObject
        {
            if (!visited.Add(parent)) yield break;
            if (parent is T t) yield return t;

            // 1. 遍历逻辑子元素（包括 ColumnDefinition 等）
            foreach (var child in LogicalTreeHelper.GetChildren(parent))
            {
                if (child is DependencyObject depChild)
                {
                    foreach (var sub in Enumerate<T>(depChild, visited))
                        yield return sub;
                }
            }

            // 2. 仅当对象是 Visual 或 Visual3D 时才遍历视觉树
            if (parent is Visual || parent is Visual3D)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                {
                    var child = VisualTreeHelper.GetChild(parent, i);
                    foreach (var sub in Enumerate<T>(child, visited))
                        yield return sub;
                }
            }
        }
    }
}
