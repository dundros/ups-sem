using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Lode.Game;
using AvPath = Avalonia.Controls.Shapes.Path;

namespace Lode.UI;

public enum BtnKind { Primary, Secondary, Text, Danger }
public enum BadgeKind { Accent, Neutral, Success, Warning, Error }

/// <summary>
/// Vzhled klienta převzatý z designu MediCzech (Figma "MediCzech_app", stránka "Komponenty v2"):
/// barevné tokeny, zaoblení 4/6/8, výška ovládacích prvků 36, mezery 8/12/16 a základní komponenty
/// (tlačítko, pole formuláře, štítek, lišta upozornění, karta).
/// </summary>
public static class Ui
{
    private static IBrush Hex(string hex) => new SolidColorBrush(Color.Parse(hex));

    // --- barvy (názvy podle tokenů ve Figmě; alfa kanál je u Avalonie na začátku: #AARRGGBB)
    public static readonly IBrush PageBg = Hex("#F5F7F9");
    public static readonly IBrush Surface = Brushes.White;
    public static readonly IBrush TextPrimary = Hex("#0A1828");
    public static readonly IBrush TextPlaceholder = Hex("#6C747E");
    public static readonly IBrush IconDefault = Hex("#545D69");
    public static readonly IBrush BorderDefault = Hex("#1A0A1828");    // ohraničení/výchozí
    public static readonly IBrush BorderStrong = Hex("#330A1828");     // ohraničení/silné
    public static readonly IBrush Accent = Hex("#00ACD8");             // pozadí/akcent
    public static readonly IBrush AccentHover = Hex("#0098BE");
    public static readonly IBrush AccentPressed = Hex("#0086A8");
    public static readonly IBrush AccentDisabled = Hex("#7FD5EB");
    public static readonly IBrush AccentText = Hex("#007FA3");         // text/akcent
    public static readonly IBrush AccentSoft = Hex("#E0F5FA");         // pozadí/akcent-jemné
    public static readonly IBrush Error = Hex("#C62828");              // stav/chyba
    public static readonly IBrush ErrorBg = Hex("#FDE8E8");            // stav/chyba-pozadí
    public static readonly IBrush Success = Hex("#23BF88");            // stav/úspěch
    public static readonly IBrush SuccessBg = Hex("#E5F6ED");          // stav/úspěch-pozadí
    public static readonly IBrush SuccessText = Hex("#16795A");
    public static readonly IBrush WarningBg = Hex("#FFF3DE");          // stav/varování-pozadí
    public static readonly IBrush WarningText = Hex("#8A5A00");
    public static readonly IBrush NeutralBg = Hex("#EEF1F4");
    public static readonly IBrush HoverSurface = Hex("#F2F5F7");
    public static readonly IBrush PressedSurface = Hex("#E8EDF1");

    public static readonly FontFamily Font =
        new("Plus Jakarta Sans, Inter, Segoe UI, Roboto, Helvetica, Arial, sans-serif");

    public const double ControlHeight = 36;

    // ------------------------------------------------------------ texty

    public static TextBlock Heading(string text, double size = 20) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = FontWeight.SemiBold,
        TextWrapping = TextWrapping.Wrap,
    };

    public static TextBlock Muted(string text, double size = 14) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = TextPlaceholder,
        TextWrapping = TextWrapping.Wrap,
    };

    // ------------------------------------------------------------ karta

    public static Border Card(Control child, double width = double.NaN, double padding = 20) => new()
    {
        Background = Surface,
        BorderBrush = BorderDefault,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(padding),
        Width = width,
        Child = child,
    };

    // ------------------------------------------------------------ tlačítko

    public static Button Btn(string text, BtnKind kind = BtnKind.Secondary)
    {
        var b = new Button
        {
            Content = text,
            Height = ControlHeight,
            MinHeight = ControlHeight,
            Padding = new Thickness(16, 0),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        b.Classes.Add(kind.ToString().ToLowerInvariant());
        return b;
    }

    /// <summary>Styly tlačítek (barvy ve stavech: výchozí, najetí myší, stisk, zakázáno).</summary>
    public static void AddStyles(Styles styles)
    {
        AddKind(styles, "primary", Accent, Brushes.White, Brushes.Transparent,
                AccentHover, AccentPressed, AccentDisabled, Brushes.White);
        AddKind(styles, "secondary", Surface, TextPrimary, BorderStrong,
                HoverSurface, PressedSurface, Surface, TextPlaceholder);
        AddKind(styles, "text", Brushes.Transparent, AccentText, Brushes.Transparent,
                AccentSoft, AccentSoft, Brushes.Transparent, TextPlaceholder);
        AddKind(styles, "danger", Surface, Error, BorderStrong,
                ErrorBg, ErrorBg, Surface, TextPlaceholder);
    }

    private static Style PresenterStyle(Func<Selector?, Selector> selector, IBrush bg, IBrush fg, IBrush border) =>
        new(selector)
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, bg),
                new Setter(ContentPresenter.ForegroundProperty, fg),
                new Setter(ContentPresenter.BorderBrushProperty, border),
            },
        };

    private static void AddKind(Styles s, string cls, IBrush bg, IBrush fg, IBrush border,
                                IBrush hoverBg, IBrush pressedBg, IBrush disabledBg, IBrush disabledFg)
    {
        s.Add(PresenterStyle(x => x.OfType<Button>().Class(cls).Template().OfType<ContentPresenter>(),
                             bg, fg, border));
        s.Add(PresenterStyle(x => x.OfType<Button>().Class(cls).Class(":pointerover").Template().OfType<ContentPresenter>(),
                             hoverBg, fg, border));
        s.Add(PresenterStyle(x => x.OfType<Button>().Class(cls).Class(":pressed").Template().OfType<ContentPresenter>(),
                             pressedBg, fg, border));
        s.Add(PresenterStyle(x => x.OfType<Button>().Class(cls).Class(":disabled").Template().OfType<ContentPresenter>(),
                             disabledBg, disabledFg, border));
    }

    // ------------------------------------------------------------ štítek

    public sealed class Badge : Border
    {
        private readonly TextBlock _text = new() { FontSize = 12, FontWeight = FontWeight.SemiBold };

        public Badge(string text = "", BadgeKind kind = BadgeKind.Neutral)
        {
            CornerRadius = new CornerRadius(4);
            Padding = new Thickness(8, 2);
            VerticalAlignment = VerticalAlignment.Center;
            Child = _text;
            Set(text, kind);
        }

        public void Set(string text, BadgeKind kind)
        {
            _text.Text = text;
            switch (kind)
            {
                case BadgeKind.Accent:
                    Background = AccentSoft;
                    _text.Foreground = AccentText;
                    break;
                case BadgeKind.Success:
                    Background = SuccessBg;
                    _text.Foreground = SuccessText;
                    break;
                case BadgeKind.Warning:
                    Background = WarningBg;
                    _text.Foreground = WarningText;
                    break;
                case BadgeKind.Error:
                    Background = ErrorBg;
                    _text.Foreground = Error;
                    break;
                default:
                    Background = NeutralBg;
                    _text.Foreground = IconDefault;
                    break;
            }
        }
    }

    // ------------------------------------------------------------ pole formuláře

    /// <summary>Popisek, vstup a pod ním nápověda; při chybě červené ohraničení a chybová zpráva.</summary>
    public sealed class Field : StackPanel
    {
        private readonly TextBlock _message = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        private readonly string _hint;
        private bool _hasError;

        public TextBox Input { get; }

        public Field(string label, string text, string hint, int maxLength = 0)
        {
            Spacing = 6;
            _hint = hint;
            Input = new TextBox
            {
                Text = text,
                Height = ControlHeight,
                MinHeight = ControlHeight,
                Padding = new Thickness(12, 0),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Background = Surface,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            if (maxLength > 0)
                Input.MaxLength = maxLength;
            Input.TextChanged += (_, _) =>
            {
                if (_hasError)
                    SetError(null);
            };

            Children.Add(new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold });
            Children.Add(Input);
            Children.Add(_message);
            SetError(null);
        }

        public string Value => Input.Text ?? "";

        public void SetError(string? error)
        {
            _hasError = error != null;
            Input.BorderBrush = _hasError ? Error : BorderStrong;
            _message.Text = error ?? _hint;
            _message.Foreground = _hasError ? Error : TextPlaceholder;
            _message.FontWeight = _hasError ? FontWeight.SemiBold : FontWeight.Medium;
            _message.IsVisible = !string.IsNullOrEmpty(_message.Text);
        }
    }

    // ------------------------------------------------------------ lišta upozornění

    /// <summary>Lišta upozornění (info / úspěch / varování / chyba) s ikonou, nadpisem, popisem a volitelnou akcí.</summary>
    public sealed class AlertBar : Border
    {
        private readonly Border _iconHost = new()
        {
            Width = 20,
            Height = 20,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 12, 0),
        };
        private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _text = new() { TextWrapping = TextWrapping.Wrap };
        private readonly Button _action = Btn("", BtnKind.Secondary);
        private Action? _onAction;
        private NoticeKind? _kind;

        public AlertBar()
        {
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(16, 12);
            IsVisible = false;

            var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(_title);
            texts.Children.Add(_text);

            _action.Margin = new Thickness(12, 0, 0, 0);
            _action.VerticalAlignment = VerticalAlignment.Center;
            _action.Click += (_, _) => _onAction?.Invoke();

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            Grid.SetColumn(_iconHost, 0);
            Grid.SetColumn(texts, 1);
            Grid.SetColumn(_action, 2);
            grid.Children.Add(_iconHost);
            grid.Children.Add(texts);
            grid.Children.Add(_action);
            Child = grid;
        }

        public void Show(NoticeKind kind, string? title, string text, string? actionText = null, Action? onAction = null)
        {
            if (_kind != kind)
            {
                _kind = kind;
                Background = kind switch
                {
                    NoticeKind.Success => SuccessBg,
                    NoticeKind.Warning => WarningBg,
                    NoticeKind.Error => ErrorBg,
                    _ => AccentSoft,
                };
                _iconHost.Child = BuildIcon(kind);
            }
            _title.Text = title ?? "";
            _title.IsVisible = !string.IsNullOrEmpty(title);
            _text.Text = text;
            _text.IsVisible = !string.IsNullOrEmpty(text);
            _onAction = onAction;
            _action.Content = actionText ?? "";
            _action.IsVisible = actionText != null;
            IsVisible = true;
        }

        public void Hide() => IsVisible = false;

        private static Control BuildIcon(NoticeKind kind)
        {
            IBrush stroke = kind switch
            {
                NoticeKind.Error => Error,
                NoticeKind.Info => AccentText,
                _ => TextPrimary,
            };
            var canvas = new Canvas { Width = 20, Height = 20 };

            AvPath Line(string data) => new()
            {
                Data = Geometry.Parse(data),
                Stroke = stroke,
                StrokeThickness = 1.5,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
            };

            if (kind == NoticeKind.Error)
            {
                canvas.Children.Add(Line("M10 2.5 L18 17 L2 17 Z"));
                canvas.Children.Add(Line("M10 8 L10 12"));
                canvas.Children.Add(Line("M10 14.6 L10 14.7"));
                return canvas;
            }

            var ring = new Ellipse { Width = 18, Height = 18, Stroke = stroke, StrokeThickness = 1.5 };
            Canvas.SetLeft(ring, 1);
            Canvas.SetTop(ring, 1);
            canvas.Children.Add(ring);

            switch (kind)
            {
                case NoticeKind.Success:
                    canvas.Children.Add(Line("M6 10.3 L9 13.3 L14.3 7"));
                    break;
                case NoticeKind.Warning:
                    canvas.Children.Add(Line("M10 5.5 L10 11"));
                    canvas.Children.Add(Line("M10 14 L10 14.1"));
                    break;
                default:
                    canvas.Children.Add(Line("M10 9 L10 14"));
                    canvas.Children.Add(Line("M10 6.2 L10 6.3"));
                    break;
            }
            return canvas;
        }
    }
}
