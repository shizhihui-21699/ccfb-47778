using CasingDesign.Core.Domain;

namespace CasingDesign.Core.Engineering;

/// <summary>
/// 自下而上（由内向外）井身结构设计。
/// 思路：从目标井深 TD 开始，假设以一套泥浆向上钻裸眼段，
/// 在满足全部约束（含溢流关井鞋部承压）的前提下把套管鞋尽量上提——
/// 鞋越浅、单层裸眼越长，套管层数就越少。
/// 每轮迭代维护“当前生产段”[shoe, deepest]：找到更浅的可行鞋深时，
/// 原生产段固化为一层技术套管（或生产尾管），新生产段继续上提；
/// 触及表层封固深度后结束，再统一补入表层套管与导管。
/// </summary>
public sealed class BottomUpDesigner
{
    private readonly WellboreValidator _validator;
    private readonly DesignConstraints _c;

    public BottomUpDesigner(WellboreValidator validator, DesignConstraints constraints)
    {
        _validator = validator;
        _c = constraints;
    }

    public CasingDesignResult Design(PressureProfile profile)
    {
        var td = profile.TotalDepth;
        var messages = new List<string>();

        // 表层/导管为浅部固定方案；井浅于表层鞋深时直接落表层方案
        if (td <= _c.DefaultSurfaceDepthM)
        {
            return BuildShallowWell(profile, td, messages);
        }

        // 已固化层段，自深向浅记录（鞋深, 该层段钻进泥浆密度）
        var solidifiedDeepToShallow = new List<(double Shoe, double MudWeight)>();

        // 当前生产段：从 TD 起步。首段可行鞋深由下面的扫描循环确定，
        // 这里只取 TD 单点窗口作为初始泥浆，不要求整井共用一套密度。
        var (tdMin, tdMax) = _validator.MudWindowAt(profile, td);
        if (tdMin > tdMax)
        {
            return CasingDesignResult.Fail("自下而上",
                $"目标井深 {td:F0} m 处泥浆窗口反转：孔隙压力加抽吸余量 {tdMin:F3} " +
                $"高于破裂压力减激动余量 {tdMax:F3} g/cm³");
        }
        var currentTop = td;
        var currentMud = tdMin;

        while (currentTop > _c.DefaultSurfaceDepthM + 1e-6)
        {
            // 在 [表层鞋深, 当前段顶) 由浅向深扫描，找最浅可行鞋深
            var lower = _c.DefaultSurfaceDepthM;
            var upper = currentTop - _c.MinSectionLengthM;
            if (upper < lower)
            {
                return CasingDesignResult.Fail("自下而上",
                    $"井深 {td:F0} m 与最小段长 {_c.MinSectionLengthM:F0} m 矛盾，无法布置套管层次");
            }

            double? chosenShoe = null;
            double chosenMud = 0;
            ConstraintViolation? blocker = null;

            foreach (var shoe in DesignerSupport.ScanDepths(lower, upper, _c.ScanStepM))
            {
                var mud = DesignerSupport.FeasibleMudWeight(_validator, profile, _c, shoe, currentTop);
                if (mud is null) continue;

                if (_validator.CheckInterval(profile, shoe, currentTop, mud.Value).Count > 0)
                    continue;

                var kick = _validator.CheckKickAtShoe(profile, mud.Value, shoe, currentTop);
                if (kick is not null)
                {
                    blocker ??= kick;
                    continue;
                }

                chosenShoe = shoe;
                chosenMud = mud.Value;
                break;
            }

            if (chosenShoe is null)
            {
                var why = blocker is not null
                    ? $"自井深 {currentTop:F0} m 向上找不到可行鞋深，瓶颈为：{blocker.Message}"
                    : $"自井深 {currentTop:F0} m 向上找不到可行鞋深：泥浆窗口反转（孔隙压力与破裂压力间隙不足）";
                return CasingDesignResult.Fail("自下而上",
                    blocker is null ? Array.Empty<ConstraintViolation>() : new[] { blocker }, why);
            }

            // 最浅可行鞋深已到表层鞋深：当前生产段直接坐于表层套管之上，迭代结束。
            // 注意：该段泥浆密度必须采用本次扫描算出的 chosenMud，而不是上一段继承下来的 currentMud。
            if (chosenShoe.Value <= _c.DefaultSurfaceDepthM + 1e-6)
            {
                currentMud = chosenMud;
                messages.Add($"生产段 {_c.DefaultSurfaceDepthM:F0}~{currentTop:F0} m " +
                             $"可直接坐于表层套管，泥浆密度 {currentMud:F3} g/cm³");
                break;
            }

            // 原生产段 [chosenShoe 之上的旧顶…] 固化：把 [chosenShoe, currentTop] 记为一层
            solidifiedDeepToShallow.Add((currentTop, currentMud));
            messages.Add($"自下而上：套管鞋 {chosenShoe.Value:F0} m，固化 {chosenShoe.Value:F0}" +
                         $"~{currentTop:F0} m 层段，泥浆密度 {currentMud:F3} g/cm³");

            currentTop = chosenShoe.Value;
            currentMud = chosenMud;
        }

        // 最后一个生产段也要落一层套管（鞋深=当前段顶，泥浆=当前段泥浆）
        solidifiedDeepToShallow.Add((currentTop, currentMud));

        // 补表层套管与导管
        var surfaceMud = RequireMud(profile, _c.DefaultConductorDepthM, _c.DefaultSurfaceDepthM, out var fail);
        if (surfaceMud is null) return fail!;

        var sectionsShallowToDeep = new List<(double Shoe, double MudWeight)>
        {
            (_c.DefaultConductorDepthM, surfaceMud.Value),
            (_c.DefaultSurfaceDepthM, surfaceMud.Value)
        };        solidifiedDeepToShallow.Reverse();
        sectionsShallowToDeep.AddRange(solidifiedDeepToShallow);

        return Assemble(sectionsShallowToDeep, td, messages);
    }

    private CasingDesignResult BuildShallowWell(
        PressureProfile profile, double td, List<string> messages)
    {
        var mud = RequireMud(profile, profile.MinDepth, td, out var fail);
        if (mud is null) return fail!;

        var sections = new List<(double Shoe, double MudWeight)>
        {
            (_c.DefaultConductorDepthM, mud.Value),
            (td, mud.Value)
        };
        messages.Add($"井深 {td:F0} m 浅于表层默认下深，采用导管+生产套管两层方案");
        return Assemble(sections, td, messages);
    }

    private double? RequireMud(
        PressureProfile profile, double from, double to,
        out CasingDesignResult? failure)
    {
        var mud = DesignerSupport.FeasibleMudWeight(_validator, profile, _c, from, to);
        if (mud is null)
        {
            failure = CasingDesignResult.Fail("自下而上",
                $"井段 {from:F0}~{to:F0} m 无可行泥浆窗口（孔隙/破裂间隙不足）");
            return null;
        }
        failure = null;
        return mud;
    }

    private CasingDesignResult Assemble(
        List<(double Shoe, double MudWeight)> sections, double td, List<string> messages)
    {
        var strings = DesignerSupport.BuildStrings(sections);
        messages.Add($"自下而上方案共 {strings.Count} 层套管，最深一层下至 {td:F0} m");
        return new CasingDesignResult
        {
            Method = "自下而上",
            Feasible = true,
            Strings = strings,
            Messages = messages
        };
    }
}
