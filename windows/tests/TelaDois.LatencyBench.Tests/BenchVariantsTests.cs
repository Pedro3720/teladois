using TelaDois.Core.Video;
using TelaDois.LatencyBench;

namespace TelaDois.LatencyBench.Tests;

public class BenchVariantsTests
{
    private static BenchVariant Get(string name) => BenchVariants.All.Single(v => v.Name == name);

    [Fact]
    public void NamesAreUniqueAndInTheAgreedOrder()
    {
        string[] expected =
        [
            "base", "lowpower", "veryfast", "cbr", "intrarefresh", "gop4", "nodup", "download", "scale1920", "scale2of3",
            "veryfast-scale1920", "veryfast-scale2of3", "x264", "mf", "fps30",
            "passthrough", "vfr", "nobuffer", "graph", "grab120",
            "amf", "amf-download", "amf-vpp", "amf-vpp30", "amf-download-ull",
        ];
        Assert.Equal(expected, BenchVariants.All.Select(v => v.Name).ToArray());
        Assert.Equal(BenchVariants.All.Count, BenchVariants.All.Select(v => v.Name).Distinct().Count());
    }

    [Fact]
    public void BaseIsTodaysDefault()
    {
        var b = Get("base");
        Assert.Equal("qsv-hwmap", b.ProfileId);
        Assert.Equal(EncodeSettings.Default, b.Settings);
    }

    /// <summary>Desde 2026-10-21 o perfil qsv-hwmap já leva -preset veryfast: base e veryfast geram a mesma linha.</summary>
    [Fact]
    public void BaseAndVeryfastProduceTheSameLineNow()
    {
        var profile = EncoderProfiles.Candidates.Single(p => p.Id == "qsv-hwmap");
        Assert.Equal(
            FfmpegArguments.ForMonitor(profile, 2, 60, Get("base").Settings),
            FfmpegArguments.ForMonitor(profile, 2, 60, Get("veryfast").Settings));
    }

    [Fact]
    public void DownloadUsesTheDownloadProfileWithDefaults()
    {
        var d = Get("download");
        Assert.Equal("qsv-download", d.ProfileId);
        Assert.Equal(EncodeSettings.Default, d.Settings);
    }

    [Fact]
    public void EveryProfileIdExistsInTheCatalog()
    {
        var ids = EncoderProfiles.Candidates.Select(p => p.Id).ToHashSet();
        foreach (var v in BenchVariants.All)
        {
            Assert.Contains(v.ProfileId, ids);
        }
    }

    [Fact]
    public void ScaledVariantsHaveEvenSizes()
    {
        Assert.Equal((1920, 886), Get("scale1920").Settings.ScaleTo);
        var s = Get("scale2of3").Settings.ScaleTo!.Value;
        Assert.Equal((1704, 786), s);
        Assert.Equal(0, s.Width % 2);
        Assert.Equal(0, s.Height % 2);
    }

    [Fact]
    public void OtherVariantsChangeOnlyWhatTheirNameSays()
    {
        Assert.Equal("1", Get("lowpower").Settings.CodecOptionOverrides["-low_power"]);
        Assert.Equal("veryfast", Get("veryfast").Settings.CodecOptionOverrides["-preset"]);

        var cbr = Get("cbr").Settings;
        Assert.Equal("12M", cbr.Bitrate);
        Assert.Equal("12M", cbr.Maxrate);
        Assert.Equal("200k", cbr.Bufsize);

        var ir = Get("intrarefresh").Settings;
        Assert.Equal(["-int_ref_type", "vertical", "-int_ref_cycle_size", "60"], ir.ExtraCodecOptions);
        Assert.Equal(10, ir.GopSeconds);

        Assert.Equal(4, Get("gop4").Settings.GopSeconds);
        Assert.Equal(":dup_frames=0", Get("nodup").Settings.GrabOptions);
    }

    [Theory]
    [InlineData("veryfast-scale1920", 1920, 886)]
    [InlineData("veryfast-scale2of3", 1704, 786)]
    public void CombinationsJoinVeryfastAndTheScale(string name, int width, int height)
    {
        var v = Get(name);
        Assert.Equal("qsv-hwmap", v.ProfileId);
        Assert.Equal((width, height), v.Settings.ScaleTo);
        Assert.Equal("veryfast", Assert.Single(v.Settings.CodecOptionOverrides).Value);
        Assert.Equal("-preset", Assert.Single(v.Settings.CodecOptionOverrides).Key);
        // O resto igual à base: só preset e tamanho mudam.
        Assert.Equal(EncodeSettings.Default with { CodecOptionOverrides = v.Settings.CodecOptionOverrides, ScaleTo = (width, height) }, v.Settings);
        Assert.Equal(BenchVariant.DefaultFps, v.Fps);
    }

    [Theory]
    [InlineData("x264")]
    [InlineData("mf")]
    public void SoftwareAndMediaFoundationDiagnosticsUseTheirProfileWithDefaults(string name)
    {
        var v = Get(name);
        Assert.Equal(name, v.ProfileId);
        Assert.Equal(EncodeSettings.Default, v.Settings);
        Assert.Equal(BenchVariant.DefaultFps, v.Fps);
    }

    [Fact]
    public void Fps30CapturesAndEncodesAt30WithTheSameGopInSeconds()
    {
        var v = Get("fps30");
        Assert.Equal("qsv-hwmap", v.ProfileId);
        Assert.Equal(EncodeSettings.Default, v.Settings);
        Assert.Equal(30, v.Fps);

        var profile = EncoderProfiles.Candidates.Single(p => p.Id == v.ProfileId);
        var args = FfmpegArguments.ForMonitor(profile, 2, v.Fps, v.Settings);
        Assert.Equal("ddagrab=output_idx=2:framerate=30:draw_mouse=1", args[args.ToList().IndexOf("-i") + 1]);
        Assert.Equal("60", args[args.ToList().IndexOf("-g") + 1]);
    }

    /// <summary>ScaleTo é absoluto: na saída 1460×674 (padrão da 5d), 1920×886 e 1704×786 ampliariam a imagem.</summary>
    [Theory]
    [InlineData("scale1920")]
    [InlineData("scale2of3")]
    [InlineData("veryfast-scale1920")]
    [InlineData("veryfast-scale2of3")]
    public void ScaleVariantsAreSkippedWhenTheyWouldEnlarge(string name)
    {
        var reason = BenchVariants.SkipReason(Get(name), 1460, 674);

        Assert.NotNull(reason);
        Assert.Contains(name, reason, StringComparison.Ordinal);
        Assert.Contains("1460×674", reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("scale1920", 1920, 886)] // igual não reduz: também pula
    [InlineData("scale2of3", 1704, 1179)] // só uma dimensão já basta
    public void ScaleNotSmallerInEitherDimensionIsSkipped(string name, int width, int height) =>
        Assert.NotNull(BenchVariants.SkipReason(Get(name), width, height));

    [Fact]
    public void ScaleVariantsRunOnTheFullSizeAndOthersAlwaysRun()
    {
        Assert.Null(BenchVariants.SkipReason(Get("scale1920"), 2556, 1179));
        Assert.Null(BenchVariants.SkipReason(Get("scale2of3"), 2556, 1179));
        Assert.All(BenchVariants.All.Where(v => v.Settings.ScaleTo is null), v => Assert.Null(BenchVariants.SkipReason(v, 1460, 674)));
    }

    [Fact]
    public void OnlyTheFps30VariantsChangeTheFrameRate()
    {
        Assert.Equal(60, BenchVariant.DefaultFps);
        Assert.All(BenchVariants.All.Where(v => v.Name is not ("fps30" or "amf-vpp30")), v => Assert.Equal(BenchVariant.DefaultFps, v.Fps));
    }
    /// <summary>Diagnósticos do parado da Task 5: cada um muda uma coisa só em relação à base (perfil, taxa e o resto iguais).</summary>
    public static TheoryData<string, EncodeSettings> ParadoDiagnostics() => new()
    {
        { "passthrough", EncodeSettings.Default with { OutputOptions = ["-fps_mode", "passthrough"] } },
        { "vfr", EncodeSettings.Default with { OutputOptions = ["-fps_mode", "vfr"] } },
        { "nobuffer", EncodeSettings.Default with { InputOptions = ["-fflags", "nobuffer"] } },
        { "graph", EncodeSettings.Default with { FilterComplex = true } },
        { "grab120", EncodeSettings.Default with { GrabFps = 120 } },
    };

    [Theory]
    [MemberData(nameof(ParadoDiagnostics))]
    public void ParadoDiagnosticsChangeOneThingAgainstBase(string name, EncodeSettings expected)
    {
        var v = Get(name);
        Assert.Equal("qsv-hwmap", v.ProfileId);
        Assert.Equal(BenchVariant.DefaultFps, v.Fps);
        Assert.Equal(expected.InputOptions, v.Settings.InputOptions);
        Assert.Equal(expected.OutputOptions, v.Settings.OutputOptions);
        Assert.Equal(expected with { InputOptions = v.Settings.InputOptions, OutputOptions = v.Settings.OutputOptions }, v.Settings);
    }

    [Theory]
    [InlineData("passthrough", "-preset veryfast -fps_mode passthrough -bf 0 -g 120")]
    [InlineData("vfr", "-preset veryfast -fps_mode vfr -bf 0 -g 120")]
    [InlineData("nobuffer", "-loglevel warning -fflags nobuffer -f lavfi -i ddagrab=output_idx=2:framerate=60:draw_mouse=1 -vf hwmap=")]
    [InlineData("graph", "-loglevel warning -filter_complex ddagrab=output_idx=2:framerate=60:draw_mouse=1,hwmap=derive_device=qsv,format=qsv,vpp_qsv=")]
    [InlineData("grab120", "-i ddagrab=output_idx=2:framerate=120:draw_mouse=1,fps=60 -vf hwmap=")]
    public void ParadoDiagnosticsProduceTheExpectedLine(string name, string fragment)
    {
        var v = Get(name);
        var profile = EncoderProfiles.Candidates.Single(p => p.Id == v.ProfileId);
        var line = string.Join(' ', FfmpegArguments.ForMonitor(profile, 2, v.Fps, v.Settings));
        Assert.Contains(fragment, line, StringComparison.Ordinal);
        Assert.Contains(" -g 120 ", line, StringComparison.Ordinal);
        Assert.EndsWith("-bsf:v h264_metadata=aud=insert -flush_packets 1 -stats_mux_pre pipe:1 -stats_mux_pre_fmt TD {size} -f h264 pipe:1", line, StringComparison.Ordinal);
    }
}
