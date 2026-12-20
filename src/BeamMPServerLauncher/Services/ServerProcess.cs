using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace BeamMPServerLauncher.Services;

public enum ServerState { Stopped, Starting, Running, Stopping }

/// <summary>
/// Runs BeamMP-Server.exe as a child process with redirected console I/O.
/// Commands (help, list, say, kick, exit...) are written to its stdin, which the
/// server reads like its own console. Stopping sends "exit" for a graceful shutdown
/// and only kills the process if it does not finish in time.
/// Events are raised on background threads; callers marshal to the UI thread.
/// </summary>
public sealed partial class ServerProcess : IDisposable
{
    public const string ExeName = "BeamMP-Server.exe";

    private Process? _process;
    private readonly JobObject _job = new();

    public ServerState State { get; private set; } = ServerState.Stopped;
    public DateTime? StartedAt { get; private set; }

    public event Action<string>? OutputReceived;
    public event Action<ServerState>? StateChanged;
    public event Action<int, string>? PlayerJoined;   // id, name
    public event Action<string>? PlayerLeft;          // name

    public bool IsRunning => State is ServerState.Running or ServerState.Starting or ServerState.Stopping;

    public void Start(string serverFolder)
    {
        if (IsRunning) throw new InvalidOperationException("The server is already running.");
        string exe = Path.Combine(serverFolder, ExeName);
        if (!File.Exists(exe)) throw new FileNotFoundException($"{ExeName} was not found in {serverFolder}.", exe);

        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = serverFolder,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        p.OutputDataReceived += (_, e) => { if (e.Data is not null) HandleLine(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data is not null) HandleLine(e.Data); };
        p.Exited += (_, _) => OnExited(p);

        SetState(ServerState.Starting);
        try
        {
            p.Start();
        }
        catch
        {
            SetState(ServerState.Stopped);
            throw;
        }
        _job.Assign(p); // the server is killed automatically if this app crashes
        _process = p;
        StartedAt = DateTime.Now;
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        OutputReceived?.Invoke($"[Launcher] Started {ExeName} (PID {p.Id}) in {serverFolder}");
    }

    public void SendCommand(string command)
    {
        if (_process is null || _process.HasExited) throw new InvalidOperationException("The server is not running.");
        _process.StandardInput.WriteLine(command);
        _process.StandardInput.Flush();
    }

    /// <summary>Sends "exit" and waits; kills the process if it has not stopped after <paramref name="timeout"/>.</summary>
    public async Task StopAsync(TimeSpan timeout)
    {
        var p = _process;
        if (p is null || p.HasExited) return;
        SetState(ServerState.Stopping);
        try
        {
            SendCommand("exit");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            // stdin already closed; fall through to the wait/kill path
        }

        using var cts = new CancellationTokenSource(timeout);
        try
        {
            await p.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            OutputReceived?.Invoke("[Launcher] Server did not stop in time, forcing it to close.");
            Kill();
        }
    }

    public void Kill()
    {
        try
        {
            if (_process is { HasExited: false }) _process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
    }

    private void OnExited(Process p)
    {
        int code = 0;
        try { code = p.ExitCode; } catch (InvalidOperationException) { }
        // Let any buffered output drain before announcing the stop.
        try { p.WaitForExit(); } catch (InvalidOperationException) { }
        // BeamMP-Server v3.9.3 often exits with 0xC0000005 even after a clean "exit", so the
        // code is only worth reporting when we didn't ask it to stop.
        OutputReceived?.Invoke(State == ServerState.Stopping
            ? "[Launcher] Server stopped."
            : $"[Launcher] Server exited unexpectedly (code {code}).");
        if (ReferenceEquals(_process, p))
        {
            _process = null;
            StartedAt = null;
        }
        p.Dispose();
        SetState(ServerState.Stopped);
    }

    private void HandleLine(string line)
    {
        // Plugins that shell out to PowerShell (e.g. BeamJoy's zip jobs) leak its CLIXML
        // progress records onto the server's stderr. They carry no useful information.
        if (line.StartsWith("#< CLIXML", StringComparison.Ordinal) ||
            (line.StartsWith("<Objs ", StringComparison.Ordinal) && line.Contains("schemas.microsoft.com/powershell", StringComparison.Ordinal)))
            return;

        OutputReceived?.Invoke(line);

        if (State == ServerState.Starting && line.Contains("ALL SYSTEMS STARTED SUCCESSFULLY", StringComparison.Ordinal))
            SetState(ServerState.Running);

        var joined = PlayerAssignedRegex().Match(line);
        if (joined.Success)
        {
            PlayerJoined?.Invoke(int.Parse(joined.Groups["id"].Value), joined.Groups["name"].Value);
            return;
        }
        var left = PlayerLeftRegex().Match(line);
        if (left.Success) PlayerLeft?.Invoke(left.Groups["name"].Value);
    }

    private void SetState(ServerState state)
    {
        if (State == state) return;
        State = state;
        StateChanged?.Invoke(state);
    }

    // Log formats observed from BeamMP-Server v3.9.3, e.g.
    //   [19/12/26 21:35:18] [INFO] Assigned ID 0 to ticouk81
    //   [19/12/26 21:43:30] [INFO] ticouk81 Connection Terminated
    [GeneratedRegex(@"\]\s*Assigned ID (?<id>\d+) to (?<name>\S+)\s*$")]
    private static partial Regex PlayerAssignedRegex();

    [GeneratedRegex(@"\]\s*(?<name>\S+) Connection Terminated\s*$")]
    private static partial Regex PlayerLeftRegex();

    public void Dispose()
    {
        Kill();
        _process?.Dispose();
        _job.Dispose();
    }

    /// <summary>Windows job object with KILL_ON_JOB_CLOSE, so an orphaned server never keeps the port busy.</summary>
    private sealed partial class JobObject : IDisposable
    {
        private readonly nint _handle;

        public JobObject()
        {
            _handle = CreateJobObjectW(0, null);
            if (_handle == 0) return;
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
            {
                BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION { LimitFlags = 0x2000 }, // KILL_ON_JOB_CLOSE
            };
            int size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
            SetInformationJobObject(_handle, 9 /* ExtendedLimitInformation */, ref info, (uint)size);
        }

        public void Assign(Process p)
        {
            if (_handle != 0) AssignProcessToJobObject(_handle, p.Handle);
        }

        public void Dispose()
        {
            if (_handle != 0) CloseHandle(_handle);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public nuint MinimumWorkingSetSize;
            public nuint MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public nuint Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public nuint ProcessMemoryLimit;
            public nuint JobMemoryLimit;
            public nuint PeakProcessMemoryUsed;
            public nuint PeakJobMemoryUsed;
        }

        [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
        private static partial nint CreateJobObjectW(nint attributes, string? name);

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetInformationJobObject(nint job, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint length);

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool AssignProcessToJobObject(nint job, nint process);

        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool CloseHandle(nint handle);
    }
}
