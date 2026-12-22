namespace Lode;

/// <summary>
/// Všechny texty, které klient zobrazuje uživateli, na jednom místě (jednotné znění, snadná úprava).
/// Texty v souboru logu (ClientLog) a v protokolu sem nepatří.
/// </summary>
public static class Txt
{
    // ------------------------------------------------------------ okno a záhlaví
    public const string AppTitle = "Lodě TCP - KIV/UPS - Dundr Bořek";
    public const string Logo = "Lodě";
    public static string LoggedIn(string nick) => $"Přihlášen jako {nick}";

    // ------------------------------------------------------------ obrazovka připojení
    public const string ConnectTitle = "Připojení k serveru";
    public const string HostLabel = "Adresa serveru";
    public const string HostHint = "IP adresa nebo hostname";
    public const string PortLabel = "Port";
    public const string PortHint = "Číslo 1-65535";
    public const string NickLabel = "Přezdívka";
    public const string NickHint = "Písmena A-Z, a-z, číslice 0-9 a _ (max. 16 znaků)";
    public const string ConnectButton = "Připojit";

    public const string HostEmpty = "Zadej adresu serveru";
    public const string PortInvalid = "Port musí být číslo 1-65535.";
    public const string NickInvalid = "Přezdívka: 1-16 znaků, jen písmena a číslice (bez diakritiky) a podtržítko.";

    // ------------------------------------------------------------ spojení se serverem
    public static string Connecting(string host, int port) => $"Připojuji se k {host}:{port} ...";
    public static string ConnectFailed(string host, int port) => $"Nepodařilo se připojit k serveru {host}:{port}.";
    public const string ServerKicked = "Server tě odpojil kvůli příliš mnoha neplatným zprávám.";
    public const string ServerGarbage = "Server posílá neplatná data, spojení bylo ukončeno.";
    public const string LongOutage = "Server je dlouhodobě nedostupný, spojení bylo ukončeno.";
    public const string Disconnected = "Odpojeno.";
    public const string ConnectionRestored = "Spojení obnoveno.";
    public const string ServerUnavailable = "Server je nedostupný, akce nebyla odeslána.";
    public static string BadServerMessage(string detail) => $"Chybná zpráva od serveru: {detail}";

    public const string LoginNickTaken = "Přezdívka je už používána.";
    public const string LoginNickInvalid = "Server odmítl přezdívku jako neplatnou.";
    public const string LoginServerFull = "Server je plný.";
    public static string LoginRejected(string code) => $"Server odmítl přihlášení ({code}).";

    // ------------------------------------------------------------ pruhy o výpadku
    public const string ServerDownTitle = "Server je nedostupný";
    public static string ServerDownText(int seconds) => $"Spojení ztraceno, připojuji znovu ... ({seconds} s)";
    public static string OppDownTitle(string nick) => $"Soupeř {nick} je nedostupný";
    public const string OppDownText = "Výpadek spojení. Hra je pozastavena, čekám na jeho návrat.";
    public const string DismissButton = "Zavřít";

    // ------------------------------------------------------------ lobby
    public const string LobbyTitle = "Lobby";
    public const string LobbySubtitle = "Otevřené místnosti";
    public const string LobbyEmptyTitle = "Zatím nikdo žádnou místnost nevytvořil.";
    public const string LobbyEmptyText = "Založ novou a počkej na soupeře.";
    public const string CreateRoomButton = "Vytvořit místnost";
    public const string RefreshButton = "Obnovit seznam";
    public const string DisconnectButton = "Odpojit od serveru";
    public const string JoinButton = "Vstoupit";
    public const string RoomFullButton = "Plná";
    public const string RoomPlayersLabel = "Hráči";
    public static string RoomName(int id) => $"Místnost {id}";
    public static string RoomPlayers(int players) => $"{players}/2";
    public const string PhaseWaiting = "Čeká na soupeře";
    public const string PhasePlacing = "Rozmisťují lodě";
    public const string PhasePlaying = "Hra probíhá";
    public const string CannotCreateRoom = "Nelze vytvořit místnost, všechny jsou obsazené. Zkus to později.";

    // ------------------------------------------------------------ konec hry
    public const string GameWon = "Vyhrál jsi";
    public const string GameLost = "Prohrál jsi";
    public const string RemovedFromGame = "Byl jsi odebrán ze hry kvůli dlouhému výpadku.";

    public static string GameOverReason(string reason, bool won) => reason switch
    {
        "FLEET" => won ? "Potopil jsi všechny lodě soupeře." : "Soupeř potopil všechny tvoje lodě.",
        "FORFEIT" => won ? "Soupeř se vzdal nebo opustil hru." : "Vzdal ses nebo jsi opustil hru.",
        "TIMEOUT" => won ? "Soupeř byl příliš dlouho nedostupný." : "Byl jsi příliš dlouho nedostupný.",
        _ => reason,
    };

    // ------------------------------------------------------------ místnost
    public const string RoomInfoRoom = "Místnost";
    public const string RoomInfoYou = "Ty";
    public const string RoomInfoOpp = "Soupeř";
    public const string OppWaiting = "čeká se";
    public const string OwnBoard = "Moje lodě";
    public const string EnemyBoard = "Moře soupeře";
    public const string TurnYou = "Jsi na tahu";
    public const string TurnOpp = "Na tahu je soupeř";

    public const string HintWaiting = "Místnost je vytvořená, čekej až do ní vstoupí soupeř.";
    public const string HintPlacedWaiting = "Flotila odeslána, čekej až soupeř rozmístí své lodě.";
    public const string HintStarting = "Začíná hra.";
    public static string HintPlacing(int len, int remaining) =>
        $"Rozmísti flotilu: klikni na levé (horní) políčko lodi o délce {len}. Zbývá {remaining} lodí. Lodě se nesmí dotýkat ani rohem.";
    public const string HintFleetComplete = "Flotila je kompletní. Potvrď ji tlačítkem Hotovo.";
    public const string HintYourTurn = "Jsi na tahu - po zásahu střílíš znovu.";
    public const string HintOppTurn = "Soupeř je na tahu.";

    public const string DirHorizontal = "Směr: vodorovně";
    public const string DirVertical = "Směr: svisle";
    public const string UndoButton = "Zpět";
    public const string RandomButton = "Náhodné rozmístění";
    public const string ReadyButton = "Hotovo";
    public const string LeaveButton = "Opustit místnost";

    // ------------------------------------------------------------ zprávy během hry
    public const string FleetIncomplete = "Nejdřív rozmísti všech 10 lodí.";
    public const string FleetCompleteUseDone = "Flotila je kompletní, potvrď ji tlačítkem Hotovo.";
    public const string ShipInvalid = "Sem loď nejde (mimo desku, překryv nebo dotyk jiné lodi).";
    public const string AlreadyShot = "Na toto políčko už jsi střílel.";
    public static string OppJoined(string nick) => $"Soupeř {nick} vstoupil do místnosti.";
    public const string OppLeftRoom = "Soupeř odešel z místnosti, čekám na dalšího.";
    public const string GameStarted = "Hra začala.";
    public static string MyShot(string shot) => $"Tvůj výstřel: {shot}";
    public static string OppShot(string shot) => $"Soupeř střílel: {shot}";
    public const string OppReturned = "Soupeř se vrátil do hry.";
    public const string GameRestored = "Stav hry byl obnoven.";
    public const string ShotMiss = "voda";
    public const string ShotHit = "zásah";
    public const string ShotSunk = "potopená loď";

    // ------------------------------------------------------------ chyby hlášené serverem (ERR)
    public static string ServerError(string name) => name switch
    {
        "SYNTAX" => "Server nerozumí zprávě klienta (chybný formát).",
        "UNKNOWN_CMD" => "Server nezná příkaz klienta.",
        "BAD_ARG" => "Server odmítl neplatné parametry.",
        "BAD_STATE" => "Tato akce teď není povolena.",
        "NICK_TAKEN" => "Přezdívka je už používána.",
        "NICK_INVALID" => "Přezdívka je neplatná.",
        "ROOM_FULL" => "Tato místnost je už plná.",
        "NO_SUCH_ROOM" => "Místnost neexistuje.",
        "BAD_PLACEMENT" => "Server odmítl rozmístění lodí.",
        "NOT_YOUR_TURN" => "Nejsi na tahu.",
        "ALREADY_SHOT" => "Na toto políčko se už střílelo.",
        "PAUSED" => "Hra je pozastavena, soupeř je nedostupný.",
        "SERVER_FULL" => "Server je plný.",
        "TOO_MANY_ERRORS" => "Server ukončil spojení kvůli příliš mnoha chybným zprávám.",
        _ => $"Server hlásí chybu ({name}).",
    };
}
