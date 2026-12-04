using WellDesign.Core.Domain;
using WellDesign.Core.Serialization;
using WellDesign.Core.Tools;

namespace WellDesign.Core.Modeling;

/// <summary>
/// 内置演示场景: 钻井工程师对“邻井 A-1”资料的口头描述, 以及假模型的固定剧本。
/// 剖面数字与 Engineering 原型标定一致, 使五类工程难点全部在同一口井上咬合。
/// </summary>
public static class DemoScenario
{
    public const string WellName = "邻井A-1(演示剖面)";
    public const double TotalDepthM = 5000;

    /// <summary>工程师的口头描述(模拟语音转写后的口语化资料汇报)。</summary>
    public const string EngineerBrief =
        "我们这口新井参考邻井A-1的实钻资料, 我把各层段的压力数报一下。" +
        "0到250米是松散覆盖层, 孔隙压力当量密度1.02, 破裂当量1.42, 浅层很弱; " +
        "250到900米砂砾岩, 孔压1.04, 破裂1.60; " +
        "900到1800米正常压力泥岩, 孔压1.07, 破裂1.78; " +
        "1800到2600米是压力过渡带, 孔压往上走, 1.28, 但破裂只有1.70, 窗口窄; " +
        "2600到3400米高压泥岩, 孔压1.52, 破裂1.86; " +
        "3400到4200米异常高压气层, 孔压1.74, 破裂2.02, 这是最深的高压层; " +
        "4200到5000米是我们的目的油层, 反而压力不高, 孔压1.38, 破裂1.72。" +
        "设计按院里的余量口径来: 起钻抽吸留0.08的当量密度, 下钻激动留0.10, " +
        "裸眼压差超过12兆帕就有粘卡风险, 关井承压再加0.5兆帕余量。" +
        "麻烦给出套管层次和每层下深, 自下而上和自上而下都推一遍, 层数和成本一起权衡。";

    /// <summary>从口头描述整理出的结构化压力剖面(真实系统中这一步由模型完成)。</summary>
    public static PressureProfile CanonicalProfile { get; } = PressureProfile.Create(WellName, new[]
    {
        new PressureSegment("松散覆盖层",   0,    250, 1.02, 1.42),
        new PressureSegment("砂砾岩浅层",  250,   900, 1.04, 1.60),
        new PressureSegment("正常压力泥岩", 900,  1800, 1.07, 1.78),
        new PressureSegment("压力过渡带",  1800, 2600, 1.28, 1.70),
        new PressureSegment("高压泥岩",    2600, 3400, 1.52, 1.86),
        new PressureSegment("异常高压气层", 3400, 4200, 1.74, 2.02),
        new PressureSegment("低压目的油层", 4200, 5000, 1.38, 1.72),
    }, TotalDepthM);

    /// <summary>假模型第一轮固定回复: 确认提取结果并发起 design_casing 工具调用。</summary>
    public static ModelReply BuildFirstScriptedReply()
    {
        var args = new DesignToolArguments
        {
            Profile = CanonicalProfile,
            Options = DesignOptions.Default,
            Strategy = "compare",
        };
        var argumentsJson = WellDesignJson.Serialize(args);
        return new ModelReply(
            Text: "收到。我已把邻井A-1的七段压力资料整理成结构化剖面" +
                  "(孔压/破裂均按当量密度 g/cm3, 深度按层段顶底), 现在调用井身结构设计工具, " +
                  "按抽吸0.08、激动0.10、压差上限12MPa、关井余量0.5MPa的口径做双方向推演和成本权衡。",
            ToolCalls: new[]
            {
                new ToolCallRequest("call-design-0001", CasingDesignTool.ToolName, argumentsJson),
            });
    }

    /// <summary>假模型第二轮固定回复: 工具结果回灌后给出固定的口头结论(数字与演示剖面的引擎结果一致)。</summary>
    public static ModelReply BuildFinalScriptedReply() => new(
        Text: "设计工具的结果我核对过了, 给你说结论: 自下而上推出来是5层套管, 鞋深250/900/3400/4200/5000米, " +
              "造价约1534.5万元, 最省钱, 但900到3400米井段在1800到2600米过渡带的泥浆窗口余量几乎为零, 属于卡着下限; " +
              "自上而下推出来也是5层, 但表层鞋位放到2600米(250/2600/3400/4200/5000), 造价约1806.5万元, 余量更厚; " +
              "两套方案的分歧在第二层鞋位: 900米封隔浅层弱破裂层更省大尺寸套管, 2600米则把过渡带一起封了更保守。" +
              "调和后的推荐方案是6层: 250/900/2600/3400/4200/5000, 约1640.1万元, 比最省方案多约105.6万元, " +
              "换来最小窗口余量从接近0提到0.10 g/cm3, 也比自上而下方案省约166.4万元。逐层泥浆密度、压差和关井余量见下面的设计报告。");

    public static FakeModelService CreateFakeModel()
        => new(new[] { BuildFirstScriptedReply(), BuildFinalScriptedReply() });

    public static ToolRegistry CreateToolRegistry()
        => new ToolRegistry().Register(new CasingDesignTool());

    public static AgentOrchestrator CreateOrchestrator()
        => new(CreateFakeModel(), CreateToolRegistry());
}
