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
    /// Malformed SOCKS5 input gets the reply RFC 1928 has for it and then the connection is closed,
    /// instead of an exception that leaves the client with a socket that just ended.
    /// </summary>
    [TestClass]
    public class Socks5MalformedInputTest
    {
        ProxyServer? _proxy;

        [TestInitialize]
        public void Start()
        {
            _proxy = new ProxyServer(IPEndPoint.Parse("127.0.0.1:0"), new LoopbackAllowingHandler());
            _proxy.StartListen();
        }

        [TestCleanup]
        public void Stop() => _proxy?.Dispose();

        // NMETHODS = 0 offers no method at all: answer "no acceptable methods" (0xFF).
        [TestMethod]
        public async Task A_greeting_with_no_methods_is_answered_with_no_acceptable_method()
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, _proxy!.IPEndPoint!.Port);
            NetworkStream stream = client.GetStream();
            await stream.WriteAsync(new byte[] { 0x05, 0x00 });

            byte[] reply = await ReadExactlyAsync(stream, 2);

            Assert.AreEqual(0x05, reply[0]);
            Assert.AreEqual(0xFF, reply[1]);
            Assert.AreEqual(0, await ReadAsync(stream), "the connection should be closed after the reply");
        }

        // A domain name of length 0 is not an address: ATYP 0x08 "address type not supported".
        [TestMethod]
        public async Task A_zero_length_domain_is_answered_with_address_type_not_supported()
        {
            byte[] reply = await RequestAsync(new byte[] { 0x05, 0x01, 0x00, 0x03, 0x00, 0x00, 0x50 });

            Assert.AreEqual(0x05, reply[0]);
            Assert.AreEqual((byte)Socks5_STATUS.AddressTypeNotSupported, reply[1]);
        }

        [TestMethod]
        public async Task An_unknown_address_type_is_answered_with_address_type_not_supported()
        {
            byte[] reply = await RequestAsync(new byte[] { 0x05, 0x01, 0x00, 0x09, 0x00, 0x00, 0x50 });

            Assert.AreEqual(0x05, reply[0]);
            Assert.AreEqual((byte)Socks5_STATUS.AddressTypeNotSupported, reply[1]);
        }

        // VER of the request has to be 5 as well.
        [TestMethod]
        public async Task A_request_with_the_wrong_version_is_answered_with_a_protocol_error()
        {
            byte[] reply = await RequestAsync(new byte[] { 0x04, 0x01, 0x00, 0x01, 127, 0, 0, 1, 0x00, 0x50 });

            Assert.AreEqual(0x05, reply[0]);
            Assert.AreEqual((byte)Socks5_STATUS.CommandNotSupportedOrProtocolError, reply[1]);
        }

        async Task<byte[]> RequestAsync(byte[] request)
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, _proxy!.IPEndPoint!.Port);
            NetworkStream stream = client.GetStream();
            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00 });
            await ReadExactlyAsync(stream, 2);
            await stream.WriteAsync(request);
            return await ReadExactlyAsync(stream, 10);
        }

        static async Task<int> ReadAsync(NetworkStream stream)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            return await stream.ReadAsync(new byte[1], 0, 1, deadline.Token);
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

        sealed class LoopbackAllowingHandler : BaseProxyServerHandler
        {
            public LoopbackAllowingHandler() : base(new LocalProxySource()) { }

            public override Task<bool> IsAcceptDomainAsync(Uri uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
                => Task.FromResult(true);
        }
    }
}
