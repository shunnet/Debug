using Snet.Iot.Debug.template;
using Snet.Core.handler;
using Snet.Mqtt.service;
using static Snet.Mqtt.service.MqttServiceData;
namespace Snet.Iot.Debug.viewModel
{
    /// <summary>MQTT TCP 服务调试模型。</summary>
    public sealed class MqttServiceModel : MqServiceTemplateModel<Basics>
    {
        /// <summary>每个页签单独持有服务和参数，启动、停止及释放始终使用同一实例。</summary>
        public MqttServiceModel()
        {
            BasicsData = new Basics();
            CreateService = static settings => new MqttServiceOperate(settings);
            Key = "MqttService";
            ToolTitle = (App.LanguageOperate.GetLanguageValue(Key) ?? Key) +
                (LanguageHandler.GetLanguage() == Snet.Model.@enum.LanguageType.zh ? " 调试工具" : " Debug Tool");
        }
    }
}
