using System.Text.Json;
using System.Text.Json.Serialization;

namespace RemoteClanker.Client;

internal sealed record RecentConnection(string Host, int Port, DateTime LastUsedUtc)
{
    [JsonIgnore]
    public string Address => $"{Host}:{Port}";
}

/// <summary>Persists the most recently used hosts in %AppData%\RemoteClanker\recent.json.</summary>
internal sealed class RecentConnectionStore
{
    private const int MAX_ENTRIES = 12;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string filePath;
    private List<RecentConnection> entries;

    public RecentConnectionStore()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RemoteClanker");
        filePath = Path.Combine(folder, "recent.json");
        entries = Load();
    }

    public IReadOnlyList<RecentConnection> Entries => entries;

    public void Record(string host, int port)
    {
        entries.RemoveAll(entry => Matches(entry, host, port));
        entries.Insert(0, new RecentConnection(host, port, DateTime.UtcNow));
        if (entries.Count > MAX_ENTRIES)
        {
            entries.RemoveRange(MAX_ENTRIES, entries.Count - MAX_ENTRIES);
        }

        Save();
    }

    public void Remove(RecentConnection connection)
    {
        entries.RemoveAll(entry => Matches(entry, connection.Host, connection.Port));
        Save();
    }

    private static bool Matches(RecentConnection entry, string host, int port) =>
        entry.Port == port && string.Equals(entry.Host, host, StringComparison.OrdinalIgnoreCase);

    private List<RecentConnection> Load()
    {
        try
        {
            if (File.Exists(filePath))
            {
                var loaded = JsonSerializer.Deserialize<List<RecentConnection>>(File.ReadAllText(filePath), JsonOptions);
                return loaded?.Where(entry => !string.IsNullOrWhiteSpace(entry.Host))
                    .OrderByDescending(entry => entry.LastUsedUtc)
                    .Take(MAX_ENTRIES)
                    .ToList() ?? [];
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A corrupt or unreadable history is not worth failing over: start empty.
        }

        return [];
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(filePath, JsonSerializer.Serialize(entries, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // History is a convenience; losing a write is acceptable.
        }
    }
}
