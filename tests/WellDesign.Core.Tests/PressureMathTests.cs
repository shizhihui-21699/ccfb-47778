using WellDesign.Core.Engineering;
using Xunit;

namespace WellDesign.Core.Tests;

public class PressureMathTests
{
    [Fact]
    public void Hydrostatic_MatchesFieldConstant_0_00981()
    {
        // P = rho(g/cm3) * 0.00981 * D(m)  (g = 9.81)
        Assert.Equal(10.1043, PressureMath.HydrostaticMpa(1.03, 1000), 9);
        Assert.Equal(71.69148, PressureMath.HydrostaticMpa(1.74, 4200), 6);
        Assert.Equal(0.0, PressureMath.HydrostaticMpa(1.0, 0), 12);
    }

    [Fact]
    public void EquivalentDensity_IsInverseOfHydrostatic()
    {
        var p = PressureMath.HydrostaticMpa(1.82, 4200);
        var rho = PressureMath.EquivalentDensityGcm3(p, 4200);
        Assert.Equal(1.82, rho, 10);
    }

    [Fact]
    public void Hydrostatic_UsesConfigurableGravity()
    {
        // g = 10 时 1.0 * 1000m -> 10.0 MPa
        Assert.Equal(10.0, PressureMath.HydrostaticMpa(1.0, 1000, gravity: 10.0), 12);
    }
}
