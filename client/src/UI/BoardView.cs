using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Lode.UI;

/// <summary>
/// Vlastní ovládací prvek: mřížka 10x10. Znaky: '.' voda, 'S' loď, 'X' zásah, '#' potopená, 'o' minutí.
/// Kliknutí na políčko vyvolá událost CellClicked(x, y).
/// </summary>
public sealed class BoardView : Control
{
    private const int N = 10;
    private static readonly IBrush Water = new SolidColorBrush(Color.Parse("#D6ECFF"));
    private static readonly IBrush Ship = new SolidColorBrush(Color.Parse("#4A5568"));
    private static readonly IBrush Hit = new SolidColorBrush(Color.Parse("#E53E3E"));
    private static readonly IBrush Sunk = new SolidColorBrush(Color.Parse("#7B1E1E"));
    private static readonly IBrush Miss = new SolidColorBrush(Color.Parse("#718096"));
    private static readonly IBrush Dimmed = new SolidColorBrush(Color.Parse("#80FFFFFF"));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#7FA8D1")), 1);

    private char[] _cells = new string('.', N * N).ToCharArray();
    private bool _active = true;

    public BoardView()
    {
        Width = 330;
        Height = 330;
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

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double cs = Math.Min(Bounds.Width, Bounds.Height) / N;
        context.DrawRectangle(Water, null, new Rect(0, 0, cs * N, cs * N));

        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                char c = _cells[y * N + x];
                var r = new Rect(x * cs + 1, y * cs + 1, cs - 2, cs - 2);
                switch (c)
                {
                    case 'S': context.DrawRectangle(Ship, null, r); break;
                    case 'X': context.DrawRectangle(Hit, null, r); break;
                    case '#': context.DrawRectangle(Sunk, null, r); break;
                    case 'o':
                        context.DrawEllipse(Miss, null, new Point(x * cs + cs / 2, y * cs + cs / 2), cs / 6, cs / 6);
                        break;
                }
            }
        }

        for (int i = 0; i <= N; i++)
        {
            context.DrawLine(GridPen, new Point(i * cs, 0), new Point(i * cs, N * cs));
            context.DrawLine(GridPen, new Point(0, i * cs), new Point(N * cs, i * cs));
        }

        if (!_active)
            context.DrawRectangle(Dimmed, null, new Rect(0, 0, cs * N, cs * N));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        double cs = Math.Min(Bounds.Width, Bounds.Height) / N;
        if (cs <= 0)
            return;
        Point p = e.GetPosition(this);
        int x = (int)(p.X / cs), y = (int)(p.Y / cs);
        if (p.X >= 0 && p.Y >= 0 && x >= 0 && x < N && y >= 0 && y < N)
            CellClicked?.Invoke(x, y);
    }
}
