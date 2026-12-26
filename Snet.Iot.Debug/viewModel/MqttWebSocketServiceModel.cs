using Snet.Iot.Debug.template;
using Snet.Core.handler;
using Snet.Mqtt.service.websocket;
using static Snet.Mqtt.service.websocket.MqttWebSocketServiceData;
namespace Snet.Iot.Debug.viewModel
{
    /// <summary>MQTT WebSocket 服务调试模型。</summary>
    public sealed class MqttWebSocketServiceModel : MqServiceTemplateModel<Basics>
    {
        /// <summary>每个页签单独持有服务和参数，启动、停止及释放始终使用同一实例。</summary>
        public MqttWebSocketServiceModel()
        {
            BasicsData = new Basics();
            CreateService = static settings => new MqttWebSocketServiceOperate(settings);
            Key = "MqttWsService";
            ToolTitle = (App.LanguageOperate.GetLanguageValue(Key) ?? Key) +
                (LanguageHandler.GetLanguage() == Snet.Model.@enum.LanguageType.zh ? " 调试工具" : " Debug Tool");
        }
    }
}
