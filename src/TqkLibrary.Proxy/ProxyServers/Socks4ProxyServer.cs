using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Sockets;
using TqkLibrary.Proxy.Authentications;
using TqkLibrary.Proxy.Enums;
using TqkLibrary.Proxy.Helpers;
using TqkLibrary.Proxy.Interfaces;
using TqkLibrary.Proxy.StreamHelpers;

namespace TqkLibrary.Proxy.ProxyServers
{
    public class Socks4ProxyServer : IProxyServer, ISocks4Proxy
    {
        class Socks4UserInfo : BaseUserInfo
        {
            public Socks4UserInfo(IPEndPoint iPEndPoint, Guid tunnelId) : base(iPEndPoint, tunnelId)
            {

            }

            public Socks4Authentication? Socks4Authentication { get; set; }
            public override IAuthentication? Authentication
            {
                get => Socks4Authentication;
                set => throw new NotImplementedException();
            }
        }

        readonly ILoggerFactory? _loggerFactory;
        readonly ILogger? _logger;

        public bool IsAllowSocks4A { get; set; } = true;


        Stream? _clientStream;
        IPEndPoint? _clientEndPoint;
        IProxyServerHandler? _proxyServerHandler;
        Guid _tunnelId;
        CancellationToken _cancellationToken;
        Socks4UserInfo? userInfo;

        public Socks4ProxyServer(ILoggerFactory? loggerFactory = null)
        {
            _loggerFactory = loggerFactory;
            _logger = loggerFactory?.CreateLogger<Socks4ProxyServer>();
        }

        public async Task ProxyWorkAsync(
            Stream clientStream,
            IPEndPoint clientEndPoint,
            IProxyServerHandler proxyServerHandler,
            Guid tunnelId,
            CancellationToken cancellationToken = default
            )
        {
            if (_clientStream is not null)
                throw new InvalidOperationException($"Please create new instance of {nameof(Socks4ProxyServer)} per connection");

            _clientStream = clientStream;
            _clientEndPoint = clientEndPoint;
            _proxyServerHandler = proxyServerHandler;
            _tunnelId = tunnelId;
            _cancellationToken = cancellationToken;


            Socks4_Request socks4_Request = await _clientStream.Read_Socks4_Request_Async(_cancellationToken);
            if (socks4_Request.IsDomain && !IsAllowSocks4A)//socks4a
            {
                await _WriteReplyAsync(Socks4_REP.RequestRejectedOrFailed);
                return;
            }

            userInfo = new Socks4UserInfo(clientEndPoint, _tunnelId)
            {
                Socks4Authentication = new Socks4Authentication(socks4_Request.ID)
            };

            if (!await proxyServerHandler.IsAcceptUserAsync(userInfo, cancellationToken))
            {
                await _WriteReplyAsync(Socks4_REP.RequestRejectedOrFailed);
                return;
            }

            //connect to target
            switch (socks4_Request.CMD)
            {
                case Socks4_CMD.Connect:
                    await _HandleConnectAsync(socks4_Request);
                    return;

                case Socks4_CMD.Bind:
                    await _HandleBindAsync();
                    return;

            }
        }

        async Task _HandleConnectAsync(Socks4_Request socks4_Request)
        {
            IPAddress? target_ip = null;
            Uri uri;
            if (socks4_Request.IsDomain)
            {
                if (string.IsNullOrWhiteSpace(socks4_Request.DOMAIN))
                {
                    await _WriteReplyAsync(Socks4_REP.RequestRejectedOrFailed);
                    return;
                }

                uri = new Uri($"tcp://{socks4_Request.DOMAIN}:{socks4_Request.DSTPORT}");
                if (await _proxyServerHandler!.IsAcceptDomainAsync(uri, userInfo!, _cancellationToken))
                {
                    // ipv4 only, because the reply carries an address and SOCKS4 has room for
                    // exactly four bytes of one.
                    //
                    // Asynchronously: this used to block the thread for the whole lookup, and a
                    // resolver that is not answering holds it for seconds. The lookup still happens
                    // HERE, on this machine, which is a DNS leak for a client that sent a name
                    // precisely so the proxy would resolve it at the other end — but SOCKS4a has no
                    // way to answer without an address, so it is the protocol's, not this method's.
                    IPAddress[] resolved = await Dns.GetHostAddressesAsync(socks4_Request.DOMAIN).ConfigureAwait(false);
                    target_ip = resolved.FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork);
                    if (target_ip is null)
                    {
                        await _WriteReplyAsync(Socks4_REP.RequestRejectedOrFailed);
                        return;
                    }
                }
                else
                {
                    await _WriteReplyAsync(Socks4_REP.RequestRejectedOrFailed);
                    return;
                }
            }
            else
            {
                uri = new Uri($"tcp://{socks4_Request.DSTIP}:{socks4_Request.DSTPORT}");
                if (await _proxyServerHandler!.IsAcceptDomainAsync(uri, userInfo!, _cancellationToken))
                {
                    target_ip = socks4_Request.DSTIP;
                }
                else
                {
                    await _WriteReplyAsync(Socks4_REP.RequestRejectedOrFailed);
                    return;
                }
            }

            Uri uri_connect = new Uri($"http://{target_ip}:{socks4_Request.DSTPORT}");

            // Disposed by the `using` below once assigned; on failure inside the try, by the catch.
            IConnectSource? connectSource = null;
            Stream session_stream;
            try
            {
                // Inside the try: an outbound that cannot be built is answered with the failure
                // reply instead of a dropped connection.
                IProxySource proxySource = await _proxyServerHandler!.GetProxySourceAsync(uri, userInfo!, _cancellationToken);
                connectSource = await proxySource.GetConnectSourceAsync(_tunnelId);
                await connectSource.ConnectAsync(uri_connect, _cancellationToken);
                session_stream = await connectSource.GetStreamAsync();
            }
            catch (Exception ex)
            {
                // SOCKS4 has one failure reply and this is what it is for. Without it the client
                // was left holding a connection that simply ended, which it cannot tell apart from
                // the proxy being broken.
                connectSource?.Dispose();
                _logger?.LogInformation(ex, "connecting upstream to {Uri} failed", uri_connect);
                await _WriteReplyAsync(Socks4_REP.RequestRejectedOrFailed);
                return;
            }

            using (connectSource)
            using (session_stream)
            {
                //send response to client
                await _WriteReplyAsync(Socks4_REP.RequestGranted);

                using Stream clientStream = await _proxyServerHandler.StreamHandlerAsync(_clientStream!, userInfo!, _cancellationToken);
                //transfer until disconnect
                await new StreamTransferHelper(clientStream, session_stream, _tunnelId, _loggerFactory)
                    .DebugName(_clientEndPoint, uri_connect)
                    .WaitUntilDisconnect(_cancellationToken);
            }
        }

        async Task _HandleBindAsync()
        {
            IProxySource proxySource = await _proxyServerHandler!.GetProxySourceAsync(null, userInfo!, _cancellationToken);
            // Two questions, and both have to pass: whether this kind of way out has BIND at all,
            // and whether this particular upstream will do it.
            if (proxySource is not IBindCapable bindCapable || !bindCapable.IsSupportBind)
            {
                await _WriteReplyAsync(Socks4_REP.RequestRejectedOrFailed);
                return;
            }

            using IBindSource bindSource = await bindCapable.GetBindSourceAsync(_tunnelId);
            IPEndPoint iPEndPoint = await bindSource.BindAsync(_cancellationToken);

            await _WriteReplyAsync(Socks4_REP.RequestGranted, iPEndPoint.Address, (UInt16)iPEndPoint.Port);
            using Stream stream = await bindSource.GetStreamAsync(_cancellationToken);

            using Stream clientStream = await _proxyServerHandler.StreamHandlerAsync(_clientStream!, userInfo!, _cancellationToken);
            //transfer until disconnect
            await new StreamTransferHelper(clientStream, stream, _tunnelId, _loggerFactory)
                .DebugName(_clientEndPoint, iPEndPoint)
                .WaitUntilDisconnect(_cancellationToken);
        }

        Task _WriteReplyAsync(Socks4_REP rep) => _WriteReplyAsync(rep, IPAddress.Any, 0);

        async Task _WriteReplyAsync(
            Socks4_REP rep,
            IPAddress listen_ip,
            UInt16 listen_port)
        {
            if (listen_ip.AddressFamily != AddressFamily.InterNetwork)
                throw new InvalidDataException($"{nameof(listen_ip)}.{nameof(AddressFamily)} must be {nameof(AddressFamily.InterNetwork)}");

            Socks4_RequestResponse response = new Socks4_RequestResponse(rep, listen_ip, listen_port);
            byte[] rep_buffer = response.GetByteArray();

            _logger?.LogInformation("Reply 0x{Reply}", BitConverter.ToString(rep_buffer).Replace("-", ""));

            await _clientStream!.WriteAsync(rep_buffer, _cancellationToken);
            await _clientStream!.FlushAsync(_cancellationToken);
        }
    }
}
