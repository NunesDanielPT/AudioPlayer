using System.IO;
using AudioPlayer.Core;

namespace AudioPlayer.Models;

/// <summary>Dados técnicos do ficheiro, para o painel de detalhes.</summary>
public sealed class TrackInfo
{
    public string Format { get; init; } = "—";
    public string SampleRate { get; init; } = "—";
    public string Bitrate { get; init; } = "—";
    public string Channels { get; init; } = "—";
    public string Size { get; init; } = "—";
    public string Folder { get; init; } = "";
    public string FileName { get; init; } = "";
    public string Album { get; init; } = "";
    public string Year { get; init; } = "";
    public string Modified { get; init; } = "";

    public static TrackInfo Read(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists) return new TrackInfo { FileName = Path.GetFileName(path), Folder = Path.GetDirectoryName(path) ?? "", Format = "⚠" };
            string fmt = fi.Extension.TrimStart('.').ToUpperInvariant(), sr = "—", br = "—", ch = "—", album = "", year = "";
            try
            {
                using var f = TagLib.File.Create(path);
                var p = f.Properties;
                if (p.AudioSampleRate > 0) sr = $"{p.AudioSampleRate / 1000.0:0.#} kHz" + (p.BitsPerSample > 0 ? $" · {p.BitsPerSample} bit" : "");
                if (p.AudioBitrate > 0) br = $"{p.AudioBitrate} kbps";
                ch = p.AudioChannels switch { 1 => "Mono", 2 => "Stereo", > 2 => $"{p.AudioChannels} ch", _ => "—" };
                if (!string.IsNullOrWhiteSpace(p.Description)) fmt += " · " + p.Description;
                album = f.Tag.Album ?? "";
                year = f.Tag.Year > 0 ? f.Tag.Year.ToString() : "";
            }
            catch (Exception ex) { Log.Info("TrackInfo: " + ex.Message); }
            return new TrackInfo
            {
                Format = fmt, SampleRate = sr, Bitrate = br, Channels = ch,
                Size = fi.Length >= 1 << 20 ? $"{fi.Length / 1048576.0:0.0} MB" : $"{fi.Length / 1024.0:0} KB",
                Folder = fi.DirectoryName ?? "", FileName = fi.Name, Album = album, Year = year,
                Modified = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
            };
        }
        catch (Exception ex) { Log.Error("TrackInfo", ex); return new TrackInfo(); }
    }
}
