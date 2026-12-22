using System.Globalization;
using System.Text;

namespace Lode.Net;

/// <summary>Jedna zpráva protokolu: příkaz + argumenty (řádek "LODE CMD arg1 arg2 ...").</summary>
public sealed record Message(string Cmd, string[] Args);

/// <summary>Formát a validace textového protokolu (viz dokumentace protokolu).</summary>
public static class Protocol
{
    public const string Magic = "LODE";
    public const int MaxLine = 1024;
    public const int MaxNick = 16;

    /// <summary>Rozparsuje jeden řádek (bez LF). Vrací null, pokud porušuje formát.</summary>
    public static Message? Parse(string line)
    {
        if (line.Length == 0 || line.Length > MaxLine)
            return null;
        foreach (char ch in line)
            if (ch < 0x20 || ch > 0x7E)
                return null;

        string[] parts = line.Split(' ');
        if (parts.Length < 2 || parts[0] != Magic)
            return null;
        foreach (string p in parts)
            if (p.Length == 0)
                return null;

        string[] args = new string[parts.Length - 2];
        Array.Copy(parts, 2, args, 0, args.Length);
        return new Message(parts[1], args);
    }

    private static bool IsInt(string s, int min, int max)
    {
        if (s.Length == 0 || s.Length > 9)
            return false;
        foreach (char c in s)
            if (c < '0' || c > '9')
                return false;
        int v = int.Parse(s, CultureInfo.InvariantCulture);
        return v >= min && v <= max;
    }

    private static bool NickOrDash(string s) => s == "-" || ValidNick(s);

    /// <summary>
    /// Zkontroluje obsah zprávy od serveru: známý příkaz, počet argumentů a jejich hodnoty
    /// (např. HELLO_OK smí mít jen LOBBY nebo RESUME). Nevyhovující zpráva je nevalidní.
    /// </summary>
    public static bool ValidServerMessage(Message m)
    {
        string[] a = m.Args;
        switch (m.Cmd)
        {
            case "HELLO_OK":
                return a.Length == 2 && ValidNick(a[0]) && (a[1] == "LOBBY" || a[1] == "RESUME");

            case "ROOMS":
                if (a.Length < 1 || !IsInt(a[0], 0, 1000))
                    return false;
                for (int i = 1; i < a.Length; i++)
                {
                    string[] p = a[i].Split(':');
                    if (p.Length != 3 || !IsInt(p[0], 1, 1000) || !IsInt(p[1], 0, 2)
                        || (p[2] != "W" && p[2] != "P" && p[2] != "G"))
                        return false;
                }
                return true;

            case "JOINED":
                return a.Length == 2 && IsInt(a[0], 1, 1000) && NickOrDash(a[1]);

            case "OPP_JOINED":
            case "START":
            case "TURN":
                return a.Length == 1 && ValidNick(a[0]);

            case "OPP_LEFT":
            case "OPP_READY":
            case "PLACED":
            case "LEFT":
            case "PONG":
            case "BYE_OK":
            case "OPP_DISCONNECTED":
            case "OPP_RECONNECTED":
            case "SYNC_END":
                return a.Length == 0;

            case "RESULT":
            case "SHOT":
                if (a.Length < 3 || !IsInt(a[0], 0, 9) || !IsInt(a[1], 0, 9))
                    return false;
                if (a[2] == "MISS" || a[2] == "HIT")
                    return a.Length == 3;
                return a[2] == "SUNK" && a.Length == 7 && IsInt(a[3], 0, 9) && IsInt(a[4], 0, 9)
                       && (a[5] == "H" || a[5] == "V") && IsInt(a[6], 1, 4);

            case "GAMEOVER":
                return a.Length == 2 && ValidNick(a[0])
                       && (a[1] == "FLEET" || a[1] == "FORFEIT" || a[1] == "TIMEOUT");

            case "SNAP":
                return a.Length == 6 && IsInt(a[0], 1, 1000)
                       && (a[1] == "WAITING" || a[1] == "PLACING" || a[1] == "PLAYING")
                       && NickOrDash(a[2]) && IsInt(a[3], 0, 1) && IsInt(a[4], 0, 1) && NickOrDash(a[5]);

            case "SYNC_OWN":
            case "SYNC_ENEMY":
                return a.Length == 1 && a[0].Length == 100;

            case "ERR":
                return a.Length == 2 && IsInt(a[0], 1, 99) && a[1].Length > 0;

            default:
                return false;
        }
    }

    /// <summary>Sestaví řádek zprávy (bez LF).</summary>
    public static string Build(string cmd, params object[] args)
    {
        var sb = new StringBuilder(Magic).Append(' ').Append(cmd);
        foreach (object a in args)
            sb.Append(' ').Append(Convert.ToString(a, CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    /// <summary>Přezdívka: 1-16 znaků [A-Za-z0-9_].</summary>
    public static bool ValidNick(string nick)
    {
        if (nick.Length < 1 || nick.Length > MaxNick)
            return false;
        foreach (char c in nick)
        {
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
            if (!ok)
                return false;
        }
        return true;
    }
}
