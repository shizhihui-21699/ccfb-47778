using CasingDesign.Core.Domain;

namespace CasingDesign.Core.Engineering;

/// <summary>两路线在同一层位上的分歧明细。</summary>
public sealed record LayerDiscrepancy(
    int SequenceIndex,
    string LayerName,
    double BottomUpShoeM,
    double TopDownShoeM,
    double DifferenceM,
    double ReconciledShoeM,
    string Resolution);

/// <summary>权衡协调结果。</summary>
public sealed record ReconciliationReport
{
    public required bool Feasible { get; init; }
    public required CasingDesignResult Reconciled { get; init; }
    public required IReadOnlyList<LayerDiscrepancy> Discrepancies { get; init; }
    public required IReadOnlyList<ConstraintViolation> RecheckViolations { get; init; }
    public required string Summary { get; init; }
    public CostReport? BottomUpCost { get; init; }
    public CostReport? TopDownCost { get; init; }
    public CostReport? ReconciledCost { get; init; }
}

/// <summary>
/// 自下而上与自上而下结果的权衡协调器。
/// 教材惯例：两路线鞋深不一致时取较深者（更保守，鞋部承压裕度更大），
/// 再以同一套约束对合并方案做整体复验，并给出成本与层数的权衡说明。
/// </summary>
public sealed class Reconciler
{
    private readonly WellboreValidator _validator;
    private readonly DesignConstraints _c;
    private readonly CostEstimator _cost;

    public Reconciler(WellboreValidator validator, DesignConstraints constraints, CostEstimator cost)
    {
        _validator = validator;
        _c = constraints;
        _cost = cost;
    }

    public ReconciliationReport Reconcile(
        PressureProfile profile, CasingDesignResult bottomUp, CasingDesignResult topDown)
    {
        if (!bottomUp.Feasible || !topDown.Feasible)
        {
            return new ReconciliationReport
            {
                Feasible = false,
                Reconciled = CasingDesignResult.Fail("权衡协调", "存在不可行的基础方案，无法协调"),
                Discrepancies = Array.Empty<LayerDiscrepancy>(),
                RecheckViolations = Array.Empty<ConstraintViolation>(),
                Summary = "自下而上或自上而下方案不可行，需先放宽约束或补充压力资料"
            };
        }

        var bu = bottomUp.Strings;
        var td = topDown.Strings;
        var discrepancies = new List<LayerDiscrepancy>();

        // 层数不一致：以层数较多的方案为骨架（更安全），不足的层位用另一方案补齐
        CasingString[] skeleton;
        CasingString[] other;
        if (td.Count >= bu.Count)
        {
            skeleton = td.ToArray();
            other = bu.ToArray();
        }
        else
        {
            skeleton = bu.ToArray();
            other = td.ToArray();
        }

        var merged = new List<(double Shoe, double MudWeight)>(skeleton.Length);
        for (var i = 0; i < skeleton.Length; i++)
        {
            var a = bu.ElementAtOrDefault(i);
            var b = td.ElementAtOrDefault(i);
            if (a is null || b is null)
            {
                // 另一路线缺少该层：直接采用骨架方案
                merged.Add((skeleton[i].SettingDepthM, skeleton[i].MudWeightGcc));
                continue;
            }

            var deeper = Math.Max(a.SettingDepthM, b.SettingDepthM);
            var diff = Math.Abs(a.SettingDepthM - b.SettingDepthM);
            if (diff > _c.DiscrepancyToleranceM)
            {
                discrepancies.Add(new LayerDiscrepancy(
                    i, skeleton[i].Name,
                    a.SettingDepthM, b.SettingDepthM, diff, deeper,
                    $"取较深鞋深 {deeper:F0} m（保守原则，保证关井鞋部承压裕度）"));
            }

            // 协调泥浆密度：取两路线较大者，再由整体复验兜底
            merged.Add((deeper, Math.Max(a.MudWeightGcc, b.MudWeightGcc)));
        }

        // 协调后的泥浆密度需重新按段确定：对每个裸眼段重算可行窗口下界，避免“取大”造成超破裂
        var sections = new List<(double Shoe, double MudWeight)>();
        double prev = 0;
        foreach (var (shoe, _) in merged)
        {
            var mud = DesignerSupport.FeasibleMudWeight(_validator, profile, _c,
                Math.Max(prev, profile.MinDepth), shoe);
            if (mud is null)
            {
                return new ReconciliationReport
                {
                    Feasible = false,
                    Reconciled = CasingDesignResult.Fail("权衡协调",
                        $"协调后井段 {prev:F0}~{shoe:F0} m 泥浆窗口反转"),
                    Discrepancies = discrepancies,
                    RecheckViolations = Array.Empty<ConstraintViolation>(),
                    Summary = "取深鞋深后窗口反转，说明两路线分歧对应的压力过渡带无法用单一泥浆密度封隔"
                };
            }
            sections.Add((shoe, mud.Value));
            prev = shoe;
        }

        var strings = DesignerSupport.BuildStrings(sections);
        var recheck = Recheck(profile, strings);

        var reconciled = new CasingDesignResult
        {
            Method = "权衡协调",
            Feasible = recheck.Count == 0,
            Strings = strings,
            Messages = new[]
            {
                recheck.Count == 0
                    ? "协调方案通过全部约束整体复验"
                    : $"协调方案复验发现 {recheck.Count} 项约束违反"
            },
            Violations = recheck
        };

        var buCost = _cost.Estimate(bottomUp);
        var tdCost = _cost.Estimate(topDown);
        var recCost = _cost.Estimate(reconciled);

        var summary = BuildSummary(bottomUp, topDown, reconciled, discrepancies, buCost, tdCost, recCost);

        return new ReconciliationReport
        {
            Feasible = recheck.Count == 0,
            Reconciled = reconciled,
            Discrepancies = discrepancies,
            RecheckViolations = recheck,
            Summary = summary,
            BottomUpCost = buCost,
            TopDownCost = tdCost,
            ReconciledCost = recCost
        };
    }

    /// <summary>对完整套管程序逐层复验：每段裸眼的常规约束 + 关井鞋部承压约束。</summary>
    private IReadOnlyList<ConstraintViolation> Recheck(
        PressureProfile profile, IReadOnlyList<CasingString> strings)
    {
        var all = new List<ConstraintViolation>();
        double prevShoe = 0;
        for (var i = 0; i < strings.Count; i++)
        {
            var s = strings[i];
            if (s.SettingDepthM > prevShoe + 1e-6)
            {
                all.AddRange(_validator.CheckInterval(profile, prevShoe, s.SettingDepthM, s.MudWeightGcc));
                // 导管（i==0，prevShoe 为其鞋深）不承担关井承压，从表层套管鞋起校核
                if (prevShoe > 0 && i >= 2)
                {
                    var kick = _validator.CheckKickAtShoe(
                        profile, s.MudWeightGcc, prevShoe, s.SettingDepthM);
                    if (kick is not null) all.Add(kick);
                }
            }
            prevShoe = s.SettingDepthM;
        }
        return all;
    }

    private static string BuildSummary(
        CasingDesignResult bu, CasingDesignResult td, CasingDesignResult rec,
        IReadOnlyList<LayerDiscrepancy> discrepancies,
        CostReport buCost, CostReport tdCost, CostReport recCost)
    {
        var parts = new List<string>
        {
            $"自下而上 {bu.StringCount} 层 / 估算 {buCost.TotalWan:F0} 万元，" +
            $"自上而下 {td.StringCount} 层 / 估算 {tdCost.TotalWan:F0} 万元",
            discrepancies.Count == 0
                ? "两路线各层鞋深差异均在容差内，方案一致"
                : $"两路线存在 {discrepancies.Count} 处分歧，已按保守原则取较深鞋深",
            rec.StringCount == Math.Min(bu.StringCount, td.StringCount)
                ? $"协调方案维持最少层数 {rec.StringCount} 层，估算 {recCost.TotalWan:F0} 万元，层数与安全裕度取得平衡"
                : $"协调方案采用 {rec.StringCount} 层（多于最少方案 {Math.Min(bu.StringCount, td.StringCount)} 层），" +
                  $"以额外一层套管换取关井承压与防粘卡裕度，估算 {recCost.TotalWan:F0} 万元"
        };
        return string.Join("；", parts);
    }
}
