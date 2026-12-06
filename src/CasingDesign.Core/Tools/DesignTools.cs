using CasingDesign.Core.Domain;
using CasingDesign.Core.Engineering;

namespace CasingDesign.Core.Tools;

/// <summary>自下而上设计工具。</summary>
public sealed class BottomUpDesignTool : IDesignTool
{
    public string Name => "design_bottom_up";
    public string Description =>
        "自下而上（由内向外）设计井身结构：从目标井深逐段上提套管鞋，" +
        "在满足防喷/防漏/防粘卡/关井鞋部承压约束下使套管层数最少。入参：pressure_profile, constraints。";

    public ToolResult Execute(ToolArguments args)
    {
        if (args.Profile is null) return ToolResult.Failure("缺少 pressure_profile");
        var c = args.Constraints ?? new DesignConstraints();
        var result = new BottomUpDesigner(new WellboreValidator(c), c).Design(args.Profile);
        return result.Feasible
            ? ToolResult.Success($"自下而上设计可行：{result.StringCount} 层套管", result)
            : ToolResult.Failure($"自下而上设计不可行：{result.Messages[0]}", result);
    }
}

/// <summary>自上而下设计工具。</summary>
public sealed class TopDownDesignTool : IDesignTool
{
    public string Name => "design_top_down";
    public string Description =>
        "自上而下（由外向内）设计井身结构：从导管鞋逐段向深钻进，" +
        "约束突破前下入下一层套管，直到目标井深。入参：pressure_profile, constraints。";

    public ToolResult Execute(ToolArguments args)
    {
        if (args.Profile is null) return ToolResult.Failure("缺少 pressure_profile");
        var c = args.Constraints ?? new DesignConstraints();
        var result = new TopDownDesigner(new WellboreValidator(c), c).Design(args.Profile);
        return result.Feasible
            ? ToolResult.Success($"自上而下设计可行：{result.StringCount} 层套管", result)
            : ToolResult.Failure($"自上而下设计不可行：{result.Messages[0]}", result);
    }
}

/// <summary>两路线权衡协调工具。</summary>
public sealed class ReconcileTool : IDesignTool
{
    public string Name => "reconcile_designs";
    public string Description =>
        "权衡自下而上与自上而下两套方案：分歧层位取较深鞋深（保守原则），" +
        "整体复验全部约束并给出层数-成本权衡说明。入参：bottom_up_result, top_down_result, pressure_profile, constraints。";

    public ToolResult Execute(ToolArguments args)
    {
        if (args.Profile is null) return ToolResult.Failure("缺少 pressure_profile");
        if (args.BottomUpResult is null || args.TopDownResult is null)
            return ToolResult.Failure("缺少两套待协调的设计结果");
        var c = args.Constraints ?? new DesignConstraints();
        var report = new Reconciler(new WellboreValidator(c), c, new CostEstimator())
            .Reconcile(args.Profile, args.BottomUpResult, args.TopDownResult);
        return report.Feasible
            ? ToolResult.Success(report.Summary, report)
            : ToolResult.Failure(report.Summary, report);
    }
}

/// <summary>完整方案整体复验工具。</summary>
public sealed class ValidateProgramTool : IDesignTool
{
    public string Name => "validate_program";
    public string Description =>
        "对候选套管程序做逐层整体复验：每段裸眼检查防喷（含抽吸）、防漏（含激动）、" +
        "防粘卡、防坍塌，并校核溢流关井时各层套管鞋的承压能力。入参：candidate, pressure_profile, constraints。";

    public ToolResult Execute(ToolArguments args)
    {
        if (args.Profile is null) return ToolResult.Failure("缺少 pressure_profile");
        if (args.Candidate is null) return ToolResult.Failure("缺少 candidate 方案");
        var c = args.Constraints ?? new DesignConstraints();
        var validator = new WellboreValidator(c);
        var violations = new List<ConstraintViolation>();
        double prev = 0;
        for (var i = 0; i < args.Candidate.Strings.Count; i++)
        {
            var s = args.Candidate.Strings[i];
            if (s.SettingDepthM > prev + 1e-6)
            {
                violations.AddRange(validator.CheckInterval(args.Profile, prev, s.SettingDepthM, s.MudWeightGcc));
                // 导管（i==0）不承担关井承压，从表层套管鞋（i>=2）起校核
                if (prev > 0 && i >= 2)
                {
                    var kick = validator.CheckKickAtShoe(args.Profile, s.MudWeightGcc, prev, s.SettingDepthM);
                    if (kick is not null) violations.Add(kick);
                }
            }
            prev = s.SettingDepthM;
        }
        return violations.Count == 0
            ? ToolResult.Success("整体复验通过：全部层位满足所有约束", violations)
            : ToolResult.Failure($"整体复验发现 {violations.Count} 项约束违反", violations);
    }
}

/// <summary>成本估算工具。</summary>
public sealed class EstimateCostTool : IDesignTool
{
    public string Name => "estimate_cost";
    public string Description =>
        "按套管尺寸序列的单位长度综合单价与每层辅助费估算方案相对成本（万元），" +
        "用于不同方案间的经济性比较。入参：candidate。";

    public ToolResult Execute(ToolArguments args)
    {
        if (args.Candidate is null) return ToolResult.Failure("缺少 candidate 方案");
        var report = new CostEstimator().Estimate(args.Candidate);
        return ToolResult.Success($"估算总成本 {report.TotalWan:F1} 万元（{report.Breakdown}）", report);
    }
}
