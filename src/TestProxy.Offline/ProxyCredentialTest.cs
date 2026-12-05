using System.Net;
using System.Net.Sockets;
using TqkLibrary.Proxy;
using TqkLibrary.Proxy.Authentications;
using TqkLibrary.Proxy.Handlers;
using TqkLibrary.Proxy.Interfaces;

namespace TestProxy.Offline
{
    [TestClass]
    public class ProxyCredentialTest
    {
        [TestMethod]
        public void Credentials_whose_joined_text_matches_are_not_equal()
        {
            Assert.AreNotEqual(new ProxyCredential("a", "b|c"), new ProxyCredential("a|b", "c"));
            Assert.AreNotEqual(new ProxyCredential("user", "pass1"), new ProxyCredential("user", "pass2"));
            Assert.AreEqual(new ProxyCredential("user", "pass"), new ProxyCredential("user", "pass"));
            Assert.AreEqual(new ProxyCredential("user", "pass").GetHashCode(), new ProxyCredential("user", "pass").GetHashCode());
        }

        [TestMethod]
        public void An_empty_password_is_a_credential()
        {
            ProxyCredential credential = new ProxyCredential("user", "");
            Assert.AreEqual("", credential.Password);
        }

        // RFC 1929 with an empty user name: the client must get status 0x01, not a dropped connection.
        [TestMethod]
        public async Task An_empty_socks5_user_name_gets_a_failure_status()
        {
            using ProxyServer proxy = new ProxyServer(IPEndPoint.Parse("127.0.0.1:0"), new PasswordHandler());
            proxy.StartListen();

            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, proxy.IPEndPoint!.Port);
            using NetworkStream stream = client.GetStream();

            await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x02 });   // offers username/password only
            byte[] greeting = await ReadExactlyAsync(stream, 2);
            Assert.AreEqual(0x02, greeting[1]);

            await stream.WriteAsync(new byte[] { 0x01, 0x00, 0x00 });   // ULEN 0, PLEN 0
            byte[] status = await ReadExactlyAsync(stream, 2);
            Assert.AreEqual(0x01, status[0]);
            Assert.AreEqual(0x01, status[1]);
        }

        [TestMethod]
        public async Task A_socks5_password_with_non_ascii_characters_survives_the_round_trip()
        {
            var packet = new TqkLibrary.Proxy.Helpers.Socks5_UsernamePassword("người", "mật khẩu");
            using var stream = new MemoryStream(packet.GetBytes().ToArray());

            var read = await TqkLibrary.Proxy.Helpers.Socks5_UsernamePassword.ReadAsync(stream);

            Assert.AreEqual("người", read.UserName);
            Assert.AreEqual("mật khẩu", read.Password);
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

        sealed class PasswordHandler : BaseProxyServerHandler
        {
            public override Task<bool> IsAcceptUserAsync(IUserInfo userInfo, CancellationToken cancellationToken = default)
            {
                if (userInfo.Authentication is Socks5Authentication socks5)
                {
                    socks5.Choice = TqkLibrary.Proxy.Enums.Socks5_Auth.UsernamePassword;
                    return Task.FromResult(true);
                }
                return Task.FromResult(userInfo.Authentication is ProxyCredential);
            }
        }
    }
}
