namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <summary>Step 2: income, then production at home and in the theater, and what there is no room for is lost.</summary>
    internal void Produce()
    {
        Grow();
        for (int n = 0; n < State.Nations.Count; n++)
            if (Data.Nations[n].Def.Major) ProduceAt(n, Home);
        for (int r = 0; r < State.Regions.Count; r++)
            if (!OnGrid(r)) ProduceAt(State.Regions[r].Controller, r);
        LoseOverflow();
    }

    /// <summary>Manpower comes in from home and from the people of the regions held.</summary>
    void Grow()
    {
        var rules = Data.Rules.Manpower;
        for (int n = 0; n < State.Nations.Count; n++)
            if (Data.Nations[n].Def.Major)
            {
                var money = Data.Rules.Money;
                ChangeManpower(n, rules.Home, LedgerCause.HomeRecruits);
                ChangeMoney(n, money.Home, LedgerCause.HomeEconomy);
                foreach (int r in Held(n))
                {
                    float people = Data.Theater.Regions[r].Def.Population * Yield(State.Regions[r]);
                    ChangeManpower(n, rules.PerPopulation * people, LedgerCause.Recruits, r);
                    ChangeMoney(n, money.PerPopulation * people, LedgerCause.Taxes, r);
                }
            }
    }

    /// <summary>The thousands of people in the regions it holds, as far as they give it anything yet.</summary>
    float PeopleOf(int nation) => Held(nation).Sum(r => Data.Theater.Regions[r].Def.Population * Yield(State.Regions[r]));

    /// <summary>The money a major nation takes in each turn.</summary>
    public float IncomeOf(int nation) => Data.Rules.Money.Home + Data.Rules.Money.PerPopulation * PeopleOf(nation);

    /// <summary>Runs the facilities that share a stock, for home those of the whole rail grid: power first, then what each takes, down the chain.</summary>
    void ProduceAt(int nation, int place)
    {
        var plans = PlansSharing(nation, place);
        if (plans.Count == 0) return;
        var stock = StockAt(nation, place);
        // Factories take first in the turn, and leave what uses ranked above them will take, as far as it isn't made now.
        var held = HeldBack(nation, place, SupplyUse.Factories);
        if (held.Any(h => h > 0))
        {
            var made = new float[stock.Length];
            Work(nation, plans, (float[])stock.Clone(), false, made);
            for (int g = 0; g < held.Length; g++) held[g] = Math.Clamp(held[g] - made[g], 0, stock[g]);
        }
        for (int g = 0; g < held.Length; g++) stock[g] -= held[g];
        Work(nation, plans, stock, true);
        for (int g = 0; g < held.Length; g++) stock[g] += held[g];
    }

    /// <param name="tell">False only to see what would come of it, on a copy of the stock.</param>
    /// <param name="made">What comes out is added to this, if given.</param>
    void Work(int nation, List<FacilityPlan> plans, float[] stock, bool tell, float[]? made = null)
    {
        if (plans.Count == 0) return;
        var ratio = Burn(plans, stock);
        if (tell)
            for (int i = 0; i < plans.Count; i++)
                if (OnGrid(plans[i].Place)) _shipped[Data.FuelGood] += plans[i].Fuel * ratio[i];

        // Once to see what each could get, then again so that nobody is kept goods it couldn't use for want of another.
        var first = Supplied((float[])stock.Clone(), plans, ratio, null);
        var got = Supplied(stock, plans, ratio, first);

        for (int i = 0; i < plans.Count; i++)
        {
            var plan = plans[i];
            float run = ratio[i];
            int lacking = -1;
            for (int g = 0; g < stock.Length; g++)
                if (plan.Inputs[g] > 0 && got.Alloc[i][g] / plan.Inputs[g] < run - 1e-4f)
                {
                    run = got.Alloc[i][g] / plan.Inputs[g];
                    lacking = g;
                }
            if (run < 0.999f && tell)
                if (Data.Nations[nation].Def.Major)
                    Report(ReportKind.Short, nation, plan.Place, lacking >= 0 ? lacking : Data.FuelGood, run, item: plan.Building);
            for (int g = 0; g < stock.Length; g++)
            {
                stock[g] += got.Alloc[i][g] - plan.Inputs[g] * run + plan.Outputs[g] * run;
                if (made != null) made[g] += plan.Outputs[g] * run;
                if (!tell || Account?.Nation != nation) continue;
                Account.Made[g] += plan.Outputs[g] * run;
                float fuel = g == Data.FuelGood ? plan.Fuel : 0;
                // What the first try could not get of it: a facility held back by another good takes less of this one too.
                Note(nation, SupplyUse.Factories, g, plan.Inputs[g] + fuel, plan.Inputs[g] * run + fuel * ratio[i],
                    first.Alloc[i][g] < plan.Inputs[g] * ratio[i] - 0.01f || fuel > 0 && ratio[i] < 0.999f);
            }
        }
        for (int g = 0; g < stock.Length; g++) stock[g] = Math.Max(0, stock[g]); // no more than rounding
    }

    /// <summary>
    /// Takes each facility's fuel for power and says how much of its work that allows. The fuel chain goes first and runs
    /// whatever there is, so that a shortage can never stop what would end it.
    /// </summary>
    float[] Burn(List<FacilityPlan> plans, float[] stock)
    {
        int fuel = Data.FuelGood;
        var ratio = new float[plans.Count];
        for (int i = 0; i < plans.Count; i++)
            if (plans[i].FuelChain)
            {
                stock[fuel] = Math.Max(0, stock[fuel] - plans[i].Fuel);
                ratio[i] = 1;
            }
        var rest = Enumerable.Range(0, plans.Count).Where(i => !plans[i].FuelChain).ToList();
        var given = Share(stock[fuel], rest.Select(i => plans[i].Fuel).ToList(), rest.Select(i => plans[i].Priority).ToList());
        for (int k = 0; k < rest.Count; k++)
        {
            ratio[rest[k]] = plans[rest[k]].Fuel > 0 ? given[k] / plans[rest[k]].Fuel : 1;
            stock[fuel] = Math.Max(0, stock[fuel] - given[k]);
        }
        return ratio;
    }

    /// <summary>
    /// Sets each facility's inputs aside. A good is shared among all that take it when the first of them comes up, which is
    /// after everything that makes it has run; what they make is added as they go. <paramref name="stock"/> is changed.
    /// </summary>
    /// <param name="before">A first try, to leave out of the sharing what a facility couldn't use.</param>
    static (float[][] Alloc, float[] Run) Supplied(float[] stock, List<FacilityPlan> plans, float[] ratio, (float[][] Alloc, float[] Run)? before)
    {
        int goods = stock.Length;
        var alloc = plans.Select(_ => new float[goods]).ToArray();
        var run = new float[plans.Count];
        var shared = new bool[goods];
        var made = new float[goods];
        for (int i = 0; i < plans.Count; i++)
        {
            for (int g = 0; g < goods; g++)
            {
                if (plans[i].Inputs[g] <= 0 || shared[g]) continue;
                shared[g] = true;
                var takers = Enumerable.Range(0, plans.Count).Where(k => plans[k].Inputs[g] > 0).ToList();
                var wanted = takers.Select(k => plans[k].Inputs[g] * (before == null ? ratio[k] : Cap(plans[k], before.Value.Alloc[k], ratio[k], g))).ToList();
                var given = Share(stock[g], wanted, takers.Select(k => plans[k].Priority).ToList());
                for (int k = 0; k < takers.Count; k++)
                {
                    alloc[takers[k]][g] = given[k];
                    stock[g] -= given[k];
                }
            }
            run[i] = Cap(plans[i], alloc[i], ratio[i], -1);
            // Its products are there for those further down the chain.
            for (int g = 0; g < goods; g++)
            {
                stock[g] += plans[i].Outputs[g] * run[i];
                made[g] += plans[i].Outputs[g] * run[i];
            }
        }
        // The products are taken out again: the caller adds them once it has counted what each facility used. Until then
        // the stock can be below zero, by what was set aside out of this turn's own products.
        for (int g = 0; g < goods; g++) stock[g] -= made[g];
        return (alloc, run);
    }

    /// <summary>The share of its work a facility can do with what it has of every input but one.</summary>
    static float Cap(in FacilityPlan plan, float[] alloc, float ratio, int but)
    {
        float cap = ratio;
        for (int g = 0; g < alloc.Length; g++)
            if (g != but && plan.Inputs[g] > 0) cap = Math.Min(cap, alloc[g] / plan.Inputs[g]);
        return cap;
    }

    void LoseOverflow()
    {
        for (int n = 0; n < State.Nations.Count; n++)
        {
            var lost = new float[Data.Game.Goods.Count];
            void Trim(float[] stock, float room)
            {
                for (int g = 0; g < stock.Length; g++)
                    if (stock[g] > room)
                    {
                        lost[g] += stock[g] - room;
                        stock[g] = room;
                    }
            }
            foreach (int place in StocksOf(n)) Trim(StockAt(n, place), Storage(n, place));
            for (int g = 0; g < lost.Length; g++)
                if (lost[g] >= 1 && Data.Nations[n].Def.Major) Report(ReportKind.Lost, n, good: g, amount: lost[g]);
        }
    }
}
