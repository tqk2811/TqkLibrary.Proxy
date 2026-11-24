using TqkLibrary.Proxy.Helpers;

namespace TestProxy.Offline
{
    /// <summary>Header lines whose value itself contains a colon.</summary>
    [TestClass]
    public class HeaderParseTest
    {
        // Split(':') into exactly two parts threw away every header whose value had a colon in it,
        // such as "Host: example.com:8080", so the proxy saw no Host at all.
        [TestMethod]
        public void A_request_header_value_may_contain_a_colon()
        {
            HeaderRequestParse parse = HeaderRequestParse.ParseRequest(new[]
            {
                "GET http://example.com:8080/ HTTP/1.1",
                "Host: example.com:8080",
            });

            Assert.AreEqual("example.com:8080", parse.Host);
        }
    }
}
