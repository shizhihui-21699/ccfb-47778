namespace CasingDesign.FakeModel.Intake;

/// <summary>
/// 一条口述压力记录的解析中间表示。
/// 真实场景中这一步由大模型完成；假模型用正则解析中文口语替代。
/// </summary>
public sealed record SpokenPressureRecord(
    double DepthM,
    double PoreDensity,
    double FractureDensity,
    double? CollapseDensity,
    string RawText);

/// <summary>解析失败明细：原始片段 + 原因，供会话层回问工程师确认。</summary>
public sealed record ParseFailure(string RawText, string Reason);

/// <summary>整段口述资料的解析结果。</summary>
public sealed record SpokenInputParseResult(
    bool Ok,
    IReadOnlyList<SpokenPressureRecord> Records,
    IReadOnlyList<ParseFailure> Failures,
    string Summary)
{
    public static SpokenInputParseResult Success(
        IReadOnlyList<SpokenPressureRecord> records, string summary) =>
        new(true, records, Array.Empty<ParseFailure>(), summary);

    public static SpokenInputParseResult Fail(
        IReadOnlyList<SpokenPressureRecord> records,
        IReadOnlyList<ParseFailure> failures, string summary) =>
        new(false, records, failures, summary);
}
