using Snet.Iot.Debug.template;
using Snet.Core.handler;
using Snet.Netty.service;
using static Snet.Netty.service.NettyServiceData;
namespace Snet.Iot.Debug.viewModel
{
    /// <summary>Netty 服务调试模型。</summary>
    public sealed class NettyServiceModel : MqServiceTemplateModel<Basics>
    {
        /// <summary>每个页签单独持有服务和参数，启动、停止及释放始终使用同一实例。</summary>
        public NettyServiceModel()
        {
            BasicsData = new Basics();
            CreateService = static settings => new NettyServiceOperate(settings);
            Key = "NettyService";
            ToolTitle = (App.LanguageOperate.GetLanguageValue(Key) ?? Key) +
                (LanguageHandler.GetLanguage() == Snet.Model.@enum.LanguageType.zh ? " 调试工具" : " Debug Tool");
        }
    }
}
