using System.Diagnostics;
using System.Text;

namespace McCentral.Core;

public enum ServerState { Stopped, Preparing, Starting, Running, Stopping }

public class ServerProcess(Store store, Server server)
{
    const int MaxLines = 3000;
    readonly Queue<string> lines = new();
    Process? process;
    Exposure? exposure;
    readonly HashSet<string> players = new(StringComparer.OrdinalIgnoreCase);

    public ServerState State { get; private set; }
    public string Status { get; private set; } = "";
    public event Action<string>? Line;
    public event Action? Changed;

    public string Folder => store.ServerDir(server);
    public Software Software => server.Software;
    public string[] Players() { lock (players) return players.Order().ToArray(); }
    public string[] History() { lock (lines) return lines.ToArray(); }

    /// <summary>A McCentral message shown in the console.</summary>
    public void Note(string text) => Append(text);

    void Append(string line)
    {
        lock (lines)
        {
            lines.Enqueue(line);
            if (lines.Count > MaxLines) lines.Dequeue();
        }
        Line?.Invoke(line);
    }

    Exposure Router => exposure ??= new(store, server, Append);

    /// <summary>Opens or closes the router ports to match the setting and the state.</summary>
    public Task UpdateExposure() => Router.Set(server.Expose && State == ServerState.Running);

    void Set(ServerState state, string status = "")
    {
        State = state;
        Status = status;
        Changed?.Invoke();
    }

    public async Task Start()
    {
        if (State != ServerState.Stopped) return;
        Set(ServerState.Preparing);
        try
        {
            var last = "";
            var java = await Installer.Prepare(store, server, new Report(text =>
            {
                // Percentages update the status only; everything else also goes to the console.
                if (!text.Contains('%') && text != last) Append(last = text);
                Set(ServerState.Preparing, text);
            }));

            var info = new ProcessStartInfo(java, Installer.Arguments(store, server))
            {
                WorkingDirectory = store.ServerDir(server), UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                StandardInputEncoding = new UTF8Encoding(false),
            };
            process = new Process { StartInfo = info, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => Read(e.Data);
            process.ErrorDataReceived += (_, e) => Read(e.Data);
            process.Exited += (_, _) =>
            {
                Append($"Proceso terminado (código {process.ExitCode}).");
                lock (players) players.Clear();
                // Waited for, so the ports are closed even when McCentral is quitting.
                if (exposure is not null) Router.Set(false).Wait(TimeSpan.FromSeconds(5));
                Set(ServerState.Stopped);
            };
            Set(ServerState.Starting);
            process.Start();
            ChildProcesses.Track(process);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
        catch (Exception e)
        {
            Append($"\u001b[31mError: {e.Message}\u001b[0m");
            Set(ServerState.Stopped, "Error");
        }
    }

    void Read(string? line)
    {
        if (line is null) return;
        Append(line);
        // Both Minecraft and Velocity print "Done (1.234s)!" once they accept players.
        if (State == ServerState.Starting && line.Contains("Done ("))
        {
            Set(ServerState.Running);
            ApplyPendingNames();
            if (server.Expose) _ = UpdateExposure();
        }
        if (Config.PlayerEvent(line) is { } change)
        {
            lock (players)
            {
                if (change.Joined) players.Add(change.Name);
                else players.Remove(change.Name);
            }
            Changed?.Invoke();
        }
    }

    void ApplyPendingNames()
    {
        if (server.PendingOps.Count + server.PendingWhitelist.Count == 0) return;
        foreach (var name in server.PendingOps.Where(Config.IsPlayerName)) Send($"op {name}");
        foreach (var name in server.PendingWhitelist.Where(Config.IsPlayerName)) Send($"whitelist add {name}");
        server.PendingOps.Clear();
        server.PendingWhitelist.Clear();
        store.Save();
    }

    public void Send(string command)
    {
        if (State is not (ServerState.Starting or ServerState.Running or ServerState.Stopping)) return;
        try
        {
            process!.StandardInput.WriteLine(command);
            process.StandardInput.Flush();
        }
        catch (IOException) { } // The process exited between the state check and the write.
    }

    public async Task Stop()
    {
        if (State is not (ServerState.Starting or ServerState.Running)) return;
        Set(ServerState.Stopping);
        Send(server.Software == Software.Velocity ? "shutdown" : "stop");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await process!.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process!.Kill(true); }
    }

    public async Task Restart()
    {
        await Stop();
        while (State != ServerState.Stopped) await Task.Delay(100);
        await Start();
    }

    sealed class Report(Action<string> action) : IProgress<string>
    {
        void IProgress<string>.Report(string value) => action(value);
    }
}
