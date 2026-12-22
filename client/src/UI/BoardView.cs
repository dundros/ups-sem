using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Lode.UI;

/// <summary>
/// Vlastní ovládací prvek: mřížka 10x10 s popisky (A-J, 1-10). Znaky: '.' voda, 'S' loď, 'X' zásah,
/// '#' potopená, 'o' minutí. Kliknutí na políčko vyvolá událost CellClicked(x, y).
/// </summary>
public sealed class BoardView : Control
{
    private const int N = 10;
    private const double Label = 24;            // šířka pruhu s popisky
    private const double CellPx = 34;

    private static readonly IBrush Water = new SolidColorBrush(Color.Parse("#E0F5FA"));
    private static readonly IBrush Ship = new SolidColorBrush(Color.Parse("#545D69"));
    private static readonly IBrush Hit = new SolidColorBrush(Color.Parse("#C62828"));
    private static readonly IBrush Sunk = new SolidColorBrush(Color.Parse("#7A1818"));
    private static readonly IBrush Miss = new SolidColorBrush(Color.Parse("#6C747E"));
    private static readonly IBrush Hover = new SolidColorBrush(Color.Parse("#5500ACD8"));
    private static readonly IBrush Dimmed = new SolidColorBrush(Color.Parse("#99FFFFFF"));
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#545D69"));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#B7DCE8")), 1);
    private static readonly IPen CrossPen = new Pen(Brushes.White, 2.5, lineCap: PenLineCap.Round);

    private char[] _cells = new string('.', N * N).ToCharArray();
    private bool _active = true;
    private int _hx = -1, _hy = -1;

    public BoardView()
    {
        Width = Height = Label + N * CellPx;
    }

    public event Action<int, int>? CellClicked;

    /// <summary>Obsah desky (100 znaků).</summary>
    public char[] Cells
    {
        get => _cells;
        set
        {
            _cells = value;
            InvalidateVisual();
        }
    }

    /// <summary>Neaktivní deska se vykreslí zesvětlená.</summary>
    public bool Active
    {
        get => _active;
        set
        {
            _active = value;
            InvalidateVisual();
        }
    }

    private double CellSize => (Math.Min(Bounds.Width, Bounds.Height) - Label) / N;

    private static void DrawLabel(DrawingContext ctx, string text, double cx, double cy)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                   new Typeface(Ui.Font), 12, LabelBrush);
        ctx.DrawText(ft, new Point(cx - ft.Width / 2, cy - ft.Height / 2));
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double cs = CellSize;
        if (cs <= 0)
            return;

        for (int i = 0; i < N; i++)
        {
            DrawLabel(context, ((char)('A' + i)).ToString(), Label + i * cs + cs / 2, Label / 2);
            DrawLabel(context, (i + 1).ToString(), Label / 2, Label + i * cs + cs / 2);
        }

        context.DrawRectangle(Water, null, new Rect(Label, Label, cs * N, cs * N), 6, 6);

        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                char c = _cells[y * N + x];
                double px = Label + x * cs, py = Label + y * cs;
                var r = new Rect(px + 2, py + 2, cs - 4, cs - 4);
                switch (c)
                {
                    case 'S':
                        context.DrawRectangle(Ship, null, r, 4, 4);
                        break;
                    case 'X':
                    case '#':
                        context.DrawRectangle(c == 'X' ? Hit : Sunk, null, r, 4, 4);
                        double m = cs * 0.3;
                        context.DrawLine(CrossPen, new Point(px + m, py + m), new Point(px + cs - m, py + cs - m));
                        context.DrawLine(CrossPen, new Point(px + cs - m, py + m), new Point(px + m, py + cs - m));
                        break;
                    case 'o':
                        context.DrawEllipse(Miss, null, new Point(px + cs / 2, py + cs / 2), cs / 8, cs / 8);
                        break;
                }
            }
        }

        for (int i = 0; i <= N; i++)
        {
            context.DrawLine(GridPen, new Point(Label + i * cs, Label), new Point(Label + i * cs, Label + N * cs));
            context.DrawLine(GridPen, new Point(Label, Label + i * cs), new Point(Label + N * cs, Label + i * cs));
        }

        if (_active && _hx >= 0 && _hy >= 0)
            context.DrawRectangle(Hover, null, new Rect(Label + _hx * cs + 1, Label + _hy * cs + 1, cs - 2, cs - 2), 3, 3);

        if (!_active)
            context.DrawRectangle(Dimmed, null, new Rect(Label, Label, cs * N, cs * N), 6, 6);
    }

    private bool CellAt(Point p, out int x, out int y)
    {
        double cs = CellSize;
        x = y = -1;
        if (cs <= 0 || p.X < Label || p.Y < Label)
            return false;
        x = (int)((p.X - Label) / cs);
        y = (int)((p.Y - Label) / cs);
        return x < N && y < N;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!CellAt(e.GetPosition(this), out int x, out int y))
            x = y = -1;
        if (x != _hx || y != _hy)
        {
            _hx = x;
            _hy = y;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hx = _hy = -1;
        InvalidateVisual();
    }

    // klik jen přepočítám na políčko, co se s ním stane, řeší controller
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (CellAt(e.GetPosition(this), out int x, out int y))
            CellClicked?.Invoke(x, y);
    }
}
