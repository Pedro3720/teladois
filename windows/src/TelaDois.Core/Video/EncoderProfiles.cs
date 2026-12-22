namespace TelaDois.Core.Video;

/// <summary>Uma compressão H.264 e como ligar a captura (superfícies D3D11 do ddagrab) a ela.</summary>
public sealed record EncoderProfile(string Id, string Codec, string Filter, IReadOnlyList<string> Options)
{
    /// <summary>
    /// Tamanho que sai do FFmpeg para um monitor de <paramref name="width"/>×<paramref name="height"/> (é o que o
    /// CONFIG informa): par quando o filtro corta para par; senão, o do monitor. Com <see cref="EncodeSettings.ScaleTo"/>
    /// (e um perfil que filtra) é o tamanho alvo, arredondado para baixo para par.
    /// </summary>
    public (int Width, int Height) EncodedSize(int width, int height, EncodeSettings? settings = null)
    {
        if (settings?.ScaleTo is { } target && CropsToEven)
        {
            return (target.Width & ~1, target.Height & ~1);
        }
        return CropsToEven ? (width & ~1, height & ~1) : (width, height);
    }

    private bool CropsToEven =>
        Filter.Contains(EncoderProfiles.EvenCrop, StringComparison.Ordinal) || Filter.Contains(EncoderProfiles.AmfVpp, StringComparison.Ordinal) || Filter.Contains(EncoderProfiles.QsvEvenCrop, StringComparison.Ordinal);

    /// <summary>
    /// O filtro do perfil com <see cref="EncodeSettings.ScaleTo"/> aplicado: <c>vpp_amf</c> e <c>vpp_qsv</c> levam o tamanho; os
    /// perfis com download ganham <c>,scale=W:H</c> logo depois do corte. Perfis sem filtro não mudam.
    /// </summary>
    public string FilterFor(EncodeSettings? settings)
    {
        if (settings?.ScaleTo is not { } target || !CropsToEven)
        {
            return Filter;
        }
        var (w, h) = (target.Width & ~1, target.Height & ~1);
        if (Filter == EncoderProfiles.AmfVpp)
        {
            return $"vpp_amf=w={w}:h={h}:format=nv12";
        }
        return Filter.Contains(EncoderProfiles.QsvEvenCrop, StringComparison.Ordinal)
            ? Filter.Replace(EncoderProfiles.QsvEvenCrop, $"{EncoderProfiles.QsvEvenCrop}:w={w}:h={h}", StringComparison.Ordinal)
            : Filter.Replace(EncoderProfiles.EvenCrop, $"{EncoderProfiles.EvenCrop},scale={w}:{h}", StringComparison.Ordinal);
    }

    /// <summary>
    /// As opções do perfil com <see cref="EncodeSettings.CodecOptionOverrides"/> trocadas no lugar; chaves que o perfil
    /// não tem e <see cref="EncodeSettings.ExtraCodecOptions"/> vão no fim.
    /// </summary>
    public IReadOnlyList<string> OptionsFor(EncodeSettings? settings)
    {
        if (settings is null)
        {
            return Options;
        }
        var result = new List<string>(Options);
        foreach (var (key, value) in settings.CodecOptionOverrides)
        {
            var index = -1;
            for (var i = 0; i + 1 < result.Count; i += 2)
            {
                if (string.Equals(result[i], key, StringComparison.Ordinal))
                {
                    index = i;
                    break;
                }
            }
            if (index >= 0)
            {
                result[index + 1] = value;
            }
            else
            {
                result.AddRange([key, value]);
            }
        }
        result.AddRange(settings.ExtraCodecOptions);
        return result;
    }
}

public static class EncoderProfiles
{
    /// <summary>
    /// Corta para largura e altura pares (no máximo 1 coluna e 1 linha, invisível no iPhone). O monitor virtual tem a
    /// resolução do iPhone (2556×1179): x264 ("height not divisible by 2") e Media Foundation (MF_E_INVALIDMEDIATYPE)
    /// recusam altura ímpar (medido em 2026-10-20). Vai antes da conversão de formato, ainda em BGRA.
    /// </summary>
    public const string EvenCrop = "crop=trunc(iw/2)*2:trunc(ih/2)*2";

    /// <summary>
    /// O mesmo corte na própria placa Intel. Sem ele o h264_qsv aceita 1179, mas codifica 1180 (arredonda para cima,
    /// medido); o <c>crop</c> comum não serve aqui (com superfícies da placa o hwmap ignora o corte, medido).
    /// </summary>
    public const string QsvEvenCrop = "vpp_qsv=cw=trunc(iw/2)*2:ch=trunc(ih/2)*2";

    /// <summary>
    /// Converte para NV12 e ajusta para lados pares dentro da placa AMD (redimensiona no máximo 1 linha e 1 coluna). Medido em 2026-12-21 (Ryzen 5 5600G, FFmpeg 9): o
    /// h264_amf recusa a textura do ddagrab direto (SubmitInput, erro 18) em qualquer tamanho, e aceita a do vpp_amf.
    /// </summary>
    public const string AmfVpp = "vpp_amf=w=trunc(iw/2)*2:h=trunc(ih/2)*2:format=nv12";

    private const string Download = "hwdownload,format=bgra," + EvenCrop;

    /// <summary>
    /// Ordem da spec. Validados no PC Intel em 2026-10-19: qsv-hwmap, qsv-download, mf, x264.
    /// AMF e NVENC (d3d11 direto e com download) são validados no PC de casa (Task 8). <c>amf-d3d11</c> e
    /// <c>nvenc-d3d11</c> ficam sem corte: não há placa AMD/NVIDIA aqui para provar um (se falharem com tamanho ímpar,
    /// a sondagem cai no perfil com download, que corta).
    /// </summary>
    public static IReadOnlyList<EncoderProfile> Candidates { get; } =
    [
        new("amf-d3d11", "h264_amf", "", ["-usage", "ultralowlatency"]),
        new("amf-vpp", "h264_amf", AmfVpp, ["-usage", "ultralowlatency"]),
        new("amf-download", "h264_amf", Download + ",format=nv12", []),
        // -preset veryfast: provisório, cortou o p95 de rolagem/vídeo de ~240 ms para 65/53 ms sem perder resolução (docs/medicoes/2026-10-21-bancada-5d.md).
        new("qsv-hwmap", "h264_qsv", "hwmap=derive_device=qsv,format=qsv," + QsvEvenCrop, ["-low_power", "0", "-look_ahead", "0", "-async_depth", "1", "-preset", "veryfast"]),
        new("qsv-download", "h264_qsv", Download + ",format=nv12", ["-async_depth", "1"]),
        new("nvenc-d3d11", "h264_nvenc", "", ["-preset", "p1", "-tune", "ull"]),
        new("nvenc-download", "h264_nvenc", Download + ",format=nv12", ["-preset", "p1", "-tune", "ull"]),
        new("mf", "h264_mf", Download + ",format=nv12", ["-rate_control", "cbr", "-scenario", "display_remoting"]),
        new("x264", "libx264", Download + ",format=yuv420p", ["-preset", "ultrafast", "-tune", "zerolatency"]),
    ];
}
