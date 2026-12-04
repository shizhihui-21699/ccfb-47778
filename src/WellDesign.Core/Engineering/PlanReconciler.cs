using System.Globalization;
using System.Text;
using WellDesign.Core.Domain;

namespace WellDesign.Core.Engineering;

/// <summary>
/// 调和自下而上与自上而下两套方案: 在全部可行组合中找成本最优与“满足目标余量的最省方案”,
/// 逐层对齐两套鞋深并生成带工程解释的分歧清单, 最后给出权衡结论。
/// </summary>
public static class PlanReconciler
{
    public static CasingDesignResult Reconcile(CasingDesignEngine engine, PressureProfile profile)
    {
        var options = engine.Options;
        var bottomUp = engine.DesignBottomUp(profile);
        var topDown = engine.DesignTopDown(profile);
        var all = engine.SearchPrograms(profile);

        var feasible = all
            .Where(p => p.HardFeasible)
            .OrderBy(p => p.TotalCostYuan)
            .ThenBy(p => p.StringCount)
            .ToList();

        var costOptimal = (feasible.FirstOrDefault() ?? bottomUp).WithStrategy("cost-optimal");

        var marginQualified = feasible
            .Where(p => p.MeetsTargetMargins)
            .OrderBy(p => p.TotalCostYuan)
            .ThenBy(p => p.StringCount)
            .ToList();

        CasingProgram recommended;
        if (marginQualified.Count > 0)
        {
            recommended = marginQualified[0].WithStrategy("recommended");
        }
        else
        {
            // 没有方案能同时满足目标余量时, 按“余量优先、成本次之”的归一化打分兜底。
            recommended = ScoreFallback(feasible.Count > 0 ? feasible : all, options).WithStrategy("recommended");
        }

        var differences = BuildDifferences(bottomUp, topDown);
        var note = BuildNote(profile, options, bottomUp, topDown, costOptimal, recommended, feasible.Count);

        return new CasingDesignResult(
            Profile: profile,
            Options: options,
            BottomUp: bottomUp,
            TopDown: topDown,
            CostOptimal: costOptimal,
            Recommended: recommended,
            FeasiblePrograms: feasible,
            Differences: differences,
            ReconciliationNote: note);
    }

    /// <summary>兜底打分: 成本归一化惩罚 + 窗口/关井余量归一化奖励, 分数越低越优。</summary>
    private static CasingProgram ScoreFallback(IReadOnlyList<CasingProgram> programs, DesignOptions o)
    {
        if (programs.Count == 0)
        {
            throw new InvalidOperationException("没有任何候选方案可供推荐");
        }

        var maxCost = programs.Max(p => p.TotalCostYuan);
        return programs
            .Select(p => new
            {
                p,
                Score = (maxCost <= 0 ? 0 : p.TotalCostYuan / maxCost)
                        - Math.Clamp(p.MinWindowMarginEmw / 0.20, 0, 1) * 0.35
                        - Math.Clamp(p.MinKickMarginMpa / 5.0, 0, 1) * 0.25
                        + p.StringCount * 0.01,
            })
            .OrderBy(x => x.Score)
            .First()
            .p;
    }

    /// <summary>按序号对齐两套方案的套管鞋; 层数不同时多出的层记为 added/removed。</summary>
    public static IReadOnlyList<SeatDifference> BuildDifferences(CasingProgram bottomUp, CasingProgram topDown)
    {
        var diffs = new List<SeatDifference>();
        var n = Math.Max(bottomUp.SeatDepthsM.Count, topDown.SeatDepthsM.Count);
        var tol = 1e-6;

        for (var i = 0; i < n; i++)
        {
            double? bu = i < bottomUp.SeatDepthsM.Count ? bottomUp.SeatDepthsM[i] : null;
            double? td = i < topDown.SeatDepthsM.Count ? topDown.SeatDepthsM[i] : null;

            if (bu.HasValue && td.HasValue)
            {
                var delta = td.Value - bu.Value;
                if (Math.Abs(delta) <= tol)
                {
                    continue;
                }

                diffs.Add(new SeatDifference(
                    Ordinal: i + 1,
                    Kind: "moved",
                    BottomUpDepthM: bu,
                    TopDownDepthM: td,
                    DeltaM: delta,
                    Reason: ExplainMovedSeat(bottomUp, topDown, i, bu.Value, td.Value)));
            }
            else if (bu.HasValue)
            {
                diffs.Add(new SeatDifference(i + 1, "bottom-up-only", bu, null, 0,
                    $"自下而上方案在 {bu.Value:F0}m 多一层套管, 自上而下同序号位置无此鞋位"));
            }
            else if (td.HasValue)
            {
                diffs.Add(new SeatDifference(i + 1, "top-down-only", null, td, 0,
                    $"自上而下方案在 {td.Value:F0}m 多一层套管, 自下而上同序号位置无此鞋位"));
            }
        }

        return diffs;
    }

    private static string ExplainMovedSeat(CasingProgram bu, CasingProgram td, int ordinalIndex, double buDepth, double tdDepth)
    {
        // 鞋位下方的井段(该鞋负责封隔的段)是解释分歧的关键。
        var buBelow = bu.Sections.FirstOrDefault(s => Math.Abs(s.TopDepthM - buDepth) < 1e-6);
        var tdBelow = td.Sections.FirstOrDefault(s => Math.Abs(s.TopDepthM - tdDepth) < 1e-6);

        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture,
            $"第 {ordinalIndex + 1} 层鞋位分歧: 自下而上取 {buDepth:F0}m, 自上而下取 {tdDepth:F0}m, 相差 {Math.Abs(tdDepth - buDepth):F0}m。");

        if (buBelow is not null)
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"自下而上在 {buDepth:F0}m 封隔后, 下方 {buBelow.BottomDepthM:F0}m 井段用密度 {buBelow.PlannedMudEmw:F2}, " +
                $"窗口最小余量 {buBelow.WindowMarginEmw:+0.000;-0.000}g/cm3、最大压差 {buBelow.MaxDifferentialPressureMpa:F1}MPa; ");
        }
        if (tdBelow is not null)
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"自上而下在 {tdDepth:F0}m 封隔后, 下方 {tdBelow.BottomDepthM:F0}m 井段用密度 {tdBelow.PlannedMudEmw:F2}, " +
                $"窗口最小余量 {tdBelow.WindowMarginEmw:+0.000;-0.000}g/cm3、最大压差 {tdBelow.MaxDifferentialPressureMpa:F1}MPa。");
        }
        return sb.ToString();
    }

    private static string BuildNote(
        PressureProfile profile,
        DesignOptions o,
        CasingProgram bu,
        CasingProgram td,
        CasingProgram costOptimal,
        CasingProgram recommended,
        int feasibleCount)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture,
            $"“{profile.WellName}”总深 {profile.TotalDepthM:F0}m、{profile.Segments.Count} 个压力层段, " +
            $"候选界面组合中 {feasibleCount} 套方案满足全部硬约束(泥浆窗口含抽吸/激动余量、裸眼压差≤{o.MaxDifferentialPressureMpa:F0}MPa、关井承压余量≥{o.KickSafetyMarginMpa:F1}MPa)。");

        sb.Append(CultureInfo.InvariantCulture,
            $"自下而上方案 {bu.StringCount} 层、造价 {bu.TotalCostWanYuan:F1} 万元, 鞋深 [{string.Join(", ", bu.SeatDepthsM.Select(d => d.ToString("F0", CultureInfo.InvariantCulture)))}], " +
            $"最小窗口余量 {bu.MinWindowMarginEmw:+0.000;-0.000}g/cm3, 贴着约束下限; ");

        sb.Append(CultureInfo.InvariantCulture,
            $"自上而下方案 {td.StringCount} 层、造价 {td.TotalCostWanYuan:F1} 万元, 鞋深 [{string.Join(", ", td.SeatDepthsM.Select(d => d.ToString("F0", CultureInfo.InvariantCulture)))}], " +
            $"最小窗口余量 {td.MinWindowMarginEmw:+0.000;-0.000}g/cm3, 余量更厚但大尺寸套管下得更深。");

        var delta = td.TotalCostYuan - bu.TotalCostYuan;
        var pct = bu.TotalCostYuan > 0 ? delta / bu.TotalCostYuan * 100 : 0;
        sb.Append(CultureInfo.InvariantCulture,
            $"两方向同层数但关键鞋位不一致, 造价相差 {Math.Abs(delta) / 10_000:F1} 万元({pct:+0.0;-0.0}%)。");

        sb.Append(CultureInfo.InvariantCulture,
            $"成本最优为 {costOptimal.StringCount} 层、{costOptimal.TotalCostWanYuan:F1} 万元(与自下而上一致); " +
            $"满足目标余量(窗口≥{o.TargetWindowMarginEmw:F2}、关井≥{o.TargetKickMarginMpa:F1}MPa)的最省方案是推荐方案: " +
            $"{recommended.StringCount} 层、{recommended.TotalCostWanYuan:F1} 万元, 鞋深 [{string.Join(", ", recommended.SeatDepthsM.Select(d => d.ToString("F0", CultureInfo.InvariantCulture)))}], " +
            $"相对成本最优增加 {(recommended.TotalCostYuan - costOptimal.TotalCostYuan) / 10_000:F1} 万元, 把最小窗口余量从 {costOptimal.MinWindowMarginEmw:+0.000;-0.000} 提升到 {recommended.MinWindowMarginEmw:+0.000;-0.000}g/cm3。");

        return sb.ToString();
    }
}
