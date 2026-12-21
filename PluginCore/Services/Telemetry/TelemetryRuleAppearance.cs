namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetryRuleBlink : IDisposable
{
    private readonly object _gate = new();
    private readonly Timer _timer;
    private readonly Action _changed;
    private readonly TimeSpan _interval;
    private int? _active;
    private bool _visible = true;
    private bool _disposed;

    internal TelemetryRuleBlink(Action changed, TimeSpan? interval = null)
    {
        _changed = changed;
        _interval = interval ?? TimeSpan.FromMilliseconds(500);
        _timer = new Timer(_ => Tick(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    internal bool Visible
    {
        get { lock (_gate) return _visible; }
    }

    internal void Configure(int? active)
    {
        lock (_gate)
        {
            if (_disposed || _active == active) return;
            _active = active;
            _visible = true;
            _timer.Change(active.HasValue ? _interval : Timeout.InfiniteTimeSpan,
                active.HasValue ? _interval : Timeout.InfiniteTimeSpan);
        }
    }

    internal void Tick()
    {
        lock (_gate)
        {
            if (_disposed || !_active.HasValue) return;
            _visible = !_visible;
            _changed();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _timer.Dispose();
        }
    }
}

internal sealed class TelemetryRuleImageSource
{
    private const int MaxBytes = 8 * 1024 * 1024;
    private static readonly byte[] s_pngHeader = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly byte[] s_jpegHeader = [255, 216, 255];
    private string? _path;
    private DateTime _modified;
    private long _length;
    private string? _data;
    private string? _embedded;
    private string? _embeddedData;

    internal async Task<string?> ReadAsync(string? path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (path?.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) == true)
        {
            if (string.Equals(_embedded, path, StringComparison.Ordinal)) return _embeddedData;
            _embedded = path;
            _embeddedData = ReadEmbedded(path);
            return _embeddedData;
        }
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return null;
        try
        {
            FileInfo file = new(path);
            if (!file.Exists || file.Length is <= 0 or > MaxBytes) return null;
            if (string.Equals(_path, path, StringComparison.OrdinalIgnoreCase) &&
                _modified == file.LastWriteTimeUtc && _length == file.Length)
                return _data;
            long length = file.Length;
            DateTime modified = file.LastWriteTimeUtc;
            byte[] bytes = new byte[(int)length];
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
            if (stream.Length != length) return null;
            file.Refresh();
            if (!file.Exists || file.Length != length || file.LastWriteTimeUtc != modified) return null;
            string? type = bytes.AsSpan().StartsWith(s_pngHeader) ? "png" :
                bytes.AsSpan().StartsWith(s_jpegHeader) ? "jpeg" : null;
            string? data = type == null ? null : $"data:image/{type};base64,{Convert.ToBase64String(bytes)}";
            _path = path;
            _modified = modified;
            _length = length;
            _data = data;
            return data;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static string? ReadEmbedded(string data)
    {
        const string prefix = "data:image/png;base64,";
        const int maxEncodedLength = 256 * 1024;
        if (!data.StartsWith(prefix, StringComparison.Ordinal) || data.Length > maxEncodedLength) return null;
        try
        {
            byte[] bytes = Convert.FromBase64String(data[prefix.Length..]);
            return bytes.AsSpan().StartsWith(s_pngHeader) ? data : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
