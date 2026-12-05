namespace Tesseract.Tests;

public class UpstreamInfoTests
{
    [Fact]
    public void VersionMatchesPinnedTag()
    {
        Assert.Equal("5.5.5", UpstreamInfo.Version);
        Assert.Equal(40, UpstreamInfo.Commit.Length);
    }

    [Fact]
    public void LeptonicaManagedIsAvailable()
    {
        Leptonica.Pix pix = Leptonica.Pix.Create(8, 4, 1);
        Assert.Equal(8, pix.Width);
    }
}
