using CasingDesign.Core.Domain;

namespace CasingDesign.Core.Engineering;

/// <summary>
/// 自上而下（由外向内）井身结构设计。
/// 思路：从导管鞋出发，以一套泥浆尽量向深钻，在任一约束被突破前下入下一层套管；
/// 逐层加深直到 TD。
/// 关井承压约束的处理：对候选井段 [当前鞋 shoe, 候选井深 to] 与该段泥浆 M，
/// 校核“钻至 to 发生溢流关井时，当前套管鞋 shoe 处的承压当量”
/// ρ_shoe = M + (M−ρ_p(to))·to/shoe ≤ ρ_f(shoe)；
/// 不通过则把候选井深调浅重试——这正是“上一层套管必须下多深”的决定逻辑。
/// </summary>
public sealed class TopDownDesigner
{
    private readonly WellboreValidator _validator;
    private readonly DesignConstraints _c;

    public TopDownDesigner(WellboreValidator validator, DesignConstraints constraints)
    {
        _validator = validator;
        _c = constraints;
    }

    public CasingDesignResult Design(PressureProfile profile)
    {
        var td = profile.TotalDepth;
        var messages = new List<string>();
        var sections = new List<(double Shoe, double MudWeight)>
        {
            // 导管为浅部固定方案
            (_c.DefaultConductorDepthM,
                DesignerSupport.FeasibleMudWeight(_validator, profile, _c,
                    profile.MinDepth, _c.DefaultConductorDepthM) ?? 1.05)
        };

        var shoe = _c.DefaultConductorDepthM;
        var firstSection = true;

        while (shoe < td - 1e-6)
        {
            var searchCeiling = firstSection
                ? Math.Min(_c.DefaultSurfaceDepthM, td)
                : td;
            var lower = shoe + _c.MinSectionLengthM;

            if (lower > searchCeiling)
            {
                // 剩余段短于最小段长：直接在 searchCeiling 落一层（表层固定深度等边界）
                var (ok, mud, fail) = TrySection(profile, shoe, searchCeiling);
                if (!ok)
                    return CasingDesignResult.Fail("自上而下",
                        fail is null ? Array.Empty<ConstraintViolation>() : new[] { fail },
                        fail?.Message ?? "短段无可行泥浆窗口");
                sections.Add((searchCeiling, mud));
                messages.Add($"自上而下：套管鞋 {searchCeiling:F0} m（短段边界），泥浆密度 {mud:F3} g/cm³");
                shoe = searchCeiling;
                firstSection = false;
                if (shoe >= td - 1e-6) break;
                continue;
            }

            // 由深向浅扫描：先求最深可行井深（层次最少），再受关井承压约束回调
            double? bestTo = null;
            double bestMud = 0;
            ConstraintViolation? blocker = null;

            foreach (var to in DesignerSupport.ScanDepths(lower, searchCeiling, _c.ScanStepM).Reverse())
            {
                var (ok, mud, intervalFail) = TrySection(profile, shoe, to);
                if (!ok)
                {
                    blocker ??= intervalFail;
                    continue;
                }
                // 关井承压：当前鞋 shoe 必须承得住钻至 to 的溢流。
                // 导管只用于封浅部松软层、建立循环，不承担关井承压，跳过；
                // 第一个承压鞋是表层套管鞋（firstSection 结束后才进入承压校核）。
                ConstraintViolation? kick = null;
                if (!firstSection)
                    kick = _validator.CheckKickAtShoe(profile, mud, shoe, to);
                if (kick is not null)
                {
                    blocker ??= kick;
                    continue; // 调浅候选井深重试
                }

                bestTo = to;
                bestMud = mud;
                break;
            }

            if (bestTo is null)
            {
                var reason = blocker is null
                    ? $"井段自 {shoe:F0} m 起无可行泥浆窗口"
                    : $"瓶颈约束：{blocker.Message}";
                return CasingDesignResult.Fail("自上而下",
                    blocker is null ? Array.Empty<ConstraintViolation>() : new[] { blocker },
                    $"套管鞋 {shoe:F0} m 以下无法继续钻进：{reason}");
            }

            if (bestTo.Value >= td - 1e-6)
            {
                sections.Add((td, bestMud));
                messages.Add($"自上而下：末层套管下至 TD {td:F0} m，泥浆密度 {bestMud:F3} g/cm³");
                break;
            }

            sections.Add((bestTo.Value, bestMud));
            messages.Add($"自上而下：套管鞋 {bestTo.Value:F0} m，泥浆密度 {bestMud:F3} g/cm³，" +
                         $"封固 {shoe:F0}~{bestTo.Value:F0} m 裸眼段");
            shoe = bestTo.Value;
            firstSection = false;
        }

        var strings = DesignerSupport.BuildStrings(sections);
        messages.Add($"自上而下方案共 {strings.Count} 层套管，最深一层下至 {td:F0} m");
        return new CasingDesignResult
        {
            Method = "自上而下",
            Feasible = true,
            Strings = strings,
            Messages = messages
        };
    }

    /// <summary>求井段 [from,to] 的可行泥浆（窗口下界）并通过常规约束校核。</summary>
    private (bool Ok, double Mud, ConstraintViolation? Failure) TrySection(
        PressureProfile profile, double from, double to)
    {
        var mud = DesignerSupport.FeasibleMudWeight(_validator, profile, _c, from, to);
        if (mud is null)
            return (false, 0, null);

        var violations = _validator.CheckInterval(profile, from, to, mud.Value);
        if (violations.Count > 0)
            return (false, 0, violations[0]);

        return (true, mud.Value, null);
    }
}
