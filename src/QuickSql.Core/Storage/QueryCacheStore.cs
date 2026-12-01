using System.Text.Json;
using QuickSql.Core.Models;

namespace QuickSql.Core.Storage;

/// <summary>
/// Stores and retrieves the last execution result for each named query (or ad-hoc scratchpad)
/// as lightweight JSON files for instant startup/hotkey preview.
/// </summary>
public sealed class QueryCacheStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _cacheDir;

    public QueryCacheStore(string? cacheDir = null)
    {
        _cacheDir = cacheDir ?? AppPaths.QueryCacheDirectory;
    }

    public async Task<CachedQueryResult?> LoadAsync(string queryKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(queryKey)) return null;
        string path = GetFilePath(queryKey);
        if (!File.Exists(path)) return null;

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<CachedQueryResult>(stream, JsonOptions, ct)
                .ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    public async Task SaveAsync(
        string queryKey,
        string connectionId,
        string sql,
        QueryResultTable result,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queryKey);
        ArgumentNullException.ThrowIfNull(result);

        Directory.CreateDirectory(_cacheDir);
        var payload = new CachedQueryResult
        {
            QueryKey = queryKey,
            ConnectionId = connectionId,
            Sql = sql,
            ExecutedAt = result.ExecutedAt,
            ElapsedMs = result.ElapsedMs,
            Truncated = result.Truncated,
            Columns = [.. result.Columns],
            Rows = [.. result.Rows]
        };

        string path = GetFilePath(queryKey);
        string tempPath = path + ".tmp";

        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, payload, JsonOptions, ct).ConfigureAwait(false);
        }

        File.Move(tempPath, path, overwrite: true);
    }

    public void Delete(string queryKey)
    {
        if (string.IsNullOrWhiteSpace(queryKey)) return;
        string path = GetFilePath(queryKey);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    public void ClearAll()
    {
        if (!Directory.Exists(_cacheDir)) return;
        foreach (var file in Directory.EnumerateFiles(_cacheDir, "*.json"))
        {
            File.Delete(file);
        }
    }

    private string GetFilePath(string queryKey)
    {
        string safe = string.Concat(queryKey.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_'));
        return Path.Combine(_cacheDir, $"{safe}.json");
    }
}
