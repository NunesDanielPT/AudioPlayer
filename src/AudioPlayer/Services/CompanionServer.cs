using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AudioPlayer.Core;

namespace AudioPlayer.Services;

/// <summary>
/// Controlo externo para o Bitfocus Companion (ou qualquer outro):
///  • OSC (UDP)  — /audioplayer/play, /pause, /stop, /next, /prev, /fade, /automix [0|1], /normalize [0|1],
///                 /volume [0..1], /track [nº], /playlist [nº], /seek [s]
///  • HTTP (TCP) — GET/POST /api/play ... /api/status (JSON com faixa, tempo restante, estado) para feedbacks/variáveis.
/// </summary>
public sealed class CompanionServer : IDisposable
{
    private UdpClient? _udp;
    private TcpListener? _tcp;
    private CancellationTokenSource? _cts;

    /// <summary>Executa um comando (nome, argumento opcional). Chamado fora da thread da UI.</summary>
    public Func<string, string?, string>? Handler { get; set; }
    /// <summary>Devolve o estado atual em JSON.</summary>
    public Func<string>? Status { get; set; }

    public static readonly string[] Commands =
        { "play", "pause", "toggle", "stop", "next", "prev", "fade", "automix", "normalize", "volume", "track", "playlist", "seek", "stackmode", "jam", "jamstop", "status" };

    public void Start(int oscPort, int httpPort)
    {
        Stop();
        _cts = new CancellationTokenSource();
        try
        {
            _udp = new UdpClient(new IPEndPoint(IPAddress.Any, oscPort));
            _ = Task.Run(() => OscLoop(_udp, _cts.Token));
            Log.Info($"OSC a escutar em UDP {oscPort}");
        }
        catch (Exception ex) { Log.Error("OSC start", ex); }
        try
        {
            _tcp = new TcpListener(IPAddress.Any, httpPort);
            _tcp.Start();
            _ = Task.Run(() => HttpLoop(_tcp, _cts.Token));
            Log.Info($"HTTP a escutar em TCP {httpPort}");
        }
        catch (Exception ex) { Log.Error("HTTP start", ex); }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _udp?.Close(); } catch { }
        try { _tcp?.Stop(); } catch { }
        _udp = null; _tcp = null;
    }

    // ---------------- OSC ----------------
    private async Task OscLoop(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var r = await udp.ReceiveAsync(ct);
                if (TryParseOsc(r.Buffer, out var addr, out var arg))
                {
                    var parts = addr.Trim('/').Split('/');
                    var cmd = parts.Length >= 2 && parts[0].Equals("audioplayer", StringComparison.OrdinalIgnoreCase) ? parts[1] : parts[^1];
                    Handler?.Invoke(cmd.ToLowerInvariant(), arg);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex) { Log.Error("OSC", ex); }
        }
    }

    /// <summary>Lê um endereço OSC e o primeiro argumento (i, f, s, T, F).</summary>
    public static bool TryParseOsc(byte[] b, out string address, out string? arg)
    {
        address = ""; arg = null;
        int i = 0;
        address = ReadString(b, ref i);
        if (!address.StartsWith('/')) return false;
        if (i >= b.Length) return true;
        var tags = ReadString(b, ref i);
        if (tags.Length < 2 || tags[0] != ',') return true;
        switch (tags[1])
        {
            case 'i' when i + 4 <= b.Length:
                arg = BitConverterBE.Int(b, i).ToString(CultureInfo.InvariantCulture); break;
            case 'f' when i + 4 <= b.Length:
                arg = BitConverterBE.Float(b, i).ToString(CultureInfo.InvariantCulture); break;
            case 's':
                arg = ReadString(b, ref i); break;
            case 'T': arg = "1"; break;
            case 'F': arg = "0"; break;
        }
        return true;
    }

    private static string ReadString(byte[] b, ref int i)
    {
        int start = i;
        while (i < b.Length && b[i] != 0) i++;
        var s = Encoding.UTF8.GetString(b, start, i - start);
        i++;                          // terminador
        while (i % 4 != 0) i++;       // alinhamento a 4 bytes
        return s;
    }

    private static class BitConverterBE
    {
        public static int Int(byte[] b, int i) => (b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3];
        public static float Float(byte[] b, int i) => BitConverter.Int32BitsToSingle(Int(b, i));
    }

    // ---------------- HTTP ----------------
    private async Task HttpLoop(TcpListener l, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var c = await l.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleHttp(c));
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { break; }
            catch (Exception ex) { Log.Error("HTTP accept", ex); }
        }
    }

    private async Task HandleHttp(TcpClient c)
    {
        using (c)
        {
            try
            {
                c.ReceiveTimeout = 3000;
                var s = c.GetStream();
                var buf = new byte[4096];
                int n = await s.ReadAsync(buf);
                var req = Encoding.ASCII.GetString(buf, 0, n);
                var first = req.Split("\r\n")[0].Split(' ');
                string path = first.Length > 1 ? Uri.UnescapeDataString(first[1]) : "/";
                string? arg = null;
                int q = path.IndexOf('?');
                if (q >= 0)
                {
                    foreach (var kv in path[(q + 1)..].Split('&'))
                    {
                        var p = kv.Split('=', 2);
                        if (p.Length == 2 && (p[0] == "value" || p[0] == "v")) arg = p[1];
                    }
                    path = path[..q];
                }
                var seg = path.Trim('/').Split('/');
                string body, type = "application/json";
                int code = 200;
                if (seg.Length >= 2 && seg[0] == "api")
                {
                    string cmd = seg[1].ToLowerInvariant();
                    if (seg.Length >= 3) arg ??= seg[2];
                    body = cmd == "status" ? (Status?.Invoke() ?? "{}") : (Handler?.Invoke(cmd, arg) ?? "{\"ok\":false}");
                }
                else
                {
                    type = "text/html; charset=utf-8";
                    body = "<h2>AUDIOPLAYER</h2><p>API: /api/" + string.Join(", /api/", Commands) + "</p>";
                }
                var bytes = Encoding.UTF8.GetBytes(body);
                var head = $"HTTP/1.1 {code} OK\r\nContent-Type: {type}\r\nAccess-Control-Allow-Origin: *\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
                await s.WriteAsync(Encoding.ASCII.GetBytes(head));
                await s.WriteAsync(bytes);
            }
            catch (Exception ex) { Log.Error("HTTP", ex); }
        }
    }

    public void Dispose() => Stop();
}
