using System.Globalization;
using TqkLibrary.Proxy.Helpers;

namespace TestProxy.Offline
{
    [TestClass]
    public class HeaderParseCultureTest
    {
        // Under tr-TR, "I".ToLower() is a dotless 'ı', so an upper-case header name never matched.
        [TestMethod]
        public void Upper_case_header_names_are_found_under_a_turkish_culture()
        {
            CultureInfo saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                HeaderRequestParse parse = HeaderRequestParse.ParseRequest(new[]
                {
                    "GET http://example.com/ HTTP/1.1",
                    "PROXY-AUTHORIZATION: Basic dXNlcjpwYXNz",
                });
                Assert.IsNotNull(parse.ProxyAuthorization);
                Assert.AreEqual("Basic", parse.ProxyAuthorization!.Scheme);
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }
        }
    }
}
