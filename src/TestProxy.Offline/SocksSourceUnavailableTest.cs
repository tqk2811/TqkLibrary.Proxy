using System.Net;
using System.Net.Sockets;
using TqkLibrary.Proxy;
using TqkLibrary.Proxy.Enums;
using TqkLibrary.Proxy.Handlers;
using TqkLibrary.Proxy.Interfaces;
using TqkLibrary.Proxy.ProxySources;

namespace TestProxy.Offline
{
    /// <summary>
    /// An outbound that cannot be built (a VPN not dialled yet, wireproxy not up) has to come back
    /// to the SOCKS client as a failure reply, not as a connection that simply ends.
    /// </summary>
    [TestClass]
    public class SocksSourceUnavailableTest
    {
        ProxyServer? _proxy;

        [TestCleanup]
        public void Stop() => _proxy?.Dispose();

        void Start(BaseProxyServerHandler handler)
        {
            _proxy = new ProxyServer(IPEndPoint.Parse("127.0.0.1:0"), handler);
            _proxy.StartListen();
        }

        [TestMethod]
        public async Task Socks5_a_proxy_source_that_cannot_be_obtained_comes_back_as_a_reply()
        {
            Start(new ThrowingSourceHandler());
            byte[] reply = await Socks5ConnectAsync();
            Assert.AreEqual(0x05, reply[0]);
            Assert.AreNotEqual((byte)Socks5_STATUS.RequestGranted, reply[1]);
        }

        [TestMethod]
        public async Task Socks5_a_connect_source_that_cannot_be_obtained_comes_back_as_a_reply()
        {
            Start(new ThrowingConnectSourceHandler());
            byte[] reply = await Socks5ConnectAsync();
            Assert.AreEqual(0x05, reply[0]);
            Assert.AreNotEqual((byte)Socks5_STATUS.RequestGranted, reply[1]);
        }

        [TestMethod]
        public async Task Socks4_a_proxy_source_that_cannot_be_obtained_comes_back_as_a_reply()
        {
            Start(new ThrowingSourceHandler());
            byte[] reply = await Socks4ConnectAsync();
            Assert.AreEqual(0x00, reply[0]);
            Assert.AreEqual((byte)Socks4_REP.RequestRejectedOrFailed, reply[1]);
        }

        [TestMethod]
        public async Task Socks4_a_connect_source_that_cannot_be_obtained_comes_back_as_a_reply()
        {
            Start(new ThrowingConnectSourceHandler());
            byte[] reply = await Socks4ConnectAsync();
            Assert.AreEqual(0x00, reply[0]);
            Assert.AreEqual((byte)Socks4_REP.RequestRejectedOrFailed, reply[1]);
        }

        async Task<byte[]> Socks5ConnectAsync()
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, _proxy!.IPEndPoint!.Port);
            NetworkStream stream = client.GetStream();
            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00 });
            await ReadExactlyAsync(stream, 2);
            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00, 0x01, 127, 0, 0, 1, 0x1F, 0x90 });
            return await ReadExactlyAsync(stream, 10);
        }

        async Task<byte[]> Socks4ConnectAsync()
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, _proxy!.IPEndPoint!.Port);
            NetworkStream stream = client.GetStream();
            // VN, CD=CONNECT, port 8080, 127.0.0.1, empty user id.
            await stream.WriteAsync(new byte[] { 0x04, 0x01, 0x1F, 0x90, 127, 0, 0, 1, 0x00 });
            return await ReadExactlyAsync(stream, 8);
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

        sealed class ThrowingSourceHandler : BaseProxyServerHandler
        {
            public ThrowingSourceHandler() : base(new LocalProxySource()) { }

            public override Task<bool> IsAcceptDomainAsync(Uri uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
                => Task.FromResult(true);

            public override Task<IProxySource> GetProxySourceAsync(Uri? uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
                => throw new InvalidOperationException("outbound not ready");
        }

        sealed class ThrowingConnectSourceHandler : BaseProxyServerHandler
        {
            public ThrowingConnectSourceHandler() : base(new ThrowingConnectSource()) { }

            public override Task<bool> IsAcceptDomainAsync(Uri uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
                => Task.FromResult(true);
        }

        sealed class ThrowingConnectSource : LocalProxySource
        {
            public override Task<IConnectSource> GetConnectSourceAsync(Guid tunnelId, CancellationToken cancellationToken = default)
                => throw new InvalidOperationException("outbound not ready");
        }
    }
}
