using TqkLibrary.Proxy.Authentications;
using TqkLibrary.Proxy.Handlers;

namespace TestProxy.Offline
{
    [TestClass]
    public class BaseProxyServerHandlerTest
    {
        [TestMethod]
        [DataRow("http://localhost:80")]
        [DataRow("http://localhost.:80")]
        [DataRow("http://LOCALHOST:80")]
        [DataRow("tcp://127.0.0.1:80")]
        [DataRow("tcp://127.0.0.2:80")]
        [DataRow("tcp://127.255.255.254:80")]
        [DataRow("tcp://0.0.0.0:80")]
        [DataRow("tcp://[::1]:80")]
        [DataRow("tcp://[::]:80")]
        [DataRow("tcp://[::ffff:127.0.0.1]:80")]
        public async Task The_default_handler_refuses_this_machine(string uri)
        {
            bool accepted = await new BaseProxyServerHandler().IsAcceptDomainAsync(new Uri(uri), new BaseUserInfo(null!, Guid.Empty));
            Assert.IsFalse(accepted, uri);
        }

        [TestMethod]
        [DataRow("http://example.com:80")]
        [DataRow("tcp://8.8.8.8:53")]
        [DataRow("tcp://[2001:db8::1]:443")]
        [DataRow("http://127.0.0.1.example.com:80")]
        public async Task The_default_handler_accepts_other_destinations(string uri)
        {
            bool accepted = await new BaseProxyServerHandler().IsAcceptDomainAsync(new Uri(uri), new BaseUserInfo(null!, Guid.Empty));
            Assert.IsTrue(accepted, uri);
        }
    }
}
