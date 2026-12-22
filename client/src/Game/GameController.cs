using Lode.Net;

namespace Lode.Game;

public enum Screen { Connect, Lobby, Room }
public enum RoomPhase { Waiting, Placing, Playing }
public sealed record RoomInfo(int Id, int Players, char Phase);
public enum NoticeKind { Info, Success, Warning, Error }

/// <summary>Jediné místo pro hlášky uživateli: chyby, výsledky akcí a události ve hře.</summary>
public sealed record Notice(NoticeKind Kind, string Text, string? Title = null);

public enum ConnectField { Host, Port, Nick }
public sealed record ConnectError(ConnectField Field, string Text);

/// <summary>
/// Stav klienta a logika hry (bez závislosti na GUI). Zprávy ze sítě se přepošlou na UI vlákno
/// (parametr 'post'), takže se se stavem pracuje vždy z jednoho vlákna.
///
/// Znaky na deskách:  '.' neznámé/voda  'S' moje loď  'X' zásah  '#' potopená loď  'o' minutí
/// </summary>
public sealed class GameController
{
    public const int N = Fleet.Size;

    private readonly ServerConnection _conn = new();
    private readonly Action<Action> _post;
    private readonly Random _rnd = new();
    private bool _createPending;
    private int _badMsgs;         // nevalidní zprávy od serveru (po MaxBadMsgs se spojení ukončí)
    private const int MaxBadMsgs = 3;
    private bool _detached;      // true po ručním odpojení: události ze starého spojení se ignorují

    /// <summary>Vyvoláno vždy na UI vlákně při jakékoliv změně stavu.</summary>
    public event Action? Changed;

    // --- stav spojení a obrazovky ---
    public Screen Screen { get; private set; } = Screen.Connect;
    public ConnState ConnState { get; private set; } = ConnState.Idle;
    public string ConnInfo { get; private set; } = "";
    /// <summary>Okamžik, kdy začal výpadek serveru (null = server je dostupný). Slouží k živému počítadlu v UI.</summary>
    public DateTime? OutageSince { get; private set; }
    public string Nick { get; private set; } = "";
    /// <summary>Aktuální hláška pro uživatele (null = žádná). Zobrazuje se vždy na stejném místě v okně.</summary>
    public Notice? CurrentNotice { get; private set; }
    public List<RoomInfo> Rooms { get; } = new();

    // --- stav místnosti / hry ---
    public int RoomId { get; private set; }
    public string? Opp { get; private set; }
    public bool OppConnected { get; private set; } = true;
    public bool OppReady { get; private set; }
    public RoomPhase Phase { get; private set; }
    public bool Placed { get; private set; }
    public string? TurnNick { get; private set; }
    public bool PendingFire { get; private set; }
    public Dir DraftDir { get; private set; } = Dir.H;
    public List<ShipPlacement> Draft { get; } = new();
    private char[] _own = NewBoard();
    public char[] Enemy { get; private set; } = NewBoard();

    public bool MyTurn => Phase == RoomPhase.Playing && TurnNick == Nick;
    public bool CanFire => MyTurn && !PendingFire && OppConnected;

    public GameController(Action<Action> post)
    {
        _post = post;
        ClientLog.Info("klient spuštěn, log: " + ClientLog.Path);
        _conn.StateChanged += (s, info) => _post(() => OnConnState(s, info));
        _conn.MessageReceived += m => _post(() => Handle(m));
    }

    private static char[] NewBoard()
    {
        var b = new char[N * N];
        Array.Fill(b, '.');
        return b;
    }

    private void Raise() => Changed?.Invoke();

    private void Say(NoticeKind kind, string text, string? title = null) => CurrentNotice = new Notice(kind, text, title);

    private void ClearNotice() => CurrentNotice = null;

    /// <summary>Uživatel hlášku zavřel.</summary>
    public void DismissNotice()
    {
        CurrentNotice = null;
        Raise();
    }

    private void ResetRoom()
    {
        _createPending = false;
        RoomId = 0;
        Opp = null;
        OppConnected = true;
        OppReady = false;
        Phase = RoomPhase.Waiting;
        Placed = false;
        TurnNick = null;
        PendingFire = false;
        Draft.Clear();
        _own = NewBoard();
        Enemy = NewBoard();
    }

    /// <summary>Vlastní deska pro zobrazení (při rozmísťování vykreslí rozpracovanou flotilu).</summary>
    public char[] OwnView()
    {
        if (Placed || Phase == RoomPhase.Playing)
            return _own;
        var v = NewBoard();
        foreach (ShipPlacement s in Draft)
            foreach (var (x, y) in s.Cells())
                v[y * N + x] = 'S';
        return v;
    }

    /// <summary>Délka lodi, která se bude umisťovat jako další (0 = flotila kompletní).</summary>
    public int NextShipLen => Draft.Count < Fleet.Lengths.Length ? Fleet.Lengths[Draft.Count] : 0;

    // ------------------------------------------------------------------ akce uživatele

    /// <summary>Validuje vstupy a zahájí připojení. Vrací chybu s polem, kterého se týká, nebo null.</summary>
    public ConnectError? Connect(string host, string portText, string nick)
    {
        host = host.Trim();
        nick = nick.Trim();
        if (host.Length == 0)
            return new ConnectError(ConnectField.Host, Txt.HostEmpty);
        if (!int.TryParse(portText.Trim(), out int port) || port < 1 || port > 65535)
            return new ConnectError(ConnectField.Port, Txt.PortInvalid);
        if (!Protocol.ValidNick(nick))
            return new ConnectError(ConnectField.Nick, Txt.NickInvalid);

        ClientLog.Info($"připojuji se k {host}:{port} jako {nick}");
        _detached = false;
        _badMsgs = 0;
        Nick = nick;
        ResetRoom();
        Rooms.Clear();
        ClearNotice();
        Screen = Screen.Connect;
        _conn.Start(host, port, nick);
        Raise();
        return null;
    }

    public void Disconnect()
    {
        ClientLog.Info("uživatel se odpojuje od serveru");
        _detached = true;        // po BYE server spojení zavře; to nesmí vypadat jako výpadek
        _conn.Stop();
        ResetRoom();
        Screen = Screen.Connect;
        ConnState = ConnState.Idle;
        ConnInfo = "";
        Say(NoticeKind.Info, Txt.Disconnected);
        Raise();
    }

    public void Shutdown()
    {
        ClientLog.Info("klient se ukončuje");
        _conn.Stop();
        Thread.Sleep(200);       // nechá odejít BYE
    }

    public void RefreshRooms()
    {
        if (Screen == Screen.Lobby)
            Send("LIST");
    }

    public void Join(int id)
    {
        if (Screen != Screen.Lobby)
            return;
        Send("JOIN", id);
    }

    /// <summary>
    /// "Založení" místnosti: protokol má pevný počet slotů, takže klient vezme čerstvý seznam
    /// a vstoupí do první volné (prázdné) místnosti. Pokračuje se v obsluze zprávy ROOMS.
    /// </summary>
    public void CreateRoom()
    {
        if (Screen != Screen.Lobby)
            return;
        _createPending = true;
        if (!Send("LIST"))
            _createPending = false;
    }

    public void Leave()
    {
        if (Screen == Screen.Room)
        {
            ClearNotice();
            Send("LEAVE");
        }
    }

    public void ToggleDir()
    {
        DraftDir = DraftDir == Dir.H ? Dir.V : Dir.H;
        Raise();
    }

    public void PlaceAt(int x, int y)
    {
        if (Phase != RoomPhase.Placing || Placed || Opp == null)
            return;
        int len = NextShipLen;
        if (len == 0)
        {
            Say(NoticeKind.Info, Txt.FleetCompleteUseDone);
        }
        else
        {
            var s = new ShipPlacement(x, y, DraftDir, len);
            if (Fleet.CanAdd(Draft, s))
            {
                Draft.Add(s);
                ClearNotice();
            }
            else
            {
                Say(NoticeKind.Warning, Txt.ShipInvalid);
            }
        }
        Raise();
    }

    public void UndoPlace()
    {
        if (Phase == RoomPhase.Placing && !Placed && Draft.Count > 0)
        {
            Draft.RemoveAt(Draft.Count - 1);
            ClearNotice();
            Raise();
        }
    }

    // jen naplní rozpracovanou flotilu, na server jde až PLACE po tlačítku Hotovo
    public void RandomPlace()
    {
        if (Phase != RoomPhase.Placing || Placed)
            return;
        Draft.Clear();
        Draft.AddRange(Fleet.RandomFleet(_rnd));
        ClearNotice();
        Raise();
    }

    public void ConfirmFleet()
    {
        if (Phase != RoomPhase.Placing || Placed || Opp == null)
            return;
        if (Draft.Count != Fleet.Lengths.Length)
        {
            Say(NoticeKind.Warning, Txt.FleetIncomplete);
            Raise();
            return;
        }
        Send("PLACE", string.Join(" ", Draft.Select(s => s.Encode())));
    }

    // tady kontroluju jen kvůli UI, o výstřelu stejně rozhoduje server
    public void Fire(int x, int y)
    {
        if (!CanFire)
            return;
        if (x < 0 || x >= N || y < 0 || y >= N)
            return;
        if (Enemy[y * N + x] != '.')
        {
            Say(NoticeKind.Warning, Txt.AlreadyShot);
            Raise();
            return;
        }
        PendingFire = true;
        if (!Send("FIRE", x, y))
            PendingFire = false;
    }

    private bool Send(string cmd, params object[] args)
    {
        bool ok = _conn.Send(cmd, args);
        if (cmd != "PING")
            ClientLog.Info((ok ? "-> " : "-> (neodesláno, spojení neaktivní) ") + cmd + (args.Length > 0 ? " " + string.Join(" ", args) : ""));
        if (!ok)
        {
            Say(NoticeKind.Error, Txt.ServerUnavailable);
            Raise();
        }
        return ok;
    }

    // ------------------------------------------------------------------ události ze sítě

    // spojení hlásí stav z vlákna na pozadí, sem se to dostane až přes post()
    private void OnConnState(ConnState s, string info)
    {
        if (_detached)
            return;
        if (s == ConnState.Reconnecting || s == ConnState.Lost)
            ClientLog.Warn($"stav spojení {s}: {info}");
        else
            ClientLog.Info($"stav spojení {s}: {info}");
        if (s == ConnState.Reconnecting)
            OutageSince ??= DateTime.UtcNow;
        else
            OutageSince = null;
        ConnState = s;
        ConnInfo = info;
        if (s == ConnState.Connecting)
        {
            Say(NoticeKind.Info, info);
        }
        else if (s == ConnState.Online)
        {
            ClearNotice();
        }
        else if (s == ConnState.Lost)
        {
            ResetRoom();
            Screen = Screen.Connect;
            Say(NoticeKind.Error, info);
        }
        Raise();
    }

    private static string Arg(Message m, int i) => i < m.Args.Length ? m.Args[i] : "";
    private static bool Num(string s, out int v) => int.TryParse(s, out v);

    private void Handle(Message m)
    {
        if (_detached)
            return;
        if (m.Cmd != "PONG")
            ClientLog.Info("<- " + m.Cmd + (m.Args.Length > 0 ? " " + string.Join(" ", m.Args) : ""));
        if (m.Cmd == "ERR")
            ClientLog.Warn("server hlásí chybu: " + string.Join(" ", m.Args));
        // jedna divná zpráva nesmí shodit celý klient
        try
        {
            HandleCore(m);
        }
        catch (Exception ex)
        {
            ClientLog.Error($"chyba při zpracování zprávy {m.Cmd}: {ex.Message}");
            Say(NoticeKind.Error, Txt.BadServerMessage(ex.Message));     // klient nesmí spadnout
            if (++_badMsgs >= MaxBadMsgs)
            {
                ClientLog.Warn($"server poslal {_badMsgs} nevalidních zpráv, odpojuji");
                _conn.Abort(Txt.ServerGarbage);
            }
        }
        Raise();
    }

    private void HandleCore(Message m)
    {
        switch (m.Cmd)
        {
            case "HELLO_OK":
                Nick = Arg(m, 0);
                if (Arg(m, 1) == "RESUME")
                {
                    Screen = Screen.Room;                   // stav dorazí v SNAP + SYNC_*
                    Say(NoticeKind.Success, Txt.ConnectionRestored);
                }
                else
                {
                    bool wasInRoom = Screen == Screen.Room;
                    ResetRoom();
                    Screen = Screen.Lobby;
                    if (wasInRoom)
                        Say(NoticeKind.Error, Txt.RemovedFromGame, Txt.GameLost);
                    else
                        ClearNotice();
                    Send("LIST");
                }
                break;

            case "ROOMS":
                Rooms.Clear();
                for (int i = 1; i < m.Args.Length; i++)
                {
                    string[] p = m.Args[i].Split(':');
                    if (p.Length != 3 || !Num(p[0], out int id) || !Num(p[1], out int pl) || p[2].Length != 1
                        || id < 1 || pl < 0 || pl > 2)
                        throw new InvalidDataException("chybný záznam místnosti");
                    Rooms.Add(new RoomInfo(id, pl, p[2][0]));
                }
                if (_createPending)
                {
                    _createPending = false;
                    RoomInfo? free = Rooms.FirstOrDefault(r => r.Players == 0 && r.Phase == 'W');
                    if (free != null)
                        Send("JOIN", free.Id);
                    else
                        Say(NoticeKind.Warning, Txt.CannotCreateRoom);
                }
                break;

            case "JOINED":
                ResetRoom();
                Screen = Screen.Room;
                RoomId = Num(Arg(m, 0), out int rid) ? rid : 0;
                Opp = Arg(m, 1) == "-" ? null : Arg(m, 1);
                Phase = Opp == null ? RoomPhase.Waiting : RoomPhase.Placing;
                ClearNotice();
                break;

            case "OPP_JOINED":
                Opp = Arg(m, 0);
                OppConnected = true;
                OppReady = false;
                Phase = RoomPhase.Placing;
                Say(NoticeKind.Info, Txt.OppJoined(Opp));
                break;

            case "OPP_LEFT":
                Opp = null;
                OppConnected = true;
                OppReady = false;
                Placed = false;
                _own = NewBoard();
                Phase = RoomPhase.Waiting;
                Say(NoticeKind.Info, Txt.OppLeftRoom);
                break;

            case "OPP_READY":
                OppReady = true;
                break;

            case "PLACED":
                Placed = true;
                _own = NewBoard();
                foreach (ShipPlacement s in Draft)
                    foreach (var (x, y) in s.Cells())
                        _own[y * N + x] = 'S';
                ClearNotice();
                break;

            case "START":
                Phase = RoomPhase.Playing;
                TurnNick = Arg(m, 0);
                PendingFire = false;
                Enemy = NewBoard();
                Say(NoticeKind.Info, Txt.GameStarted);
                break;

            case "TURN":
                TurnNick = Arg(m, 0);
                PendingFire = false;
                break;

            case "RESULT":
                ApplyShot(Enemy, m);
                PendingFire = false;
                Say(NoticeKind.Info, Txt.MyShot(ShotText(m)));
                break;

            case "SHOT":
                ApplyShot(_own, m);
                Say(NoticeKind.Info, Txt.OppShot(ShotText(m)));
                break;

            case "GAMEOVER":
            {
                string winner = Arg(m, 0), reason = Arg(m, 1);
                bool won = winner == Nick;
                Say(won ? NoticeKind.Success : NoticeKind.Error, Txt.GameOverReason(reason, won),
                    won ? Txt.GameWon : Txt.GameLost);
                ResetRoom();
                Screen = Screen.Lobby;
                Send("LIST");
                break;
            }

            case "LEFT":
                // hláška se nemaže: při opuštění rozehrané hry přijde GAMEOVER těsně před LEFT
                ResetRoom();
                Screen = Screen.Lobby;
                Send("LIST");
                break;

            case "OPP_DISCONNECTED":
                OppConnected = false;
                break;

            case "OPP_RECONNECTED":
                OppConnected = true;
                Say(NoticeKind.Success, Txt.OppReturned);
                break;

            case "SNAP":
            {
                // SNAP id fáze soupeř soupeřPřipojen rozmístěno naTahu
                Screen = Screen.Room;
                RoomId = Num(Arg(m, 0), out int sid) ? sid : 0;
                Phase = Arg(m, 1) switch { "PLAYING" => RoomPhase.Playing, "PLACING" => RoomPhase.Placing, _ => RoomPhase.Waiting };
                Opp = Arg(m, 2) == "-" ? null : Arg(m, 2);
                OppConnected = Arg(m, 3) != "0";
                Placed = Arg(m, 4) == "1";
                TurnNick = Arg(m, 5) == "-" ? null : Arg(m, 5);
                PendingFire = false;
                break;
            }

            case "SYNC_OWN":
                if (Placed || Phase == RoomPhase.Playing)
                    CopyBoard(_own, Arg(m, 0));
                break;

            case "SYNC_ENEMY":
                CopyBoard(Enemy, Arg(m, 0));
                break;

            case "SYNC_END":
                Say(NoticeKind.Info, Txt.GameRestored);
                break;

            case "ERR":
                PendingFire = false;
                Say(Arg(m, 1) == "PAUSED" ? NoticeKind.Warning : NoticeKind.Error, Txt.ServerError(Arg(m, 1)));
                if (Arg(m, 1) == "ROOM_FULL")
                    Send("LIST");
                break;

            case "PONG":
            case "BYE_OK":
                break;

            default:
                throw new InvalidDataException("neznámý příkaz " + m.Cmd);
        }
    }

    private static void CopyBoard(char[] dst, string src)
    {
        if (src.Length != dst.Length)
            throw new InvalidDataException("chybná délka desky");
        for (int i = 0; i < dst.Length; i++)
        {
            char c = src[i];
            dst[i] = (c == '.' || c == 'S' || c == 'X' || c == '#' || c == 'o') ? c : '.';
        }
    }

    private static string ShotText(Message m)
    {
        int x = Num(Arg(m, 0), out int px) ? px : 0;
        int y = Num(Arg(m, 1), out int py) ? py : 0;
        string coord = ((char)('A' + x)).ToString() + (y + 1);
        string what = Arg(m, 2) switch
        {
            "MISS" => Txt.ShotMiss,
            "HIT" => Txt.ShotHit,
            "SUNK" => Txt.ShotSunk,
            _ => "?",
        };
        return coord + " - " + what;
    }

    /// <summary>Zapíše výsledek výstřelu (RESULT/SHOT: x y MISS|HIT|SUNK [sx sy d len]) na desku.</summary>
    private static void ApplyShot(char[] cells, Message m)
    {
        if (!Num(Arg(m, 0), out int x) || !Num(Arg(m, 1), out int y) || x < 0 || x >= N || y < 0 || y >= N)
            throw new InvalidDataException("chybné souřadnice výstřelu");
        string res = Arg(m, 2);
        if (res == "MISS")
        {
            cells[y * N + x] = 'o';
        }
        else if (res == "HIT")
        {
            cells[y * N + x] = 'X';
        }
        else if (res == "SUNK" && Num(Arg(m, 3), out int sx) && Num(Arg(m, 4), out int sy)
                 && Num(Arg(m, 6), out int len) && len >= 1 && len <= 4)
        {
            bool horiz = Arg(m, 5) == "H";
            var ship = new ShipPlacement(sx, sy, horiz ? Dir.H : Dir.V, len);
            foreach (var (cx, cy) in ship.Cells())
                if (cx >= 0 && cx < N && cy >= 0 && cy < N)
                    cells[cy * N + cx] = '#';
            // okolí potopené lodi je jistě voda
            foreach (var (cx, cy) in ship.Cells())
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if (nx >= 0 && nx < N && ny >= 0 && ny < N && cells[ny * N + nx] == '.')
                            cells[ny * N + nx] = 'o';
                    }
        }
    }
}
