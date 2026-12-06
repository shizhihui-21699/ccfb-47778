using CasingDesign.FakeModel.Intake;
using Xunit;

namespace CasingDesign.Core.Tests.FakeModel;

public class SpokenPressureParserTests
{
    private readonly SpokenPressureParser _parser = new();

    [Fact]
    public void 中文口述_标准格式解析成功()
    {
        var text =
            "2500米，孔隙压力1.55，破裂压力1.95克每立方厘米\n" +
            "3000米，孔隙压力1.75，破裂压力2.00";

        var result = _parser.Parse(text);

        Assert.True(result.Ok, result.Summary);
        Assert.Equal(2, result.Records.Count);
        Assert.Equal(2500, result.Records[0].DepthM);
        Assert.Equal(1.55, result.Records[0].PoreDensity, 2);
        Assert.Equal(1.95, result.Records[0].FractureDensity, 2);
    }

    [Fact]
    public void 带单位与坍塌压力_解析成功()
    {
        var text = "3000m 孔隙1.75g/cm3 破裂2.00 坍塌1.62";

        var result = _parser.Parse(text);

        Assert.True(result.Ok);
        Assert.NotNull(result.Records[0].CollapseDensity);
        Assert.Equal(1.62, result.Records[0].CollapseDensity!.Value, 2);
    }

    [Fact]
    public void 分号分隔的多控制点_解析成功()
    {
        var text = "1000米 孔隙1.10 破裂1.75；2000米 孔隙1.30 破裂1.85";

        var result = _parser.Parse(text);

        Assert.True(result.Ok);
        Assert.Equal(2, result.Records.Count);
    }

    [Fact]
    public void 缺破裂压力_该行失败并说明原因()
    {
        var text = "2000米，孔隙压力1.30";

        var result = _parser.Parse(text);

        Assert.False(result.Ok);
        Assert.Empty(result.Records);
        Assert.Single(result.Failures);
        Assert.Contains("破裂压力", result.Failures[0].Reason);
    }

    [Fact]
    public void 破裂低于孔隙_判为口误失败()
    {
        var text = "2000米，孔隙压力1.50，破裂压力1.30";

        var result = _parser.Parse(text);

        Assert.False(result.Ok);
        Assert.Contains("口误", result.Failures[0].Reason);
    }

    [Fact]
    public void 部分行有效_返回记录并列出失败行()
    {
        var text =
            "1000米 孔隙1.10 破裂1.75\n" +
            "这行没有任何数据\n" +
            "2000米 孔隙1.30 破裂1.85";

        var result = _parser.Parse(text);

        Assert.False(result.Ok);
        Assert.Equal(2, result.Records.Count);
        Assert.Single(result.Failures);
    }
}
