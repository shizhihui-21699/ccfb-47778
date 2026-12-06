using CasingDesign.Core.Domain;

namespace CasingDesign.Core.Engineering;

/// <summary>
/// 裸眼井段约束校核器。两条设计路线（自下而上 / 自上而下）共用同一套校核逻辑，
/// 保证方案差异只来自搜索方向，不来自约束口径不一致。
/// </summary>
public sealed class WellboreValidator
{
    private readonly DesignConstraints _c;

    public WellboreValidator(DesignConstraints constraints) => _c = constraints;

    /// <summary>
    /// 校核以恒定泥浆密度 <paramref name="mudWeight"/> 钻开 [fromDepth, toDepth] 裸眼段是否可行。
    /// 逐扫描点检查：防喷（含抽吸余量）、防漏（含激动余量）、防粘卡（压差上限）、防坍塌。
    /// 每类约束只返回最严重的一条违反记录。
    /// </summary>
    public IReadOnlyList<ConstraintViolation> CheckInterval(
        PressureProfile profile, double fromDepth, double toDepth, double mudWeight)
    {
        if (toDepth <= fromDepth)
            throw new ArgumentException($"裸眼段深度非法：{fromDepth:F0} ~ {toDepth:F0} m");

        var worst = new Dictionary<ConstraintKind, ConstraintViolation>();
        var gap = new Dictionary<ConstraintKind, double>();

        void Consider(ConstraintViolation v, double severity)
        {
            if (!worst.TryGetValue(v.Kind, out _) || severity > gap[v.Kind])
            {
                worst[v.Kind] = v;
                gap[v.Kind] = severity;
            }
        }

        var steps = Math.Max(1, (int)Math.Ceiling((toDepth - fromDepth) / _c.ScanStepM));
        for (var i = 0; i <= steps; i++)
        {
            var d = Math.Min(toDepth, fromDepth + i * _c.ScanStepM);
            var pore = profile.PoreAt(d);
            var fracture = profile.FractureAt(d);

            // 1. 基本防喷：泥浆密度必须高于孔隙压力
            if (mudWeight < pore)
                Consider(ConstraintViolation.Pore(d, mudWeight, pore), pore - mudWeight);

            // 2. 抽吸余量：ρ_m ≥ ρ_p + 抽吸余量
            var requiredKick = pore + _c.SwabMargin;
            if (mudWeight < requiredKick)
                Consider(ConstraintViolation.Swab(d, mudWeight, requiredKick), requiredKick - mudWeight);

            // 3. 激动余量：ρ_m + 激动余量 ≤ ρ_f
            if (mudWeight + _c.SurgeMargin > fracture)
                Consider(ConstraintViolation.Surge(d, mudWeight, fracture),
                    mudWeight + _c.SurgeMargin - fracture);

            // 4. 防压差卡钻：(ρ_m − ρ_p)·g·D ≤ 最大允许压差
            var diff = mudWeight - pore;
            if (diff > 0)
            {
                var dp = PressureMath.DifferentialPressureMPa(diff, d, _c.Gravity);
                if (dp > _c.MaxDifferentialPressureMPa)
                    Consider(ConstraintViolation.Sticking(d, mudWeight, pore, dp, _c.MaxDifferentialPressureMPa),
                        dp - _c.MaxDifferentialPressureMPa);
            }

            // 5. 防坍塌（仅有坍塌压力资料时）：ρ_m ≥ ρ_坍塌 + 坍塌余量
            var collapse = profile.CollapseAt(d);
            if (collapse is { } col)
            {
                var requiredCol = col + _c.CollapseMargin;
                if (mudWeight < requiredCol)
                    Consider(ConstraintViolation.Collapse(d, mudWeight, requiredCol), requiredCol - mudWeight);
            }
        }

        return worst.Values
            .OrderBy(v => v.DepthM)
            .ThenBy(v => v.Kind.ToString(), StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 溢流关井鞋部承压校核（决定上一层套管必须下多深的关键约束）。
    /// 钻至 <paramref name="wellDepth"/> 发生溢流、以密度 <paramref name="mudWeight"/> 的泥浆关井时，
    /// 套管鞋 (<paramref name="shoeDepth"/>) 处承压当量密度为：
    /// ρ_shoe = ρ_m + (ρ_m − ρ_p(井深)) · D_井 / D_鞋，要求 ρ_shoe ≤ ρ_f(鞋深)。
    /// </summary>
    public ConstraintViolation? CheckKickAtShoe(
        PressureProfile profile, double mudWeight, double shoeDepth, double wellDepth)
    {
        if (shoeDepth <= 0 || wellDepth <= shoeDepth)
            throw new ArgumentException($"鞋深/井深参数非法：鞋 {shoeDepth:F0} m，井 {wellDepth:F0} m");

        var poreAtWell = profile.PoreAt(wellDepth);
        var shoeEquivalent = mudWeight + (mudWeight - poreAtWell) * wellDepth / shoeDepth;
        var fractureAtShoe = profile.FractureAt(shoeDepth);

        return shoeEquivalent > fractureAtShoe
            ? ConstraintViolation.KickAtShoe(shoeDepth, wellDepth, mudWeight, shoeEquivalent, fractureAtShoe)
            : null;
    }

    /// <summary>返回给定深度处满足防喷+防漏的泥浆密度窗口（已含抽吸/激动余量）。</summary>
    public (double Min, double Max) MudWindowAt(PressureProfile profile, double depth)
    {
        return PressureMath.MudWindow(
            profile.PoreAt(depth), profile.FractureAt(depth),
            _c.SwabMargin, _c.SurgeMargin);
    }
}
