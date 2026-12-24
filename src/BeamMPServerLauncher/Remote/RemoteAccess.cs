using System.Net;
using System.Net.Sockets;
using BeamMPServerLauncher.Services;

namespace BeamMPServerLauncher.Remote;

/// <summary>Runs <see cref="RemoteServer"/> according to the launcher's settings. Use from the UI thread.</summary>
public sealed class RemoteAccess
{
    private readonly AppState _state;
    private readonly RemoteServer _server;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public RemotePairing Pairing { get; }
    public bool IsRunning => _server.IsRunning;
    /// <summary>Why the page couldn't be started, or null.</summary>
    public string? Error { get; private set; }
    /// <summary>Raised on the UI thread when the page starts or stops, or the paired devices change.</summary>
    public event Action? Changed;

    public RemoteAccess(AppState state)
    {
        _state = state;
        Pairing = new RemotePairing(state.Settings.RemoteDevices, devices => state.RunOnUi(() =>
        {
            state.Settings.RemoteDevices = [.. devices];
            state.Settings.Save();
            Changed?.Invoke();
        }));
        _server = new RemoteServer(new AppRemoteBackend(state), Pairing);
    }

    /// <summary>Address to open on the phone, or null when the PC has no network connection.</summary>
    public string? Url
    {
        get
        {
            string bind = _state.Settings.RemoteBindAddress;
            string? host = bind is "0.0.0.0" or "" ? NetworkInfo.GetLocalIPv4() : bind;
            return host is null ? null : $"http://{host}:{_state.Settings.RemotePort}";
        }
    }

    /// <summary>Starts, restarts or stops the page to match the settings.</summary>
    public async Task ApplyAsync()
    {
        await _gate.WaitAsync();
        try
        {
            Error = null;
            await _server.StopAsync();
            var s = _state.Settings;
            if (!s.RemoteEnabled)
            {
                Pairing.CancelCode();
                return;
            }
            if (!IPAddress.TryParse(s.RemoteBindAddress, out var address)) address = IPAddress.Any;
            await _server.StartAsync(address, s.RemotePort);
            _state.AddConsoleLine($"[Launcher] Phone control is on: {Url}");
        }
        catch (Exception ex)
        {
            Error = ex is IOException or SocketException
                ? $"Port {_state.Settings.RemotePort} can't be used, probably because another program has it. Try a different port."
                : ex.Message;
            _state.AddConsoleLine($"[Launcher] Phone control couldn't start. {Error}");
        }
        finally
        {
            _gate.Release();
            Changed?.Invoke();
        }
    }
}
