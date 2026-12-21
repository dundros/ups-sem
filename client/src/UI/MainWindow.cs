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
/// Všechny hlášky uživateli se zobrazují na jednom místě: v oblasti upozornění pod záhlavím
/// (trvalé upozornění na výpadek + jedna aktuální hláška z GameController.CurrentNotice).
/// Texty jsou v Strings.cs, vzhled v Ui.cs.
/// </summary>
public sealed class MainWindow : Window
{
    private readonly GameController _ctl;

    // záhlaví a upozornění
    private readonly Ui.Badge _nickBadge = new("", BadgeKind.Accent) { IsVisible = false };
    private readonly Ui.AlertBar _outageBar = new();
    private readonly Ui.AlertBar _noticeBar = new();

    // obrazovka připojení
    private readonly Control _connectPanel;
    private readonly Ui.Field _hostField = new(Txt.HostLabel, "127.0.0.1", Txt.HostHint);
    private readonly Ui.Field _portField = new(Txt.PortLabel, "10000", Txt.PortHint);
    private readonly Ui.Field _nickField = new(Txt.NickLabel, "", Txt.NickHint, 16);
    private readonly Button _connectBtn = Ui.Btn(Txt.ConnectButton, BtnKind.Primary);

    // lobby
    private readonly Control _lobbyPanel;
    private readonly StackPanel _roomRows = new() { Spacing = 8 };
    private readonly Control _roomEmpty;
    private readonly Button _createBtn = Ui.Btn(Txt.CreateRoomButton, BtnKind.Primary);
    private string _roomSignature = "";

    // místnost
    private readonly Control _roomPanel;
    private readonly TextBlock _roomValue = new();
    private readonly TextBlock _youValue = new();
    private readonly TextBlock _oppValue = new();
    private readonly TextBlock _roomHint = new() { TextWrapping = TextWrapping.Wrap, Foreground = Ui.TextPlaceholder };
    private readonly BoardView _ownBoard = new();
    private readonly BoardView _enemyBoard = new();
    private readonly Ui.Badge _turnBadge = new("", BadgeKind.Neutral) { IsVisible = false };
    private readonly Button _dirBtn = Ui.Btn(Txt.DirHorizontal);
    private readonly Button _undoBtn = Ui.Btn(Txt.UndoButton);
    private readonly Button _randomBtn = Ui.Btn(Txt.RandomButton);
    private readonly Button _readyBtn = Ui.Btn(Txt.ReadyButton, BtnKind.Primary);

    public MainWindow()
    {
        Title = Txt.AppTitle;
        Width = 880;
        Height = 760;
        MinWidth = 860;
        MinHeight = 720;
        Background = Ui.PageBg;
        Foreground = Ui.TextPrimary;
        FontFamily = Ui.Font;
        FontSize = 14;

        Ui.AddStyles(Styles);

        _ctl = new GameController(a => Dispatcher.UIThread.Post(a));
        _ctl.Changed += Refresh;
        // počítadlo výpadku se překresluje každou sekundu (zprávy o stavu spojení chodí jen při pokusu o připojení)
        var outageTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        outageTimer.Tick += (_, _) => { if (_ctl.ConnState == ConnState.Reconnecting) Refresh(); };
        outageTimer.Start();

        _roomEmpty = BuildEmptyState();
        _connectPanel = BuildConnectPanel();
        _lobbyPanel = BuildLobbyPanel();
        _roomPanel = BuildRoomPanel();
        Content = BuildLayout();
        Closing += (_, _) => _ctl.Shutdown();
        Refresh();
    }

    // ---------------------------------------------------------------- sestavení GUI

    private Control BuildLayout()
    {
        var logo = new TextBlock
        {
            Text = Txt.Logo,
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var headerRow = new DockPanel();
        DockPanel.SetDock(_nickBadge, Dock.Right);
        headerRow.Children.Add(_nickBadge);
        headerRow.Children.Add(logo);
        var header = new Border
        {
            Background = Ui.Surface,
            BorderBrush = Ui.BorderDefault,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(24, 0),
            Height = 60,
            Child = headerRow,
        };

        var alerts = new StackPanel { Spacing = 8, Margin = new Thickness(24, 16, 24, 0) };
        alerts.Children.Add(_outageBar);
        alerts.Children.Add(_noticeBar);

        var center = new Grid();
        center.Children.Add(_connectPanel);
        center.Children.Add(_lobbyPanel);
        center.Children.Add(_roomPanel);

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(alerts, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(alerts);
        root.Children.Add(center);
        return root;
    }

    private static Control Centered(Control card) => new Grid
    {
        Children = { new Border { Child = card, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } },
    };

    private Control BuildConnectPanel()
    {
        var p = new StackPanel { Spacing = 16 };
        p.Children.Add(Ui.Heading(Txt.ConnectTitle));
        p.Children.Add(_hostField);
        p.Children.Add(_portField);
        p.Children.Add(_nickField);
        _connectBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        p.Children.Add(_connectBtn);
        _connectBtn.Click += (_, _) => OnConnectClicked();
        return Centered(Ui.Card(p, 400));
    }

    private Control BuildEmptyState()
    {
        var p = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 24) };
        p.Children.Add(new TextBlock { Text = Txt.LobbyEmptyTitle, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        p.Children.Add(new TextBlock { Text = Txt.LobbyEmptyText, Foreground = Ui.TextPlaceholder, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        return p;
    }

    private Control BuildLobbyPanel()
    {
        var refresh = Ui.Btn(Txt.RefreshButton);
        var leave = Ui.Btn(Txt.DisconnectButton, BtnKind.Text);
        _createBtn.Click += (_, _) => _ctl.CreateRoom();
        refresh.Click += (_, _) => _ctl.RefreshRooms();
        leave.Click += (_, _) => _ctl.Disconnect();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_createBtn);
        buttons.Children.Add(refresh);
        buttons.Children.Add(leave);

        var list = new ScrollViewer
        {
            MaxHeight = 300,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = _roomRows,
        };

        var p = new StackPanel { Spacing = 16 };
        var titles = new StackPanel { Spacing = 2 };
        titles.Children.Add(Ui.Heading(Txt.LobbyTitle));
        titles.Children.Add(Ui.Muted(Txt.LobbySubtitle));
        p.Children.Add(titles);
        p.Children.Add(list);
        p.Children.Add(_roomEmpty);
        p.Children.Add(buttons);
        return Centered(Ui.Card(p, 600));
    }

    private static Control InfoCell(string label, TextBlock value)
    {
        value.FontWeight = FontWeight.SemiBold;
        var s = new StackPanel { Spacing = 2 };
        s.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = Ui.TextPlaceholder });
        s.Children.Add(value);
        return s;
    }

    private static Control BoardCard(string title, BoardView board, Control? badge)
    {
        var head = new DockPanel();
        if (badge != null)
        {
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);
        }
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var p = new StackPanel { Spacing = 12 };
        p.Children.Add(head);
        p.Children.Add(board);
        return Ui.Card(p);
    }

    private Control BuildRoomPanel()
    {
        var info = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 40 };
        info.Children.Add(InfoCell(Txt.RoomInfoRoom, _roomValue));
        info.Children.Add(InfoCell(Txt.RoomInfoYou, _youValue));
        info.Children.Add(InfoCell(Txt.RoomInfoOpp, _oppValue));

        var boards = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, HorizontalAlignment = HorizontalAlignment.Center };
        boards.Children.Add(BoardCard(Txt.OwnBoard, _ownBoard, null));
        boards.Children.Add(BoardCard(Txt.EnemyBoard, _enemyBoard, _turnBadge));

        var leaveBtn = Ui.Btn(Txt.LeaveButton, BtnKind.Danger);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        actions.Children.Add(_dirBtn);
        actions.Children.Add(_undoBtn);
        actions.Children.Add(_randomBtn);
        actions.Children.Add(_readyBtn);
        actions.Children.Add(leaveBtn);

        _dirBtn.Click += (_, _) => _ctl.ToggleDir();
        _undoBtn.Click += (_, _) => _ctl.UndoPlace();
        _randomBtn.Click += (_, _) => _ctl.RandomPlace();
        _readyBtn.Click += (_, _) => _ctl.ConfirmFleet();
        leaveBtn.Click += (_, _) => _ctl.Leave();
        _ownBoard.CellClicked += (x, y) => _ctl.PlaceAt(x, y);
        _enemyBoard.CellClicked += (x, y) => _ctl.Fire(x, y);

        var p = new StackPanel { Margin = new Thickness(24, 16), Spacing = 16 };
        p.Children.Add(Ui.Card(new StackPanel { Spacing = 12, Children = { info, _roomHint } }, double.NaN, 16));
        p.Children.Add(boards);
        p.Children.Add(actions);
        return p;
    }

    // ---------------------------------------------------------------- akce

    private void OnConnectClicked()
    {
        _hostField.SetError(null);
        _portField.SetError(null);
        _nickField.SetError(null);
        ConnectError? err = _ctl.Connect(_hostField.Value, _portField.Value, _nickField.Value);
        if (err == null)
            return;
        switch (err.Field)
        {
            case ConnectField.Host: _hostField.SetError(err.Text); break;
            case ConnectField.Port: _portField.SetError(err.Text); break;
            default: _nickField.SetError(err.Text); break;
        }
    }

    // ---------------------------------------------------------------- vykreslení stavu

    private static string PhaseText(RoomInfo r) => r.Phase switch
    {
        'G' => Txt.PhasePlaying,
        'P' => Txt.PhasePlacing,
        _ => Txt.PhaseWaiting,
    };

    private static BadgeKind PhaseKind(RoomInfo r) => r.Phase switch
    {
        'G' => BadgeKind.Warning,
        'P' => BadgeKind.Neutral,
        _ => BadgeKind.Accent,
    };

    private void RefreshAlerts()
    {
        // trvalé upozornění: nedostupnost serveru má přednost před nedostupností soupeře
        bool serverDown = _ctl.ConnState == ConnState.Reconnecting;
        bool oppDown = _ctl.Screen == Screen.Room && _ctl.Opp != null && !_ctl.OppConnected;
        if (serverDown)
        {
            int secs = _ctl.OutageSince is { } since ? (int)(DateTime.UtcNow - since).TotalSeconds : 0;
            _outageBar.Show(NoticeKind.Error, Txt.ServerDownTitle, Txt.ServerDownText(secs));
        }
        else if (oppDown)
        {
            _outageBar.Show(NoticeKind.Warning, Txt.OppDownTitle(_ctl.Opp!), Txt.OppDownText);
        }
        else
        {
            _outageBar.Hide();
        }

        // jedna aktuální hláška; při výpadku serveru ji nahrazuje trvalé upozornění
        Notice? n = serverDown ? null : _ctl.CurrentNotice;
        if (n == null)
            _noticeBar.Hide();
        else
            _noticeBar.Show(n.Kind, n.Title, n.Text, Txt.DismissButton, _ctl.DismissNotice);
    }

    private void Refresh()
    {
        RefreshAlerts();

        _connectPanel.IsVisible = _ctl.Screen == Screen.Connect;
        _lobbyPanel.IsVisible = _ctl.Screen == Screen.Lobby;
        _roomPanel.IsVisible = _ctl.Screen == Screen.Room;
        _nickBadge.IsVisible = _ctl.Screen != Screen.Connect;
        _nickBadge.Set(Txt.LoggedIn(_ctl.Nick), BadgeKind.Accent);

        if (_ctl.Screen == Screen.Connect)
            _connectBtn.IsEnabled = _ctl.ConnState != ConnState.Connecting;
        if (_ctl.Screen == Screen.Lobby)
            RefreshLobby();
        if (_ctl.Screen == Screen.Room)
            RefreshRoom();
    }

    private Control RoomRow(RoomInfo r)
    {
        bool full = r.Players >= 2;
        var left = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(new TextBlock { Text = Txt.RoomName(r.Id), FontWeight = FontWeight.SemiBold });
        left.Children.Add(new TextBlock { Text = Txt.RoomPlayersLabel + " " + Txt.RoomPlayers(r.Players), FontSize = 12, Foreground = Ui.TextPlaceholder });

        var badge = new Ui.Badge(PhaseText(r), PhaseKind(r)) { Margin = new Thickness(0, 0, 16, 0) };
        var join = Ui.Btn(full ? Txt.RoomFullButton : Txt.JoinButton, full ? BtnKind.Secondary : BtnKind.Primary);
        join.IsEnabled = !full;
        int id = r.Id;
        join.Click += (_, _) => _ctl.Join(id);

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(badge, 1);
        Grid.SetColumn(join, 2);
        row.Children.Add(left);
        row.Children.Add(badge);
        row.Children.Add(join);

        return new Border
        {
            Background = Ui.Surface,
            BorderBrush = Ui.BorderDefault,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 12),
            Child = row,
        };
    }

    private void RefreshLobby()
    {
        // zobrazujeme jen místnosti, které už někdo vytvořil (je v nich aspoň jeden hráč)
        List<RoomInfo> shown = _ctl.Rooms.Where(r => r.Players > 0).ToList();
        _roomEmpty.IsVisible = shown.Count == 0;
        _createBtn.IsEnabled = _ctl.Rooms.Count == 0 || _ctl.Rooms.Any(r => r.Players == 0);

        string sig = string.Join("|", shown.Select(r => $"{r.Id}:{r.Players}:{r.Phase}"));
        if (sig != _roomSignature)                     // seznam překreslíme jen při změně
        {
            _roomRows.Children.Clear();
            foreach (RoomInfo r in shown)
                _roomRows.Children.Add(RoomRow(r));
            _roomSignature = sig;
        }
    }

    private void RefreshRoom()
    {
        _roomValue.Text = _ctl.RoomId.ToString();
        _youValue.Text = _ctl.Nick;
        _oppValue.Text = _ctl.Opp ?? Txt.OppWaiting;

        _ownBoard.Cells = _ctl.OwnView();
        _enemyBoard.Cells = _ctl.Enemy;
        _enemyBoard.Active = _ctl.Phase == RoomPhase.Playing && _ctl.MyTurn && _ctl.OppConnected;
        _ownBoard.Active = true;

        bool playing = _ctl.Phase == RoomPhase.Playing;
        _turnBadge.IsVisible = playing;
        if (playing)
            _turnBadge.Set(_ctl.MyTurn ? Txt.TurnYou : Txt.TurnOpp, _ctl.MyTurn ? BadgeKind.Accent : BadgeKind.Neutral);

        bool placing = _ctl.Phase == RoomPhase.Placing && !_ctl.Placed;
        _dirBtn.IsVisible = _undoBtn.IsVisible = _randomBtn.IsVisible = _readyBtn.IsVisible = placing;
        _dirBtn.Content = _ctl.DraftDir == Dir.H ? Txt.DirHorizontal : Txt.DirVertical;
        _readyBtn.IsEnabled = _ctl.Draft.Count == Fleet.Lengths.Length;

        _roomHint.Text = _ctl.Phase switch
        {
            RoomPhase.Waiting => Txt.HintWaiting,
            RoomPhase.Placing when _ctl.Placed => _ctl.OppReady ? Txt.HintStarting : Txt.HintPlacedWaiting,
            RoomPhase.Placing => _ctl.NextShipLen > 0
                ? Txt.HintPlacing(_ctl.NextShipLen, Fleet.Lengths.Length - _ctl.Draft.Count)
                : Txt.HintFleetComplete,
            _ => _ctl.MyTurn ? Txt.HintYourTurn : Txt.HintOppTurn,
        };
    }
}
