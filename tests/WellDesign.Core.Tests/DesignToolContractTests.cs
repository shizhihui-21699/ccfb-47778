using System.Text.Json;
using WellDesign.Core.Modeling;
using WellDesign.Core.Serialization;
using WellDesign.Core.Tools;
using Xunit;

namespace WellDesign.Core.Tests;

/// <summary>工具契约与随仓库发布的 samples/offset-well-a1.json 样例文件的校验。</summary>
public class DesignToolContractTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WellStructureAssistant.sln"))
                || File.Exists(Path.Combine(dir.FullName, "WellStructureAssistant.slnx")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("找不到仓库根(WellStructureAssistant.slnx)");
    }

    [Fact]
    public async Task Tool_InvokedWithSampleFile_ProducesRecommendedPlan()
    {
        var samplePath = Path.Combine(RepoRoot(), "samples", "offset-well-a1.json");
        Assert.True(File.Exists(samplePath), $"样例文件不存在: {samplePath}");

        var argsJson = await File.ReadAllTextAsync(samplePath);
        var tool = new CasingDesignTool();
        var resultJson = await tool.InvokeAsync(argsJson);

        using var doc = JsonDocument.Parse(resultJson);
        Assert.Equal("design_casing", doc.RootElement.GetProperty("tool").GetString());
        var recommended = doc.RootElement.GetProperty("result").GetProperty("recommended");
        var seats = recommended.GetProperty("seatDepthsM").EnumerateArray()
            .Select(e => e.GetDouble()).ToArray();
        Assert.Equal(new[] { 250.0, 900.0, 2600.0, 3400.0, 4200.0, 5000.0 }, seats);
    }

    [Fact]
    public async Task Tool_BadJson_ReturnsErrorEnvelope_InsteadOfThrowing()
    {
        var tool = new CasingDesignTool();
        var json = await tool.InvokeAsync("{ not json");
        using var doc = JsonDocument.Parse(json);
        Assert.Contains("error", doc.RootElement.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task Tool_MissingProfile_ReturnsError()
    {
        var tool = new CasingDesignTool();
        var json = await tool.InvokeAsync(WellDesignJson.Serialize(new { strategy = "compare" }));
        using var doc = JsonDocument.Parse(json);
        Assert.Contains("profile", doc.RootElement.GetProperty("error").GetString()!);
    }

    [Fact]
    public void ToolDescriptor_DeclaresFunctionSchema()
    {
        var tool = new CasingDesignTool();
        Assert.Equal("design_casing", tool.Descriptor.Name);
        Assert.Contains("porePressureEmw", tool.Descriptor.JsonSchema);
        Assert.Contains("fracturePressureEmw", tool.Descriptor.JsonSchema);
    }
}
