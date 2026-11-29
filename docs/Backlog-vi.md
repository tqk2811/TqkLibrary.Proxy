# Backlog

Việc còn treo và việc nên làm của thư viện. Xử lý xong mục nào thì xoá mục đó trong cùng commit với bản sửa.

Phần lớn mục chuyển từ backlog của app ProxyDivert ngày 2026-11-08. Mục mang mã D/E đến từ đợt rà soát ngày 2026-09-08: D = lỗi TqkLibrary.Proxy, E = thiết kế (OOP, tái sử dụng, test). Mức `Cao`/`Vừa`/`Thấp` theo nhãn trong tiêu đề; mục E: `Must` = đã gây lỗi thật hoặc chặn việc mở rộng, `Should` = giảm trùng lặp hoặc cho phép test, `Nice` = sạch hơn, không đổi hành vi. Đường dẫn `src/ProxyDivert.*` là của repo app ProxyDivert (repo cha, nhúng thư viện này làm submodule); đường dẫn khác tính từ gốc repo này.

### Kiểm chống DPI trên mạng thật

- **Vấn đề:** cờ Anti-DPI (tách tên miền trong CONNECT, tách ClientHello thành nhiều TLS record quanh SNI) mới được kiểm bằng test offline. Một server TLS thật (SslStream/SChannel trên loopback) đã nhận ClientHello bị tách và bắt tay xong. Còn hai câu hỏi chưa ai trả lời: nhà mạng đang chặn có bị lách thật không, và ra dây mỗi record có thành segment riêng không (bắt bằng Wireshark).
- **Vị trí:** `src/TqkLibrary.Proxy/StreamHelpers/TlsHandshakeChunkingStream.cs`, `StreamExtensions.cs` (`WriteSplitAroundAsync`).
- **Vì sao:** DPI có trạng thái (ráp lại TCP, ráp cả các mảnh handshake) thì cách tách record không qua được; khi đó cần thêm mức gói qua WinDivert (gói giả TTL thấp, checksum sai) như GoodbyeDPI.
- **Ngày ghi:** 2026-10-03.

### Chế độ dự phòng "chỉ tách segment" cho Anti-DPI

- **Vấn đề:** vài server hoặc middlebox cũ (cân bằng tải, TLS nhúng) có thể từ chối ClientHello bị tách thành nhiều record, dù RFC 8446 cho phép. Hiện chưa có chế độ chỉ tách TCP segment mà giữ nguyên record. Ngoài ra, ClientHello gửi lại sau HelloRetryRequest đi nguyên, không bị tách.
- **Vị trí:** `TlsHandshakeChunkingStream.cs` (`SplitAroundServerName`), cờ `Outbound.AntiDpiTls` ở `src/ProxyDivert.Core/Routing/Models/Outbound.cs`.
- **Vì sao:** finding của review ngày 2026-10-03; chỉ đáng làm nếu gặp trang hỏng khi bật cờ.
- **Ngày ghi:** 2026-10-03.

### D5. Nhóm TqkLibrary.Proxy core, phía client ProxyDivert dùng (Thấp)

- **Vấn đề:**
  - `HttpProxySource` dùng `_proxy.Host` (giữ ngoặc `[::1]`) thay vì `DnsSafeHost` như Socks4/5: [HttpProxySource.ConnectTunnel.cs:39-41](../src/TqkLibrary.Proxy/ProxySources/HttpProxySource.ConnectTunnel.cs#L39-L41). HTTP proxy cấu hình bằng literal IPv6 resolve thất bại.
  - CONNECT không gửi header `Host` (RFC 7230 bắt buộc): [HttpProxySource.ConnectTunnel.cs:72-80](../src/TqkLibrary.Proxy/ProxySources/HttpProxySource.ConnectTunnel.cs#L72-L80).
  - `BaseProxySourceTunnel` finalizer gọi `Dispose(false)` nhưng override vẫn chạm object managed: [BaseProxySourceTunnel.cs:16-25](../src/TqkLibrary.Proxy/ProxySources/BaseProxySourceTunnel.cs#L16-L25), [Socks5ProxySource.BaseTunnel.cs](../src/TqkLibrary.Proxy/ProxySources/Socks5ProxySource.BaseTunnel.cs). Đường tới được: A22.
  - Nhánh netstandard2.0 không có timeout connect/handshake, một số chỗ không truyền token: [Socks5ProxySource.BaseTunnel.cs](../src/TqkLibrary.Proxy/ProxySources/Socks5ProxySource.BaseTunnel.cs), [Socks4ProxySource.BaseTunnel.cs](../src/TqkLibrary.Proxy/ProxySources/Socks4ProxySource.BaseTunnel.cs).
  - `LocalProxySource` UDP chỉ IPv4 dù `IsSupportIpv6 = true`: [LocalProxySource.cs](../src/TqkLibrary.Proxy/ProxySources/LocalProxySource.cs), [LocalProxySource.UdpTunnel.cs](../src/TqkLibrary.Proxy/ProxySources/LocalProxySource.UdpTunnel.cs). Chỉ chạm nếu UDP Direct đi qua relay thay vì passthrough.
  - `LocalProxySource.ConnectTunnel`: `AllowIpv6 = false` mà host chỉ có AAAA thì `ConnectAsync(mảng rỗng)` ném `ArgumentException` khó hiểu: [LocalProxySource.ConnectTunnel.cs:70-84](../src/TqkLibrary.Proxy/ProxySources/LocalProxySource.ConnectTunnel.cs#L70-L84).
  - Chỉ 26/223 `await` có `ConfigureAwait(false)` (số đếm 2026-09-11); `async void _MainLoopListen`: [ProxyServer.cs:166](../src/TqkLibrary.Proxy/ProxyServer.cs#L166). Nhánh Test ở [OutboundTester.cs:51-52](../../../src/ProxyDivert.Core/Outbounds/OutboundTester.cs#L51-L52) gọi từ UI, `ConfigureAwait(false)` đã có ở app nhưng continuation nội bên trong lib bị post về Dispatcher.
- **Vị trí:** xem từng gạch.
- **Ngày ghi:** 2026-09-08 (kiểm lại 2026-09-11 và 2026-10-09).

### D6. Phía server TqkLibrary.Proxy (chỉ `ProxyDivert.Cli --self-host-port`)

- **Vấn đề:** còn 7 mục (6 mục đã sửa trong `fix/wave2`). Test có sẵn ở `src/TestProxy/ServerTest/HttpProxyServerForwardingTest.cs` và `Socks5FailureReplyTest.cs`.
  - **Vừa**, nhánh 1xx: `_ResponseCanHaveBody` ([HttpProxyServer.cs:245-250](../src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs#L245-L250)) coi 1xx là response không body và kết thúc `_HttpTransfer`; `source_stream` bị dispose trước khi origin gửi response thật, nên client gửi `Expect: 100-continue` mất response. Gặp 1xx thì đọc tiếp response kế trên cùng upstream.
  - **Vừa**, `GetProxySourceAsync`/`GetConnectSourceAsync` vẫn nằm ngoài `try` ([Socks5ProxyServer.cs:160-161](../src/TqkLibrary.Proxy/ProxyServers/Socks5ProxyServer.cs#L160-L161), [Socks4ProxyServer.cs:149-152](../src/TqkLibrary.Proxy/ProxyServers/Socks4ProxyServer.cs#L149-L152)): outbound không dựng được (wireproxy chưa lên, VPN chưa quay số) vẫn là "connection tự đứt không lời giải thích". Kéo hai lời gọi vào `try`; thêm test cho nhánh SOCKS4.
  - **Vừa**, BIND thiếu reply thứ hai cả hai phía: `Socks5ProxyServer`, `Socks4ProxyServer` và `Socks5ProxySource.BindTunnel`. ProxyDivert không dùng BIND ở đường nào và không có cách kiểm thật ngoài tự viết cả hai đầu nên chưa làm; cần sửa đồng bộ cả ba.
  - **Vừa**, `PreReadAsync` đọc tới khi một lượt không thêm byte ([PreReadStream.cs](../src/TqkLibrary.Proxy/StreamHelpers/PreReadStream.cs), `PreReadAsync` dòng 17, `PreReadLineAsync` dòng 53): peer gửi vài byte không CRLF rồi im thì `PreReadLineAsync` chờ vô hạn; `tcpClient.ReceiveTimeout` ([ProxyServer.cs:208](../src/TqkLibrary.Proxy/ProxyServer.cs#L208)) không áp cho `ReadAsync`, nên slowloris giữ slot. Cần timeout riêng cho giai đoạn nhận diện giao thức. Nhánh SOCKS không chạm (nhận diện bằng 1 byte).
  - **Thấp**, `HeaderRequestParse`/`HeaderResponseParse` `Split(':')` vứt header có dấu `:` trong value: [HeaderRequestParse.cs:68](../src/TqkLibrary.Proxy/Helpers/HeaderRequestParse.cs#L68). `Split(':', 2)`.
  - **Thấp**, `client_isKeepAlive` gán sau `continue` của nhánh 407: [HttpProxyServer.cs:84-92](../src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs#L84-L92).
  - **Thấp**, input SOCKS5 dị dạng ném exception thay vì reply (NMETHODS=0, domain length=0, VER không kiểm): [Socks5ProxyServer.cs](../src/TqkLibrary.Proxy/ProxyServers/Socks5ProxyServer.cs), [Socks5_DSTADDR.cs](../src/TqkLibrary.Proxy/Helpers/Socks5_DSTADDR.cs).
- **Vị trí:** xem từng gạch.
- **Ngày ghi:** 2026-09-08 (kiểm lại 2026-09-11 và 2026-10-09).

### D7. Các project TqkLibrary.Proxy mà ProxyDivert không dùng (SshCli, GlobalUnicast, Reverse)

- **Vấn đề:** lỗi thư viện, ProxyDivert không chạm tới (SSH dùng `SshNet`, không phải `SshCli`); ghi lại vì là lỗi thật của thư viện. Chưa dò lại từng dòng ngày 2026-10-09, tra theo ký hiệu. Mọi file nằm dưới `src/` của repo này.
  - **Cao**, SshCli: stdio của tiến trình ControlMaster redirect nhưng không đọc, ssh deadlock khi pipe đầy (`TqkLibrary.Proxy.SshCli/SshProcessRunner.cs`). Dùng `redirect: false` cho master.
  - **Cao**, GlobalUnicast: offset xoá địa chỉ sai (8 thay vì 6) và chọn NIC không lọc khi xoá, nên IPv6 tạm không bao giờ gỡ (`SlaccHelper.cs`).
  - **Cao**, GlobalUnicast: `SemaphoreSlim` static bị dispose theo instance, finalizer `Wait()` trên nó (`GlobalUnicastProxySource.cs`).
  - **Cao**, Reverse: `StreamCopy.PumpAsync` `WhenAny` rồi dispose cả hai, cắt cụt response (`Reverse/Client/StreamCopy.cs`); cùng gốc với E6.7.
  - **Cao**, Reverse: data channel không xác thực (`AuthSignature` khai báo nhưng client không set, server không kiểm), transport mặc định plaintext (`ReverseServer.cs`, `ReverseClient.cs`, `Protocol/Payloads.cs`).
  - **Vừa**, SshCli: password ghi plaintext ra `%TEMP%` suốt đời runner, helper `.cmd` trong thư mục user ghi được (`SshProcessRunner.cs`); mỗi kết nối cõng cứng 500ms (`OpenSshConnectSource.cs`).
  - **Vừa**, Reverse: session đóng nhưng control channel không bao giờ `DisposeAsync` (`ReverseServer.cs`, `ReverseClientSession.cs`); accept không giới hạn và byte định danh kênh không timeout, slowloris (`RawTcpReverseTransportServer.cs`, `HttpListenerWebSocketTransportServer.cs`); AspNetCore dispose `WebSocket` do framework sở hữu, cần `ownsSocket: false` (`AspNetCoreReverseTransportServer.cs`); accept loop HttpListener `catch { break; }` chết vì một exception lẻ; backoff không reset sau khi kết nối thành công, reset khi nhận `HelloAck` (`ReverseClient.cs`); `DialBindAsync` rò listener trên `Any:<random>` khi gửi `BindReady` thất bại.
  - **Vừa**, GlobalUnicast: interface ID sinh bằng `new Random()` (netstandard2.0 seed theo tick), `Task.Delay(3000)` trong semaphore bỏ qua cancellation; chọn prefix sai (bỏ DHCPv6/Manual, nhận nhầm ULA, không loại tentative/deprecated, không refresh khi interface đổi) (`SlaccHelper.cs`).
  - **Thấp**, Reverse: `BindReady.Address` luôn `0.0.0.0`, `BindAccepted.PeerAddress` không điền; `ToEndPoint()` parse địa chỉ rác giết cả session; `_ = SendAsync` nuốt lỗi async; `HandleFrameAsync` không giới hạn đồng thời; `WebSocketStream` coi message rỗng là EOF; `RawTcp.StopAsync` không dispose `_cts`.
  - **Thấp**, GlobalUnicast: `Console.WriteLine` trong thư viện dù có `ILoggerFactory`; `ConnectTunnel` bỏ qua token, socket v6-only nên host chỉ có A record fail.
- **Vị trí:** xem từng gạch.
- **Ngày ghi:** 2026-09-08.

### E4.6. Exception là API nhưng không nhất quán, lib Proxy (Should)

- **Vấn đề:** server chỉ bắt `InitConnectSourceFailedException`; Socks5 auth fail ném `Exception` trần; Http ném không message, mất status; `WireGuardException : Exception` ngoài cây `ProxySourceException`; `InitConnectSourceFailedException` không có ctor `(message, inner)` nên app bọc mất inner (`VpnClientConnectSource.cs`). Hệ quả: `catch (Exception) when (isIpv6 ...)` trong [TcpConnectionRouter.cs:186-192](../../../src/ProxyDivert.Core/Engine/TcpConnectionRouter.cs#L186-L192) đánh dấu outbound "IPv4-only" kể cả khi lỗi là 407/auth/proxy chết.
- **Cách sửa:** cây `ProxySourceException` → `UpstreamUnreachableException`, `ProxyHandshakeException { Status }`, `ProxyAuthenticationException`, `DestinationUnreachableException`; mọi lớp có `(message, inner)`; `WireGuardException` vào cây. App: `NoteIpv6Failure` chỉ với `DestinationUnreachableException`/timeout; C8 (dial timeout thành "cancelled") sửa cùng.
- **Ngày ghi:** 2026-09-08.

### E4.7. Nhóm Nice (abstraction)

- **Phạm vi:** chỉ các gạch thuộc TqkLibrary.Proxy; các gạch còn lại của mục này nằm ở backlog app ProxyDivert (repo cha, `docs/Backlog-vi.md`, cùng tiêu đề).
- **Vấn đề:**
  - Marker interface rỗng và dán nhãn sai trong Proxy: `IHttpProxy/ISocks4Proxy/ISocks5Proxy/ISsh/IVpn/IAuthentication`; `LocalProxySource : IHttpProxy`, `WireGuardProxySource : ISocks5Proxy` lộ chi tiết cài đặt. Xoá hoặc cho một member thật.
  - Reverse: `event Func<…,Task>` chỉ await delegate cuối (`RawTcpReverseTransportServer.cs`); AspNetCore phải poll `socket.State` mỗi giây vì `IControlChannel` thiếu `Task Closed`.
  - `Singleton` limit toàn process trong Proxy (`Singleton.cs`); `LogCritical` cho mọi tunnel fail và header ở `Information` (`ProxyServer.cs`, `HttpProxyServer.cs`) là noise với hàng trăm tunnel/phút.
- **Vị trí:** xem từng gạch.
- **Ngày ghi:** 2026-09-08. Xen kẽ khi chạm file liên quan, không lên lịch riêng.

### E6.5. Tunnel client trong Proxy lặp 7 lần, base class rỗng mang finalizer (Should)

- **Vấn đề:** [BaseProxySourceTunnel.cs](../src/TqkLibrary.Proxy/ProxySources/BaseProxySourceTunnel.cs) rỗng; mỗi source (`Socks5ProxySource.BaseTunnel.cs`, `HttpProxySource.ConnectTunnel.cs`, `LocalProxySource.ConnectTunnel.cs`...) tự khai `TcpClient` + `Stream` + Dispose; guard `GetStreamAsync` "Mustbe run X first" giống hệt ở 7 chỗ; fallback "BND.ADDR = 0.0.0.0" chép 3 lần. ProxyDivert tạo 1 tunnel/1 kết nối TCP nên mỗi kết nối trả phí finalization queue vô ích.
- **Cách sửa:** `UpstreamTcpTunnel<TSource>` chứa `_tcpClient/_stream`, `ConnectUpstreamAsync`, `GetStreamAsync`, `Dispose(bool)` đúng cờ, bỏ finalizer; `Socks5ClientHandshake`/`Socks4ClientHandshake` static nhận `Stream` (test codec in-memory được). Bump minor vì `BaseTunnel` là public API.
- **Ngày ghi:** 2026-09-08.

### E6.6. WireProxyCli và SshCli copy-paste 5 tiện ích process (Should)

- **Vấn đề:** locate binary (`WireProxyProcessRunner.cs` ↔ `SshProcessRunner.cs`), `BuildPsi`/`BuildArgumentString`, chmod file tạm, stderr buffer, idiom Kill+Dispose ×5. Hình dạng khác nhau hợp lý (daemon + socket vs child-per-connection) nên cái dùng chung là helper, không phải base source.
- **Cách sửa:** `TqkLibrary.Proxy.Process` (hoặc internal + `InternalsVisibleTo`): `ExecutableLocator`, `ChildProcess` (Start, stderr tail giới hạn N dòng cuối, `Exited` không bắn khi Dispose, `KillAndDispose`, Job Object), `TempSecretFile` (tạo đúng quyền, xoá), `TcpListenerProbe`. `IChildProcess` là seam để test `WireGuardProxySource` không cần `wireproxy.exe`.
- **Ngày ghi:** 2026-09-08.

### E6.7. Relay hai chiều có ba bản với ngữ nghĩa half-close khác nhau (Should)

- **Vấn đề:** [StreamTransferHelper.cs](../src/TqkLibrary.Proxy/StreamHelpers/StreamTransferHelper.cs) (`WhenAll`, không đóng chiều kia), `Reverse/Client/StreamCopy.cs` (`WhenAny`, dispose cả hai), [ConnectSourceExtensions.cs](../../../src/ProxyDivert.Core/Outbounds/Extensions/ConnectSourceExtensions.cs) (app bọc thêm với chú thích "lib để boilerplate cho caller"). Liên quan C10.
- **Cách sửa:** một `StreamRelay` trong core Proxy với policy half-close rõ, extension `IConnectSource.RelayAsync(Stream, ...)` để app bỏ file này; Reverse dùng chung.
- **Ngày ghi:** 2026-09-08.

### E6.8. Nhóm nhỏ trùng lặp (Nice)

- **Phạm vi:** chỉ các gạch thuộc TqkLibrary.Proxy; các gạch còn lại của mục này nằm ở backlog app ProxyDivert (repo cha, `docs/Backlog-vi.md`, cùng tiêu đề).
- **Vấn đề:**
  - Bỏ ngoặc IPv6 `Trim('[', ']')` ở 7 chỗ và `host:port` qua `LastIndexOf(':')` ở 2 chỗ (`LocalProxySource.ConnectTunnel.cs`, `Socks5_DSTADDR.cs`, `OutboundUrl.cs`, `VpnProfileReader.cs`, `InTunnelResolver.cs`, `WireGuardConfigParser.cs`). Làm `EndPointParsing` trong core Proxy.
  - Credential từ `Uri.UserInfo` ba cách, độ đúng khác nhau (Http `Split(':')` không unescape): `HttpProxySource.cs`, `Socks5ProxySource.cs`, `Socks4ProxySource.cs`. Làm `ProxyUri.ParseCredential(Uri)`.
- **Vị trí:** xem từng gạch.
- **Ngày ghi:** 2026-09-08.

### E9.2. Seam test còn thiếu ở app và Proxy (Should)

- **Phạm vi:** chỉ các gạch thuộc TqkLibrary.Proxy; các gạch còn lại của mục này nằm ở backlog app ProxyDivert (repo cha, `docs/Backlog-vi.md`, cùng tiêu đề).
- **Vấn đề:**
  - Proxy lib: `TestProxy` = 6 test đánh internet thật, 0 test in-memory cho codec Socks4/5/HTTP; `TestProxy.Local` cần SSH/WG thật với mật khẩu hard-code (`OpenSshProxySourceTest.cs`; nên lấy từ env như `TESTPROXY_HTTPBIN`); Reverse 0 test dù chạy trên `Stream` (một duplex pipe + `StreamControlChannel` là đủ). E6.5 handshake static trên `Stream` mở đường test codec.
- **Vị trí:** xem từng gạch.
- **Ngày ghi:** 2026-09-08 (kiểm lại 2026-09-11).

## Đợt rà soát 2026-11-30

### [Cao] UDP ASSOCIATE bỏ qua bộ lọc đích `IsAcceptDomainAsync`

- Vấn đề: `IsAcceptDomainAsync` chỉ được gọi với `socks5_Request.Uri` của lệnh; với UDP ASSOCIATE đó là địa chỉ client tự khai, không phải đích. Sau đó pump gửi từng datagram tới bất kỳ `dgram.IPAddress`/`dgram.Domain` nào client yêu cầu mà không kiểm tra lại handler.
- Vị trí: `src/TqkLibrary.Proxy/ProxyServers/Socks5ProxyServer.cs:114`, `src/TqkLibrary.Proxy/ProxyServers/Socks5ProxyServer.cs:336`, `src/TqkLibrary.Proxy/ProxyServers/Socks5ProxyServer.cs:363`
- Vì sao: handler chặn domain/IP (vd mạng nội bộ) bị vượt hoàn toàn qua UDP; cần gọi handler cho từng đích (có cache) trước khi `egress.SendAsync`.
- Ngày ghi: 2026-11-30

### [Cao] Mật khẩu SSH ghi ra file tạm có quyền đọc mặc định trước khi `chmod`

- Vấn đề: `CreatePasswordFile` ghi mật khẩu dạng rõ vào `Path.GetTempPath()` bằng `File.WriteAllText` (quyền theo umask, thường 644 trên Linux, `/tmp` dùng chung), rồi mới gọi `chmod 600`; lỗi `chmod` bị nuốt bởi `catch { }` nên file có thể nằm nguyên ở 644. Process bị kill thì `Dispose` không chạy, file còn lại trên đĩa.
- Vị trí: `src/TqkLibrary.Proxy.SshCli/SshProcessRunner.cs:253`, `src/TqkLibrary.Proxy.SshCli/SshProcessRunner.cs:257`, `src/TqkLibrary.Proxy.SshCli/SshProcessRunner.cs:262`
- Vì sao: user khác trên máy đọc được mật khẩu. Nên tạo file với quyền 600 ngay từ đầu (`File.Create` + `UnixFileMode` trên .NET 7+, hoặc thư mục riêng 700), hoặc truyền mật khẩu qua pipe/stdin.
- Liên quan: D7 (mục Vừa SshCli), mục này bổ sung chi tiết quyền file.
- Ngày ghi: 2026-11-30

### [Cao] `HttpProxyServer` log toàn bộ header ở mức Information, gồm cả `Proxy-Authorization`

- Vấn đề: header client (có `Proxy-Authorization: Basic <base64 user:pass>`, `Cookie`, `Authorization`) và header gửi đi/nhận về được log nguyên văn bằng `LogInformation`.
- Vị trí: `src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs:63`, `src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs:164`, `src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs:187`
- Vì sao: credential proxy và session của người dùng lọt vào log production. Cần che header nhạy cảm và hạ xuống Debug/Trace.
- Ngày ghi: 2026-11-30

### [Vừa] Phản hồi 403/503/407 keep-alive không có `Content-Length`

- Vấn đề: `_WriteResponse` chỉ thêm `Content-Length` khi có body, nhưng vẫn gửi `Proxy-Connection: keep-alive`. Theo RFC 7230 response không có độ dài thì client đọc body tới khi đóng kết nối, nên client treo chờ trên kết nối đang được giữ mở.
- Vị trí: `src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs:261`, `src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs:297`
- Vì sao: luôn gửi `Content-Length: 0` khi không có body.
- Ngày ghi: 2026-11-30

### [Vừa] Basic auth từ chối mật khẩu chứa dấu `:`

- Vấn đề: `parameter.Split(':')` rồi đòi đúng 2 phần; RFC 7617 chỉ tách ở dấu `:` đầu tiên, mật khẩu được phép chứa `:`.
- Vị trí: `src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs:75`
- Vì sao: dùng `Split(new[] { ':' }, 2)`. Ngoài ra `Proxy-Authenticate: Basic Scheme='Data'` ở dòng 257 không đúng cú pháp (`Basic realm="..."`).
- Ngày ghi: 2026-11-30

### [Vừa] Body request dạng `Transfer-Encoding: chunked` từ client không được chuyển tiếp

- Vấn đề: `_HttpTransfer` chỉ chuyển `ContentLength` byte body; request chunked có `ContentLength` = 0 nên body nằm lại trong stream client, bị hiểu là request kế tiếp, còn upstream chờ body mãi.
- Vị trí: `src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs:177`
- Vì sao: dùng lại `TransferChunkedAsync` (đã có cho response) cho request chunked.
- Ngày ghi: 2026-11-30

### [Vừa] SOCKS5 BIND không dispose stream đích

- Vấn đề: `target_stream` từ `GetStreamAsync` không nằm trong `using` (phần thiếu reply thứ hai đã có ở D6).
- Vị trí: `src/TqkLibrary.Proxy/ProxyServers/Socks5ProxyServer.cs:447`, `src/TqkLibrary.Proxy/ProxyServers/Socks5ProxyServer.cs:449`
- Vì sao: stream đích rò nếu `IBindSource.Dispose` không tự đóng nó.
- Ngày ghi: 2026-11-30

### [Vừa] `ProxyServer.Dispose` gọi lại sẽ ném, finalizer chạm object managed

- Vấn đề: `_ShutdownCurrentConnection(false)` dispose CTS mà không thay mới; lần `Dispose` thứ hai gọi `Cancel()` trên CTS đã dispose và ném `ObjectDisposedException`, connection đang chạy đọc `_CancellationToken` cũng ném. Finalizer `~ProxyServer` gọi `StopListen`/`Cancel` trên object managed từ finalizer thread.
- Vị trí: `src/TqkLibrary.Proxy/ProxyServer.cs:109`, `src/TqkLibrary.Proxy/ProxyServer.cs:118`, `src/TqkLibrary.Proxy/ProxyServer.cs:154`
- Vì sao: thêm cờ `_disposed`, bỏ finalizer (không có tài nguyên unmanaged trực tiếp).
- Ngày ghi: 2026-11-30

### [Thấp] Setter `ReceiveTimeout`/`SendTimeout` kiểm tra giá trị cũ thay vì `value`

- Vấn đề: điều kiện `if (_ReceiveTimeout < 0)` / `if (_SendTimeout < 0)` xét field cũ nên giá trị âm vẫn được nhận; exception dùng `IndexOutOfRangeException` thay vì `ArgumentOutOfRangeException`.
- Vị trí: `src/TqkLibrary.Proxy/ProxyServer.cs:53`, `src/TqkLibrary.Proxy/ProxyServer.cs:64`
- Vì sao: validate sai, lỗi chỉ lộ khi gán vào `TcpClient`.
- Ngày ghi: 2026-11-30

### [Thấp] Vòng accept quay liên tục khi lỗi lặp lại

- Vấn đề: `catch (Exception)` trong `_MainLoopListen` chỉ log rồi lặp ngay; lỗi bền (vd hết file descriptor) làm vòng lặp chiếm CPU và ngập log Critical.
- Vị trí: `src/TqkLibrary.Proxy/ProxyServer.cs:189`
- Vì sao: thêm delay ngắn/backoff sau lỗi.
- Ngày ghi: 2026-11-30

### [Thấp] `ProxyCredential` không chấp nhận mật khẩu rỗng, SOCKS5 user/pass rỗng làm rớt kết nối

- Vấn đề: constructor ném `ArgumentNullException` khi password rỗng/khoảng trắng; ở luồng RFC 1929 điều này xảy ra trước khi gửi status, client nhận kết nối bị cắt thay vì reply 0x01.
- Vị trí: `src/TqkLibrary.Proxy/Authentications/ProxyCredential.cs:10`, `src/TqkLibrary.Proxy/ProxyServers/Socks5ProxyServer.cs:98`
- Vì sao: để handler quyết định chấp nhận hay không, và luôn trả status đúng giao thức.
- Ngày ghi: 2026-11-30

## Đợt rà sâu 2026-11-30

### [Cao] File config WireGuard (có `PrivateKey`) trên Linux/macOS tạo với quyền umask rồi mới `chmod`

- Vấn đề: chú thích nói "elsewhere the file is created with 0600 and only then filled in", nhưng code dùng `new FileStream(path, FileMode.CreateNew, ...)` (quyền theo umask, thường 0644 trong `/tmp` dùng chung), ghi xong `PrivateKey` rồi mới chạy `chmod 600 {path}`; path không được quote (TMPDIR có dấu cách làm `chmod` hỏng) và mọi lỗi `chmod` bị `catch { }` nuốt, nên file có thể ở lại 0644 suốt đời runner.
- Vị trí: `src/TqkLibrary.Proxy.Vpn.WireProxyCli/WireProxyProcessRunner.cs:525`, `src/TqkLibrary.Proxy.Vpn.WireProxyCli/WireProxyProcessRunner.cs:532`
- Vì sao: user khác trên máy đọc được private key WireGuard (cùng loại với mục mật khẩu SSH ở đợt trước nhưng là file khác). Sửa: .NET 7+ dùng `FileStreamOptions.UnixCreateMode = UserRead|UserWrite`, hoặc tạo thư mục riêng 0700 trước khi ghi; dùng `ArgumentList` cho `chmod` và ném lỗi nếu không hạ được quyền.
- Ngày ghi: 2026-11-30

### [Vừa] Half-close về phía client là no-op vì stream client luôn là `PreReadStream`, tunnel treo khi đích đóng trước

- Vấn đề: `ProxyServer` luôn bọc stream client trong `PreReadStream` rồi đưa vào các server; `StreamTransferHelper.HalfClose` chỉ biết `NetworkStream` hoặc `IHalfClosableStream`, mà `PreReadStream` không phải cả hai, và không server nào gọi `ShutdownSendWith`. Khi đích gửi FIN (vd response close-delimited, server đóng sau `close_notify`), chiều đích→client kết thúc nhưng client không nhận FIN, chiều client→đích vẫn chờ đọc, tunnel và slot treo tới khi client tự đóng.
- Vị trí: `src/TqkLibrary.Proxy/ProxyServer.cs:219`, `src/TqkLibrary.Proxy/StreamHelpers/StreamTransferHelper.cs:146`, `src/TqkLibrary.Proxy/StreamHelpers/StreamTransferHelper.cs:156`
- Vì sao: nguyên nhân cụ thể của một phần E6.7. Sửa: cho `PreReadStream` cài `IHalfClosableStream` (chuyển xuống base stream, cuối cùng là `Socket.Shutdown(Send)`), hoặc server truyền `ShutdownSendWith` với socket của `TcpClient`.
- Ngày ghi: 2026-11-30

### [Vừa] Bộ lọc loopback mặc định của `BaseProxyServerHandler` vượt được dễ dàng

- Vấn đề: chỉ chặn `localhost`, chuỗi bắt đầu bằng `127.0.0.1` và `[::1]`. Lọt qua: `127.0.0.2`..`127.255.255.255`, `0.0.0.0` (nối tới máy local), `[::ffff:127.0.0.1]`, `localhost.`, mọi tên miền trỏ về 127.x (vd `localtest.me`); SOCKS4a còn resolve tên rồi nối tới IP mà không lọc lại IP.
- Vị trí: `src/TqkLibrary.Proxy/Handlers/BaseProxyServerHandler.cs:47`, `src/TqkLibrary.Proxy/Handlers/BaseProxyServerHandler.cs:54`, `src/TqkLibrary.Proxy/ProxyServers/Socks4ProxyServer.cs:121`
- Vì sao: người dùng tin handler mặc định chặn truy cập dịch vụ nội bộ của máy proxy. Sửa: parse `IPAddress`, dùng `IPAddress.IsLoopback` (sau `MapToIPv4` nếu là mapped) và chặn `Any`; với tên miền thì kiểm sau khi resolve, hoặc ghi rõ trong doc là không chặn.
- Ngày ghi: 2026-11-30

### [Vừa] `ProxyCredential.Equals` so sánh bằng hash code của chuỗi `"{UserName}|{Password}"`

- Vấn đề: `Equals` trả `GetHashCode() == other.GetHashCode()`, nên (a) user `a` + pass `b|c` bằng user `a|b` + pass `c` (chuỗi ghép trùng), (b) hai credential khác nhau trùng hash 32 bit cũng bằng nhau.
- Vị trí: `src/TqkLibrary.Proxy/Authentications/ProxyCredential.cs:25`, `src/TqkLibrary.Proxy/Authentications/ProxyCredential.cs:37`
- Vì sao: handler của người dùng so credential bằng `Equals` sẽ chấp nhận sai mật khẩu. Sửa: so `UserName` và `Password` từng trường (Ordinal, password so constant-time); `GetHashCode` dùng `HashCode.Combine`.
- Ngày ghi: 2026-11-30

### [Vừa] Trả 403 nhưng không đọc bỏ body request, body bị hiểu là request kế tiếp

- Vấn đề: nhánh `IsAcceptDomainAsync == false` ghi 403 rồi lặp tiếp nếu keep-alive, nhưng không đọc `ContentLength` byte body như nhánh 407; body của POST/PUT bị đọc như dòng request mới (lỗi parse, hoặc request do body tự soạn được xử lý như request thật).
- Vị trí: `src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs:119`
- Vì sao: lệch khung message trên kết nối keep-alive. Sửa: đọc bỏ body (hoặc đóng kết nối) trước khi gửi 403.
- Ngày ghi: 2026-11-30

### [Vừa] Một lỗi nhận datagram ở egress làm sập cả phiên UDP ASSOCIATE

- Vấn đề: `_UdpTargetToClientPumpAsync` `return` ở mọi exception của `egress.ReceiveAsync`, và `WhenAny` đóng luôn phiên. Lỗi xảy ra trong dùng bình thường: (1) `LocalProxySource.UdpTunnel` trên Windows nhận ICMP port unreachable thì lần `ReceiveAsync` sau ném `SocketException` ConnectionReset (không tắt `SIO_UDP_CONNRESET`); (2) `Socks5ProxySource.UdpTunnel.ReceiveAsync` gọi `Socks5_UdpDatagram.Parse` không bắt, một datagram dị dạng/FRAG≠0 từ relay ném ra ngoài.
- Vị trí: `src/TqkLibrary.Proxy/ProxyServers/Socks5ProxyServer.cs:389`, `src/TqkLibrary.Proxy/ProxySources/LocalProxySource.UdpTunnel.cs:74`, `src/TqkLibrary.Proxy/ProxySources/Socks5ProxySource.UdpTunnel.cs:105`
- Vì sao: gửi một gói tới cổng UDP đóng (thường gặp với DNS/QUIC) là mất toàn bộ association. Sửa: `IOControl(-1744830452, new byte[4], null)` trên Windows cho socket UDP; bỏ qua (log) datagram hỏng và `SocketException` ConnectionReset rồi lặp tiếp.
- Ngày ghi: 2026-11-30

### [Vừa] `ReverseConnectSource.ConnectAsync` chờ data channel vô hạn

- Vấn đề: sau khi gửi `OpenConnect`, `await pending.DataStreamTcs.Task` không có timeout; token truyền vào từ server SOCKS/HTTP là token sống cả đời `ProxyServer`. Client reverse không trả lời (bản cũ, handler treo, data channel bị firewall chặn) thì kết nối của người dùng treo mãi và pending không được dọn. `ReverseUdpAssociateSource.GetStreamAsync` cũng vậy.
- Vị trí: `src/TqkLibrary.Proxy.Reverse/Server/ReverseConnectSource.cs:23`, `src/TqkLibrary.Proxy.Reverse/Server/ReverseUdpAssociateSource.cs:79`
- Vì sao: rò kết nối/slot không giới hạn. Sửa: thêm `ReverseServerOptions.OpenTunnelTimeout`, link vào token trong `CreatePending`.
- Ngày ghi: 2026-11-30

### [Thấp] Reverse client: BIND rò socket `inbound` khi mở data channel thất bại, `accept` không timeout

- Vấn đề: nếu `OpenDataChannelAsync` hoặc gửi `BindAccepted` ném, nhánh `catch` chỉ gửi `TunnelError`, `inbound` không được dispose; `accept(ct)` dùng token cả phiên nên listener chờ vô hạn khi không ai nối tới (khác mục rò listener khi gửi `BindReady` lỗi đã có ở D7).
- Vị trí: `src/TqkLibrary.Proxy.Reverse/Client/ReverseClient.cs:191`, `src/TqkLibrary.Proxy.Reverse/Client/ReverseClient.cs:199`
- Vì sao: rò socket. Sửa: giữ `inbound`/`data` ngoài `try` và dispose trong `catch`; thêm timeout cho accept.
- Ngày ghi: 2026-11-30

### [Thấp] Username/password SOCKS5 mã hoá ASCII, lệch với HTTP Basic (UTF-8)

- Vấn đề: `Socks5_UsernamePassword` dùng `Encoding.ASCII` cả khi đọc lẫn ghi; ký tự ngoài ASCII thành `?`, nên client gửi sai mật khẩu tới upstream và server so sai, trong khi `HttpProxyServer` giải Basic bằng UTF-8. Kiểm độ dài cũng tính trên byte ASCII.
- Vị trí: `src/TqkLibrary.Proxy/Helpers/Socks5_UsernamePassword.cs:16`, `src/TqkLibrary.Proxy/Helpers/Socks5_UsernamePassword.cs:40`
- Vì sao: credential có dấu không dùng được qua SOCKS5. Sửa: dùng UTF-8 (thông lệ curl/Chrome), kiểm độ dài theo byte UTF-8.
- Ngày ghi: 2026-11-30

### [Thấp] SshCli: `User`/`Host` bắt đầu bằng `-` bị ssh hiểu là option

- Vấn đề: đích ssh được thêm dạng `{User}@{Host}` mà không có `--` và không kiểm ký tự đầu; `User = "-oProxyCommand=..."` thành option `-o` của ssh, chạy lệnh tuỳ ý.
- Vị trí: `src/TqkLibrary.Proxy.SshCli/SshProcessRunner.cs:66`, `src/TqkLibrary.Proxy.SshCli/SshProcessRunner.cs:81`
- Vì sao: nguy hiểm khi cấu hình SSH đến từ nguồn không tin cậy (profile nhập vào). Sửa: từ chối `User`/`Host` bắt đầu bằng `-` hoặc chứa khoảng trắng/ký tự điều khiển, thêm `--` trước đích.
- Ngày ghi: 2026-11-30

### [Thấp] Header `Host` tự sinh khi request không có `Host` bỏ mất port

- Vấn đề: `Host: {Uri.Host}` không kèm port khác mặc định, nên origin chạy cổng không chuẩn nhận sai `Host` (vhost sai).
- Vị trí: `src/TqkLibrary.Proxy/ProxyServers/HttpProxyServer.cs:155`
- Vì sao: chỉ chạm request HTTP/1.0 không có `Host`. Sửa: dùng `Uri.Authority`.
- Ngày ghi: 2026-11-30

### [Thấp] `GetFreeTcpPort` của WireProxy lấy port rồi nhả, race với tiến trình khác

- Vấn đề: mở `TcpListener` port 0, đọc port, `Stop()` rồi mới đưa port cho wireproxy; giữa hai bước tiến trình khác (hoặc runner khác chạy song song) có thể chiếm port, wireproxy bind lỗi hoặc app nối nhầm vào listener khác trên loopback.
- Vị trí: `src/TqkLibrary.Proxy.Vpn.WireProxyCli/WireProxyProcessRunner.cs:220`, `src/TqkLibrary.Proxy.Vpn.WireProxyCli/WireProxyProcessRunner.cs:565`
- Vì sao: lỗi khởi động ngắt quãng. Sửa: thử lại khi wireproxy báo bind lỗi; luôn bật Socks5 user/pass ngẫu nhiên để không dùng nhầm listener lạ.
- Ngày ghi: 2026-11-30

### [Thấp] `LocalProxySource.BindTunnel.GetStreamAsync` bỏ qua `cancellationToken`

- Vấn đề: chỉ chờ theo `BindListenTimeout`; huỷ kết nối hoặc dừng server không làm `GetStreamAsync` trả về sớm.
- Vị trí: `src/TqkLibrary.Proxy/ProxySources/LocalProxySource.BindTunnel.cs:56`
- Vì sao: shutdown chậm tới hết `BindListenTimeout`. Sửa: `CreateLinkedTokenSource(cancellationToken)` rồi `CancelAfter(BindListenTimeout)`.
- Ngày ghi: 2026-11-30
