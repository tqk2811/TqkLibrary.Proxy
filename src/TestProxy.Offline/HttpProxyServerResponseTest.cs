using System.Net;
using System.Net.Sockets;
using System.Text;
using TqkLibrary.Proxy;
using TqkLibrary.Proxy.Authentications;
using TqkLibrary.Proxy.Handlers;
using TqkLibrary.Proxy.Interfaces;

namespace TestProxy.Offline
{
    /// <summary>
    /// Answers the HTTP proxy server writes itself (407, 403) and how it reads what the client
    /// sent, without any origin server.
    /// </summary>
    [TestClass]
    public class HttpProxyServerResponseTest
    {
        ProxyServer? _proxy;
        readonly TestHandler _handler = new TestHandler();

        [TestInitialize]
        public void Start()
        {
            _proxy = new ProxyServer(IPEndPoint.Parse("127.0.0.1:0"), _handler);
            _proxy.StartListen();
        }

        [TestCleanup]
        public void Stop() => _proxy?.Dispose();

        [TestMethod]
        public async Task A_basic_password_containing_a_colon_is_accepted()
        {
            _handler.RequiredCredential = new ProxyCredential("user", "pa:ss");
            string auth = Convert.ToBase64String(Encoding.UTF8.GetBytes("user:pa:ss"));

            using var client = await ConnectAsync();
            string response = await ExchangeAsync(client.GetStream(),
                $"GET http://blocked.invalid/ HTTP/1.1\r\nHost: blocked.invalid\r\nProxy-Authorization: Basic {auth}\r\n\r\n");

            // Past authentication the domain is refused, which is the answer this test wants:
            // a 407 here means the password was cut at its colon.
            StringAssert.StartsWith(response, "HTTP/1.1 403");
        }

        async Task<TcpClient> ConnectAsync()
        {
            var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, _proxy!.IPEndPoint!.Port);
            return client;
        }

        internal static async Task<string> ExchangeAsync(NetworkStream stream, string request)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(request);
            await stream.WriteAsync(bytes, 0, bytes.Length);
            await stream.FlushAsync();
            return await ReadResponseAsync(stream);
        }

        /// <summary>Reads one response: headers, then Content-Length bytes; empty when nothing arrives in time.</summary>
        internal static async Task<string> ReadResponseAsync(NetworkStream stream)
        {
            var received = new MemoryStream();
            byte[] one = new byte[1];
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try
            {
                while (true)
                {
                    int read = await stream.ReadAsync(one, 0, 1, deadline.Token);
                    if (read <= 0) break;
                    received.WriteByte(one[0]);
                    string soFar = Encoding.ASCII.GetString(received.ToArray());
                    int headerEnd = soFar.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    if (headerEnd < 0) continue;
                    int at = soFar.IndexOf("Content-Length:", StringComparison.OrdinalIgnoreCase);
                    if (at < 0 || at > headerEnd) break;
                    int length = int.Parse(soFar.Substring(at + 15).Split('\r')[0].Trim());
                    if (soFar.Length - headerEnd - 4 >= length) break;
                }
            }
            catch (OperationCanceledException) { }
            return Encoding.ASCII.GetString(received.ToArray());
        }

        sealed class TestHandler : BaseProxyServerHandler
        {
            public ProxyCredential? RequiredCredential { get; set; }

            public override Task<bool> IsAcceptUserAsync(IUserInfo userInfo, CancellationToken cancellationToken = default)
            {
                if (RequiredCredential is null) return Task.FromResult(true);
                return Task.FromResult(userInfo.Authentication is ProxyCredential c
                    && c.UserName == RequiredCredential.UserName
                    && c.Password == RequiredCredential.Password);
            }

            public override Task<bool> IsAcceptDomainAsync(Uri uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
                => Task.FromResult(false);
        }
    }
}
