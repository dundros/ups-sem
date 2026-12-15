namespace Lode;

/// <summary>
/// Jednoduchý záznam událostí klienta do souboru lode-client.log (vedle spustitelného souboru).
/// Bezpečný pro volání z více vláken; chyba zápisu klienta nikdy neshodí.
/// </summary>
public static class ClientLog
{
    private static readonly object Gate = new();

    /// <summary>Cesta k logu.</summary>
    public static readonly string Path = System.IO.Path.Combine(AppContext.BaseDirectory, "lode-client.log");

    public static void Info(string msg) => Write("INFO ", msg);
    public static void Warn(string msg) => Write("WARN ", msg);
    public static void Error(string msg) => Write("ERROR", msg);

    private static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
                File.AppendAllText(Path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {msg}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // log je pomocná věc, nesmí způsobit pád aplikace (např. adresář bez práva zápisu)
        }
    }
}
