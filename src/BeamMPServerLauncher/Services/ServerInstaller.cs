using System.Diagnostics;
using BeamMPServerLauncher.Models;
using Microsoft.Win32;

namespace BeamMPServerLauncher.Services;

/// <summary>First-time setup steps shared by the guided setup and the Setup page.</summary>
public static class ServerInstaller
{
    /// <summary>BeamMP-Server.exe won't start without the x64 Visual C++ runtime.</summary>
    public static bool HasVcRuntime()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64");
        return key?.GetValue("Installed") is 1;
    }

    /// <summary>
    /// Runs the server once so it generates its own ServerConfig.toml (with its built-in comments), then stops it as
    /// soon as the file appears. Without an AuthKey the server exits on its own anyway.
    /// Returns false if no config appeared. An existing config is never touched.
    /// </summary>
    public static async Task<bool> CreateConfigAsync(string folder)
    {
        string configPath = Path.Combine(folder, ServerConfig.FileName);
        if (File.Exists(configPath)) return true;

        using var p = Process.Start(new ProcessStartInfo(Path.Combine(folder, ServerProcess.ExeName))
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        }) ?? throw new InvalidOperationException("The server could not be started.");
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();

        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!File.Exists(configPath) && !p.HasExited && DateTime.UtcNow < deadline)
            await Task.Delay(250);
        await Task.Delay(500); // let it finish writing the file
        if (!p.HasExited)
        {
            try { p.StandardInput.WriteLine("exit"); } catch (IOException) { }
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await p.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException) { p.Kill(entireProcessTree: true); }
        }
        return File.Exists(configPath);
    }
}
