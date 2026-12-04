using WellDesign.Core.Domain;

namespace WellDesign.Core.Engineering;

/// <summary>
/// 井身结构设计引擎。所有方案都由 <see cref="ProgramEvaluator"/> 同一套约束口径评估。
/// 提供三种产出路径:
/// - <see cref="DesignBottomUp"/> 自下而上: 从总深的目的层段开始, 逐段向上找“能作为该段顶界的最浅地质界面”,
///   倾向于用最少的大尺寸套管长度、贴着约束下限走, 成本低但余量薄。
/// - <see cref="DesignTopDown"/> 自上而下: 从导管鞋开始, 每一段尽量向深延伸到“仍满足硬约束的最深界面”,
///   倾向于把大尺寸套管下得更深、早期就封隔复杂层系, 方案保守、成本高。
/// - <see cref="SearchPrograms"/> 穷举候选界面的全部套管组合, 给出可行集与成本最优, 供调和与权衡。
/// </summary>
public sealed class CasingDesignEngine
{
    private readonly DesignOptions _o;
    private readonly ProgramEvaluator _evaluator;

    public CasingDesignEngine(DesignOptions? options = null)
    {
        _o = options ?? DesignOptions.Default;
        _evaluator = new ProgramEvaluator(_o);
    }

    public DesignOptions Options => _o;
    public ProgramEvaluator Evaluator => _evaluator;

    /// <summary>候选套管鞋深度: 压力剖面的全部正深度地质界面(含总深)。</summary>
    public IReadOnlyList<double> CandidateSeats(PressureProfile profile)
        => profile.BoundaryDepthsM.Where(d => d > _o.Tolerance).Distinct().OrderBy(d => d).ToList();

    /// <summary>导管鞋: 允许区间内最浅的地质界面; 区间内没有界面时退化为最浅正界面。</summary>
    public double ConductorSeat(PressureProfile profile)
    {
        var candidates = CandidateSeats(profile);
        var inRange = candidates
            .Where(d => d >= _o.ConductorMinDepthM - _o.Tolerance && d <= _o.ConductorMaxDepthM + _o.Tolerance)
            .ToList();
        return inRange.FirstOrDefault() is var c and > 0 ? c : candidates[0];
    }

    /// <summary>
    /// 校核单个井段 (top, bottom) 本身的窗口/压差, 以及 top 处套管鞋对该段溢流的关井承压。
    /// 贪心设计器用它判断“这一段能不能一口气钻完”。
    /// </summary>
    public bool PairHardFeasible(PressureProfile profile, double topDepthM, double bottomDepthM,
        out SectionDesign section, out KickScenario? worstKick)
    {
        section = _evaluator.SectionEvaluator.EvaluateSection(profile, 0, topDepthM, bottomDepthM);
        var kicks = topDepthM > _o.Tolerance
            ? _evaluator.SectionEvaluator.EvaluateKickScenarios(profile, topDepthM, section)
            : Array.Empty<KickScenario>();
        worstKick = kicks.MinBy(k => k.SafetyMarginMpa);

        return section.WindowConstraintPassed
               && section.DifferentialConstraintPassed
               && (worstKick is null || worstKick.Passed);
    }

    /// <summary>
    /// 自下而上(底-up)贪心: 末层鞋固定在总深; 对当前最深已定位的顶界 end,
    /// 从浅到深扫描候选界面, 取第一个使整段硬约束通过的最浅界面作为上一层鞋
    /// (段越长、套管层数越少、大尺寸套管越短)。直到推到导管鞋。
    /// </summary>
    public CasingProgram DesignBottomUp(PressureProfile profile)
    {
        var candidates = CandidateSeats(profile);
        var conductor = ConductorSeat(profile);
        var totalDepth = profile.TotalDepthM;

        var builtDescending = new List<double> { totalDepth };
        var end = totalDepth;
        var guard = 0;

        while (end > conductor + _o.Tolerance && guard++ < 10_000)
        {
            var choices = candidates
                .Where(m => m >= conductor - _o.Tolerance && m < end - _o.Tolerance)
                .OrderBy(m => m)
                .ToList();

            double? choice = null;
            foreach (var m in choices)
            {
                if (PairHardFeasible(profile, m, end, out _, out _))
                {
                    choice = m;
                    break;
                }
            }

            // 兜底: 任何界面都无法让单段通过(剖面存在无窗口层段)时, 仍插入最深候选,
            // 由 ProgramEvaluator 产出带违约的方案, 而不是让流程静默失败。
            choice ??= choices.Count > 0 ? choices[^1] : conductor;

            builtDescending.Add(choice.Value);
            end = choice.Value;

            if (builtDescending.Count > _o.CasingSizes.Count)
            {
                break;
            }
        }

        var seats = builtDescending.Distinct().OrderBy(d => d).ToList();
        return _evaluator.Evaluate(seats, "bottom-up", profile);
    }

    /// <summary>
    /// 自上而下(顶-down)贪心: 首层导管鞋固定; 从当前鞋 a 出发, 从深到浅扫描候选底界,
    /// 取第一个使整段硬约束通过的最深界面作为下一层鞋(把裸眼段尽量延伸, 直到约束逼出套管)。
    /// </summary>
    public CasingProgram DesignTopDown(PressureProfile profile)
    {
        var candidates = CandidateSeats(profile);
        var conductor = ConductorSeat(profile);
        var totalDepth = profile.TotalDepthM;

        var seats = new List<double> { conductor };
        var current = conductor;
        var guard = 0;

        while (current < totalDepth - _o.Tolerance && guard++ < 10_000)
        {
            var choices = candidates.Where(b => b > current + _o.Tolerance).OrderByDescending(b => b).ToList();

            double? choice = null;
            foreach (var b in choices)
            {
                if (PairHardFeasible(profile, current, b, out _, out _))
                {
                    choice = b;
                    break;
                }
            }

            choice ??= choices.Count > 0 ? choices[0] : totalDepth;

            seats.Add(choice.Value);
            current = choice.Value;

            if (seats.Count > _o.CasingSizes.Count)
            {
                break;
            }
        }

        return _evaluator.Evaluate(seats, "top-down", profile);
    }

    /// <summary>
    /// 穷举“导管鞋 + 总深固定、中间界面任意组合”的全部套管方案并逐一评估。
    /// 候选界面通常是几个到十几个地质层界, 组合数 2^k 可接受; 超过 20 个中间界面时拒绝枚举。
    /// </summary>
    public IReadOnlyList<CasingProgram> SearchPrograms(PressureProfile profile)
    {
        var candidates = CandidateSeats(profile);
        var conductor = ConductorSeat(profile);
        var totalDepth = profile.TotalDepthM;

        var internals = candidates
            .Where(d => d > conductor + _o.Tolerance && d < totalDepth - _o.Tolerance)
            .ToList();

        if (internals.Count > 20)
        {
            throw new InvalidOperationException(
                $"中间候选界面 {internals.Count} 个, 穷举组合超过 2^20; 请先按层位归并候选深度");
        }

        var results = new List<CasingProgram>();
        var maskCount = 1 << internals.Count;
        for (var mask = 0; mask < maskCount; mask++)
        {
            var seats = new List<double> { conductor };
            for (var i = 0; i < internals.Count; i++)
            {
                if ((mask & (1 << i)) != 0)
                {
                    seats.Add(internals[i]);
                }
            }
            seats.Add(totalDepth);

            if (seats.Count > _o.CasingSizes.Count)
            {
                continue;
            }

            results.Add(_evaluator.Evaluate(seats, "search", profile));
        }

        return results;
    }

    /// <summary>运行双方向推演 + 全组合搜索 + 调和, 产出设计工具的完整结果。</summary>
    public CasingDesignResult DesignComparison(PressureProfile profile)
        => PlanReconciler.Reconcile(this, profile);
}
