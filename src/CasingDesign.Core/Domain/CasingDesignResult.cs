using CasingDesign.Core.Engineering;

namespace CasingDesign.Core.Domain;

/// <summary>
/// 一条完整的井身结构设计路线的输出。
/// </summary>
public sealed record CasingDesignResult
{
    public required string Method { get; init; }
    public required bool Feasible { get; init; }
    public required IReadOnlyList<CasingString> Strings { get; init; }
    public required IReadOnlyList<string> Messages { get; init; }

    /// <summary>不可行时携带的约束违反明细；可行时为空。</summary>
    public IReadOnlyList<ConstraintViolation> Violations { get; init; } = Array.Empty<ConstraintViolation>();

    public int StringCount => Strings.Count;

    public static CasingDesignResult Fail(string method, IReadOnlyList<ConstraintViolation> violations, string message) =>
        new()
        {
            Method = method,
            Feasible = false,
            Strings = Array.Empty<CasingString>(),
            Violations = violations,
            Messages = new[] { message }
        };

    public static CasingDesignResult Fail(string method, string message) =>
        Fail(method, Array.Empty<ConstraintViolation>(), message);
}
