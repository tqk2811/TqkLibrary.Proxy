using System.Net;
using Microsoft.Extensions.Logging;
using TqkLibrary.Proxy.Authentications;
using TqkLibrary.Proxy.Interfaces;

namespace TqkLibrary.Proxy.ProxySources
{
    public partial class Socks5ProxySource : IProxySource, IUdpCapable, IBindCapable, ISocks5Proxy
    {
        private readonly ILoggerFactory? _loggerFactory;
        public Uri Uri { get; }
        public ProxyCredential? Credential { get; }
        public Socks5ProxySource(IPEndPoint iPEndPoint, ILoggerFactory? loggerFactory = null)
        {
            if (iPEndPoint is null) throw new ArgumentNullException(nameof(iPEndPoint));
            Uri = new UriBuilder("socks5", iPEndPoint.Address.ToString(), iPEndPoint.Port).Uri;
            _loggerFactory = loggerFactory;
        }
        public Socks5ProxySource(IPEndPoint iPEndPoint, ProxyCredential credential, ILoggerFactory? loggerFactory = null) : this(iPEndPoint, loggerFactory)
        {
            Credential = credential ?? throw new ArgumentNullException(nameof(credential));
        }

        /// <summary>
        /// Construct from a <c>socks5://[user:pass@]host:port</c> URI. <paramref name="uri"/> host may be a domain, IPv4, or IPv6 literal (in brackets).
        /// </summary>
        public Socks5ProxySource(Uri uri, ILoggerFactory? loggerFactory = null)
        {
            if (uri is null) throw new ArgumentNullException(nameof(uri));
            if (!"socks5".Equals(uri.Scheme, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Uri scheme must be 'socks5', got '{uri.Scheme}'", nameof(uri));
            if (uri.Port <= 0) throw new ArgumentException($"Uri must include a port: '{uri}'", nameof(uri));

            Uri = uri;

            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                string userInfo = Uri.UnescapeDataString(uri.UserInfo);
                int colonIdx = userInfo.IndexOf(':');
                if (colonIdx > 0)
                {
                    string user = userInfo.Substring(0, colonIdx);
                    string pass = userInfo.Substring(colonIdx + 1);
                    Credential = new ProxyCredential(user, pass);
                }
            }

            _loggerFactory = loggerFactory;
        }

        // Both default to true and are settable, because the protocol has them but a particular
        // upstream may not: a SOCKS5 server built without UDP, or wireproxy's listener, which is
        // TCP-only. Whoever knows which server this points at turns them off.
        public virtual bool IsSupportUdp { get; set; } = true;
        public virtual bool IsSupportBind { get; set; } = true;

        /// <summary>
        /// When above 0, sends the destination address in the CONNECT request this
        /// many bytes per TCP segment, the rest of the request in one write each, so a DPI box reading single segments never sees the whole name. Greeting
        /// and auth go out as usual. 0 (the default) sends it in one piece.
        /// </summary>
        public int ConnectRequestChunkSize
        {
            get => _connectRequestChunkSize;
            set => _connectRequestChunkSize = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }
        int _connectRequestChunkSize;

        /// <summary>
        /// When above 0, the ClientHello written into the tunnel is re-framed into several TLS records
        /// around its SNI host name, the name itself this many bytes per record, each record in its own
        /// segment; everything after the ClientHello is relayed as usual. See <see cref="StreamHelpers.TlsHandshakeChunkingStream"/>.
        /// 0 (the default) leaves the tunnel alone.
        /// </summary>
        public int TlsHandshakeChunkSize
        {
            get => _tlsHandshakeChunkSize;
            set => _tlsHandshakeChunkSize = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }
        int _tlsHandshakeChunkSize;
        /// <summary>
        /// How the ClientHello is broken up when <see cref="TlsHandshakeChunkSize"/> is above 0:
        /// <see cref="Enums.TlsSplitMode.TcpSegments"/> (the default) keeps it one TLS record and only
        /// splits the writes, <see cref="Enums.TlsSplitMode.TlsRecords"/> re-frames it into several records.
        /// </summary>
        public Enums.TlsSplitMode TlsSplitMode { get; set; } = Enums.TlsSplitMode.TcpSegments;

        // No address family setting: the destination goes to the upstream as a name and the upstream
        // resolves it, so there is nothing here to keep AAAA records out of.

        /// <summary>Nothing to release: this source holds no session, only the address of one.</summary>
        public ValueTask DisposeAsync() => default;

        public virtual Task<IConnectSource> GetConnectSourceAsync(Guid tunnelId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IConnectSource>(new ConnectTunnel(this, tunnelId));
        }

        public virtual Task<IBindSource> GetBindSourceAsync(Guid tunnelId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IBindSource>(new BindTunnel(this, tunnelId));
        }

        public virtual Task<IUdpAssociateSource> GetUdpAssociateSourceAsync(Guid tunnelId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IUdpAssociateSource>(new UdpTunnel(this, tunnelId));
        }
    }
}
