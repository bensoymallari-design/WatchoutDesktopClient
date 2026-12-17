using Watchout.Core.Media;
using Watchout.Core.Models;
using Xunit;

namespace Watchout.Core.Tests;

public class CodecTests
{
    [Fact]
    public void ClassifiesCommonExtensions()
    {
        Assert.Equal(AssetKind.Image, Codecs.MediaKind("wall.png"));
        Assert.Equal(AssetKind.Audio, Codecs.MediaKind("sting.wav"));
        Assert.Equal(AssetKind.Video, Codecs.MediaKind("show.mov"));
        Assert.Equal(AssetKind.Video, Codecs.MediaKind("loop.mp4"));
    }

    [Fact]
    public void H264Mp4PlaysNativelyThroughDxva()
    {
        Assert.True(Codecs.PlaysNatively("h264", "clip.mp4", "video/mp4"));
        Assert.True(Codecs.PlaysNatively("avc", "show.mov"));
        Assert.True(Codecs.PlaysNatively("hevc", "clip.mp4"));
        Assert.False(Codecs.NeedsH264Transcode("h264", "clip.mp4", "video/mp4"));
    }

    [Fact]
    public void HapDxvProresNeedH264NotWebm()
    {
        Assert.True(Codecs.NeedsH264Transcode("prores", "clip.mov"));
        Assert.False(Codecs.NeedsH264Transcode("hap", "clip.mov"));
        Assert.True(Codecs.NeedsH264Transcode("dxv", "clip.dxv"));
        Assert.False(Codecs.PlaysNatively("hap", "clip.mov"));
        Assert.True(HapCodec.IsHap("hap", "clip.mov"));
    }

    [Fact]
    public void WavDoesNotNeedAProxy()
    {
        Assert.True(Codecs.PlaysNatively("pcm_s16le", "hit.wav"));
        Assert.False(Codecs.NeedsH264Transcode("pcm_s16le", "hit.wav"));
    }

    [Fact]
    public void H264TranscodeKeepsPixelsAacAndNeverMentionsWebm()
    {
        var args = Codecs.H264TranscodeArgs("in.mov", "out.mp4", "libx264", 3840, 2160);
        Assert.DoesNotContain("-an", args);
        Assert.Contains("0:a:0?", args);
        Assert.Contains("aac", args);
        Assert.Contains("libx264", args);
        Assert.Contains("yuv420p", args);
        Assert.Contains("high", args);
        Assert.Contains("scale=3840:2160", args);
        Assert.DoesNotContain(args, a => a.Contains("webm", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(args, a => a.Contains("libvpx", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("out.mp4", args[^1]);
    }

    [Fact]
    public void LaptopPrepareDownscales4k()
    {
        var size = Codecs.ScaledProxySize(3840, 2160, 1920);
        Assert.Equal((1920, 1080), size);
        var args = Codecs.H264TranscodeArgs("in.mov", "in.mp4", "libx264", 3840, 2160, 1920);
        Assert.Contains("scale=1920:1080", args);
    }

    [Fact]
    public void SidecarMp4SitsNextToTheMaster()
    {
        Assert.Equal(Path.Combine("C:", "Shows", "clip.mp4"), Codecs.SiblingH264Path(Path.Combine("C:", "Shows", "clip.mov")));
        Assert.Equal("/shows/loop.mp4", Codecs.SiblingH264Path("/shows/loop.mp4"));
        Assert.DoesNotContain("/shows/loop.mp4", Codecs.PreparedSidecarCandidates("/shows/loop.mp4"));
        Assert.Contains(Path.Combine("C:", "Shows", "clip.mp4"), Codecs.PreparedSidecarCandidates(Path.Combine("C:", "Shows", "clip.mov")));
        Assert.False(Codecs.IsPreparedH264Sidecar("/shows/hdr.mp4", "/shows/hdr.mp4"));
        Assert.True(Codecs.IsPreparedH264Sidecar("/shows/clip.mov", "/shows/clip.mp4"));
        Assert.True(Codecs.PrefersPreparedH264("hevc", "clip.mp4"));
        Assert.False(Codecs.PrefersPreparedH264("h264", "Ultimate 4K Dolby Vision.mp4"));
        Assert.False(Codecs.PrefersPreparedH264("h264", "clip.mp4"));
        Assert.Contains("8-bit H.264", Codecs.ClientPlayWarning("hevc", "clip.mp4"));
        Assert.Null(Codecs.ClientPlayWarning("h264", "clip.mp4"));
        Assert.Null(Codecs.ClientPlayWarning("hap_q", "clip.hap.mov"));
        Assert.Null(Codecs.ClientPlayWarning("prores", "clip.mov"));
    }

    [Fact]
    public void HardwareEncoderPreference()
    {
        Assert.Equal("h264_nvenc", Codecs.PickH264Encoder(["libx264", "h264_nvenc", "h264_qsv"]));
        Assert.Equal("h264_amf", Codecs.PickH264Encoder(["libx264", "h264_amf"]));
        Assert.Equal("h264_qsv", Codecs.PickH264Encoder(["libx264", "h264_qsv"]));
        Assert.Equal("libx264", Codecs.PickH264Encoder(["libx264", "libvpx-vp9"]));
    }

    [Fact]
    public void CliIsFfmpegH264NotVp9()
    {
        var cmd = Codecs.H264Cli("show.mov", "show.mp4");
        Assert.Contains("libx264", cmd);
        Assert.Contains("aac", cmd);
        Assert.EndsWith("show.mp4", cmd);
        Assert.DoesNotContain("webm", cmd);
        Assert.DoesNotContain("libvpx", cmd);
    }

    [Fact]
    public void NativeH264DoesNotNeedRebuild()
    {
        Assert.False(Codecs.NeedsHqRebuild(new Asset
        {
            Kind = AssetKind.Video,
            Codec = "h264",
            OriginalPath = "clip.mp4",
            ProxyVersion = 3,
        }));
        Assert.False(Codecs.NeedsHqRebuild(new Asset
        {
            Kind = AssetKind.Video,
            Codec = "hap",
            OriginalPath = "clip.mov",
        }));
        Assert.False(Codecs.NeedsHqRebuild(new Asset
        {
            Kind = AssetKind.Audio,
            Codec = "pcm_s16le",
            OriginalPath = "hit.wav",
            ProxyVersion = 4,
        }));
        Assert.False(Codecs.NeedsHqRebuild(new Asset { Kind = AssetKind.Image, OriginalPath = "card.png" }));
        Assert.False(Codecs.NeedsHqRebuild(new Asset
        {
            Kind = AssetKind.Video,
            Codec = "hap",
            OriginalPath = "show.mov",
            Bytes = 100L * 1024 * 1024 * 1024,
            Width = 3840,
            Height = 2160,
        }));
    }

    [Fact]
    public void PlaybackPrefersH264SidecarForHevcOriginal()
    {
        var dir = Path.Combine(Path.GetTempPath(), "watchout-codec-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(dir);
        var hevc = Path.Combine(dir, "hdr.mp4");
        var h264 = Path.Combine(dir, "hdr.prepared.mp4");
        File.WriteAllText(hevc, "x");
        File.WriteAllText(h264, "y");
        try
        {
            var asset = new Asset
            {
                Codec = "hevc",
                OriginalPath = hevc,
                ProxyPath = h264,
                Optimized = true,
                Url = new Uri(hevc).AbsoluteUri,
            };
            Assert.Equal(h264, Codecs.PlaybackPath(asset));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void PlaybackPrefersOriginalH264OverLeftoverWebm()
    {
        var dir = Path.Combine(Path.GetTempPath(), "watchout-codec-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(dir);
        var mp4 = Path.Combine(dir, "clip.mp4");
        var webm = Path.Combine(dir, "clip.webm");
        File.WriteAllText(mp4, "x");
        File.WriteAllText(webm, "y");
        try
        {
            var asset = new Asset
            {
                Codec = "h264",
                OriginalPath = mp4,
                ProxyPath = webm,
                Url = new Uri(webm).AbsoluteUri,
            };
            Assert.Equal(mp4, Codecs.PlaybackPath(asset));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void FileUrlKeepsSpacesInThePath()
    {
        var path = Path.Combine(Path.GetTempPath(), "Ultimate 4K clip.mp4");
        var url = MediaImport.ToFileUrl(path);
        Assert.StartsWith("file:", url, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("4K", url);
        var back = Codecs.TryFileUrl(url);
        Assert.NotNull(back);
        Assert.Equal(Path.GetFullPath(path), Path.GetFullPath(back!));
    }

    [Theory]
    [InlineData("hevc + aac", 8, 60, 3840, 2160, true)]
    [InlineData("vp9", 8, 30, 1920, 1080, true)]
    [InlineData("av1 + opus", 8, 30, 1920, 1080, true)]
    [InlineData("prores + pcm_s16le", 10, 30, 1920, 1080, true)]
    [InlineData("h264 + aac", 10, 30, 1920, 1080, true)]
    [InlineData("h264 + aac", 8, 120, 3840, 2160, true)]
    [InlineData("h264 + aac", 8, 60, 3840, 2160, false)]
    [InlineData("h264 + aac", 8, 29.97, 1920, 1080, false)]
    [InlineData("hap", 8, 30, 1920, 1080, false)]
    public void CompatibilityReasonFlagsWhatDxvaCannotPlay(string codec, int bits, double fps, double w, double h, bool flagged)
    {
        var reason = Codecs.CompatibilityReason(AssetKind.Video, codec, "clip.mp4", bits, fps, w, h);
        Assert.Equal(flagged, reason is not null);
    }

    [Fact]
    public void CompatibilityReasonIgnoresImagesAudioAndLiveSources()
    {
        Assert.Null(Codecs.CompatibilityReason(AssetKind.Image, "hevc", "a.png", 10, 120, 8000, 8000));
        Assert.Null(Codecs.CompatibilityReason(AssetKind.Audio, "aac", "a.m4a", 0, 0, 0, 0));
        Assert.Null(Codecs.CompatibilityReason(AssetKind.Video, "hevc", null, 10, 120, 3840, 2160));
    }

    [Fact]
    public void CompatVersionBecomesThePlaybackFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "watchme-compat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var original = Path.Combine(dir, "master.mp4");
            var compat = Path.Combine(dir, Codecs.CompatDestName("asset_1"));
            File.WriteAllText(original, "x");
            var asset = new Asset { Id = "asset_1", Kind = AssetKind.Video, Codec = "hevc + aac", OriginalPath = original, BitDepth = 10 };
            Assert.NotNull(Codecs.CompatibilityReason(asset));
            Assert.False(Codecs.HasCompatVersion(asset));

            File.WriteAllText(compat, "y");
            asset.ProxyPath = compat;
            Assert.True(Codecs.HasCompatVersion(asset));
            Assert.Equal(compat, Codecs.PlaybackPath(asset));

            var plain = new Asset { Id = "asset_2", Kind = AssetKind.Video, Codec = "h264 + aac", OriginalPath = original, ProxyPath = compat };
            Assert.Equal(compat, Codecs.PlaybackPath(plain));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void CompatTranscodeArgsCap60FpsAnd1080WideAndTonemapHdr()
    {
        var args = Codecs.CompatTranscodeArgs("in.mp4", "out.mp4", "libx264", 3840, 2160, 119.88, tonemap: true, 2);
        var vf = args[Array.IndexOf(args, "-vf") + 1];
        Assert.Contains("fps=60", vf);
        Assert.Contains("scale=1920:1080", vf);
        Assert.Contains("tonemap=", vf);
        Assert.EndsWith("format=yuv420p", vf);
        Assert.Equal("yuv420p", args[Array.IndexOf(args, "-pix_fmt") + 1]);
        Assert.Equal("out.mp4", args[^1]);

        var sdr = Codecs.CompatTranscodeArgs("in.mp4", "out.mp4", "libx264", 1280, 720, 30, tonemap: false, 2);
        var sdrVf = sdr[Array.IndexOf(sdr, "-vf") + 1];
        Assert.DoesNotContain("fps=", sdrVf);
        Assert.DoesNotContain("tonemap", sdrVf);
        Assert.Contains("scale=1280:720", sdrVf);
    }

    [Fact]
    public void HdrTransfersAreRecognised()
    {
        Assert.True(Codecs.IsHdrTransfer("smpte2084"));
        Assert.True(Codecs.IsHdrTransfer("arib-std-b67"));
        Assert.False(Codecs.IsHdrTransfer("bt709"));
        Assert.False(Codecs.IsHdrTransfer(null));
    }
}
