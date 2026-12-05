using System.Net;
using System.Net.Sockets;
using TqkLibrary.Proxy;
using TqkLibrary.Proxy.Handlers;
using TqkLibrary.Proxy.Helpers;
using TqkLibrary.Proxy.Interfaces;
using TqkLibrary.Proxy.ProxySources;

namespace TestProxy.Offline
{
    /// <summary>
    /// The handler's destination filter has to apply to UDP ASSOCIATE datagrams too: the request
    /// itself only names the client's endpoint, so filtering just that let UDP go anywhere.
    /// </summary>
    [TestClass]
    public class Socks5UdpDestinationFilterTest
    {
        [TestMethod]
        public async Task A_datagram_to_a_rejected_destination_is_not_forwarded()
        {
            using var blocked = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            using var allowed = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            int blockedPort = ((IPEndPoint)blocked.Client.LocalEndPoint!).Port;
            int allowedPort = ((IPEndPoint)allowed.Client.LocalEndPoint!).Port;

            using var proxy = new ProxyServer(IPEndPoint.Parse("127.0.0.1:0"), new PortBlockingHandler(blockedPort));
            proxy.StartListen();

            using var control = new TcpClient();
            await control.ConnectAsync(IPAddress.Loopback, proxy.IPEndPoint!.Port);
            using NetworkStream stream = control.GetStream();

            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00 });
            await ReadExactlyAsync(stream, 2);
            // UDP ASSOCIATE 0.0.0.0:0 (client endpoint unknown yet).
            await stream.WriteAsync(new byte[] { 0x05, 0x03, 0x00, 0x01, 0, 0, 0, 0, 0, 0 });
            byte[] reply = await ReadExactlyAsync(stream, 10);
            Assert.AreEqual(0x00, reply[1], "UDP ASSOCIATE was not granted");
            int relayPort = (reply[8] << 8) | reply[9];

            using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var relay = new IPEndPoint(IPAddress.Loopback, relayPort);
            byte[] payload = new byte[] { 1, 2, 3 };

            byte[] toBlocked = Socks5_UdpDatagram.Encode(new IPEndPoint(IPAddress.Loopback, blockedPort), payload, 0, payload.Length);
            byte[] toAllowed = Socks5_UdpDatagram.Encode(new IPEndPoint(IPAddress.Loopback, allowedPort), payload, 0, payload.Length);
            await client.SendAsync(toBlocked, toBlocked.Length, relay);
            await client.SendAsync(toAllowed, toAllowed.Length, relay);

            // The allowed one proves the relay works; by then the blocked one, sent first, would have arrived.
            using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                await allowed.ReceiveAsync(deadline.Token);

            using var wait = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            bool leaked;
            try { await blocked.ReceiveAsync(wait.Token); leaked = true; }
            catch (OperationCanceledException) { leaked = false; }
            Assert.IsFalse(leaked, "a datagram reached a destination the handler rejects");
        }

        static async Task<byte[]> ReadExactlyAsync(NetworkStream stream, int count)
        {
            byte[] buffer = new byte[count];
            int total = 0;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (total < count)
            {
                int read = await stream.ReadAsync(buffer, total, count - total, deadline.Token);
                if (read <= 0) throw new IOException($"the connection ended after {total} of {count} byte(s)");
                total += read;
            }
            return buffer;
        }

        sealed class PortBlockingHandler : BaseProxyServerHandler
        {
            readonly int _blockedPort;
            public PortBlockingHandler(int blockedPort) : base(new LocalProxySource()) { _blockedPort = blockedPort; }

            public override Task<bool> IsAcceptDomainAsync(Uri uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
                => Task.FromResult(uri.Port != _blockedPort);
        }
    }
}
