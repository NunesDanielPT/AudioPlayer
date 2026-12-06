using AudioPlayer.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioPlayer.Audio;

public sealed class OutputDeviceInfo
{
    public OutputKind Kind { get; init; }
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public bool IsDante { get; init; }
    public int Channels { get; init; } = 2;
    public string[] ChannelNames { get; init; } = Array.Empty<string>();

    public string Display => Kind switch
    {
        OutputKind.Default => Loc.T("DeviceDefault"),
        OutputKind.Asio => $"{(IsDante ? "🔷 DANTE · " : "")}ASIO · {Name}",
        _ => $"{(IsDante ? "🔷 DANTE · " : "")}WASAPI · {Name}",
    };
    public override string ToString() => Display;
}

/// <summary>
/// Deteção de saídas de áudio. O Dante aparece no Windows de três formas:
/// Dante Virtual Soundcard em modo ASIO (driver "Dante Virtual Soundcard"),
/// DVS em modo WDM (endpoints "DVS Transmit ..."), e Dante Via ("Dante Via Receive/Transmit").
/// Placas Dante PCIe/USB (ex.: Focusrite RedNet, Yamaha, AVIO USB) mostram "Dante" no nome.
/// </summary>
public static class AudioDevices
{
    private static readonly string[] DanteHints = { "dante", "dvs ", "dvs-", "dvs transmit", "audinate", "avio", "rednet" };

    public static bool LooksLikeDante(string name)
    {
        var n = name.ToLowerInvariant();
        return DanteHints.Any(h => n.Contains(h));
    }

    /// <param name="reprobeAsio">false = usa os dados ASIO já conhecidos (rápido, não abre drivers) — para ligações a quente.</param>
    public static List<OutputDeviceInfo> Enumerate(bool reprobeAsio = true)
    {
        var list = new List<OutputDeviceInfo> { new() { Kind = OutputKind.Default, Id = "", Name = "Default" } };

        try
        {
            using var en = new MMDeviceEnumerator();
            foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                string name = SafeName(d);
                int ch = 2;
                try { ch = d.AudioClient.MixFormat.Channels; } catch { }
                list.Add(new OutputDeviceInfo { Kind = OutputKind.Wasapi, Id = d.ID, Name = name, IsDante = LooksLikeDante(name), Channels = ch });
                d.Dispose();
            }
        }
        catch (Exception ex) { Log.Error("Enumerate WASAPI", ex); }

        try
        {
            foreach (var drv in AsioOut.GetDriverNames())
            {
                var info = !reprobeAsio && AsioCache.TryGetValue(drv, out var known) ? known : ProbeAsio(drv);
                list.Add(info);
            }
        }
        catch (Exception ex) { Log.Error("Enumerate ASIO", ex); }

        // Dante primeiro (a seguir ao Default) para ser fácil de encontrar.
        return list.Take(1).Concat(list.Skip(1).OrderByDescending(d => d.IsDante).ThenBy(d => d.Kind).ThenBy(d => d.Name)).ToList();
    }

    public static List<OutputDeviceInfo> EnumeratePreview() =>
        Enumerate().Where(d => d.Kind == OutputKind.Wasapi).ToList();

    private static readonly Dictionary<string, OutputDeviceInfo> AsioCache = new();

    private static OutputDeviceInfo ProbeAsio(string driver)
    {
        // Muitos drivers ASIO (incl. DVS) só aceitam um cliente: não abrir o que já está em uso.
        if (driver == AudioEngine.ActiveAsioDriver && AsioCache.TryGetValue(driver, out var cached)) return cached;
        var info = ProbeAsioCore(driver);
        AsioCache[driver] = info;
        return info;
    }

    private static OutputDeviceInfo ProbeAsioCore(string driver)
    {
        if (driver == AudioEngine.ActiveAsioDriver)
            return new OutputDeviceInfo { Kind = OutputKind.Asio, Id = driver, Name = driver, IsDante = LooksLikeDante(driver) };
        int channels = 2;
        string[] names = Array.Empty<string>();
        try
        {
            using var asio = new AsioOut(driver);
            channels = asio.DriverOutputChannelCount;
            names = Enumerable.Range(0, channels).Select(i =>
            {
                try { return asio.AsioOutputChannelName(i); } catch { return $"Out {i + 1}"; }
            }).ToArray();
        }
        catch (Exception ex) { Log.Error("Probe ASIO " + driver, ex); }
        return new OutputDeviceInfo
        {
            Kind = OutputKind.Asio, Id = driver, Name = driver,
            IsDante = LooksLikeDante(driver), Channels = Math.Max(2, channels), ChannelNames = names,
        };
    }

    private static string SafeName(MMDevice d)
    {
        try { return d.FriendlyName; } catch { return d.ID; }
    }

    public static OutputDeviceInfo? FindDante(IEnumerable<OutputDeviceInfo> devices) =>
        devices.Where(d => d.IsDante).OrderBy(d => d.Kind == OutputKind.Asio ? 0 : 1).FirstOrDefault();
}
