using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using AudioPlayer.Core;

namespace AudioPlayer.Services;

/// <summary>Verifica a última release em github.com/NunesDanielPT/AUDIOPLAYER (o ShowKit também usa estas releases).</summary>
public static class UpdateChecker
{
    public const string Repo = "NunesDanielPT/AUDIOPLAYER";
    public static Version Current => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);

    public static async Task<(Version version, string url)?> CheckAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("AUDIOPLAYER");
            var json = await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v', 'V') ?? "";
            var url = doc.RootElement.GetProperty("html_url").GetString() ?? $"https://github.com/{Repo}/releases";
            if (Version.TryParse(tag, out var v) && v > Current) return (v, url);
        }
        catch (Exception ex) { Log.Info("Update check: " + ex.Message); }
        return null;
    }
}
