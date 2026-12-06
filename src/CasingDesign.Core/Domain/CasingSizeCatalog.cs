namespace CasingDesign.Core.Domain;

/// <summary>
/// 标准套管-井眼尺寸序列（英寸）。
/// 索引 0 为导管，1 为表层套管，依次向内；层次越多取越靠内的尺寸。
/// 数据采用陆上/海上常规井常用配合：钻头井眼略大于套管外径。
/// </summary>
public static class CasingSizeCatalog
{
    public sealed record SizePair(double CasingOdIn, double HoleDiameterIn);

    private static readonly SizePair[] Sequence =
    [
        // 导管、表层、技术1、技术2、技术3/油层、尾管
        new(30.00, 36.00),
        new(20.00, 26.00),
        new(13.375, 17.50),
        new(9.625, 12.25),
        new(7.000, 8.500),
        new(5.000, 6.000),
    ];

    /// <summary>按从外到内的层次序号（0 起）取尺寸；超过表长时取最内一层并给出尾管标记依据。</summary>
    public static SizePair Get(int sequenceIndex)
    {
        var idx = Math.Clamp(sequenceIndex, 0, Sequence.Length - 1);
        return Sequence[idx];
    }

    /// <summary>
    /// 按总层数与从外到内序号命名：0=导管，1=表层，中间层=技术套管（依次编号），
    /// 最内层在存在技术套管时称生产套管（尾管），否则即表层之后的生产套管。
    /// </summary>
    public static string NameFor(int sequenceIndex, int totalCount)
    {
        if (sequenceIndex == 0) return "导管";
        if (sequenceIndex == 1) return "表层套管";
        if (sequenceIndex == totalCount - 1 && totalCount > 3) return "生产套管（尾管）";
        var techNo = sequenceIndex - 1;
        return $"技术套管{techNo}";
    }
}
