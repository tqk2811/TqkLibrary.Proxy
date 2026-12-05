using TqkLibrary.Proxy.Authentications;
using TqkLibrary.Proxy.Enums;
using TqkLibrary.Proxy.Interfaces;
using TqkLibrary.Proxy.ProxySources;

namespace TqkLibrary.Proxy.Handlers
{
    public class BaseProxyServerHandler : IProxyServerHandler
    {
        protected readonly IProxySource _proxySource;
        public BaseProxyServerHandler()
        {
            _proxySource = new LocalProxySource();
        }
        public BaseProxyServerHandler(IProxySource proxySource)
        {
            _proxySource = proxySource ?? throw new ArgumentNullException(nameof(proxySource));
        }
        public virtual Task<bool> IsAcceptUserAsync(IUserInfo userInfo, CancellationToken cancellationToken = default)
        {
            if (userInfo.Authentication is Socks5Authentication socks5Authentication)
            {
                foreach (var socks5_Auth in socks5Authentication.Auths)
                {
                    switch (socks5_Auth)
                    {
                        case Socks5_Auth.NoAuthentication:
                            socks5Authentication.Choice = socks5_Auth;
                            return Task.FromResult(true);

                        default:
                            continue;
                    }
                }
            }
            return Task.FromResult(true);
        }
        public virtual Task<bool> IsAcceptDomainAsync(Uri uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
        {
            if (uri is null)
                throw new ArgumentNullException(nameof(uri));

            return Task.FromResult(!IsLocalDestination(uri));
        }

        /// <summary>
        /// Whether the destination is this machine: <c>localhost</c> (also with a trailing dot or as
        /// a subdomain), any loopback address (all of 127.0.0.0/8, ::1, IPv4-mapped loopback) and
        /// the unspecified address (0.0.0.0 / ::), which connects to the local host.
        /// </summary>
        /// <remarks>
        /// Only the literal is checked: a DNS name that resolves to a loopback address is not caught
        /// here, override <see cref="IsAcceptDomainAsync"/> to resolve and check if that matters.
        /// </remarks>
        static bool IsLocalDestination(Uri uri)
        {
            string host = uri.DnsSafeHost.TrimEnd('.');
            if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
                return true;

            if (System.Net.IPAddress.TryParse(host, out System.Net.IPAddress? ip))
            {
                if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
                return System.Net.IPAddress.IsLoopback(ip)
                    || ip.Equals(System.Net.IPAddress.Any)
                    || ip.Equals(System.Net.IPAddress.IPv6Any);
            }
            return false;
        }
        public virtual Task<IProxySource> GetProxySourceAsync(Uri? uri, IUserInfo userInfo, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_proxySource);
        }
        public virtual Task<Stream> StreamHandlerAsync(Stream stream, IUserInfo userInfo, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(stream);
        }
    }
}
