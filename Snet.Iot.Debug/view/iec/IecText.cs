using Snet.Core.handler;

namespace Snet.Iot.Debug.view.iec;

/// <summary>按主窗口的当前语言读取 IEC 操作文本，设备返回的数据作为参数保留原样。</summary>
internal static class IecText
{
    public static string Get(string key, params object?[] args)
    {
        string text = App.LanguageOperate.GetLanguageValue(key) ?? key;
        return args.Length == 0 ? text : string.Format(text, args);
    }
}
