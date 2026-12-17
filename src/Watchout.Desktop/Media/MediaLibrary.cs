using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Watchout.Core;
using Watchout.Core.Media;
using Watchout.Core.Models;
using Watchout.Core.Stage;

namespace Watchout.Desktop.Media;

public static class MediaLibrary
{
    public static async Task<List<string>> ImportFilesAsync(IEnumerable<string> paths, ProducerSession session)
    {
        await FfmpegTools.DetectAsync();
        var root = Path.Combine(App.DataDir(), "media");
        var ids = new List<string>();
        foreach (var src in Codecs.CollapseImportPaths(paths))
        {
            if (!File.Exists(src)) continue;
            var bytes = new FileInfo(src).Length;
            var dest = src;
            session.Log($"Linking {Path.GetFileName(src)} ({MediaPolicy.FormatBytes(bytes)}) — playing from the original disk file, not copying into AppData");

            var probe = await FfmpegTools.ProbeAsync(dest);
            if (Codecs.ExtOf(src) == "wav" && WavHeader.TryReadFile(dest, out var wav))
            {
                probe.Channels = wav.Channels;
                probe.BitDepth = wav.BitsPerSample;
                probe.HasAudio = true;
                if (string.IsNullOrEmpty(probe.Codec)) probe.Codec = $"pcm_s{wav.BitsPerSample}le";
            }
            if (probe.Width == 0 && Codecs.MediaKind(src) == AssetKind.Image)
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = LocalUri(dest);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    probe.Width = bmp.PixelWidth;
                    probe.Height = bmp.PixelHeight;
                    probe.Codec = Codecs.ExtOf(src).ToUpperInvariant();
                }
                catch { /* still import */ }
            }

            var prepared = FindPreparedH264(src, dest);
            if (prepared is not null)
            {
                probe = await FfmpegTools.ProbeAsync(prepared);
                dest = prepared;
                session.Log($"Using prepared H.264 next to {Path.GetFileName(src)} — DXVA playback starts immediately");
            }

            var media = MediaImport.FromProbe(src, dest, probe, bytes, linked: true);
            if (prepared is not null)
            {
                media.ProxyPath = prepared;
                media.ProxyVersion = Codecs.ProxyVersion;
                media.Optimized = true;
                media.Url = MediaImport.ToFileUrl(prepared);
            }

            if (Codecs.MediaKind(src) == AssetKind.Video)
                media.PosterUrl = await ExtractPosterAsync(media.Id, dest);

            session.ApplyImported(media);
            ids.Add(media.Id);

            var autoCompat = prepared is null
                && FfmpegTools.Available
                && Codecs.CompatibilityReason(media.Kind, probe.Codec, dest, probe.BitDepth, probe.Fps, probe.Width, probe.Height) is not null;
            if (autoCompat)
                StartCompat(session, media.Id, null);
            else if (Codecs.ClientPlayWarning(probe.Codec, dest) is { } warn)
                session.Log($"{Path.GetFileName(src)} — {warn}", "warn");

            if (!autoCompat && prepared is null && FfmpegTools.Available && MediaPolicy.ShouldBuildFullProxy(bytes, probe.Width, probe.Height)
                && (Codecs.NeedsH264Transcode(probe.Codec, dest) || WavHeader.NeedsStereoDownmix(probe.Channels)))
            {
                var id = media.Id;
                var audioOnly = Codecs.MediaKind(src) == AssetKind.Audio || WavHeader.NeedsStereoDownmix(probe.Channels) && probe.Width == 0;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        if (audioOnly)
                        {
                            var proxy = Path.Combine(root, "proxies", $"{id}.stereo.wav");
                            UiLog(session, $"Downmixing {Path.GetFileName(src)} ({probe.Channels} ch) → stereo WAV for Media Foundation");
                            if (FfmpegTools.FfmpegPath is null) throw new InvalidOperationException("ffmpeg not found");
                            var result = await FfmpegTools.RunAsync(FfmpegTools.FfmpegPath, Codecs.AudioDownmixArgs(dest, proxy, probe.Channels));
                            if (result.Code != 0) throw new InvalidOperationException(result.Stderr);
                            var updated = MediaImport.WithH264Proxy(media, proxy, probe);
                            updated.Codec = "pcm stereo";
                            updated.Notes = $"{Path.GetFileName(src)} · {probe.Channels} ch downmixed to stereo";
                            Ui(session, () => session.ApplyImported(updated));
                        }
                        else
                        {
                            var proxy = Path.Combine(root, "proxies", $"{id}.v{Codecs.ProxyVersion}.mp4");
                            UiLog(session, $"Transcoding {Path.GetFileName(src)} → H.264 ({FfmpegTools.H264Encoder}) for DXVA. Not WebM.");
                            await FfmpegTools.TranscodeH264Async(dest, proxy, probe, null, progress: null);
                            var updated = MediaImport.WithH264Proxy(media, proxy, probe);
                            Ui(session, () => session.ApplyImported(updated));
                        }
                    }
                    catch (Exception ex)
                    {
                        UiLog(session, ex.Message, "error");
                    }
                });
            }
        }
        return ids;
    }

    static readonly object CompatLock = new();
    static readonly HashSet<string> CompatBusy = [];
    static readonly HashSet<string> CompatFailed = [];
    static bool _compatScanQueued;
    static bool _ffmpegNagged;

    /// <summary>
    /// Checks the clips on the timeline shortly after the show changes and builds
    /// an 8-bit H.264 version for any that DXVA cannot play (HEVC, 10-bit/HDR, 120 fps, AV1, VP9, ProRes).
    /// </summary>
    public static void ScheduleCompatScan(ProducerSession session)
    {
        lock (CompatLock)
        {
            if (_compatScanQueued) return;
            _compatScanQueued = true;
        }
        _ = Task.Run(async () =>
        {
            await Task.Delay(1500);
            lock (CompatLock) _compatScanQueued = false;
            Ui(session, () => ScanCompat(session));
        });
    }

    static void ScanCompat(ProducerSession session)
    {
        var show = session.Show;
        if (show is null) return;
        var used = new HashSet<string>();
        foreach (var cue in show.Timelines.SelectMany(t => t.Cues))
            if (!string.IsNullOrEmpty(cue.AssetId)) used.Add(cue.AssetId);
        foreach (var asset in show.Assets.ToList())
        {
            if (!used.Contains(asset.Id) || Codecs.HasCompatVersion(asset)) continue;
            if (Codecs.CompatibilityReason(asset) is null) continue;
            StartCompat(session, asset.Id, null);
        }
    }

    /// <summary>Output or Stage could not decode this file: build the compatibility version even if its tags looked fine.</summary>
    public static void RequestCompatForFile(string playbackPath, string why)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null) return;
        d.BeginInvoke(() =>
        {
            var session = App.Session;
            var target = SafeFullPath(playbackPath);
            var asset = session.Show?.Assets.FirstOrDefault(a =>
                a.Kind == AssetKind.Video && string.Equals(SafeFullPath(Codecs.TryFileUrl(Codecs.PlaybackPath(a)) ?? Codecs.PlaybackPath(a)), target, StringComparison.OrdinalIgnoreCase));
            if (asset is not null) StartCompat(session, asset.Id, why);
        });
    }

    public static void RequestCompatForAsset(string? assetId, string why)
    {
        if (string.IsNullOrEmpty(assetId)) return;
        var d = Application.Current?.Dispatcher;
        d?.BeginInvoke(() => StartCompat(App.Session, assetId, why));
    }

    static string SafeFullPath(string path)
    {
        try { return Path.GetFullPath(path); } catch { return path; }
    }

    static void StartCompat(ProducerSession session, string assetId, string? forcedReason)
    {
        var asset = session.Show?.Assets.FirstOrDefault(a => a.Id == assetId);
        if (asset is null || asset.Kind != AssetKind.Video || Codecs.HasCompatVersion(asset)) return;
        var reason = forcedReason ?? Codecs.CompatibilityReason(asset);
        if (reason is null) return;
        var file = !string.IsNullOrEmpty(asset.OriginalPath) && File.Exists(asset.OriginalPath) ? asset.OriginalPath : null;
        if (file is null) return;
        if (!FfmpegTools.Available && _ffmpegNagged) return;
        lock (CompatLock)
        {
            if (CompatFailed.Contains(assetId) || !CompatBusy.Add(assetId)) return;
        }

        var name = asset.Name;
        var dest = Path.Combine(App.DataDir(), "media", "proxies", Codecs.CompatDestName(assetId));
        session.Log($"{name} — {reason}. WatchMe is making an 8-bit H.264 compatibility version in the background and will switch playback to it when it is ready.", "warn");
        _ = Task.Run(async () =>
        {
            var failed = false;
            try
            {
                if (!FfmpegTools.Available) await FfmpegTools.DetectAsync();
                if (!FfmpegTools.Available)
                {
                    failed = true;
                    if (!_ffmpegNagged)
                    {
                        _ffmpegNagged = true;
                        UiLog(session, $"{name} needs a compatibility version but ffmpeg was not found. Install ffmpeg (winget install Gyan.FFmpeg) and restart WatchMe.", "error");
                    }
                    return;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                if (!File.Exists(dest))
                {
                    var probe = await FfmpegTools.ProbeAsync(file);
                    UiLog(session, $"Converting {name} → 8-bit H.264 ({probe.Width}×{probe.Height}, {probe.Fps:0} fps) at up to {Codecs.CompatMaxWidth} px wide and {Codecs.CompatMaxFps:0} fps. Large 4K clips take a few minutes.");
                    var (ok, error) = await FfmpegTools.TranscodeCompatAsync(file, dest, probe);
                    if (!ok)
                    {
                        failed = true;
                        UiLog(session, $"{name} — compatibility conversion failed: {error}", "error");
                        return;
                    }
                }
                var url = MediaImport.ToFileUrl(dest);
                Ui(session, () => session.PushAssetRevision(assetId, url, dest,
                    $"Compatibility version ready — {name} now plays as 8-bit H.264 (≤{Codecs.CompatMaxFps:0} fps, ≤{Codecs.CompatMaxWidth} px)"));
            }
            catch (Exception ex)
            {
                failed = true;
                UiLog(session, $"{name} — compatibility conversion failed: {ex.Message}", "error");
            }
            finally
            {
                lock (CompatLock)
                {
                    CompatBusy.Remove(assetId);
                    if (failed) CompatFailed.Add(assetId);
                }
            }
        });
    }

    public static async Task CreateVersionAsync(string assetId, ProducerSession session)
    {
        await FfmpegTools.DetectAsync();
        var asset = session.Show?.Assets.FirstOrDefault(a => a.Id == assetId);
        if (asset is null)
        {
            session.Log("Select an imported clip in Assets first", "warn");
            return;
        }
        if (asset.Kind is not (AssetKind.Video or AssetKind.Audio))
        {
            session.Log("Create version is for video or audio files", "warn");
            return;
        }
        if (!FfmpegTools.Available)
        {
            session.Log("ffmpeg is not on PATH — install it to create an H.264 version", "warn");
            return;
        }
        var src = Codecs.PlaybackPath(asset);
        var file = Codecs.TryFileUrl(src) ?? (File.Exists(src) ? src : asset.OriginalPath);
        if (string.IsNullOrEmpty(file) || !File.Exists(file))
        {
            session.Log($"No file on disk for {asset.Name}", "warn");
            return;
        }
        var probe = await FfmpegTools.ProbeAsync(file);
        var dest = Path.Combine(App.DataDir(), "media", "proxies", $"{asset.Id}.v{DateTime.UtcNow:yyyyMMddHHmmss}.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        session.Log($"Creating H.264 version of {asset.Name} ({FfmpegTools.H264Encoder}) — not WebM");
        try
        {
            await FfmpegTools.TranscodeH264Async(file, dest, probe, null, progress: null);
            var url = MediaImport.ToFileUrl(dest);
            Ui(session, () => session.PushAssetRevision(assetId, url, dest, $"H.264 version · {FfmpegTools.H264Encoder} · DXVA"));
        }
        catch (Exception ex)
        {
            session.Log(ex.Message, "error");
        }
    }

    public static async Task EncodeHapAsync(string assetId, ProducerSession session)
    {
        await FfmpegTools.DetectAsync();
        var asset = session.Show?.Assets.FirstOrDefault(a => a.Id == assetId);
        if (asset is null || asset.Kind != AssetKind.Video)
        {
            session.Log("Select a video in Assets, then Encode HAP", "warn");
            return;
        }
        if (!FfmpegTools.Available)
        {
            session.Log("ffmpeg is not on PATH — HAP encode needs ffmpeg built with libsnappy/hap", "warn");
            return;
        }
        var src = Codecs.PlaybackPath(asset);
        var file = Codecs.TryFileUrl(src) ?? (File.Exists(src) ? src : asset.OriginalPath);
        if (string.IsNullOrEmpty(file) || !File.Exists(file))
        {
            session.Log($"No file on disk for {asset.Name}", "warn");
            return;
        }
        var dest = Path.Combine(App.DataDir(), "media", "proxies", $"{asset.Id}.hap.mov");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        session.Log($"Encoding HAP Q of {asset.Name} — optional GPU DXT texture. Play already uses the original H.264.");
        try
        {
            await FfmpegTools.HapEncodeAsync(file, dest, alpha: false, progress: null);
            var url = MediaImport.ToFileUrl(dest);
            Ui(session, () => session.PushAssetRevision(assetId, url, dest, "HAP Q · optional GPU texture"));
        }
        catch (Exception ex)
        {
            session.Log($"HAP encode failed: {ex.Message}", "error");
        }
    }

    static void Ui(ProducerSession session, Action action)
    {
        _ = session;
        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess()) action();
        else d.Invoke(action);
    }

    static void UiLog(ProducerSession session, string message, string level = "info") =>
        Ui(session, () => session.Log(message, level));

    static string? FindPreparedH264(string src, string dest)
    {
        foreach (var candidate in Codecs.PreparedSidecarCandidates(src, dest))
        {
            if (File.Exists(candidate) && Codecs.IsPreparedH264Sidecar(src, candidate) && Codecs.PlaysNatively("h264", candidate))
                return candidate;
        }
        return null;
    }

    static async Task<string?> ExtractPosterAsync(string id, string src)
    {
        if (!FfmpegTools.Available || FfmpegTools.FfmpegPath is null) return null;
        var poster = Path.Combine(App.DataDir(), "media", "proxies", $"{id}.poster.jpg");
        var result = await FfmpegTools.RunAsync(FfmpegTools.FfmpegPath, ["-y", "-ss", "0.15", "-i", src, "-frames:v", "1", "-q:v", "3", poster]);
        return result.Code == 0 && File.Exists(poster) ? MediaImport.ToFileUrl(poster) : null;
    }

    public static ImageSource? LoadStill(Asset asset)
    {
        if (DemoArt.ForUrl(asset.Url, Math.Max(64, (int)asset.Width), Math.Max(64, (int)asset.Height)) is { } demo)
            return demo;
        var path = asset.PosterUrl ?? Codecs.PlaybackPath(asset);
        var file = Codecs.TryFileUrl(path) ?? (File.Exists(path) ? path : null);
        if (file is null || !File.Exists(file)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = LocalUri(file);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    public static Uri LocalUri(string path)
    {
        if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(path, UriKind.Absolute, out var file))
            return file;
        return new Uri(Path.GetFullPath(path));
    }

    public static BitmapSource? ChromaKey(BitmapSource source, string hex, double tolerance)
    {
        if (!CueLooks.TryParseHex(hex, out var kr, out var kg, out var kb)) return null;
        try
        {
            var conv = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
            var w = conv.PixelWidth;
            var h = conv.PixelHeight;
            var stride = w * 4;
            var pixels = new byte[h * stride];
            conv.CopyPixels(pixels, stride, 0);
            var t = Math.Max(8, tolerance) * 2.55;
            var limit = t * 3;
            for (var i = 0; i < pixels.Length; i += 4)
            {
                var d = Math.Abs(pixels[i + 2] - kr) + Math.Abs(pixels[i + 1] - kg) + Math.Abs(pixels[i] - kb);
                if (d < limit) pixels[i + 3] = 0;
            }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
