namespace WellDesign.Core.Domain;

/// <summary>
/// 邻井资料中的一个层段。钻井工程师口头描述的就是这类数据:
/// 每个层段给出顶底深, 以及孔隙压力、破裂压力的当量密度(g/cm^3, 钻井现场常用 EMW)。
/// </summary>
/// <param name="Name">层位名称, 如“异常高压气层”。</param>
/// <param name="TopDepthM">顶界深度(m)。</param>
/// <param name="BottomDepthM">底界深度(m)。</param>
/// <param name="PorePressureEmw">孔隙压力当量密度(g/cm^3)。</param>
/// <param name="FracturePressureEmw">地层破裂压力梯度当量密度(g/cm^3)。</param>
public sealed record PressureSegment(
    string Name,
    double TopDepthM,
    double BottomDepthM,
    double PorePressureEmw,
    double FracturePressureEmw)
{
    public double ThicknessM => BottomDepthM - TopDepthM;
}

/// <summary>一口井的压力剖面: 若干首尾相接的层段, 覆盖从地表到总深。</summary>
public sealed record PressureProfile(
    string WellName,
    IReadOnlyList<PressureSegment> Segments,
    double TotalDepthM)
{
    /// <summary>
    /// 构造并校验剖面: 层段按顶深排序、首尾相接、深度与密度为正、破裂当量密度高于孔隙。
    /// </summary>
    public static PressureProfile Create(string wellName, IEnumerable<PressureSegment> segments, double? totalDepthM = null)
    {
        if (string.IsNullOrWhiteSpace(wellName))
        {
            throw new ArgumentException("井名不能为空", nameof(wellName));
        }

        var list = segments?.OrderBy(s => s.TopDepthM).ToList()
                   ?? throw new ArgumentNullException(nameof(segments));
        if (list.Count == 0)
        {
            throw new ArgumentException("压力剖面至少需要一个层段", nameof(segments));
        }

        foreach (var s in list)
        {
            if (string.IsNullOrWhiteSpace(s.Name))
            {
                throw new ArgumentException("层段名称不能为空");
            }
            if (s.BottomDepthM <= s.TopDepthM)
            {
                throw new ArgumentException($"层段“{s.Name}”深度区间无效: 顶 {s.TopDepthM}m, 底 {s.BottomDepthM}m");
            }
            if (s.PorePressureEmw is <= 0 or > 3.0)
            {
                throw new ArgumentException($"层段“{s.Name}”孔隙压力当量密度超出合理范围(0,3]: {s.PorePressureEmw}");
            }
            if (s.FracturePressureEmw is <= 0 or > 3.0)
            {
                throw new ArgumentException($"层段“{s.Name}”破裂压力当量密度超出合理范围(0,3]: {s.FracturePressureEmw}");
            }
            if (s.FracturePressureEmw <= s.PorePressureEmw)
            {
                throw new ArgumentException(
                    $"层段“{s.Name}”破裂当量密度 {s.FracturePressureEmw} 必须高于孔隙当量密度 {s.PorePressureEmw}");
            }
        }

        const double depthTol = 1e-6;
        if (Math.Abs(list[0].TopDepthM) > depthTol)
        {
            throw new ArgumentException($"第一个层段“{list[0].Name}”顶界必须从 0m 开始, 实际为 {list[0].TopDepthM}m");
        }

        for (var i = 1; i < list.Count; i++)
        {
            var gap = list[i].TopDepthM - list[i - 1].BottomDepthM;
            if (gap > depthTol)
            {
                throw new ArgumentException(
                    $"层段“{list[i - 1].Name}”底界 {list[i - 1].BottomDepthM}m 与“{list[i].Name}”顶界 {list[i].TopDepthM}m 之间存在 {gap:F2}m 未覆盖区间");
            }
            if (gap < -depthTol)
            {
                throw new ArgumentException(
                    $"层段“{list[i - 1].Name}”与“{list[i].Name}”深度区间重叠 {Math.Abs(gap):F2}m");
            }
        }

        var td = totalDepthM ?? list[^1].BottomDepthM;
        if (Math.Abs(td - list[^1].BottomDepthM) > depthTol)
        {
            throw new ArgumentException($"总深 {td}m 与最后一个层段底界 {list[^1].BottomDepthM}m 不一致");
        }

        return new PressureProfile(wellName.Trim(), list, td);
    }

    /// <summary>全部层段界面深度(含 0 与总深), 升序去重。套管鞋候选深度就取自这些地质界面。</summary>
    public IReadOnlyList<double> BoundaryDepthsM
        => Segments.SelectMany(s => new[] { s.TopDepthM, s.BottomDepthM })
                   .Distinct()
                   .OrderBy(d => d)
                   .ToList();

    /// <summary>深度 d 处相邻的所有层段(界面处两侧层段都算, 用于保守取最弱破裂梯度)。</summary>
    public IEnumerable<PressureSegment> TouchingSegments(double depthM, double tolerance = 1e-6)
        => Segments.Where(s => depthM >= s.TopDepthM - tolerance && depthM <= s.BottomDepthM + tolerance);
}
