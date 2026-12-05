using System.IO;

namespace AudioPlayer.Core;

/// <summary>Registo simples em ficheiro. Nunca lança exceções.</summary>
public static class Log
{
    private static readonly object Gate = new();
    public static string FilePath => Path.Combine(AppPaths.Data, "audioplayer.log");

    public static void Info(string msg) => Write("INFO", msg);
    public static void Error(string where, Exception ex) => Write("ERROR", $"{where}: {ex}");

    private static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
            {
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 2_000_000) fi.Delete();
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {msg}{Environment.NewLine}");
            }
        }
        catch { /* nunca falhar por causa do log */ }
    }
}

public static class AppPaths
{
    public static string Data { get; } = Ensure(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioPlayer"));
    public static string Tools => Ensure(Path.Combine(Data, "tools"));
    public static string Cache => Ensure(Path.Combine(Data, "cache"));
    public static string SettingsFile => Path.Combine(Data, "settings.json");
    public static string DefaultDownloads => Ensure(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "AUDIOPLAYER"));

    public static string Ensure(string dir)
    {
        try { Directory.CreateDirectory(dir); } catch { }
        return dir;
    }
}
