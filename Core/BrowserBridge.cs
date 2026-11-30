using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace ByteSplit.Core;

public sealed class BrowserDownloadRequest
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = "download";

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("referrer")]
    public string Referrer { get; set; } = string.Empty;

    [JsonPropertyName("userAgent")]
    public string UserAgent { get; set; } = string.Empty;

    [JsonPropertyName("cookie")]
    public string Cookie { get; set; } = string.Empty;

    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("fileSize")]
    public long FileSize { get; set; }
}

public static class BrowserBridge
{
    public const string HostName = "com.bytesplit.native";
    public const int BridgePort = 47892;
    public const string BridgeEndpointUrl = "http://127.0.0.1:47892/";
    public const string SingleInstanceMutexName = @"Local\ByteSplit_Native_SingleInstance";
    private const string LaunchLockMutexName = @"Local\ByteSplit_Native_HostLaunchLock";
    private const int MaxMessageBytes = 1024 * 1024;

    private static readonly HttpClient BridgeClient = new(new HttpClientHandler
    {
        UseProxy = false
    })
    {
        Timeout = TimeSpan.FromSeconds(3)
    };

    private static readonly string[] BrowserRegistryPaths =
    {
        $@"Software\Google\Chrome\NativeMessagingHosts\{HostName}",
        $@"Software\Microsoft\Edge\NativeMessagingHosts\{HostName}",
        $@"Software\BraveSoftware\Brave-Browser\NativeMessagingHosts\{HostName}"
    };

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private static readonly JsonSerializerOptions CompactJsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public static bool IsNativeHostInvocation(string[] args)
    {
        foreach (string arg in args)
        {
            if (string.Equals(arg, "--native-host", StringComparison.OrdinalIgnoreCase) ||
                arg.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public static bool IsMainInstanceRunning()
    {
        if (Mutex.TryOpenExisting(SingleInstanceMutexName, out Mutex? existing))
        {
            existing.Dispose();
            return true;
        }
        return false;
    }

    public static void NotifyExistingInstanceToShow()
    {
        string payload = JsonSerializer.Serialize(new BrowserDownloadRequest { Action = "show" }, CompactJsonOpts);
        _ = TrySendOnceAsync(payload, timeoutMs: 1200).GetAwaiter().GetResult();
    }

    public static async Task<int> RunNativeHostAsync()
    {
        using Stream stdin = Console.OpenStandardInput();
        using Stream stdout = Console.OpenStandardOutput();

        byte[] lenBuf = new byte[4];
        if (await ReadExactAsync(stdin, lenBuf, 4) < 4)
            return 0;

        int msgLen = BitConverter.ToInt32(lenBuf, 0);
        if (msgLen <= 0 || msgLen > MaxMessageBytes)
        {
            await WriteNativeResponseAsync(stdout, new { ok = false, error = "Ukuran pesan tidak valid." });
            return 1;
        }

        byte[] msgBuf = new byte[msgLen];
        if (await ReadExactAsync(stdin, msgBuf, msgLen) < msgLen)
            return 1;

        string json = Encoding.UTF8.GetString(msgBuf);
        BrowserDownloadRequest? req;
        try
        {
            req = JsonSerializer.Deserialize<BrowserDownloadRequest>(json, JsonOpts);
        }
        catch (Exception ex)
        {
            LogBridge($"JSON deserialize error: {ex.Message}");
            await WriteNativeResponseAsync(stdout, new { ok = false, error = ex.Message });
            return 1;
        }

        if (req == null)
        {
            await WriteNativeResponseAsync(stdout, new { ok = false, error = "Payload kosong." });
            return 1;
        }

        if (string.Equals(req.Action, "ping", StringComparison.OrdinalIgnoreCase))
        {
            string pingLine = JsonSerializer.Serialize(new BrowserDownloadRequest { Action = "ping" }, CompactJsonOpts);
            bool alive = await TrySendOnceAsync(pingLine, timeoutMs: 1500);
            await WriteNativeResponseAsync(stdout, alive
                ? new { ok = true, app = "ByteSplit" }
                : new { ok = false, error = "ByteSplit Desktop belum aktif atau port 47892 tidak merespons." });
            return alive ? 0 : 1;
        }

        if (!IsValidHttpUrl(req.Url))
        {
            await WriteNativeResponseAsync(stdout, new { ok = false, error = "URL tidak didukung." });
            return 1;
        }

        string singleLineJson = JsonSerializer.Serialize(req, CompactJsonOpts);
        bool delivered = await ForwardToPipeAsync(singleLineJson);
        await WriteNativeResponseAsync(stdout, delivered
            ? new { ok = true }
            : new { ok = false, error = "Gagal menghubungkan ke ByteSplit Desktop." });

        return delivered ? 0 : 1;
    }

    public static async Task ListenPipeAsync(Action<BrowserDownloadRequest> onRequestReceived, CancellationToken ct)
    {
        TcpListener? listener = null;
        try
        {
            listener = new TcpListener(IPAddress.Loopback, BridgePort);
            listener.Start();
            LogBridge($"TcpListener aktif di 127.0.0.1:{BridgePort}");
        }
        catch (Exception ex)
        {
            LogBridge($"TcpListener gagal start di port {BridgePort}: {ex.Message}");
            return;
        }

        using var reg = ct.Register(() =>
        {
            try { listener.Stop(); } catch { }
        });

        while (!ct.IsCancellationRequested)
        {
            TcpClient? client = null;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct);
                _ = HandleTcpClientAsync(client, onRequestReceived, ct);
            }
            catch (OperationCanceledException)
            {
                try { client?.Dispose(); } catch { }
                break;
            }
            catch (Exception ex)
            {
                try { client?.Dispose(); } catch { }
                if (ct.IsCancellationRequested) break;
                LogBridge($"AcceptTcpClient error: {ex.Message}");
                try { await Task.Delay(200, ct); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    private static async Task HandleTcpClientAsync(
        TcpClient client,
        Action<BrowserDownloadRequest> onRequestReceived,
        CancellationToken ct)
    {
        using TcpClient tcp = client;
        tcp.ReceiveTimeout = 3000;
        tcp.SendTimeout = 3000;

        try
        {
            await using NetworkStream stream = tcp.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
            using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

            string? line = await reader.ReadLineAsync(ct);
            if (!string.IsNullOrWhiteSpace(line))
            {
                var req = JsonSerializer.Deserialize<BrowserDownloadRequest>(line, JsonOpts);
                if (req != null)
                {
                    if (string.Equals(req.Action, "ping", StringComparison.OrdinalIgnoreCase))
                    {
                        await writer.WriteLineAsync("OK");
                        return;
                    }

                    if (string.Equals(req.Action, "show", StringComparison.OrdinalIgnoreCase) || IsValidHttpUrl(req.Url))
                    {
                        onRequestReceived(req);
                        await writer.WriteLineAsync("OK");
                        return;
                    }
                }
            }

            await writer.WriteLineAsync("ERR");
        }
        catch (Exception ex)
        {
            LogBridge($"HandleTcpClient error: {ex.Message}");
        }
    }

    public static string RegisterNativeHost(string extensionId)
    {
        string cleanId = extensionId.Trim().ToLowerInvariant();
        if (!IsValidExtensionId(cleanId))
        {
            throw new ArgumentException("Extension ID harus terdiri dari 32 huruf kecil (a-p).");
        }

        string exePath = ResolveExecutablePath();
        string dataDir = Path.Combine(AppContext.BaseDirectory, "data");
        Directory.CreateDirectory(dataDir);

        string manifestPath = Path.Combine(dataDir, $"{HostName}.json");
        var manifestObj = new
        {
            name = HostName,
            description = "ByteSplit Native Messaging Host",
            path = exePath,
            type = "stdio",
            allowed_origins = new[] { $"chrome-extension://{cleanId}/" }
        };

        string manifestJson = JsonSerializer.Serialize(manifestObj, JsonOpts);
        File.WriteAllText(manifestPath, manifestJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        foreach (string regPath in BrowserRegistryPaths)
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(regPath, writable: true);
            key.SetValue(null, manifestPath, RegistryValueKind.String);
        }

        return manifestPath;
    }

    public static void UnregisterNativeHost()
    {
        foreach (string regPath in BrowserRegistryPaths)
        {
            Registry.CurrentUser.DeleteSubKeyTree(regPath, throwOnMissingSubKey: false);
        }

        string manifestPath = Path.Combine(AppContext.BaseDirectory, "data", $"{HostName}.json");
        if (File.Exists(manifestPath))
        {
            File.Delete(manifestPath);
        }
    }

    public static string GetRegisteredExtensionId()
    {
        try
        {
            string manifestPath = Path.Combine(AppContext.BaseDirectory, "data", $"{HostName}.json");
            if (!File.Exists(manifestPath)) return string.Empty;

            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            if (doc.RootElement.TryGetProperty("allowed_origins", out JsonElement origins) &&
                origins.ValueKind == JsonValueKind.Array &&
                origins.GetArrayLength() > 0)
            {
                string? origin = origins[0].GetString();
                if (!string.IsNullOrEmpty(origin) &&
                    origin.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase))
                {
                    return origin["chrome-extension://".Length..].TrimEnd('/');
                }
            }
        }
        catch { }

        return string.Empty;
    }

    public static bool IsValidExtensionId(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length != 32) return false;
        foreach (char c in id)
        {
            if (c < 'a' || c > 'p') return false;
        }
        return true;
    }

    private static bool IsValidHttpUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    private static string ResolveExecutablePath()
    {
        string? procPath = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(procPath) &&
            procPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            !Path.GetFileName(procPath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return procPath;
        }

        string localExe = Path.Combine(AppContext.BaseDirectory, "ByteSplit.exe");
        if (File.Exists(localExe))
            return localExe;

        throw new InvalidOperationException("Jalankan ByteSplit.exe terlebih dahulu sebelum mendaftarkan integrasi browser.");
    }

    private static async Task<bool> ForwardToPipeAsync(string singleLineJson)
    {
        if (await TrySendOnceAsync(singleLineJson, timeoutMs: 1200))
            return true;

        bool alreadyRunning = IsMainInstanceRunning();
        if (!alreadyRunning)
        {
            using var launchLock = new Mutex(false, LaunchLockMutexName);
            bool hasLock = false;
            try
            {
                hasLock = launchLock.WaitOne(TimeSpan.FromSeconds(3));
                if (!IsMainInstanceRunning())
                {
                    string exePath = ResolveExecutablePath();
                    Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                LogBridge($"Auto-launch error: {ex.Message}");
                return false;
            }
            finally
            {
                if (hasLock) launchLock.ReleaseMutex();
            }
        }

        int maxAttempts = alreadyRunning ? 4 : 12;
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            await Task.Delay(250);
            if (await TrySendOnceAsync(singleLineJson, timeoutMs: 700))
                return true;
        }

        LogBridge($"TCP bridge timeout after {maxAttempts} attempts (alreadyRunning={alreadyRunning}).");
        return false;
    }

    private static async Task<bool> TrySendOnceAsync(string singleLineJson, int timeoutMs)
    {
        try
        {
            using var client = new TcpClient();
            using var cts = new CancellationTokenSource(timeoutMs);

            await client.ConnectAsync(IPAddress.Loopback, BridgePort, cts.Token);
            await using NetworkStream stream = client.GetStream();
            using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);

            await writer.WriteLineAsync(singleLineJson);
            string? ack = await reader.ReadLineAsync(cts.Token);
            return string.Equals(ack?.Trim(), "OK", StringComparison.Ordinal);
        }
        catch (Exception ex)
        {
            LogBridge($"TrySendOnce failed: {ex.GetType().Name} - {ex.Message}");
            return false;
        }
    }

    private static void LogBridge(string message)
    {
        try
        {
            string dataDir = Path.Combine(AppContext.BaseDirectory, "data");
            Directory.CreateDirectory(dataDir);
            string logPath = Path.Combine(dataDir, "bridge.log");
            string line = $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}";
            File.AppendAllText(logPath, line);
        }
        catch { }
    }

    private static async Task<int> ReadExactAsync(Stream stream, byte[] buffer, int count)
    {
        int offset = 0;
        while (offset < count)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, count - offset));
            if (read == 0) break;
            offset += read;
        }
        return offset;
    }

    private static async Task WriteNativeResponseAsync(Stream stdout, object payload)
    {
        string json = JsonSerializer.Serialize(payload);
        byte[] body = Encoding.UTF8.GetBytes(json);
        byte[] lenPrefix = BitConverter.GetBytes(body.Length);
        await stdout.WriteAsync(lenPrefix);
        await stdout.WriteAsync(body);
        await stdout.FlushAsync();
    }
}