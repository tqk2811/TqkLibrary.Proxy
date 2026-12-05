using System.Net;
using System.Net.Sockets;
using TqkLibrary.Proxy;
using TqkLibrary.Proxy.Enums;
using TqkLibrary.Proxy.Handlers;
using TqkLibrary.Proxy.Helpers;
using TqkLibrary.Proxy.Interfaces;
using TqkLibrary.Proxy.ProxySources;

namespace TestProxy.Offline
{
    /// <summary>
    /// What a SOCKS5 client is told when the connection it asked for cannot be made, and what an
    /// IPv6 destination turns into on the way.
    /// </summary>
    [TestClass]
    public class Socks5FailureReplyTest
    {
        ProxyServer? _proxy;
        readonly LoopbackAllowingHandler _handler = new LoopbackAllowingHandler();

        [TestInitialize]
        public void Start()
        {
            _proxy = new ProxyServer(IPEndPoint.Parse("127.0.0.1:0"), _handler);
            _proxy.StartListen();
        }

        [TestCleanup]
        public void Stop() => _proxy?.Dispose();

        // An upstream that refuses is the everyday failure — a port with nothing listening on it.
        // The protocol has a reply that says so; without one the client sees a socket that simply
        // ended, which it cannot tell apart from the proxy itself being broken.
        [TestMethod]
        public async Task A_refused_upstream_comes_back_as_a_reply_not_a_dropped_connection()
        {
            int deadPort = FindAClosedPort();

            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, _proxy!.IPEndPoint!.Port);
            using NetworkStream stream = client.GetStream();

            await GreetAsync(stream);
            // CONNECT 127.0.0.1:deadPort, as an IPv4 address (ATYP 0x01).
            await stream.WriteAsync(new byte[]
            {
                0x05, 0x01, 0x00, 0x01,
                127, 0, 0, 1,
                (byte)(deadPort >> 8), (byte)deadPort,
            });
            await stream.FlushAsync();

            byte[] reply = await ReadExactlyAsync(stream, 10);

            Assert.AreEqual(0x05, reply[0], "the reply is not a SOCKS5 one");
            Assert.AreNotEqual((byte)Socks5_STATUS.RequestGranted, reply[1], "a refused connection was reported as granted");
        }

        // An outbound the handler cannot build (VPN not dialled yet...) is a failure like any other.
        [TestMethod]
        public async Task An_outbound_that_cannot_be_built_comes_back_as_a_socks5_reply()
        {
            _handler.FailOutbound = true;

            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, _proxy!.IPEndPoint!.Port);
            using NetworkStream stream = client.GetStream();

            await GreetAsync(stream);
            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00, 0x01, 127, 0, 0, 1, 0, 80 });
            await stream.FlushAsync();

            byte[] reply = await ReadExactlyAsync(stream, 10);
            Assert.AreEqual(0x05, reply[0]);
            Assert.AreEqual((byte)Socks5_STATUS.GeneralFailure, reply[1]);
        }

        [TestMethod]
        public async Task An_outbound_that_cannot_be_built_comes_back_as_a_socks4_reply()
        {
            _handler.FailOutbound = true;

            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, _proxy!.IPEndPoint!.Port);
            using NetworkStream stream = client.GetStream();

            // SOCKS4 CONNECT 127.0.0.1:80, empty user id.
            await stream.WriteAsync(new byte[] { 0x04, 0x01, 0, 80, 127, 0, 0, 1, 0x00 });
            await stream.FlushAsync();

            byte[] reply = await ReadExactlyAsync(stream, 8);
            Assert.AreEqual(0x5B, reply[1], "expected the SOCKS4 'rejected or failed' reply");
        }

        // The destination finishing first must reach the client as a FIN; the client wrapper
        // (PreReadStream) used to swallow the half-close and the tunnel hung until the client closed.
        [TestMethod]
        public async Task The_destination_closing_first_reaches_the_client_as_end_of_stream()
        {
            using var origin = new TcpListener(IPAddress.Loopback, 0);
            origin.Start();
            int originPort = ((IPEndPoint)origin.LocalEndpoint).Port;
            Task serve = Task.Run(async () =>
            {
                using TcpClient c = await origin.AcceptTcpClientAsync();
                await c.GetStream().WriteAsync(new byte[] { 0x42 });
                c.Client.Shutdown(SocketShutdown.Send);
                await Task.Delay(3000);   // keeps its receiving side open, like a server after close_notify
            });

            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, _proxy!.IPEndPoint!.Port);
            using NetworkStream stream = client.GetStream();

            await GreetAsync(stream);
            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00, 0x01, 127, 0, 0, 1, (byte)(originPort >> 8), (byte)originPort });
            await stream.FlushAsync();
            byte[] reply = await ReadExactlyAsync(stream, 10);
            Assert.AreEqual((byte)Socks5_STATUS.RequestGranted, reply[1]);

            byte[] data = await ReadExactlyAsync(stream, 1);
            Assert.AreEqual(0x42, data[0]);

            byte[] buffer = new byte[1];
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            int read;
            try { read = await stream.ReadAsync(buffer, 0, 1, deadline.Token); }
            catch (OperationCanceledException) { read = -1; }
            Assert.AreEqual(0, read, "the client never got the FIN");
        }

        // ATYP 0x04 carries an IPv6 literal, and a URI needs it in brackets or its colons read as
        // the port separator. Building it without them threw before the connection was attempted,
        // so the server could not carry an IPv6 CONNECT at all.
        [TestMethod]
        public void An_ipv6_destination_becomes_a_usable_uri()
        {
            Socks5_Request request = Socks5_Request.CreateConnect(new Uri("tcp://[2001:db8::1]:443"));

            Uri uri = request.Uri;

            Assert.AreEqual(443, uri.Port);
            Assert.AreEqual(IPAddress.Parse("2001:db8::1"), IPAddress.Parse(uri.Host.Trim('[', ']')));
        }

        static async Task GreetAsync(NetworkStream stream)
        {
            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00 });   // one method: no auth
            await stream.FlushAsync();
            await ReadExactlyAsync(stream, 2);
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

        static int FindAClosedPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        sealed class LoopbackAllowingHandler : BaseProxyServerHandler
        {
            public LoopbackAllowingHandler() : base(new LocalProxySource()) { }

            public bool FailOutbound { get; set; }

            public override Task<bool> IsAcceptDomainAsync(Uri uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
                => Task.FromResult(true);

            public override Task<IProxySource> GetProxySourceAsync(Uri? uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
                => FailOutbound
                    ? throw new InvalidOperationException("outbound not ready")
                    : base.GetProxySourceAsync(uri, userInfo, cancellationToken);
        }
    }
}
