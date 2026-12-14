using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Lode.Game;
using Lode.Net;

namespace Lode.UI;

/// <summary>
/// Hlavní okno: tři "obrazovky" (připojení, lobby, místnost) ve stejné buňce, mezi nimi se přepíná
/// viditelností. Veškerý stav drží GameController, okno ho jen vykresluje (Refresh).
/// </summary>
public sealed class MainWindow : Window
{
    private readonly GameController _ctl;

    // banner a stavový řádek
    private readonly Border _banner = new() { Padding = new Thickness(8), IsVisible = false };
    private readonly TextBlock _bannerText = new() { Foreground = Brushes.White, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { Margin = new Thickness(10, 6), TextWrapping = TextWrapping.Wrap };

    // obrazovka připojení
    private readonly StackPanel _connectPanel = new();
    private readonly TextBox _hostBox = new() { Text = "127.0.0.1", Width = 260 };
    private readonly TextBox _portBox = new() { Text = "10000", Width = 260 };
    private readonly TextBox _nickBox = new() { Text = "", Width = 260, MaxLength = 16 };
    private readonly Button _connectBtn = new() { Content = "Připojit", Width = 260, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _connectMsg = new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Width = 260 };

    // lobby
    private readonly StackPanel _lobbyPanel = new();
    private readonly TextBlock _lobbyTitle = new() { FontSize = 20, FontWeight = FontWeight.Bold };
    private readonly TextBlock _lobbyResult = new() { FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
    private readonly ListBox _roomList = new() { Height = 280, Width = 520 };
    private string _roomSignature = "";

    // místnost
    private readonly StackPanel _roomPanel = new();
    private readonly TextBlock _roomTitle = new() { FontSize = 18, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _roomHint = new() { TextWrapping = TextWrapping.Wrap };
    private readonly BoardView _ownBoard = new();
    private readonly BoardView _enemyBoard = new();
    private readonly TextBlock _ownCaption = new() { FontWeight = FontWeight.Bold };
    private readonly TextBlock _enemyCaption = new() { FontWeight = FontWeight.Bold };
    private readonly StackPanel _placeButtons = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly Button _dirBtn = new() { Content = "Otočit" };
    private readonly Button _undoBtn = new() { Content = "Zpět" };
    private readonly Button _randomBtn = new() { Content = "Náhodně" };
    private readonly Button _readyBtn = new() { Content = "Hotovo" };

    public MainWindow()
    {
        Title = "Lodě - KIV/UPS";
        Width = 820;
        Height = 700;
        MinWidth = 760;
        MinHeight = 640;

        _ctl = new GameController(a => Dispatcher.UIThread.Post(a));
        _ctl.Changed += Refresh;

        Content = BuildLayout();
        Closing += (_, _) => _ctl.Shutdown();
        Refresh();
    }

    // ---------------------------------------------------------------- sestavení GUI

    private Control BuildLayout()
    {
        BuildConnectPanel();
        BuildLobbyPanel();
        BuildRoomPanel();

        _banner.Child = _bannerText;

        var center = new Grid();
        center.Children.Add(_connectPanel);
        center.Children.Add(_lobbyPanel);
        center.Children.Add(_roomPanel);

        var root = new DockPanel();
        DockPanel.SetDock(_banner, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(_banner);
        root.Children.Add(_status);
        root.Children.Add(center);
        return root;
    }

    private static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(0, 6, 0, 0) };

    private void BuildConnectPanel()
    {
        _connectPanel.HorizontalAlignment = HorizontalAlignment.Center;
        _connectPanel.VerticalAlignment = VerticalAlignment.Center;
        _connectPanel.Spacing = 4;
        _connectPanel.Children.Add(new TextBlock { Text = "Lodě", FontSize = 32, FontWeight = FontWeight.Bold });
        _connectPanel.Children.Add(Label("Adresa serveru (IP nebo hostname)"));
        _connectPanel.Children.Add(_hostBox);
        _connectPanel.Children.Add(Label("Port"));
        _connectPanel.Children.Add(_portBox);
        _connectPanel.Children.Add(Label("Přezdívka (A-Z, a-z, 0-9, _; max. 16 znaků)"));
        _connectPanel.Children.Add(_nickBox);
        _connectPanel.Children.Add(new Border { Height = 8 });
        _connectPanel.Children.Add(_connectBtn);
        _connectPanel.Children.Add(_connectMsg);
        _connectBtn.Click += (_, _) => OnConnectClicked();
    }

    private void BuildLobbyPanel()
    {
        _lobbyPanel.HorizontalAlignment = HorizontalAlignment.Center;
        _lobbyPanel.VerticalAlignment = VerticalAlignment.Center;
        _lobbyPanel.Spacing = 8;

        var refresh = new Button { Content = "Obnovit seznam" };
        var join = new Button { Content = "Vstoupit do vybrané místnosti" };
        var leave = new Button { Content = "Odpojit od serveru" };
        refresh.Click += (_, _) => _ctl.RefreshRooms();
        join.Click += (_, _) => OnJoinClicked();
        leave.Click += (_, _) => _ctl.Disconnect();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(refresh);
        buttons.Children.Add(join);
        buttons.Children.Add(leave);

        _lobbyPanel.Children.Add(_lobbyTitle);
        _lobbyPanel.Children.Add(_lobbyResult);
        _lobbyPanel.Children.Add(new TextBlock { Text = "Herní místnosti (hra pro 2 hráče):" });
        _lobbyPanel.Children.Add(_roomList);
        _lobbyPanel.Children.Add(buttons);
        _roomList.DoubleTapped += (_, _) => OnJoinClicked();
    }

    private void BuildRoomPanel()
    {
        _roomPanel.Margin = new Thickness(12);
        _roomPanel.Spacing = 8;

        var boards = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, HorizontalAlignment = HorizontalAlignment.Center };
        var left = new StackPanel { Spacing = 4 };
        left.Children.Add(_ownCaption);
        left.Children.Add(_ownBoard);
        var right = new StackPanel { Spacing = 4 };
        right.Children.Add(_enemyCaption);
        right.Children.Add(_enemyBoard);
        boards.Children.Add(left);
        boards.Children.Add(right);

        _placeButtons.Children.Add(_dirBtn);
        _placeButtons.Children.Add(_undoBtn);
        _placeButtons.Children.Add(_randomBtn);
        _placeButtons.Children.Add(_readyBtn);
        var leaveBtn = new Button { Content = "Opustit místnost" };
        _placeButtons.Children.Add(leaveBtn);

        _dirBtn.Click += (_, _) => _ctl.ToggleDir();
        _undoBtn.Click += (_, _) => _ctl.UndoPlace();
        _randomBtn.Click += (_, _) => _ctl.RandomPlace();
        _readyBtn.Click += (_, _) => _ctl.ConfirmFleet();
        leaveBtn.Click += (_, _) => _ctl.Leave();
        _ownBoard.CellClicked += (x, y) => _ctl.PlaceAt(x, y);
        _enemyBoard.CellClicked += (x, y) => _ctl.Fire(x, y);

        _roomPanel.Children.Add(_roomTitle);
        _roomPanel.Children.Add(_roomHint);
        _roomPanel.Children.Add(boards);
        _roomPanel.Children.Add(_placeButtons);
    }

    // ---------------------------------------------------------------- akce

    private void OnConnectClicked()
    {
        string? error = _ctl.Connect(_hostBox.Text ?? "", _portBox.Text ?? "", _nickBox.Text ?? "");
        if (error != null)
        {
            _connectMsg.Text = error;
            _connectMsg.Foreground = Brushes.Firebrick;
        }
    }

    private void OnJoinClicked()
    {
        int idx = _roomList.SelectedIndex;
        if (idx < 0 || idx >= _ctl.Rooms.Count)
        {
            _status.Text = "Vyber nejdřív místnost ze seznamu.";
            return;
        }
        _ctl.Join(_ctl.Rooms[idx].Id);
    }

    // ---------------------------------------------------------------- vykreslení stavu

    private static string PhaseText(RoomInfo r) => r.Phase switch
    {
        'G' => "hra probíhá",
        'P' => "rozmisťují lodě",
        _ => r.Players == 0 ? "volná" : "čeká na soupeře",
    };

    private void Refresh()
    {
        // banner: nedostupnost serveru má přednost před nedostupností soupeře
        bool serverDown = _ctl.ConnState == ConnState.Reconnecting;
        bool oppDown = _ctl.Screen == Screen.Room && _ctl.Opp != null && !_ctl.OppConnected;
        if (serverDown)
        {
            _banner.Background = Brushes.DarkRed;
            _bannerText.Text = "Server je nedostupný. " + _ctl.ConnInfo;
            _banner.IsVisible = true;
        }
        else if (oppDown)
        {
            _banner.Background = Brushes.DarkOrange;
            _bannerText.Text = "Soupeř " + _ctl.Opp + " je nedostupný (výpadek spojení). Hra je pozastavena, čekám na jeho návrat.";
            _banner.IsVisible = true;
        }
        else
        {
            _banner.IsVisible = false;
        }

        _connectPanel.IsVisible = _ctl.Screen == Screen.Connect;
        _lobbyPanel.IsVisible = _ctl.Screen == Screen.Lobby;
        _roomPanel.IsVisible = _ctl.Screen == Screen.Room;
        _status.Text = _ctl.Status;

        if (_ctl.Screen == Screen.Connect)
        {
            bool connecting = _ctl.ConnState == ConnState.Connecting;
            _connectBtn.IsEnabled = !connecting;
            if (connecting)
            {
                _connectMsg.Foreground = Brushes.DimGray;
                _connectMsg.Text = _ctl.ConnInfo;
            }
            else if (_ctl.ConnState == ConnState.Lost)
            {
                _connectMsg.Foreground = Brushes.Firebrick;
                _connectMsg.Text = _ctl.ConnInfo;
            }
        }

        if (_ctl.Screen == Screen.Lobby)
            RefreshLobby();
        if (_ctl.Screen == Screen.Room)
            RefreshRoom();
    }

    private void RefreshLobby()
    {
        _lobbyTitle.Text = "Lobby - přihlášen jako " + _ctl.Nick;
        _lobbyResult.Text = _ctl.LastGameResult ?? "";
        _lobbyResult.Foreground = (_ctl.LastGameResult ?? "").StartsWith("Vyhrál") ? Brushes.DarkGreen : Brushes.Firebrick;

        var items = _ctl.Rooms.Select(r => $"Místnost {r.Id}   -   hráči {r.Players}/2   -   {PhaseText(r)}").ToList();
        string sig = string.Join("|", items);
        if (sig != _roomSignature)                     // seznam překreslíme jen při změně (zachová výběr)
        {
            int sel = _roomList.SelectedIndex;
            _roomList.ItemsSource = items;
            if (sel >= 0 && sel < items.Count)
                _roomList.SelectedIndex = sel;
            _roomSignature = sig;
        }
    }

    private void RefreshRoom()
    {
        _roomTitle.Text = $"Místnost {_ctl.RoomId}  |  Ty: {_ctl.Nick}  |  Soupeř: {_ctl.Opp ?? "(čeká se)"}";
        _ownCaption.Text = "Moje loďstvo";
        _enemyCaption.Text = "Moře soupeře" + (_ctl.Phase == RoomPhase.Playing ? (_ctl.MyTurn ? "  - klikni a střílej!" : "  - na tahu je soupeř") : "");

        _ownBoard.Cells = _ctl.OwnView();
        _enemyBoard.Cells = _ctl.Enemy;
        _enemyBoard.Active = _ctl.Phase == RoomPhase.Playing && _ctl.MyTurn && _ctl.OppConnected;
        _ownBoard.Active = true;

        bool placing = _ctl.Phase == RoomPhase.Placing && !_ctl.Placed;
        _dirBtn.IsVisible = _undoBtn.IsVisible = _randomBtn.IsVisible = _readyBtn.IsVisible = placing;
        _dirBtn.Content = "Směr: " + (_ctl.DraftDir == Dir.H ? "vodorovně" : "svisle");
        _readyBtn.IsEnabled = _ctl.Draft.Count == Fleet.Lengths.Length;

        _roomHint.Text = _ctl.Phase switch
        {
            RoomPhase.Waiting => "Čekám, až do místnosti vstoupí soupeř.",
            RoomPhase.Placing when _ctl.Placed => _ctl.OppReady ? "Začíná hra ..." : "Flotila odeslána, čekám, až soupeř rozmístí své lodě.",
            RoomPhase.Placing => _ctl.NextShipLen > 0
                ? $"Rozmísti flotilu: klikni na levé (horní) políčko lodi o délce {_ctl.NextShipLen}. Zbývá {Fleet.Lengths.Length - _ctl.Draft.Count} lodí. Lodě se nesmí dotýkat ani rohem."
                : "Flotila je kompletní. Potvrď ji tlačítkem Hotovo (nebo ji uprav tlačítkem Zpět).",
            _ => _ctl.MyTurn
                ? "Jsi na tahu - po zásahu střílíš znovu."
                : "Soupeř je na tahu.",
        };
    }
}
