using System.Collections.Generic;

namespace BMC.InfiniteMap
{
    /// <summary>噪聲條件帶（對應遊戲端 NoiseBand）。</summary>
    public interface IScatterNoiseBand
    {
        float Scale { get; }
        float Min { get; }
        float Max { get; }
        float Salt { get; }
    }

    /// <summary>可選放置範圍（對應遊戲端 Area）。</summary>
    public interface IScatterArea
    {
        bool Contains(int x, int y);
    }

    /// <summary>
    /// 散佈規則介面。規則資料（atom 鍵、陣營字串等）留在遊戲；
    /// 框架只看放置條件與機率／噪聲。
    /// </summary>
    public interface IScatterRule
    {
        string Type { get; }
        IScatterArea Area { get; }
        IReadOnlyList<IScatterNoiseBand> Noise { get; }
        float Chance { get; }
        float ChancePerDifficulty { get; }
        float ChanceMax { get; }
        int MinSpacing { get; }
        string[] AvoidGround { get; }
        int[] OnlyHeights { get; }
    }
}
