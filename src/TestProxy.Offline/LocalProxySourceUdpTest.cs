using System.Net;
using System.Net.Sockets;
using TqkLibrary.Proxy.Interfaces;
using TqkLibrary.Proxy.ProxySources;

namespace TestProxy.Offline
{
    [TestClass]
    public class LocalProxySourceUdpTest
    {
        // A datagram to a closed port (common for DNS/QUIC) must not break the next receive:
        // on Windows the ICMP unreachable used to surface as ConnectionReset and end the session.
        [TestMethod]
        public async Task A_send_to_a_closed_port_does_not_break_the_next_receive()
        {
            LocalProxySource source = new LocalProxySource();
            using IUdpAssociateSource udp = await source.GetUdpAssociateSourceAsync(Guid.NewGuid());
            await udp.AssociateAsync();

            int closedPort;
            using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                closedPort = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;

            using var echo = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            IPEndPoint echoEndPoint = (IPEndPoint)echo.Client.LocalEndPoint!;

            byte[] payload = new byte[] { 1, 2, 3 };
            await udp.SendAsync(new IPEndPoint(IPAddress.Loopback, closedPort), payload, 0, payload.Length);
            await Task.Delay(200);
            await udp.SendAsync(echoEndPoint, payload, 0, payload.Length);

            UdpReceiveResult got = await echo.ReceiveAsync();
            await echo.SendAsync(new byte[] { 9 }, 1, got.RemoteEndPoint);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            UdpAssociateDatagram reply = await udp.ReceiveAsync(cts.Token);
            CollectionAssert.AreEqual(new byte[] { 9 }, reply.Payload);
        }
    }
}
