namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>What a turn made, bought, asked for and got of each good, for one nation. Only kept on a copy that is looked into.</summary>
    internal sealed class TurnAccount
    {
        public readonly int Nation;
        public readonly float[] Made, Bought;
        /// <summary>By use, then by good.</summary>
        public readonly float[][] Asked, Got;

        public TurnAccount(int nation, int goods)
        {
            Nation = nation;
            Made = new float[goods];
            Bought = new float[goods];
            Asked = DefaultUseOrder.Select(_ => new float[goods]).ToArray();
            Got = DefaultUseOrder.Select(_ => new float[goods]).ToArray();
        }
    }

    internal TurnAccount? Account;

    void Note(int nation, SupplyUse use, int good, float asked, float got)
    {
        if (Account == null || Account.Nation != nation) return;
        Account.Asked[(int)use][good] += asked;
        Account.Got[(int)use][good] += got;
    }
}
