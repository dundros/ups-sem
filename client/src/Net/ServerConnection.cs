using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace Lode.Net;

public enum ConnState { Idle, Connecting, Online, Reconnecting, Lost }

/// <summary>
/// Spojení se serverem. Veškerá práce se sítí běží na vláknech z thread poolu, takže
/// UI se nikdy nezasekne. Po výpadku se spojení obnovuje automaticky (HELLO se stejnou
/// přezdívkou); po dlouhodobém výpadku (LongOutageMs) se vzdá a ohlásí stav Lost.
/// </summary>
public sealed class ServerConnection
{
    public const int PingIntervalMs = 5000;   // PING jen když se déle nic neodeslalo
    public const int DeadAfterMs    = 12000;  // bez jakýchkoliv dat od serveru = spojení je mrtvé
    public const int LongOutageMs   = 60000;  // po této době už nepokračujeme
    public const int RetryDelayMs   = 1500;
    public const int ConnectTimeoutMs = 3000;

    /// <summary>Zpráva od serveru (volá se z vlákna na pozadí!).</summary>
    public event Action<Message>? MessageReceived;
    /// <summary>Změna stavu spojení (volá se z vlákna na pozadí!).</summary>
    public event Action<ConnState, string>? StateChanged;

    private readonly object _lock = new();
    private Channel<byte[]>? _outbox;
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _sessionCts;   // aktuální relace (pro Abort)
    private volatile string? _abortReason;

    private sealed class Session
    {
        public long LastRx;
        public long LastTx;
        public volatile bool GotHello;
    }

    private sealed record SessionResult(string? Error, bool Retryable);

    /// <summary>Spustí připojování (neblokuje).</summary>
    public void Start(string host, int port, string nick)
    {
        Stop();
        _abortReason = null;
        var cts = new CancellationTokenSource();
        _cts = cts;
        CancellationToken ct = cts.Token;
        _ = Task.Run(() => RunAsync(host, port, nick, ct));
    }

    /// <summary>Korektní odpojení (pošle BYE a ukončí vlákna).</summary>
    public void Stop()
    {
        CancellationTokenSource? cts = _cts;
        _cts = null;
        if (cts == null)
            return;
        Send("BYE");
        cts.CancelAfter(300);          // nechá odejít BYE
    }

    /// <summary>
    /// Okamžitě ukončí aktuální spojení kvůli porušení protokolu serverem. Znovu se nepřipojuje:
    /// stav přejde do Lost s textem důvodu (volá se z UI vlákna).
    /// </summary>
    public void Abort(string reason)
    {
        lock (_lock)
        {
            if (_sessionCts == null)
                return;
            _abortReason = reason;
            _sessionCts.Cancel();
        }
    }

    /// <summary>Zařadí zprávu k odeslání. Vrací false, pokud není aktivní spojení.</summary>
    public bool Send(string cmd, params object[] args)
    {
        byte[] data = Encoding.ASCII.GetBytes(Protocol.Build(cmd, args) + "\n");
        lock (_lock)
        {
            return _outbox != null && _outbox.Writer.TryWrite(data);
        }
    }

    private void SetState(ConnState s, string info)
    {
        StateChanged?.Invoke(s, info);
    }

    private async Task RunAsync(string host, int port, string nick, CancellationToken ct)
    {
        bool everOnline = false;
        DateTime? outageSince = null;
        SetState(ConnState.Connecting, Txt.Connecting(host, port));

        while (!ct.IsCancellationRequested)
        {
            SessionResult res;
            try
            {
                using var tcp = new TcpClient { NoDelay = true };
                using (var cc = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cc.CancelAfter(ConnectTimeoutMs);
                    await tcp.ConnectAsync(host, port, cc.Token);
                }
                res = await RunSessionAsync(tcp, nick, everOnline, () =>
                {
                    everOnline = true;
                    outageSince = null;
                    SetState(ConnState.Online, "Připojeno");
                }, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                res = new SessionResult(null, true);      // nepodařilo se připojit
            }
            catch (Exception)
            {
                break;                                     // zrušeno uživatelem
            }

            if (ct.IsCancellationRequested)
                break;
            // chyba, se kterou nemá smysl zkoušet dál (špatná přezdívka, smetí od serveru)
            if (res.Error != null && !res.Retryable)
            {
                SetState(ConnState.Lost, res.Error);
                return;
            }
            if (!everOnline)
            {
                SetState(ConnState.Lost, res.Error ?? Txt.ConnectFailed(host, port));
                return;
            }

            // od prvního výpadku se počítá minuta do vzdání
            outageSince ??= DateTime.UtcNow;
            double outageMs = (DateTime.UtcNow - outageSince.Value).TotalMilliseconds;
            if (outageMs > LongOutageMs)
            {
                SetState(ConnState.Lost, Txt.LongOutage);
                return;
            }
            SetState(ConnState.Reconnecting,
                $"Spojení ztraceno, připojuji znovu ... ({(int)(outageMs / 1000)} s)");
            try { await Task.Delay(RetryDelayMs, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task<SessionResult> RunSessionAsync(TcpClient tcp, string nick, bool reconnecting,
                                                      Action onOnline, CancellationToken ct)
    {
        NetworkStream stream = tcp.GetStream();
        var outbox = Channel.CreateUnbounded<byte[]>();
        lock (_lock) { _outbox = outbox; }

        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        CancellationToken st = sessionCts.Token;
        var s = new Session { LastRx = Environment.TickCount64, LastTx = Environment.TickCount64 };
        _abortReason = null;
        lock (_lock) { _sessionCts = sessionCts; }

        outbox.Writer.TryWrite(Encoding.ASCII.GetBytes(Protocol.Build("HELLO", nick) + "\n"));

        // Zapisovač: odesílá frontu zpráv, UI vlákno nikdy neblokuje.
        Task writer = Task.Run(async () =>
        {
            try
            {
                await foreach (byte[] b in outbox.Reader.ReadAllAsync(st))
                {
                    await stream.WriteAsync(b, 0, b.Length, st);
                    Interlocked.Exchange(ref s.LastTx, Environment.TickCount64);
                }
            }
            catch (Exception) { }
            finally { sessionCts.Cancel(); }
        });

        // Hlídač: detekce mrtvého spojení a odesílání PING při nečinnosti.
        Task watchdog = Task.Run(async () =>
        {
            try
            {
                while (!st.IsCancellationRequested)
                {
                    await Task.Delay(1000, st);
                    long now = Environment.TickCount64;
                    if (now - Interlocked.Read(ref s.LastRx) > DeadAfterMs)
                    {
                        try { tcp.Close(); } catch (Exception) { }
                        break;
                    }
                    if (s.GotHello && now - Interlocked.Read(ref s.LastTx) > PingIntervalMs)
                        outbox.Writer.TryWrite(Encoding.ASCII.GetBytes(Protocol.Build("PING") + "\n"));
                }
            }
            catch (Exception) { }
        });

        string? error = null;
        string? protocolError = null;      // server porušil protokol: spojení ukončíme a znovu se nepřipojujeme
        bool retryable = false;
        try
        {
            var buf = new byte[4096];
            var line = new byte[Protocol.MaxLine];
            int len = 0, invalid = 0;
            bool stop = false;
            bool lastWasErr = false;          // poslední zpráva byla ERR: zavření spojení pak znamená vyhození
            while (!stop)
            {
                // čtu po blocích a řádky skládám sám, TCP hranice zpráv nezachovává
                int n = await stream.ReadAsync(buf, 0, buf.Length, st);
                if (n == 0)
                {
                    if (lastWasErr && s.GotHello)
                    {
                        ClientLog.Warn("server zavřel spojení hned po ERR, odpojuji");
                        protocolError = Txt.ServerKicked;
                    }
                    break;                                   // server zavřel spojení
                }
                Interlocked.Exchange(ref s.LastRx, Environment.TickCount64);

                for (int i = 0; i < n && !stop; i++)
                {
                    byte b = buf[i];
                    if (b != (byte)'\n')
                    {
                        if (len >= Protocol.MaxLine)
                        {
                            ClientLog.Warn("server poslal příliš dlouhý řádek, odpojuji");
                            protocolError = Txt.ServerGarbage;
                            stop = true;
                            break;
                        }
                        line[len++] = b;
                        continue;
                    }

                    string text = Encoding.ASCII.GetString(line, 0, len);
                    len = 0;
                    Message? msg = Protocol.Parse(text);
                    if (msg == null || !Protocol.ValidServerMessage(msg))
                    {
                        ClientLog.Warn($"nevalidní zpráva od serveru, počítadlo {invalid + 1}/3: {text}");
                        // před přihlášením (HELLO_OK) odpojíme hned: nejde o server hry Lodě
                        if (!s.GotHello || ++invalid >= 3)
                        {
                            protocolError = Txt.ServerGarbage;
                            stop = true;
                            break;
                        }
                        continue;
                    }

                    if (!s.GotHello)
                    {
                        if (msg.Cmd == "HELLO_OK")
                        {
                            s.GotHello = true;
                            onOnline();
                        }
                        else if (msg.Cmd == "ERR")
                        {
                            (error, retryable) = DescribeLoginError(msg, reconnecting);
                            stop = true;
                            break;
                        }
                        else
                        {
                            // před HELLO_OK server nesmí poslat nic jiného než ERR
                            if (++invalid >= 3)
                            {
                                protocolError = Txt.ServerGarbage;
                                stop = true;
                                break;
                            }
                            continue;
                        }
                    }
                    if (msg.Cmd == "ERR" && msg.Args.Length >= 2 && msg.Args[1] == "TOO_MANY_ERRORS")
                    {
                        // server nás odpojuje: nemá smysl se znovu připojovat
                        ClientLog.Warn("server hlásí TOO_MANY_ERRORS, odpojuji");
                        protocolError = Txt.ServerKicked;
                        stop = true;
                        break;
                    }
                    lastWasErr = msg.Cmd == "ERR";
                    MessageReceived?.Invoke(msg);
                }
            }
        }
        catch (Exception) { /* ztráta spojení nebo zrušení */ }
        finally
        {
            sessionCts.Cancel();
            lock (_lock)
            {
                if (ReferenceEquals(_outbox, outbox)) _outbox = null;
                if (ReferenceEquals(_sessionCts, sessionCts)) _sessionCts = null;
            }
            outbox.Writer.TryComplete();
            try { tcp.Close(); } catch (Exception) { }
            await Task.WhenAll(writer, watchdog);
        }
        string? fatal = protocolError ?? _abortReason;
        if (fatal != null)
            return new SessionResult(fatal, false);
        return new SessionResult(error, retryable);
    }

    /// <summary>Chyba při přihlášení: NICK_TAKEN / SERVER_FULL při obnově spojení zkusíme znovu.</summary>
    private static (string, bool) DescribeLoginError(Message msg, bool reconnecting)
    {
        string name = msg.Args.Length >= 2 ? msg.Args[1] : "?";
        return name switch
        {
            "NICK_TAKEN"   => (Txt.LoginNickTaken, reconnecting),
            "NICK_INVALID" => (Txt.LoginNickInvalid, false),
            "SERVER_FULL"  => (Txt.LoginServerFull, reconnecting),
            _              => (Txt.LoginRejected(name), false),
        };
    }
}
