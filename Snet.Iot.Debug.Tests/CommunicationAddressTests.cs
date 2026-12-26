using Snet.Core.communication.net.tcp.client;
using Snet.Core.communication.net.udp.broadcast;
using Snet.Core.communication.net.udp.multicast;
using Snet.Core.communication.net.udp.unicast.client;
using Snet.Core.communication.net.ws.client;
using Snet.Core.communication.serial;
using Snet.Iot.Debug.viewModel;

namespace Snet.Iot.Debug.Tests;

/// <summary>仅用内存中的通信参数和连接事件验证界面数据，不访问网络与串口。</summary>
[TestClass]
public sealed class CommunicationAddressTests
{
    /// <summary>六类通信参数均应显示各自的地址，串口与 WebSocket 不依赖 Port。</summary>
    [TestMethod]
    public void ReceiveAddress_UsesProtocolSpecificFields()
    {
        Assert.AreEqual("COM12", CommunicationModel.FormatAddress(new SerialData.Basics { PortName = "COM12" }));
        Assert.AreEqual("ws://localhost:9090/", CommunicationModel.FormatAddress(new WsClientData.Basics { Host = "ws://localhost:9090/" }));
        Assert.AreEqual("127.0.0.1:3210", CommunicationModel.FormatAddress(new TcpClientData.Basics { IpAddress = "127.0.0.1", Port = 3210 }));
        Assert.AreEqual("127.0.0.2:3211", CommunicationModel.FormatAddress(new UdpClientData.Basics { IpAddress = "127.0.0.2", Port = 3211 }));
        Assert.AreEqual("255.255.255.255:3212", CommunicationModel.FormatAddress(new UdpBroadcastData.Basics { BroadcastAddress = "255.255.255.255", BroadcastPort = 3212 }));
        Assert.AreEqual("239.0.0.1:3213", CommunicationModel.FormatAddress(new UdpMulticastData.Basics { MulticastAddress = "239.0.0.1", MulticastPort = 3213 }));
    }

    /// <summary>重复连接和断开均幂等，IPv6 保留原始发送键，断开时移除定向发送目标。</summary>
    [TestMethod]
    public void Clients_KeepUniqueEndpointsAndInvalidateSelection()
    {
        using var model = new CommunicationServiceModel();
        model.UpdateClient("invalid", true);
        model.UpdateClient("127.0.0.1:4321", true);
        model.UpdateClient("[::1]:3210", true);
        model.UpdateClient("[::1]:3210", true);
        Assert.HasCount(2, model.DataGridItemsSource);
        var row = model.DataGridItemsSource[1];
        Assert.AreEqual("::1", row.IpAddress);
        Assert.AreEqual(3210, row.Port);
        Assert.AreEqual("[::1]:3210", row.IPENDPORT);
        model.DataGridSelectionItem = row;
        model.UpdateClient("[::1]:3210", false);
        model.UpdateClient("[::1]:3210", false);
        Assert.IsNull(model.DataGridSelectionItem);
        Assert.AreEqual("127.0.0.1", model.DataGridItemsSource.Single().IpAddress);
    }
}
