using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace McCentral.Core;

/// <summary>Player skins from Mojang's own services, for the heads in the player list.</summary>
public static class Heads
{
    static readonly ConcurrentDictionary<string, Task<byte[]?>> skins = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The skin PNG, or null for names without a Mojang account.</summary>
    public static async Task<byte[]?> Skin(string name)
    {
        if (!Config.IsPlayerName(name)) return null;
        try { return await skins.GetOrAdd(name, Fetch); }
        catch
        {
            skins.TryRemove(name, out _); // Offline or rate limited: try again next time.
            throw;
        }
    }

    static async Task<byte[]?> Fetch(string name)
    {
        using var found = await Downloads.Http.GetAsync($"https://api.mojang.com/users/profiles/minecraft/{name}");
        if (found.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.NoContent) return null;
        found.EnsureSuccessStatusCode();
        using var account = JsonDocument.Parse(await found.Content.ReadAsStringAsync());
        var id = account.RootElement.GetProperty("id").GetString();
        var profile = await Downloads.Json($"https://sessionserver.mojang.com/session/minecraft/profile/{Uri.EscapeDataString(id!)}");
        return SkinUrl(profile) is { } url ? await Downloads.Http.GetByteArrayAsync(url) : null;
    }

    /// <summary>The skin address inside a session profile; only Mojang's texture host is accepted.</summary>
    public static Uri? SkinUrl(JsonElement profile)
    {
        foreach (var property in profile.GetProperty("properties").EnumerateArray())
        {
            if (property.GetProperty("name").GetString() != "textures") continue;
            using var textures = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(property.GetProperty("value").GetString()!)));
            if (textures.RootElement.GetProperty("textures").TryGetProperty("SKIN", out var skin) &&
                Uri.TryCreate(skin.GetProperty("url").GetString(), UriKind.Absolute, out var url) && url.Host == "textures.minecraft.net")
                return new UriBuilder(url) { Scheme = "https", Port = -1 }.Uri;
        }
        return null;
    }
}
