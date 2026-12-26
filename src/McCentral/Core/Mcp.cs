using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;

namespace McCentral.Core;

/// <summary>
/// Claude connector. `McCentral.exe mcp` speaks MCP on stdio and forwards every tool call to the open app
/// through a named pipe, one JSON line each way.
/// </summary>
public static class Mcp
{
    static readonly UTF8Encoding Utf8 = new(false);

    public static string PipeName => "McCentral.Api-" +
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Utf8.GetBytes(Store.DefaultRoot.ToLowerInvariant())))[..16];

    record Tool(string Name, string Description, string[] Required, (string Name, string Type, string Description)[] Params);

    static readonly (string, string, string) Project = ("project", "string", "Project name");
    static readonly (string, string, string) Server = ("server", "string", "Server name inside the project");
    static readonly string[] Target = ["project", "server"];

    static readonly Tool[] Tools =
    [
        new("list_servers", "List McCentral projects and their Minecraft servers with state, software, version, port and folder.", [], []),
        new("create_server", "Create a server (and its project if missing). Accepts the Minecraft EULA.", ["project", "server", "software"],
            [Project, Server, ("software", "string", "Paper, Fabric, NeoForge or Velocity"),
             ("version", "string", "Game version; latest stable when omitted"), ("ramGb", "integer", "Memory in GB, default 2")]),
        new("start_server", "Start a server and wait until it is ready or fails. Returns the last console lines.", Target, [Project, Server]),
        new("stop_server", "Stop a server, saving the world.", Target, [Project, Server]),
        new("restart_server", "Restart a server and wait until it is ready.", Target, [Project, Server]),
        new("read_console", "Read the latest console lines of a server.", Target, [Project, Server, ("lines", "integer", "Default 100")]),
        new("send_command", "Send a console command and return what the server printed.", ["project", "server", "command"],
            [Project, Server, ("command", "string", "Command without the leading slash")]),
        new("install_jar", "Install a locally built plugin or mod .jar into a server, optionally restarting it.", ["project", "server", "path"],
            [Project, Server, ("path", "string", "Absolute path of the .jar"), ("restart", "boolean", "Restart (or start) so it loads")]),
        new("search_addons", "Search Modrinth or SpigotMC for plugins or mods that fit a server. Returns the ids install_addon takes.", ["project", "server", "query"],
            [Project, Server, ("query", "string", "Text to search"), ("source", "string", "Modrinth (default) or Spigot (Paper only)")]),
        new("install_addon", "Download a plugin or mod from a source into a server. Modrinth also brings required dependencies. "
            + "BuiltByBit needs the user's browser: once the file is downloaded, use install_jar.", ["project", "server", "source", "id"],
            [Project, Server, ("source", "string", "Modrinth, Spigot, GitHub or Url"),
             ("id", "string", "Id from search_addons (Modrinth also takes the slug), GitHub repository or release URL, or direct .jar URL"),
             ("file", "string", "GitHub only: which .jar, when the release has several"), ("restart", "boolean", "Restart (or start) so it loads")]),
        new("list_addons", "List the plugins or mods installed in a server. The ones in development show their project folder.", Target, [Project, Server]),
        new("link_project", "Mark an installed plugin or mod as in development and link it to its source folder. Empty path undoes it.", ["project", "server", "file", "path"],
            [Project, Server, ("file", "string", "File name as list_addons gives it"), ("path", "string", "Absolute path of the project folder")]),
        new("watch_build", "Copy the newest jar matching a path into the server each time it is rebuilt. Empty path turns it off.", ["project", "server", "path"],
            [Project, Server, ("path", "string", @"Pattern such as C:\code\MyPlugin\build\libs\*.jar"), ("restart", "boolean", "Restart the server after copying")]),
    ];

    public static async Task Run()
    {
        using var input = new StreamReader(Console.OpenStandardInput(), Utf8);
        await using var output = new StreamWriter(Console.OpenStandardOutput(), Utf8) { AutoFlush = true, NewLine = "\n" };
        while (await input.ReadLineAsync() is { } line)
        {
            if (line.Length == 0) continue;
            if (await Handle(line, CallApp) is { } reply) await output.WriteLineAsync(reply);
        }
    }

    /// <summary>Answers one JSON-RPC message; notifications get no answer.</summary>
    public static async Task<string?> Handle(string line, Func<string, JsonObject, Task<(bool Ok, string Text)>> call)
    {
        JsonNode? message;
        try { message = JsonNode.Parse(line); }
        catch (System.Text.Json.JsonException) { return null; }
        if (message?["id"] is not { } id) return null;

        var result = new JsonObject();
        switch ((string?)message["method"])
        {
            case "initialize":
                result["protocolVersion"] = (string?)message["params"]?["protocolVersion"] ?? "2025-06-18";
                result["capabilities"] = new JsonObject { ["tools"] = new JsonObject() };
                result["serverInfo"] = new JsonObject { ["name"] = "mccentral", ["version"] = typeof(Mcp).Assembly.GetName().Version!.ToString(3) };
                break;
            case "tools/list":
                result["tools"] = new JsonArray(Tools.Select(Describe).ToArray());
                break;
            case "tools/call":
                var name = (string?)message["params"]?["name"] ?? "";
                var args = message["params"]?["arguments"]?.DeepClone() as JsonObject ?? [];
                (bool Ok, string Text) answer;
                try { answer = await call(name, args); }
                catch (Exception e) { answer = (false, $"McCentral no respondió: {e.Message}"); }
                result["content"] = new JsonArray((JsonNode)new JsonObject { ["type"] = "text", ["text"] = answer.Text });
                result["isError"] = !answer.Ok;
                break;
            case "ping":
                break;
            default:
                return new JsonObject
                {
                    ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(),
                    ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" },
                }.ToJsonString();
        }
        return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["result"] = result }.ToJsonString();
    }

    static JsonNode Describe(Tool tool)
    {
        var properties = new JsonObject();
        foreach (var (name, type, description) in tool.Params)
            properties[name] = new JsonObject { ["type"] = type, ["description"] = description };
        return new JsonObject
        {
            ["name"] = tool.Name,
            ["description"] = tool.Description,
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["required"] = new JsonArray(tool.Required.Select(r => (JsonNode)r!).ToArray()),
            },
        };
    }

    static async Task<(bool, string)> CallApp(string tool, JsonObject args)
    {
        await using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try { await pipe.ConnectAsync(1000); }
        catch (TimeoutException)
        {
            // The app is closed: open it hidden in the tray and wait for it.
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--background") { UseShellExecute = true });
            await pipe.ConnectAsync(60_000);
        }
        using var reader = new StreamReader(pipe, Utf8, false, 4096, true);
        await using var writer = new StreamWriter(pipe, Utf8, 4096, true) { AutoFlush = true, NewLine = "\n" };
        await writer.WriteLineAsync(new JsonObject { ["tool"] = tool, ["args"] = args }.ToJsonString());
        var reply = JsonNode.Parse(await reader.ReadLineAsync() ?? throw new IOException("Conexión cerrada."))!;
        return ((bool)reply["ok"]!, (string)reply["text"]!);
    }

    /// <summary>App side of the pipe. The handler decides on which thread the work runs.</summary>
    public static async Task Serve(Func<string, JsonObject, Task<string>> handle)
    {
        while (true)
        {
            var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.WaitForConnectionAsync();
            _ = Answer(pipe, handle);
        }
    }

    static async Task Answer(NamedPipeServerStream pipe, Func<string, JsonObject, Task<string>> handle)
    {
        await using var _ = pipe;
        try
        {
            using var reader = new StreamReader(pipe, Utf8, false, 4096, true);
            await using var writer = new StreamWriter(pipe, Utf8, 4096, true) { AutoFlush = true, NewLine = "\n" };
            var request = JsonNode.Parse(await reader.ReadLineAsync() ?? "{}")!;
            var reply = new JsonObject { ["ok"] = true };
            try { reply["text"] = await handle((string)request["tool"]!, (JsonObject)request["args"]!); }
            catch (Exception e) { (reply["ok"], reply["text"]) = (false, e.Message); }
            await writer.WriteLineAsync(reply.ToJsonString());
        }
        catch (Exception e) { Trace.WriteLine(e); } // The caller went away.
    }

    /// <summary>Registers this executable in Claude Code for the current user.</summary>
    public static async Task<string> Register()
    {
        var claude = DevTools.OnPath("claude.exe", "claude.cmd")
            ?? throw new InvalidOperationException("No encontré Claude Code en este PC.");
        async Task<(int, string)> Claude(params string[] args)
        {
            var info = new ProcessStartInfo(claude, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return (process.ExitCode, error + await output);
        }
        await Claude("mcp", "remove", "--scope", "user", "mccentral");
        var (code, text) = await Claude("mcp", "add", "--scope", "user", "mccentral", "--", Environment.ProcessPath!, "mcp");
        return code == 0 ? "Conectado. Abre una sesión nueva de Claude Code." : throw new InvalidOperationException(text.Trim());
    }
}
