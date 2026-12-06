using CasingDesign.Core.Domain;
using CasingDesign.Core.Engineering;
using CasingDesign.FakeModel.Conversation;

namespace CasingDesign.App.Reporting;

/// <summary>
/// 终端报告渲染器：把两套路线、权衡协调结果、约束复验与成本
/// 渲染成钻井工程师可读的中文文本报告。
/// </summary>
public static class DesignReportRenderer
{
    public static string Render(
        PressureProfile profile,
        DesignConstraints constraints,
        DesignSessionResultView view)
    {
        var sb = new System.Text.StringBuilder();
        var line = new string('─', 72);

        sb.AppendLine(line);
        sb.AppendLine("                  井身结构设计报告（假模型驱动）");
        sb.AppendLine(line);
        sb.AppendLine($"目标井深：{profile.TotalDepth:F0} m    控制点：{profile.Points.Count} 个");
        sb.AppendLine($"抽吸余量 {constraints.SwabMargin:F2}　激动余量 {constraints.SurgeMargin:F2}　" +
                      $"防粘卡压差上限 {constraints.MaxDifferentialPressureMPa:F0} MPa　" +
                      $"扫描步长 {constraints.ScanStepM:F0} m");
        sb.AppendLine();

        sb.AppendLine("【邻井压力剖面（当量密度 g/cm³）】");
        sb.AppendLine("  深度(m)  孔隙压力  破裂压力  坍塌压力  可用窗口(含余量)");
        foreach (var p in profile.Points)
        {
            var (lo, hi) = (p.PoreDensity + constraints.SwabMargin,
                            p.FractureDensity - constraints.SurgeMargin);
            sb.AppendLine($"  {p.DepthM,7:F0}  {p.PoreDensity,8:F3}  {p.FractureDensity,8:F3}  " +
                          $"{(p.CollapseDensity?.ToString("F3") ?? "  —  "),8}  [{lo:F3}, {hi:F3}] 宽 {hi - lo:F3}");
        }
        sb.AppendLine();

        AppendProgram(sb, "方案一 · 自下而上", view.BottomUp);
        AppendProgram(sb, "方案二 · 自上而下", view.TopDown);

        sb.AppendLine("【两路线权衡协调】");
        if (view.Reconciliation is null)
        {
            sb.AppendLine("  未产出协调结果。");
        }
        else
        {
            foreach (var d in view.Reconciliation.Discrepancies)
            {
                sb.AppendLine($"  - {d.LayerName}：自下而上 {d.BottomUpShoeM:F0} m / 自上而下 {d.TopDownShoeM:F0} m" +
                              $"（差 {d.DifferenceM:F0} m）→ {d.Resolution}");
            }
            if (view.Reconciliation.Discrepancies.Count == 0)
                sb.AppendLine("  两路线各层鞋深差异均在容差内，未产生需协调的分歧。");
            sb.AppendLine($"  结论：{view.Reconciliation.Summary}");
            sb.AppendLine($"  整体复验：{(view.Reconciliation.RecheckViolations.Count == 0
                ? "通过，全部约束满足"
                : $"{view.Reconciliation.RecheckViolations.Count} 项违反：" +
                  string.Join("；", view.Reconciliation.RecheckViolations.Select(v => v.Message)))}");
        }
        sb.AppendLine();

        AppendProgram(sb, "推荐方案 · 权衡协调结果",
            view.Reconciliation?.Reconciled, showCost: true, cost: view.Reconciliation?.ReconciledCost);

        sb.AppendLine("【成本对比（相对估算，万元）】");
        sb.AppendLine($"  自下而上：{view.BottomUpCost?.TotalWan:F1}（{view.BottomUp.StringCount} 层）");
        sb.AppendLine($"  自上而下：{view.TopDownCost?.TotalWan:F1}（{view.TopDown.StringCount} 层）");
        sb.AppendLine($"  协调推荐：{view.Reconciliation?.ReconciledCost?.TotalWan:F1}" +
                      $"（{view.Reconciliation?.Reconciled.StringCount} 层）");
        sb.AppendLine(line);
        return sb.ToString();
    }

    private static void AppendProgram(
        System.Text.StringBuilder sb, string title,
        CasingDesignResult? design, bool showCost = false, CostReport? cost = null)
    {
        sb.AppendLine($"【{title}】");
        if (design is null || !design.Feasible)
        {
            sb.AppendLine($"  不可行：{design?.Messages.FirstOrDefault() ?? "无结果"}");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("  层位          鞋深(m)  泥浆(g/cm³)  套管(in)  井眼(in)  形式");
        foreach (var s in design.Strings)
        {
            sb.AppendLine($"  {s.Name,-10}  {s.SettingDepthM,7:F0}  {s.MudWeightGcc,10:F3}  " +
                          $"{s.CasingOuterDiameterIn,7:G}  {s.HoleDiameterIn,7:G}  " +
                          $"{(s.IsLiner ? "尾管" : "全井")}");
        }
        if (showCost && cost is not null)
            sb.AppendLine($"  估算成本：{cost.TotalWan:F1} 万元（{cost.Breakdown}）");
        sb.AppendLine();
    }
}

/// <summary>报告渲染所需的聚合视图。</summary>
public sealed record DesignSessionResultView(
    CasingDesignResult BottomUp,
    CasingDesignResult TopDown,
    ReconciliationReport? Reconciliation,
    CostReport? BottomUpCost,
    CostReport? TopDownCost);
