using WellDesign.Core.Domain;
using Xunit;

namespace WellDesign.Core.Tests;

public class ProfileValidationTests
{
    private static PressureSegment Seg(string name, double t, double b, double pp, double pf)
        => new(name, t, b, pp, pf);

    [Fact]
    public void Create_AcceptsContiguousProfile()
    {
        var p = PressureProfile.Create("T", new[]
        {
            Seg("a", 0, 100, 1.0, 1.5),
            Seg("b", 100, 500, 1.2, 1.8),
        });
        Assert.Equal(500, p.TotalDepthM);
        Assert.Equal(new[] { 0.0, 100.0, 500.0 }, p.BoundaryDepthsM);
    }

    [Fact]
    public void Create_RejectsGapBetweenSegments()
    {
        Assert.Throws<ArgumentException>(() => PressureProfile.Create("T", new[]
        {
            Seg("a", 0, 100, 1.0, 1.5),
            Seg("b", 150, 500, 1.2, 1.8),
        }));
    }

    [Fact]
    public void Create_RejectsFractureBelowPore()
    {
        Assert.Throws<ArgumentException>(() => PressureProfile.Create("T", new[]
        {
            Seg("a", 0, 500, 1.8, 1.7),
        }));
    }

    [Fact]
    public void Create_RejectsFirstSegmentNotStartingAtSurface()
    {
        Assert.Throws<ArgumentException>(() => PressureProfile.Create("T", new[]
        {
            Seg("a", 20, 500, 1.0, 1.5),
        }));
    }

    [Fact]
    public void Create_RejectsEmptyProfile()
    {
        Assert.Throws<ArgumentException>(() => PressureProfile.Create("T", Array.Empty<PressureSegment>()));
    }
}
