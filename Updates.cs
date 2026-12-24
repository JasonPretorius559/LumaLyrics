using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Networking.Connectivity;

namespace Luma;

/// <summary>
/// Updates from this project's GitHub releases. A new version is downloaded beside the app, checked against the SHA-256 GitHub
/// publishes for it, started once out of sight, and only then swapped in when Luma closes.
/// </summary>
public partial class Player
{
    const string Repository = "JasonPretorius559/LumaLyrics";
    static readonly Version Current = Normal(typeof(Player).Assembly.GetName().Version ?? new Version(1, 0, 0));
    static Version Normal(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));
    // Only the released single file updates itself. A development build has its library next to it and is left alone.
    static bool Released => Environment.ProcessPath is { } path && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        !File.Exists(Path.Combine(AppContext.BaseDirectory, "LumaLyrics.dll"));
    static string AppFile => Environment.ProcessPath!;
    static string StagedFile => Path.ChangeExtension(AppFile, ".update.exe");
    static string OldFile => Path.ChangeExtension(AppFile, ".old.exe");

    sealed record Update(Version Version, string Url, string Sha256, long Size);
    Update? staged; bool updating, restarting; string updateNote = "";
    readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromSeconds(15) };

    /// <summary>Reads a release, and refuses anything that is not a newer build of this app with a published checksum.</summary>
    static Update? ReadRelease(string json, Version current, string asset)
    {
        using var data = JsonDocument.Parse(json); var root = data.RootElement;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean()) return null;
        if (!Version.TryParse((root.GetProperty("tag_name").GetString() ?? "").TrimStart('v'), out var version) || Normal(version) <= current) return null;
        foreach (var x in root.GetProperty("assets").EnumerateArray())
        {
            if (x.GetProperty("name").GetString() != asset) continue;
            string url = x.GetProperty("browser_download_url").GetString() ?? "", digest = x.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString()! : "";
            long size = x.GetProperty("size").GetInt64();
            if (!url.StartsWith($"https://github.com/{Repository}/releases/download/", StringComparison.Ordinal) || !Regex.IsMatch(digest, "^sha256:[0-9a-f]{64}$") || size is < 1_000_000 or > 400_000_000) return null;
            return new(Normal(version), url, digest[7..], size);
        }
        return null;
    }
    static async Task<bool> Genuine(string file, Update update)
    {
        if (!File.Exists(file) || new FileInfo(file).Length != update.Size) return false;
        await using var stream = File.OpenRead(file);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream)).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>Starts a version with no window. It answers only if it unpacks, loads and is the version it claims to be.</summary>
    static async Task<bool> Healthy(string file, Version version)
    {
        using var p = Process.Start(new ProcessStartInfo(file, ["--health", version.ToString()]) { UseShellExecute = false, CreateNoWindow = true });
        if (p == null) return false;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await p.WaitForExitAsync(limit.Token); return p.ExitCode == 0; }
        catch (OperationCanceledException) { p.Kill(); return false; }
    }
    /// <summary>Windows lets a running program be renamed, so the new file takes its name and the old one is kept until the next start.</summary>
    static bool Swap(string app, string next, string old)
    {
        try { File.Delete(old); File.Move(app, old); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        try { File.Move(next, app); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { File.Move(old, app); return false; }
    }
    static bool Metered()
    {
        try { return NetworkInformation.GetInternetConnectionProfile()?.GetConnectionCost() is { NetworkCostType: not NetworkCostType.Unrestricted }; }
        catch (Exception) { return false; }
    }

    void StartUpdates()
    {
        if (!Released) { updateNote = "Development build. Released versions update themselves."; return; }
        updateNote = $"Version {Current}";
        _ = Task.Run(async () =>
        {
            // The previous version may still be closing.
            for (int i = 0; i < 20 && File.Exists(OldFile); i++) { try { File.Delete(OldFile); } catch (Exception) { await Task.Delay(500); } }
        });
        updateTimer.Tick += async (_, _) => { updateTimer.Interval = TimeSpan.FromHours(6); if (prefs.AutoUpdate) await CheckUpdates(false); };
        updateTimer.Start();
    }
    void Noted(string note) { updateNote = note; if (tab == 4) RefreshStudio(); }
    async Task CheckUpdates(bool asked)
    {
        if (!Released || updating || staged != null) return;
        updating = true;
        try
        {
            if (asked) Noted("Checking for updates…");
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LumaLyrics/" + Current);
            string asset = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "LumaLyrics-arm64.exe" : "LumaLyrics-x64.exe";
            var update = ReadRelease(await client.GetStringAsync($"https://api.github.com/repos/{Repository}/releases/latest"), Current, asset);
            if (update == null) { try { File.Delete(StagedFile); } catch (Exception) { } Noted($"Version {Current} is up to date"); return; }
            if (!asked && Metered()) { Noted($"Version {update.Version} is available. It will download on an unmetered connection."); return; }
            if (!await Task.Run(() => Genuine(StagedFile, update)))
            {
                Noted($"Downloading version {update.Version}…");
                using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(30));
                using var response = await client.GetAsync(update.Url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
                response.EnsureSuccessStatusCode();
                await using (var file = File.Create(StagedFile)) await response.Content.CopyToAsync(file, limit.Token);
                if (!await Task.Run(() => Genuine(StagedFile, update))) { File.Delete(StagedFile); Noted("The download did not match its checksum, so it was discarded"); return; }
            }
            if (!await Healthy(StagedFile, update.Version)) { File.Delete(StagedFile); Noted($"Version {update.Version} does not start on this PC, so Luma stayed on {Current}"); return; }
            staged = update; Noted($"Version {update.Version} is ready. It installs when you exit Luma."); BuildMenu();
            tray?.ShowBalloonTip(6000, $"Luma {update.Version} is ready", "Right-click Luma's icon by the clock and choose Restart to update, or it installs when you exit.", System.Windows.Forms.ToolTipIcon.None);
        }
        catch (UnauthorizedAccessException) { Noted("Luma can't write to its own folder. Move it somewhere like Documents to get updates."); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or JsonException or KeyNotFoundException or InvalidOperationException or System.ComponentModel.Win32Exception) { Noted("Couldn't update just now. Luma will try again later."); }
        finally { updating = false; }
    }
    void RestartToUpdate() { restarting = true; Leave(); }
    /// <summary>Runs once every window is closed.</summary>
    void FinishUpdate()
    {
        updateTimer.Stop();
        if (staged == null) return;
        // Checked again, because the file has been sitting in a folder other programs can write to.
        if (!Task.Run(() => Genuine(StagedFile, staged)).GetAwaiter().GetResult()) return;
        Swap(AppFile, StagedFile, OldFile);
        if (restarting) Process.Start(new ProcessStartInfo(AppFile, "--updated") { UseShellExecute = false });
    }

    // ---- one copy at a time ------------------------------------------------------------------------------------
    static Mutex? single; static EventWaitHandle? knock;
    /// <summary>Two copies would fight over the wallpaper and settings, so a second start shows the first one instead.</summary>
    static bool FirstCopy(bool wait)
    {
        single = new Mutex(false, "LumaLyrics.Running"); knock = new EventWaitHandle(false, EventResetMode.AutoReset, "LumaLyrics.Show");
        bool mine; try { mine = single.WaitOne(wait ? 15000 : 0); } catch (AbandonedMutexException) { mine = true; }
        if (!mine) knock.Set();
        return mine;
    }
    void AnswerKnocks() => ThreadPool.RegisterWaitForSingleObject(knock!, (_, _) => Dispatcher.BeginInvoke(OpenLuma), null, -1, false);

    static bool TestUpdates()
    {
        string hash = new('a', 64), good = $"https://github.com/{Repository}/releases/download/v2.0.0/LumaLyrics-x64.exe";
        string Release(string tag, string url, string digest, string extra = "false") => $$"""{"draft":false,"prerelease":{{extra}},"tag_name":"{{tag}}","assets":[{"name":"LumaLyrics-x64.exe","size":70000000,"digest":{{digest}},"browser_download_url":"{{url}}"}]}""";
        Update? Read(string json, string asset = "LumaLyrics-x64.exe") => ReadRelease(json, new(1, 9, 0), asset);
        string sum = $"\"sha256:{hash}\"";
        if (Read(Release("v2.0.0", good, sum)) is not { } found || found.Version != new Version(2, 0, 0) || found.Sha256 != hash) return false;
        if (Read(Release("v1.9.0", good, sum)) != null || Read(Release("v1.10.0", good, sum)) == null || Read(Release("v2.0.0", good, sum, "true")) != null) return false;
        if (Read(Release("v2.0.0", "https://example.com/LumaLyrics-x64.exe", sum)) != null || Read(Release("v2.0.0", good, "null")) != null || Read(Release("v2.0.0", good, sum), "LumaLyrics-arm64.exe") != null) return false;
        string folder = Directory.CreateTempSubdirectory("luma-test-").FullName, app = Path.Combine(folder, "app"), next = Path.Combine(folder, "next"), old = Path.Combine(folder, "old");
        try
        {
            File.WriteAllText(app, "1"); File.WriteAllText(next, "2"); File.WriteAllText(old, "0");
            if (!Swap(app, next, old) || File.ReadAllText(app) != "2" || File.ReadAllText(old) != "1") return false;
            // With no new file to move in, the app has to be left as it was.
            return !Swap(app, next, old) && File.ReadAllText(app) == "2";
        }
        finally { Directory.Delete(folder, true); }
    }
}
