namespace CasingDesign.Core.Domain;

/// <summary>
/// 一层套管的设计结果。
/// </summary>
/// <param name="Name">层名：导管 / 表层套管 / 技术套管1… / 生产套管（尾管）</param>
/// <param name="SettingDepthM">套管下深（鞋深），米</param>
/// <param name="MudWeightGcc">该层钻进其下裸眼段使用的泥浆密度 g/cm³</param>
/// <param name="CasingOuterDiameterIn">套管外径（英寸），按标准层次序列匹配</param>
/// <param name="HoleDiameterIn">对应钻头/井眼直径（英寸）</param>
/// <param name="IsLiner">是否尾管（重叠于上层套管之内，不到井口）</param>
public sealed record CasingString(
    string Name,
    double SettingDepthM,
    double MudWeightGcc,
    double CasingOuterDiameterIn,
    double HoleDiameterIn,
    bool IsLiner = false);
