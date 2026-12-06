using AudioPlayer.Core;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace AudioPlayer.Audio;

/// <summary>
/// Escuta o Windows: dispositivos ligados/desligados (fones, USB, Bluetooth, Dante) e mudança da saída predefinida.
/// Os avisos chegam numa thread COM — aqui só se reencaminham; o trabalho é feito na UI.
/// </summary>
public sealed class DeviceWatcher : IMMNotificationClient, IDisposable
{
    private MMDeviceEnumerator? _en;

    /// <summary>Algo mudou nos dispositivos de saída (thread COM).</summary>
    public event Action? Changed;

    public void Start()
    {
        try
        {
            _en = new MMDeviceEnumerator();
            _en.RegisterEndpointNotificationCallback(this);
        }
        catch (Exception ex) { Log.Error("DeviceWatcher", ex); }
    }

    private void Raise() { try { Changed?.Invoke(); } catch { } }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState) => Raise();
    public void OnDeviceAdded(string pwstrDeviceId) => Raise();
    public void OnDeviceRemoved(string deviceId) => Raise();
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render) Raise();
    }
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    public void Dispose()
    {
        try { _en?.UnregisterEndpointNotificationCallback(this); } catch { }
        try { _en?.Dispose(); } catch { }
        _en = null;
    }
}
