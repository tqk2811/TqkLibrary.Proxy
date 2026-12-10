namespace TqkLibrary.Proxy.Enums
{
    /// <summary>
    /// How <see cref="StreamHelpers.TlsHandshakeChunkingStream"/> breaks up the ClientHello around
    /// its SNI host name.
    /// </summary>
    public enum TlsSplitMode
    {
        /// <summary>
        /// The ClientHello stays one TLS record, byte for byte; only the writes are split, so the
        /// host name crosses several TCP segments. Every server accepts it.
        /// </summary>
        TcpSegments = 0,
        /// <summary>
        /// The ClientHello is re-framed into several TLS records, the host name spread over them.
        /// Some servers (seen on Azure-fronted hosts) never answer a ClientHello split this way.
        /// </summary>
        TlsRecords = 1,
    }
}
