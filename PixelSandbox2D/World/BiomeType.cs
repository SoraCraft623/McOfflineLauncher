namespace PixelSandbox2D.World
{
    /// <summary>
    /// 水平生物群系类型。
    /// </summary>
    internal enum BiomeType : byte
    {
        Plains = 0,
        Forest = 1,
        Desert = 2,
        Snow = 3,
        Mountains = 4
    }

    internal static class BiomeHelper
    {
        public static string GetDisplayName(BiomeType biome)
        {
            switch (biome)
            {
                case BiomeType.Plains:
                    return "平原";
                case BiomeType.Forest:
                    return "森林";
                case BiomeType.Desert:
                    return "沙漠";
                case BiomeType.Snow:
                    return "雪原";
                case BiomeType.Mountains:
                    return "山地";
                default:
                    return "未知";
            }
        }
    }
}
