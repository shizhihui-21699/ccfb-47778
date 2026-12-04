using System.Globalization;
using System.Text;
using WellDesign.Core.Domain;

namespace WellDesign.Core.Reporting;

/// <summary>把设计结果渲染成终端可读的中文文本报告(表格按显示宽度对齐, 中文占两列)。</summary>
public static class ReportFormatter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string RenderComparison(CasingDesignResult r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("================================================================");
        sb.AppendLine($"  井身结构设计报告  |  {r.Profile.WellName}");
        sb.AppendLine($"  总深 {F0(r.Profile.TotalDepthM)}m, 压力层段 {r.Profile.Segments.Count} 个, " +
                      $"口径: 抽吸余量 {r.Options.SwabMarginEmw:F2} / 激动余量 {r.Options.SurgeMarginEmw:F2} g/cm3, " +
                      $"压差上限 {r.Options.MaxDifferentialPressureMpa:F0}MPa, 关井余量 {r.Options.KickSafetyMarginMpa:F1}MPa");
        sb.AppendLine("================================================================");

        sb.AppendLine();
        sb.AppendLine("【1】邻井压力剖面(工程师口头描述结构化结果)");
        sb.Append(RenderTable(
            new[] { "层位", "顶深m", "底深m", "厚度m", "孔压EMW", "破裂EMW", "自然窗口" },
            r.Profile.Segments.Select(s => new[]
            {
                s.Name,
                F0(s.TopDepthM), F0(s.BottomDepthM), F0(s.ThicknessM),
                s.PorePressureEmw.ToString("F2", Inv),
                s.FracturePressureEmw.ToString("F2", Inv),
                (s.FracturePressureEmw - s.PorePressureEmw).ToString("F2", Inv),
            })));

        sb.AppendLine();
        sb.AppendLine("【2】自下而上方案(从目的层向上推, 最省套管长度)");
        sb.Append(RenderProgram(r.BottomUp));

        sb.AppendLine();
        sb.AppendLine("【3】自上而下方案(从导管向下推, 约束逼出套管)");
        sb.Append(RenderProgram(r.TopDown));

        sb.AppendLine();
        sb.AppendLine("【4】全部可行组合的成本-余量权衡(候选鞋位取自地质界面)");
        sb.Append(RenderTradeTable(r));

        sb.AppendLine();
        sb.AppendLine("【5】两方向分歧定位");
        if (r.Differences.Count == 0)
        {
            sb.AppendLine("  两套方案鞋深序列完全一致。");
        }
        else
        {
            foreach (var d in r.Differences)
            {
                sb.AppendLine($"  - 第{d.Ordinal}层({d.Kind}): {d.Reason}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("【6】调和结论与推荐");
        sb.AppendLine("  " + r.ReconciliationNote);
        sb.AppendLine();
        sb.AppendLine("  推荐方案逐层明细:");
        sb.Append(RenderProgramSections(r.Recommended, showHeader: false));
        sb.AppendLine($"  推荐: {r.Recommended.StringCount} 层套管, 造价 {r.Recommended.TotalCostWanYuan:F1} 万元, " +
                      $"鞋深 {FormatSeats(r.Recommended.SeatDepthsM)}m");

        return sb.ToString();
    }

    /// <summary>渲染单个方案: 套管层次表 + 逐段约束明细 + 违约清单。</summary>
    public static string RenderProgram(CasingProgram p)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"  策略: {StrategyLabel(p.Strategy)}  层数: {p.StringCount}  造价: {p.TotalCostWanYuan:F1} 万元  " +
                      $"硬约束: {(p.HardFeasible ? "全部通过" : "存在违约")}  目标余量: {(p.MeetsTargetMargins ? "满足" : "未满足")}");
        sb.AppendLine();
        sb.Append(RenderCasingTable(p));
        sb.AppendLine();
        sb.Append(RenderProgramSections(p, showHeader: true));

        if (p.Violations.Count > 0)
        {
            sb.AppendLine("  约束违约:");
            foreach (var v in p.Violations)
            {
                sb.AppendLine($"    [{v.Code}] {v.Message}");
            }
            sb.AppendLine();
        }

        return sb.ToString();
    }

    public static string RenderCasingTable(CasingProgram p)
    {
        var rows = p.Strings.Select(s => new[]
        {
            $"第{s.Ordinal}层",
            s.Size.Name,
            F0(s.ShoeDepthM),
            s.Size.CostPerMeterYuan.ToString("F0", Inv),
            (s.StringCostYuan / 10_000.0).ToString("F1", Inv),
        });
        return RenderTable(new[] { "序号", "套管尺寸", "鞋深m", "单价元/m", "成本万元" }, rows);
    }

    public static string RenderProgramSections(CasingProgram p, bool showHeader)
    {
        var sb = new StringBuilder();
        if (showHeader)
        {
            sb.AppendLine("  逐段泥浆与约束校核(泥浆密度=段内最高孔压当量+抽吸余量):");
        }

        var rows = p.Sections.Select(s =>
        {
            var kick = s.WorstKick;
            var kickText = kick is null
                ? "-"
                : $"{kick.SafetyMarginMpa:+0.00;-0.00}@{F0(kick.KickDepthM)}m";
            var winFlag = s.WindowConstraintPassed ? "OK" : "超窗";
            var dpFlag = s.DifferentialConstraintPassed ? "OK" : "超压差";
            return new[]
            {
                $"{s.Index + 1}",
                $"{F0(s.TopDepthM)}-{F0(s.BottomDepthM)}",
                s.PlannedMudEmw.ToString("F2", Inv),
                $"{s.WindowMarginEmw:+0.000;-0.000} {winFlag}",
                $"{s.MaxDifferentialPressureMpa:F2} {dpFlag}",
                kickText,
            };
        });

        sb.Append(RenderTable(
            new[] { "段", "井段m", "泥浆EMW", "窗口余量g/cm3", "最大压差MPa", "最不利关井余量MPa" },
            rows, indent: "  "));

        // 每段最不利关井场景的文字锚点
        foreach (var s in p.Sections)
        {
            if (s.WorstKick is { } k && !k.Passed)
            {
                sb.AppendLine($"    ! 段{s.Index + 1}: 鞋{F0(k.ShoeDepthM)}m 对 {F0(k.KickDepthM)}m {k.KickLayerName} 溢流关井校核失败");
            }
        }

        sb.AppendLine();
        return sb.ToString();
    }

    private static string RenderTradeTable(CasingDesignResult r)
    {
        var tagOf = (CasingProgram p) =>
        {
            if (SeatsEqual(p.SeatDepthsM, r.Recommended.SeatDepthsM)) return "推荐";
            if (SeatsEqual(p.SeatDepthsM, r.CostOptimal.SeatDepthsM)) return "成本最优/自下而上";
            if (SeatsEqual(p.SeatDepthsM, r.TopDown.SeatDepthsM)) return "自上而下";
            if (SeatsEqual(p.SeatDepthsM, r.BottomUp.SeatDepthsM)) return "自下而上";
            return "可行组合";
        };

        var rows = r.FeasiblePrograms.Select(p => new[]
        {
            tagOf(p),
            p.StringCount.ToString(Inv),
            FormatSeats(p.SeatDepthsM),
            p.TotalCostWanYuan.ToString("F1", Inv),
            p.MinWindowMarginEmw.ToString("F3", Inv),
            p.MaxDifferentialPressureMpa.ToString("F2", Inv),
            p.MinKickMarginMpa.ToString("F2", Inv),
            p.MeetsTargetMargins ? "是" : "否",
        });

        return RenderTable(
            new[] { "方案标签", "层数", "鞋深序列(m)", "造价万元", "最小窗口", "最大压差", "最小关井余量", "达目标余量" },
            rows);
    }

    /// <summary>渲染几个“凭直觉少下套管”的参照方案的违约情况, 作为约束机制的实证。</summary>
    public static string RenderReferenceChecks(IReadOnlyList<CasingProgram> references)
    {
        var sb = new StringBuilder();
        sb.AppendLine("【附】直觉方案校核(工程师最容易提出的“少下一层”做法):");
        foreach (var p in references)
        {
            sb.AppendLine($"  方案 [{FormatSeats(p.SeatDepthsM)}] {p.StringCount} 层, " +
                          $"造价 {p.TotalCostWanYuan:F1} 万元 -> {(p.HardFeasible ? "硬约束通过" : "硬约束不通过")}");
            foreach (var v in p.Violations)
            {
                sb.AppendLine($"    - [{v.Code}] {v.Message}");
            }
        }
        sb.AppendLine();
        return sb.ToString();
    }

    public static string RenderTranscript(Modeling.AgentRunResult run)
    {
        var sb = new StringBuilder();
        sb.AppendLine("------------------------------------------------------------");
        sb.AppendLine("  Agent 会话轨迹(模型环为固定回复假服务, 设计计算为真实工具)");
        sb.AppendLine("------------------------------------------------------------");
        foreach (var e in run.Events)
        {
            switch (e.Kind)
            {
                case "model-reply":
                    sb.AppendLine($"[假模型/{e.Role}] {e.Text}");
                    break;
                case "tool-call" when e.ToolCall is { } call:
                    sb.AppendLine($"[模型 -> 工具] 调用 {call.Name} (id={call.Id}), 参数 {call.ArgumentsJson.Length} 字符");
                    break;
                case "tool-result" when e.ToolCall is { } c:
                    var preview = e.ToolResultJson ?? string.Empty;
                    if (preview.Length > 600)
                    {
                        preview = preview[..600] + $"...(共 {preview.Length} 字符, 完整结果见 --json 输出)";
                    }
                    sb.AppendLine($"[工具 -> 模型] {c.Name} 返回: {preview}");
                    break;
            }
        }
        sb.AppendLine("[假模型/最终回复] " + run.FinalText);
        sb.AppendLine("------------------------------------------------------------");
        return sb.ToString();
    }

    public static string FormatSeats(IReadOnlyList<double> seats)
        => string.Join("/", seats.Select(d => F0(d)));

    public static string StrategyLabel(string strategy) => strategy switch
    {
        "bottom-up" => "自下而上",
        "top-down" => "自上而下",
        "cost-optimal" => "成本最优",
        "recommended" => "余量推荐",
        "search" => "组合搜索",
        _ => strategy,
    };

    private static bool SeatsEqual(IReadOnlyList<double> a, IReadOnlyList<double> b)
        => a.Count == b.Count && a.Zip(b).All(x => Math.Abs(x.First - x.Second) <= 1e-6);

    private static string F0(double v) => v.ToString("F0", Inv);

    // ---- 显示宽度感知的表格 ----

    private static string RenderTable(IReadOnlyList<string> headers, IEnumerable<string[]> rows, string indent = "")
    {
        var tableRows = rows as IReadOnlyList<string[]> ?? rows.ToList();
        var colCount = headers.Count;
        var widths = new int[colCount];
        for (var i = 0; i < colCount; i++)
        {
            widths[i] = DisplayWidth(headers[i]);
        }

        foreach (var row in tableRows)
        {
            for (var i = 0; i < colCount && i < row.Length; i++)
            {
                widths[i] = Math.Max(widths[i], DisplayWidth(row[i]));
            }
        }

        var sb = new StringBuilder();
        sb.Append(indent);
        sb.Append("| ");
        sb.Append(string.Join(" | ", headers.Select((h, i) => PadDisplay(h, widths[i]))));
        sb.AppendLine(" |");
        sb.Append(indent);
        sb.Append("|");
        sb.Append(string.Join("|", widths.Select(w => new string('-', w + 2))));
        sb.AppendLine("|");

        foreach (var row in tableRows)
        {
            sb.Append(indent);
            sb.Append("| ");
            sb.Append(string.Join(" | ", Enumerable.Range(0, colCount).Select(i =>
                PadDisplay(i < row.Length ? row[i] : string.Empty, widths[i]))));
            sb.AppendLine(" |");
        }

        return sb.ToString();
    }

    private static int DisplayWidth(string text)
    {
        var width = 0;
        foreach (var ch in text)
        {
            width += IsWide(ch) ? 2 : 1;
        }
        return width;
    }

    private static string PadDisplay(string text, int width)
    {
        var gap = width - DisplayWidth(text);
        return gap > 0 ? text + new string(' ', gap) : text;
    }

    private static bool IsWide(char c) => c switch
    {
        >= (char)0x1100 and <= (char)0x115F => true,   // Hangul Jamo
        >= (char)0x2E80 and <= (char)0x303E => true,   // CJK 部首/标点
        >= (char)0x3041 and <= (char)0x33FF => true,   // 假名/CJK 符号
        >= (char)0x3400 and <= (char)0x4DBF => true,   // 扩展A
        >= (char)0x4E00 and <= (char)0x9FFF => true,   // CJK 统一汉字
        >= (char)0xF900 and <= (char)0xFAFF => true,   // 兼容表意
        >= (char)0xFE30 and <= (char)0xFE4F => true,   // CJK 兼容标点
        >= (char)0xFF00 and <= (char)0xFF60 => true,   // 全角形式
        >= (char)0xFFE0 and <= (char)0xFFE6 => true,
        >= '—' and <= '—' => true,           // —
        >= '‘' and <= '‟' => true,            // ‘’“”
        >= '…' and <= '…' => true,           // …
        _ => false,
    };
}
