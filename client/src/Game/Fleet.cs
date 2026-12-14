namespace Lode.Game;

public enum Dir { H, V }

/// <summary>Jedna loď na desce: levý horní konec, směr a délka.</summary>
public readonly record struct ShipPlacement(int X, int Y, Dir Dir, int Len)
{
    public IEnumerable<(int X, int Y)> Cells()
    {
        for (int k = 0; k < Len; k++)
            yield return (X + (Dir == Dir.H ? k : 0), Y + (Dir == Dir.V ? k : 0));
    }

    /// <summary>Tvar pro protokol: x:y:H|V:délka</summary>
    public string Encode() => $"{X}:{Y}:{(Dir == Dir.H ? 'H' : 'V')}:{Len}";
}

/// <summary>Pravidla rozmístění flotily (stejná jako na serveru).</summary>
public static class Fleet
{
    public const int Size = 10;

    /// <summary>Flotila: jedna čtyřka, dvě trojky, tři dvojky, čtyři jedničky.</summary>
    public static readonly int[] Lengths = { 4, 3, 3, 2, 2, 2, 1, 1, 1, 1 };

    /// <summary>Lze loď přidat? (uvnitř desky, bez překryvu a bez dotyku i přes roh)</summary>
    public static bool CanAdd(IReadOnlyList<ShipPlacement> existing, ShipPlacement s)
    {
        foreach (var (x, y) in s.Cells())
        {
            if (x < 0 || x >= Size || y < 0 || y >= Size)
                return false;
            foreach (ShipPlacement o in existing)
                foreach (var (ox, oy) in o.Cells())
                    if (Math.Abs(ox - x) <= 1 && Math.Abs(oy - y) <= 1)
                        return false;
        }
        return true;
    }

    /// <summary>Náhodné platné rozmístění celé flotily.</summary>
    public static List<ShipPlacement> RandomFleet(Random rnd)
    {
        while (true)
        {
            var list = new List<ShipPlacement>();
            bool ok = true;
            foreach (int len in Lengths)
            {
                bool placed = false;
                for (int t = 0; t < 500 && !placed; t++)
                {
                    var s = new ShipPlacement(rnd.Next(Size), rnd.Next(Size), rnd.Next(2) == 0 ? Dir.H : Dir.V, len);
                    if (CanAdd(list, s))
                    {
                        list.Add(s);
                        placed = true;
                    }
                }
                if (!placed)
                {
                    ok = false;
                    break;
                }
            }
            if (ok)
                return list;
        }
    }
}
