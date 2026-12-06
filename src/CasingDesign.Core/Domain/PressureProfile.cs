namespace CasingDesign.Core.Domain;

/// <summary>
/// 邻井压力剖面：按深度排序的控制点序列，任意深度处用线性插值取值，
/// 区间外按端点值钳制。设计工具与约束校核器都只通过本类读取压力数据。
/// </summary>
public sealed class PressureProfile
{
    private PressurePoint[] _points = Array.Empty<PressurePoint>();

    /// <summary>反序列化用无参构造；正常代码请使用带控制点的构造函数。</summary>
    [System.Text.Json.Serialization.JsonConstructor]
    public PressureProfile()
    {
    }

    public PressureProfile(IEnumerable<PressurePoint> points)
    {
        _points = points.OrderBy(p => p.DepthM).ToArray();
        EnsureValid();
    }

    /// <summary>控制点属性同时承载 JSON 序列化；setter 会重新排序并校验。</summary>
    public IReadOnlyList<PressurePoint> Points
    {
        get => _points;
        init
        {
            _points = value.ToArray();
            EnsureValid();
        }
    }

    private void EnsureValid()
    {
        if (_points.Length < 2)
            throw new ArgumentException("压力剖面至少需要 2 个控制点");
        if (_points.Select(p => p.DepthM).Distinct().Count() != _points.Length)
            throw new ArgumentException("压力剖面存在重复深度控制点");
        _points = _points.OrderBy(p => p.DepthM).ToArray();
    }

    public double MinDepth => _points[0].DepthM;
    public double MaxDepth => _points[^1].DepthM;

    /// <summary>目标井深（TD）= 最深控制点。</summary>
    public double TotalDepth => MaxDepth;

    public double PoreAt(double depth) => Interpolate(depth, p => p.PoreDensity);
    public double FractureAt(double depth) => Interpolate(depth, p => p.FractureDensity);
    public double? CollapseAt(double depth)
    {
        if (_points.All(p => p.CollapseDensity is null)) return null;
        return InterpolateNullable(depth);
    }

    /// <summary>剖面自检：破裂压力必须始终高于孔隙压力，否则任何泥浆密度都无法同时满足两条约束。</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        for (var i = 0; i < _points.Length; i++)
        {
            var p = _points[i];
            if (p.PoreDensity <= 0)
                errors.Add($"深度 {p.DepthM}m 处孔隙压力密度 {p.PoreDensity} 非法");
            if (p.FractureDensity <= p.PoreDensity)
                errors.Add($"深度 {p.DepthM}m 处破裂密度 {p.FractureDensity} 不大于孔隙密度 {p.PoreDensity}，无可行泥浆窗口");
            if (p.CollapseDensity is { } c && c > p.FractureDensity)
                errors.Add($"深度 {p.DepthM}m 处坍塌密度 {c} 高于破裂密度 {p.FractureDensity}，无可行泥浆窗口");
        }
        return errors;
    }

    private double Interpolate(double depth, Func<PressurePoint, double> selector)
    {
        if (depth <= _points[0].DepthM) return selector(_points[0]);
        if (depth >= _points[^1].DepthM) return selector(_points[^1]);

        for (var i = 0; i < _points.Length - 1; i++)
        {
            var a = _points[i];
            var b = _points[i + 1];
            if (depth > b.DepthM) continue;
            var t = (depth - a.DepthM) / (b.DepthM - a.DepthM);
            return selector(a) + t * (selector(b) - selector(a));
        }
        return selector(_points[^1]);
    }

    private double? InterpolateNullable(double depth)
    {
        var has = _points.Where(p => p.CollapseDensity is not null).ToList();
        if (has.Count == 0) return null;
        if (depth <= has[0].DepthM) return has[0].CollapseDensity;
        if (depth >= has[^1].DepthM) return has[^1].CollapseDensity;

        for (var i = 0; i < has.Count - 1; i++)
        {
            var a = has[i];
            var b = has[i + 1];
            if (depth > b.DepthM) continue;
            var t = (depth - a.DepthM) / (b.DepthM - a.DepthM);
            return a.CollapseDensity!.Value + t * (b.CollapseDensity!.Value - a.CollapseDensity!.Value);
        }
        return has[^1].CollapseDensity;
    }
}
