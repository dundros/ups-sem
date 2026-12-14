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
