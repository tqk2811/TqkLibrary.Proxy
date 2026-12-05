using System.Net;
using TqkLibrary.Proxy;
using TqkLibrary.Proxy.ProxySources;

namespace TestProxy.Offline
{
    [TestClass]
    public class ProxyServerLifecycleTest
    {
        [TestMethod]
        public void Dispose_can_be_called_twice()
        {
            ProxyServer proxy = new ProxyServer(IPEndPoint.Parse("127.0.0.1:0"), new LocalProxySource());
            proxy.StartListen();
            proxy.Dispose();
            proxy.Dispose();
        }

        [TestMethod]
        public void Negative_timeouts_are_rejected()
        {
            using ProxyServer proxy = new ProxyServer(IPEndPoint.Parse("127.0.0.1:0"), new LocalProxySource());
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => proxy.ReceiveTimeout = -1);
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => proxy.SendTimeout = -1);
            Assert.AreEqual(0, proxy.ReceiveTimeout);
            Assert.AreEqual(0, proxy.SendTimeout);
        }
    }
}
