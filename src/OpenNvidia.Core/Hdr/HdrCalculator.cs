namespace OpenNvidia.Core.Hdr;

/// <summary>
/// Pure RTX HDR tone-row math. These values feed the overlay path
/// (driver flags off); the driver path ignores them.
/// Ported from the locally verified record in
/// references/nvidiaProfileInspector/RTX-HDR.md sections 3-4.
/// </summary>
public static class HdrCalculator
{
    public const double Hlg75PercentLinear = 0.26496256;

    public static double PaperWhiteBt2408(double peakNits)
    {
        if (peakNits >= 1000)
            return 203;
        if (peakNits <= 400)
            return 100;
        return 100 + (peakNits - 400) * (203 - 100) / (1000 - 400);
    }

    public static double HlgSystemGamma(double peakNits)
        => 1.2 + 0.42 * Math.Log10(peakNits / 1000);

    public static double PaperWhiteHlg(double peakNits)
        => peakNits * Math.Pow(Hlg75PercentLinear, HlgSystemGamma(peakNits));

    public static long MiddleGrey(double paperWhite, double gamma)
        => (long)Math.Round(paperWhite * Math.Pow(0.5, gamma), MidpointRounding.AwayFromZero);

    public static double GammaFromOverlayContrast(int overlayContrast)
        => 2.0 + overlayContrast * 0.008;

    public static int ContrastRawFromOverlay(int overlayContrast)
        => overlayContrast + 100;

    public static int OverlayContrastFromRaw(int raw)
        => raw - 100;

    public static double ActualPeakOutput(double requestedNits) => requestedNits switch
    {
        <= 400 => requestedNits * 398.08 / 400,
        <= 650 => 398.08 + (requestedNits - 400) * (647.40 - 398.08) / (650 - 400),
        <= 800 => 647.40 + (requestedNits - 650) * (796.27 - 647.40) / (800 - 650),
        <= 1000 => 796.27 + (requestedNits - 800) * (996.59 - 796.27) / (1000 - 800),
        _ => 998.93,
    };

    public static (uint Peak, uint MiddleGrey, uint Contrast, uint Saturation) OverlayToneRows(
        double peakNits, double gamma, long saturation)
    {
        var paperWhite = PaperWhiteBt2408(peakNits);
        var middleGrey = MiddleGrey(paperWhite, gamma);
        var contrast = ContrastRawFromOverlay((int)Math.Round((gamma - 2.0) / 0.008, MidpointRounding.AwayFromZero));
        return ((uint)peakNits, (uint)middleGrey, (uint)contrast, unchecked((uint)(int)saturation));
    }
}
