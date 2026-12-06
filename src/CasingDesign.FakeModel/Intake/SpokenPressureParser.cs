using System.Globalization;
using System.Text.RegularExpressions;

namespace CasingDesign.FakeModel.Intake;

/// <summary>
/// 邻井口述资料解析器（假模型的“自然语言理解”环节）。
/// 支持工程师按行口述，每行一个深度控制点，例如：
/// “2500米，孔隙压力1.55，破裂压力1.95克每立方厘米”
/// “3000m 孔隙1.75g/cm3 破裂2.00 坍塌1.62”
/// 密度单位允许 g/cm³、g/cm3、克每立方厘米或省略（默认即 g/cm³）。
/// </summary>
public sealed partial class SpokenPressureParser
{
    // 深度：阿拉伯数字 + 米/m
    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*(?:米|m)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DepthRegex();

    // 孔隙压力：“孔隙(压力)” 后接数字
    [GeneratedRegex(@"孔隙(?:压力)?\s*(?:当量密度\s*)?(\d+(?:\.\d+)?)")]
    private static partial Regex PoreRegex();

    // 破裂压力
    [GeneratedRegex(@"破裂(?:压力)?\s*(?:当量密度\s*)?(\d+(?:\.\d+)?)")]
    private static partial Regex FractureRegex();

    // 坍塌压力（可选）
    [GeneratedRegex(@"坍塌(?:压力)?\s*(?:当量密度\s*)?(\d+(?:\.\d+)?)")]
    private static partial Regex CollapseRegex();

    private static readonly string[] Separators = ["\r\n", "\n", "；", ";"];

    public SpokenInputParseResult Parse(string spokenText)
    {
        if (string.IsNullOrWhiteSpace(spokenText))
            return SpokenInputParseResult.Fail(
                Array.Empty<SpokenPressureRecord>(),
                Array.Empty<ParseFailure>(),
                "口述资料为空");

        var lines = spokenText
            .Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();

        var records = new List<SpokenPressureRecord>();
        var failures = new List<ParseFailure>();

        foreach (var line in lines)
        {
            var depthMatch = DepthRegex().Match(line);
            var poreMatch = PoreRegex().Match(line);
            var fractureMatch = FractureRegex().Match(line);

            if (!depthMatch.Success)
            {
                failures.Add(new ParseFailure(line, "未识别到深度（需要“数字+米/m”）"));
                continue;
            }
            if (!poreMatch.Success || !fractureMatch.Success)
            {
                var missing = new List<string>();
                if (!poreMatch.Success) missing.Add("孔隙压力");
                if (!fractureMatch.Success) missing.Add("破裂压力");
                failures.Add(new ParseFailure(line, $"缺少 {string.Join("、", missing)} 数值"));
                continue;
            }

            var depth = ParseDouble(depthMatch.Groups[1].Value);
            var pore = ParseDouble(poreMatch.Groups[1].Value);
            var fracture = ParseDouble(fractureMatch.Groups[1].Value);
            double? collapse = CollapseRegex().Match(line) is { Success: true } cm
                ? ParseDouble(cm.Groups[1].Value)
                : null;

            if (fracture <= pore)
            {
                failures.Add(new ParseFailure(line,
                    $"破裂密度 {fracture:F2} 不大于孔隙密度 {pore:F2}，数据可能口误"));
                continue;
            }

            records.Add(new SpokenPressureRecord(depth, pore, fracture, collapse, line));
        }

        if (records.Count == 0)
        {
            return SpokenInputParseResult.Fail(records, failures,
                $"未能解析出任何有效控制点（{failures.Count} 行失败）");
        }

        var ordered = records.OrderBy(r => r.DepthM).ToList();
        var summary = failures.Count == 0
            ? $"成功解析 {ordered.Count} 个压力控制点（{ordered[0].DepthM:F0}~{ordered[^1].DepthM:F0} m）"
            : $"解析出 {ordered.Count} 个控制点，{failures.Count} 行失败待确认";

        return failures.Count == 0
            ? SpokenInputParseResult.Success(ordered, summary)
            : SpokenInputParseResult.Fail(ordered, failures, summary);
    }

    private static double ParseDouble(string s) =>
        double.Parse(s, CultureInfo.InvariantCulture);
}
