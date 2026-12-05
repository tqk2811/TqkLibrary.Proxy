using System.Diagnostics;
using TqkLibrary.Proxy.Interfaces;
using TqkLibrary.Proxy.ProxySources;

namespace TestProxy.Offline
{
    [TestClass]
    public class LocalProxySourceBindTest
    {
        // The wait for the inbound connection follows the caller's token, not only BindListenTimeout.
        [TestMethod]
        public async Task Waiting_for_the_inbound_connection_stops_when_canceled()
        {
            LocalProxySource source = new LocalProxySource() { BindListenTimeout = 30000 };
            using IBindSource bind = await source.GetBindSourceAsync(Guid.NewGuid());
            await bind.BindAsync();

            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
            Stopwatch stopwatch = Stopwatch.StartNew();
            Task<Stream> wait = bind.GetStreamAsync(cts.Token);
            Task finished = await Task.WhenAny(wait, Task.Delay(5000));

            Assert.AreSame(wait, finished, "GetStreamAsync ignored the canceled token");
            await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => wait);
            Assert.IsTrue(stopwatch.ElapsedMilliseconds < 5000);
        }
    }
}
