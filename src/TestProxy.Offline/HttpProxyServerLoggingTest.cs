using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using TqkLibrary.Proxy;
using TqkLibrary.Proxy.Handlers;
using TqkLibrary.Proxy.Interfaces;
using TqkLibrary.Proxy.ProxySources;

namespace TestProxy.Offline
{
    /// <summary>
    /// Header dumps must not carry credentials or session cookies into the log, and must not be
    /// written at Information, which is what production logging keeps.
    /// </summary>
    [TestClass]
    public class HttpProxyServerLoggingTest
    {
        const string ProxySecret = "dXNlcjpzM2NyZXQ=";          // user:s3cret
        const string OriginSecret = "Bearer origin-token-123";
        const string CookieSecret = "session=abcdef0123456789";
        const string SetCookieSecret = "sid=fedcba9876543210";

        [TestMethod]
        public async Task Credentials_and_cookies_never_reach_the_log()
        {
            using var origin = new TcpListener(IPAddress.Loopback, 0);
            origin.Start();
            int originPort = ((IPEndPoint)origin.LocalEndpoint).Port;
            _ = Task.Run(async () =>
            {
                using TcpClient c = await origin.AcceptTcpClientAsync();
                NetworkStream s = c.GetStream();
                byte[] buf = new byte[8192];
                var got = new StringBuilder();
                while (!got.ToString().Contains("\r\n\r\n"))
                {
                    int n = await s.ReadAsync(buf, 0, buf.Length);
                    if (n <= 0) return;
                    got.Append(Encoding.ASCII.GetString(buf, 0, n));
                }
                byte[] reply = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nSet-Cookie: {SetCookieSecret}\r\nContent-Length: 2\r\n\r\nok");
                await s.WriteAsync(reply, 0, reply.Length);
                await Task.Delay(500);
            });

            var sink = new CapturingLoggerFactory();
            using var proxy = new ProxyServer(IPEndPoint.Parse("127.0.0.1:0"), new AllowAllHandler(), sink);
            proxy.StartListen();

            using (var client = new TcpClient())
            {
                await client.ConnectAsync(IPAddress.Loopback, proxy.IPEndPoint!.Port);
                NetworkStream stream = client.GetStream();
                string request =
                    $"GET http://127.0.0.1:{originPort}/ HTTP/1.1\r\n" +
                    $"Host: 127.0.0.1:{originPort}\r\n" +
                    $"Proxy-Authorization: Basic {ProxySecret}\r\n" +
                    $"Authorization: {OriginSecret}\r\n" +
                    $"Cookie: {CookieSecret}\r\n\r\n";
                byte[] bytes = Encoding.ASCII.GetBytes(request);
                await stream.WriteAsync(bytes, 0, bytes.Length);

                var response = new StringBuilder();
                byte[] buf = new byte[4096];
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (!response.ToString().EndsWith("ok"))
                {
                    int n = await stream.ReadAsync(buf, 0, buf.Length, deadline.Token);
                    if (n <= 0) break;
                    response.Append(Encoding.ASCII.GetString(buf, 0, n));
                }
                StringAssert.EndsWith(response.ToString(), "ok", "the request did not go through the proxy");
            }

            var entries = sink.Entries.ToArray();
            Assert.IsTrue(entries.Any(e => e.Message.Contains("Cookie")), "no header dump was logged at all; the test proves nothing");
            foreach (var (level, message) in entries)
            {
                foreach (string secret in new[] { ProxySecret, OriginSecret, "origin-token-123", CookieSecret, SetCookieSecret })
                    Assert.IsFalse(message.Contains(secret), $"secret '{secret}' was logged at {level}: {message}");
                if (message.Contains("Host: 127.0.0.1"))
                    Assert.IsTrue(level < LogLevel.Information, $"a header dump was logged at {level}");
            }
        }

        sealed class AllowAllHandler : BaseProxyServerHandler
        {
            public AllowAllHandler() : base(new LocalProxySource()) { }

            public override Task<bool> IsAcceptDomainAsync(Uri uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
                => Task.FromResult(true);
        }

        sealed class CapturingLoggerFactory : ILoggerFactory
        {
            public ConcurrentQueue<(LogLevel Level, string Message)> Entries { get; } = new();
            public void AddProvider(ILoggerProvider provider) { }
            public ILogger CreateLogger(string categoryName) => new Logger(Entries);
            public void Dispose() { }

            sealed class Logger : ILogger
            {
                readonly ConcurrentQueue<(LogLevel, string)> _entries;
                public Logger(ConcurrentQueue<(LogLevel, string)> entries) { _entries = entries; }
                public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
                public bool IsEnabled(LogLevel logLevel) => true;
                public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                    => _entries.Enqueue((logLevel, formatter(state, exception)));
            }
        }
    }
}
