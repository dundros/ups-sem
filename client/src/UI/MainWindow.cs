using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Lode.Game;
using Lode.Net;

namespace Lode.UI;

/// <summary>
/// Hlavní okno: tři "obrazovky" (připojení, lobby, místnost) ve stejné buňce, mezi nimi se přepíná
/// viditelností. Veškerý stav drží GameController, okno ho jen vykresluje (Refresh).
/// Místnosti zde "zakládají" hráči: lobby ukazuje jen obsazené místnosti a tlačítko
/// "Vytvořit místnost" vstoupí do první volné.
/// </summary>
public sealed class MainWindow : Window
{
    private static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#2B6CB0"));
    private static readonly IBrush AccentHover = new SolidColorBrush(Color.Parse("#2C5282"));
    private static readonly IBrush PageBg = new SolidColorBrush(Color.Parse("#EEF3F9"));
    private static readonly IBrush HeaderBg = new SolidColorBrush(Color.Parse("#1A365D"));
    private static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#718096"));

    private readonly GameController _ctl;

    // záhlaví, banner a stavový řádek
    private readonly TextBlock _headerInfo = new() { Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _banner = new() { Padding = new Thickness(12, 8), IsVisible = false };
    private readonly TextBlock _bannerText = new() { Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { Margin = new Thickness(14, 8), TextWrapping = TextWrapping.Wrap, Foreground = Muted };

    // obrazovka připojení
    private readonly Control _connectPanel;
    private readonly TextBox _hostBox = new() { Text = "127.0.0.1" };
    private readonly TextBox _portBox = new() { Text = "10000" };
    private readonly TextBox _nickBox = new() { Text = "", MaxLength = 16 };
    private readonly Button _connectBtn = Btn("Připojit", true);
    private readonly TextBlock _connectMsg = new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };

    // lobby
    private readonly Control _lobbyPanel;
    private readonly TextBlock _lobbyTitle = new() { FontSize = 22, FontWeight = FontWeight.Bold };
    private readonly TextBlock _lobbyResult = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly ListBox _roomList = new() { Height = 240 };
    private readonly TextBlock _roomEmpty = new() { Text = "Zatím nikdo žádnou místnost nevytvořil.\nZalož novou a počkej na soupeře.", Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 12) };
    private readonly Button _createBtn = Btn("Vytvořit místnost", true);
    private string _roomSignature = "";
    private List<RoomInfo> _shown = new();

    // místnost
    private readonly Control _roomPanel;
    private readonly TextBlock _roomTitle = new() { FontSize = 20, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _roomHint = new() { TextWrapping = TextWrapping.Wrap, Foreground = Muted };
    private readonly BoardView _ownBoard = new();
    private readonly BoardView _enemyBoard = new();
    private readonly TextBlock _ownCaption = new() { FontWeight = FontWeight.SemiBold, FontSize = 15 };
    private readonly TextBlock _enemyCaption = new() { FontWeight = FontWeight.SemiBold, FontSize = 15 };
    private readonly StackPanel _placeButtons = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly Button _dirBtn = Btn("Otočit");
    private readonly Button _undoBtn = Btn("Zpět");
    private readonly Button _randomBtn = Btn("Náhodně");
    private readonly Button _readyBtn = Btn("Hotovo", true);

    public MainWindow()
    {
        Title = "Lodě - KIV/UPS";
        Width = 880;
        Height = 760;
        MinWidth = 860;
        MinHeight = 720;
        Background = PageBg;

        AddButtonStyles();

        _ctl = new GameController(a => Dispatcher.UIThread.Post(a));
        _ctl.Changed += Refresh;
        // počítadlo výpadku se překresluje každou sekundu (zprávy o stavu spojení chodí jen při pokusu o připojení)
        var outageTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        outageTimer.Tick += (_, _) => { if (_ctl.ConnState == ConnState.Reconnecting) Refresh(); };
        outageTimer.Start();

        _connectPanel = BuildConnectPanel();
        _lobbyPanel = BuildLobbyPanel();
        _roomPanel = BuildRoomPanel();
        Content = BuildLayout();
        Closing += (_, _) => _ctl.Shutdown();
        Refresh();
    }

    // ---------------------------------------------------------------- pomocné prvky

    private static Button Btn(string text, bool primary = false)
    {
        var b = new Button
        {
            Content = text,
            Padding = new Thickness(16, 9),
            CornerRadius = new CornerRadius(8),
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        if (primary)
            b.Classes.Add("primary");
        return b;
    }

    /// <summary>Styl "primary" tlačítek (včetně efektu při najetí myší).</summary>
    private void AddButtonStyles()
    {
        Styles.Add(new Style(x => x.OfType<Button>().Class("primary").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, Accent),
                new Setter(ContentPresenter.ForegroundProperty, Brushes.White),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("primary").Class(":pointerover").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, AccentHover),
                new Setter(ContentPresenter.ForegroundProperty, Brushes.White),
            },
        });
    }

    private static Border Card(Control child, double width = double.NaN) => new()
    {
        Background = Brushes.White,
        CornerRadius = new CornerRadius(14),
        Padding = new Thickness(22),
        BoxShadow = BoxShadows.Parse("0 2 12 0 #22000000"),
        Width = width,
        Child = child,
    };

    private static TextBlock Label(string text) =>
        new() { Text = text, Margin = new Thickness(0, 8, 0, 0), Foreground = Muted, FontSize = 12 };

    // ---------------------------------------------------------------- sestavení GUI

    private Control BuildLayout()
    {
        _banner.Child = _bannerText;

        var logo = new TextBlock { Text = "LODĚ", FontSize = 20, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        var header = new Border { Background = HeaderBg, Padding = new Thickness(18, 12) };
        var headerRow = new DockPanel();
        DockPanel.SetDock(_headerInfo, Dock.Right);
        headerRow.Children.Add(_headerInfo);
        headerRow.Children.Add(logo);
        header.Child = headerRow;

        var statusBar = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#D5DEE9")),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = _status,
        };

        var center = new Grid();
        center.Children.Add(_connectPanel);
        center.Children.Add(_lobbyPanel);
        center.Children.Add(_roomPanel);

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_banner, Dock.Top);
        DockPanel.SetDock(statusBar, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(_banner);
        root.Children.Add(statusBar);
        root.Children.Add(center);
        return root;
    }

    private Control BuildConnectPanel()
    {
        var p = new StackPanel { Spacing = 4 };
        p.Children.Add(new TextBlock { Text = "Připojení k serveru", FontSize = 22, FontWeight = FontWeight.Bold });
        p.Children.Add(Label("Adresa serveru (IP nebo hostname)"));
        p.Children.Add(_hostBox);
        p.Children.Add(Label("Port"));
        p.Children.Add(_portBox);
        p.Children.Add(Label("Přezdívka (A-Z, a-z, 0-9, _; max. 16 znaků)"));
        p.Children.Add(_nickBox);
        p.Children.Add(new Border { Height = 10 });
        p.Children.Add(_connectBtn);
        p.Children.Add(_connectMsg);
        _connectBtn.Click += (_, _) => OnConnectClicked();

        return new Grid
        {
            Children = { new Border { Child = Card(p, 360), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } },
        };
    }

    private Control BuildLobbyPanel()
    {
        var refresh = Btn("Obnovit seznam");
        var join = Btn("Vstoupit do vybrané");
        var leave = Btn("Odpojit od serveru");
        _createBtn.Click += (_, _) => _ctl.CreateRoom();
        refresh.Click += (_, _) => _ctl.RefreshRooms();
        join.Click += (_, _) => OnJoinClicked();
        leave.Click += (_, _) => _ctl.Disconnect();

        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (Button b in new[] { _createBtn, join, refresh, leave })
        {
            b.Margin = new Thickness(0, 0, 8, 8);
            buttons.Children.Add(b);
        }

        var p = new StackPanel { Spacing = 10 };
        p.Children.Add(_lobbyTitle);
        p.Children.Add(_lobbyResult);
        p.Children.Add(new TextBlock { Text = "Otevřené místnosti (hra pro 2 hráče)", Foreground = Muted });
        p.Children.Add(_roomList);
        p.Children.Add(_roomEmpty);
        p.Children.Add(buttons);
        _roomList.DoubleTapped += (_, _) => OnJoinClicked();

        return new Grid
        {
            Children = { new Border { Child = Card(p, 600), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } },
        };
    }

    private Control BuildRoomPanel()
    {
        var left = new StackPanel { Spacing = 6 };
        left.Children.Add(_ownCaption);
        left.Children.Add(_ownBoard);
        var right = new StackPanel { Spacing = 6 };
        right.Children.Add(_enemyCaption);
        right.Children.Add(_enemyBoard);

        var boards = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20, HorizontalAlignment = HorizontalAlignment.Center };
        boards.Children.Add(Card(left));
        boards.Children.Add(Card(right));

        var leaveBtn = Btn("Opustit místnost");
        _placeButtons.Children.Add(_dirBtn);
        _placeButtons.Children.Add(_undoBtn);
        _placeButtons.Children.Add(_randomBtn);
        _placeButtons.Children.Add(_readyBtn);
        _placeButtons.Children.Add(leaveBtn);
        _placeButtons.HorizontalAlignment = HorizontalAlignment.Center;

        _dirBtn.Click += (_, _) => _ctl.ToggleDir();
        _undoBtn.Click += (_, _) => _ctl.UndoPlace();
        _randomBtn.Click += (_, _) => _ctl.RandomPlace();
        _readyBtn.Click += (_, _) => _ctl.ConfirmFleet();
        leaveBtn.Click += (_, _) => _ctl.Leave();
        _ownBoard.CellClicked += (x, y) => _ctl.PlaceAt(x, y);
        _enemyBoard.CellClicked += (x, y) => _ctl.Fire(x, y);

        var p = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
        p.Children.Add(_roomTitle);
        p.Children.Add(_roomHint);
        p.Children.Add(boards);
        p.Children.Add(_placeButtons);
        return p;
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
        if (idx < 0 || idx >= _shown.Count)
        {
            _status.Text = "Vyber nejdřív místnost ze seznamu (nebo vytvoř novou).";
            return;
        }
        RoomInfo r = _shown[idx];
        if (r.Players >= 2)
        {
            _status.Text = "Tato místnost je už plná.";
            return;
        }
        _ctl.Join(r.Id);
    }

    // ---------------------------------------------------------------- vykreslení stavu

    private static string PhaseText(RoomInfo r) => r.Phase switch
    {
        'G' => "hra probíhá",
        'P' => "rozmisťují lodě",
        _ => "čeká na soupeře",
    };

    private void Refresh()
    {
        // banner: nedostupnost serveru má přednost před nedostupností soupeře
        bool serverDown = _ctl.ConnState == ConnState.Reconnecting;
        bool oppDown = _ctl.Screen == Screen.Room && _ctl.Opp != null && !_ctl.OppConnected;
        if (serverDown)
        {
            _banner.Background = Brushes.DarkRed;
            int secs = _ctl.OutageSince is { } since ? (int)(DateTime.UtcNow - since).TotalSeconds : 0;
            _bannerText.Text = $"Server je nedostupný. Spojení ztraceno, připojuji znovu ... ({secs} s)";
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
        _headerInfo.Text = _ctl.Screen == Screen.Connect ? "" : "Přihlášen jako " + _ctl.Nick;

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
        _lobbyTitle.Text = "Lobby";
        _lobbyResult.Text = _ctl.LastGameResult ?? "";
        _lobbyResult.IsVisible = !string.IsNullOrEmpty(_lobbyResult.Text);
        _lobbyResult.Foreground = (_ctl.LastGameResult ?? "").StartsWith("Vyhrál") ? Brushes.DarkGreen : Brushes.Firebrick;

        // zobrazujeme jen místnosti, které už někdo vytvořil (je v nich aspoň jeden hráč)
        List<RoomInfo> shown = _ctl.Rooms.Where(r => r.Players > 0).ToList();
        var items = shown.Select(r => $"Místnost {r.Id}   •   hráči {r.Players}/2   •   {PhaseText(r)}").ToList();
        _roomEmpty.IsVisible = items.Count == 0;
        _roomList.IsVisible = items.Count > 0;
        _createBtn.IsEnabled = _ctl.Rooms.Count == 0 || _ctl.Rooms.Any(r => r.Players == 0);

        string sig = string.Join("|", items);
        _shown = shown;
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
        _roomTitle.Text = $"Místnost {_ctl.RoomId}   |   Ty: {_ctl.Nick}   |   Soupeř: {_ctl.Opp ?? "(čeká se)"}";
        _ownCaption.Text = "Moje loďstvo";
        _enemyCaption.Text = "Moře soupeře" + (_ctl.Phase == RoomPhase.Playing ? (_ctl.MyTurn ? "  -  klikni a střílej!" : "  -  na tahu je soupeř") : "");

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
            RoomPhase.Waiting => "Místnost je vytvořená. Čekám, až do ní vstoupí soupeř.",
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
