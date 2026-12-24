using Meridian.Sim.Cabinet;
using Meridian.Sim.Corporations;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Affairs;

public sealed partial class Ministry
{
    public SortedDictionary<int,double> Capacity {get;set;}=new();
    public double Factories {get;set;}
    public double Research {get;set;}
    public double Dividends {get;set;}
    public int Months {get;set;}
}

public sealed partial class Governance
{
    public void OnMonth(Simulation sim)
    {
        var s=sim.State;
        if(!sim.Content.Documents.ContainsKey("statecraft.json") || s.Market.Price.Length==0) return;
        var p=PolicyBook.For(sim);
        var w=s.Affairs;
        var t=Month(s);
        var cat=GoodsCatalog.For(sim.Content);
        var regions=s.Provinces.Where(x=>(x.Owner!=x.Controller || x.Unrecognized || x.Insurgent) && x.Owner>0 && x.Controller>0).ToLookup(x=>x.Controller);
        foreach(var site in w.Districts.ToArray())
        {
            var province=s.Province(site.Place);
            if(province.Flooded || !s.Nation(site.Owner).Exists && province.Owner==0 ||
                site.Completion>=t && (province.Controller!=site.Owner || !s.Nation(site.Owner).Exists))
            {
                w.Districts.Remove(site);
                CabinetSystem.Log(sim,site.Owner,"Projects","Work halted","Control of the site was lost.",site.Place);
            }
            else if(site.Completion<t && province.Owner!=site.Owner && province.Controller==province.Owner && province.Owner>0)
            {
                w.Districts.Remove(site);
                w.Districts.Add(site with {Owner=province.Owner});
            }
        }
        var sites=w.Districts.Where(x=>x.Completion<=t).ToLookup(x=>x.Owner);
        Accords.Settle(sim,t,p);
        foreach(var n in s.Nations.Where(n=>n.Exists))
        {
            int id=n.Id;
            var m=w.Get(id);
            m.Months++;
            var e=n.Economy;
            var pol=n.Politics;
            void Report(string title,string detail,int place=0)=>CabinetSystem.Log(sim,id,"Government",title,detail,place);
            void Trust(double change)=>pol.Legitimacy=Math.Clamp(pol.Legitimacy+change,0,100);
            if(m.Months>1 && (pol.Government!=m.LastGovernment || pol.Elections!=m.LastElection))
            {
                m.Minister=-1; m.CabinetUntil=0;
                Report("Cabinet reshuffle","A new term has begun. Appoint a minister. Existing national promises still stand.");
            }
            m.LastElection=pol.Elections; m.LastGovernment=pol.Government;
            if(m.CabinetUntil<=t) m.Minister=-1;
            if(m.LawUntil<=t) m.Statute="";
            if(m.Proposal is { } bill && bill.Due<=t)
            {
                double vote=Vote(n,m,p);
                bool pass=vote>=p.WhipTarget;
                if(pass){m.Statute=bill.Kind; m.LawUntil=t+p.Term;}
                else {m.Gridlock=t+p.LegislativeTime;Trust(-p.FailedVote);}
                Report(bill.Kind+" bill "+(pass?"passed":"defeated"),$"{vote:0.0} support of {p.WhipTarget:0} needed. "+(pass?"Active through "+CabinetSystem.DateOf(m.LawUntil):$"Legitimacy −{p.FailedVote}. Try again after {p.LegislativeTime} months."));
                m.Proposal=null;
            }
            if(m.Mandate is { } goal)
            {
                double progress=Score(s,n,m,goal.Kind);
                bool won=progress>=goal.Goal;
                if(won || goal.Due<=t)
                {
                    Trust(won?p.GoalReward:-p.GoalReward);
                    if(won) m.Wins++;
                    m.Mandate=null;
                    Report(won?"Promise kept":"Promise broken",GoalTitle(goal.Kind)+" • "+GoalValue(goal.Kind,progress)+" of "+GoalValue(goal.Kind,goal.Goal)+$". Legitimacy {(won?"+":"−")}{p.GoalReward}.");
                }
            }
            e.ProgramSpending=m.StockInvoice+(m.Statute==""?0:e.Gdp*p.Installment);
            m.StockInvoice=0;
            e.Audit=m.Statute=="integrity"?p.CorruptionPenalty:0;
            if(m.Statute=="charter"){Trust(p.ApprovalCost/12);n.Diplomacy.Influence=Math.Min(DiplomacyParams.For(sim.Content).InfluenceMax,n.Diplomacy.Influence+p.Trust/12);}
            m.Jobs=0;m.Dividends=0;m.Factories=0;m.Capacity.Clear();
            m.Research=(m.Minister==2?p.CabinetBonus:0)+(m.Statute=="research"?p.CabinetBonus:0);
            foreach(var x in sites[id])
            {
                var site=s.Province(x.Place);
                if(site.Controller!=id) continue;
                if(x.Completion==t)
                {
                    Report("Project complete",Quote(sim,id,x.Kind,x.Place)!.Title+" • "+sim.Map.Province(x.Place).Name,x.Place);
                    switch(x.Kind)
                    {
                        case "port":case "rail":site.Infrastructure+=p.Development;break;
                        case "hospital":site.HumanCapital+=p.Development;Trust(p.ApprovalCost);break;
                        case "rebuild":site.BombDamage=Math.Max(0,site.BombDamage-p.ReleaseShare);
                            site.WarDamage=Math.Max(0,site.WarDamage-p.ReleaseShare);w.Districts.Remove(x);continue;
                        case "constabulary":case "academy":break;
                        default:site.Industry+=p.Development;break;
                    }
                    e.Workforce.Unemployment=Math.Max(0,e.Workforce.Unemployment-p.PlantWorkers/Math.Max(1,e.Working));
                }
                double staff=Math.Clamp(site.Working/Math.Max(1,p.PlantWorkers),0,1);
                m.Jobs+=Math.Min(Math.Max(0,e.Working-m.Jobs),staff*p.PlantWorkers);
                if(x.Kind=="academy") m.Research+=p.LabGain*staff;
                if(x.Kind=="arsenal") m.Factories+=staff;
                if(x.Kind=="constabulary") site.Separatism=Math.Max(0,site.Separatism-p.Coercion);
                if(x.Kind is "food" or "steel" or "semiconductors")
                {
                    int good=cat.IndexOf(x.Kind);
                    m.Capacity[good]=m.Capacity.GetValueOrDefault(good)+p.PlantExpansion*staff;
                }
                if(x.Firm>0 && Corp.Get(s,x.Firm) is { } firm && !Corp.Banned(s,id,x.Firm))
                {
                    // State availability payments are a recurring fiscal cost to the owner.
                    double payment=x.Investment*p.Ownership*staff/12;
                    firm.Wealth+=payment;
                    m.Dividends+=payment;
                    e.ProgramSpending+=payment;
                }
            }
            foreach(var site in regions[id])
            {
                if(m.Reconstruction>0)
                {
                    e.ProgramSpending+=e.Gdp*p.Installment/Math.Max(1,regions[id].Count());
                    site.WarDamage=Math.Max(0,site.WarDamage-p.Relief);
                    site.BombDamage=Math.Max(0,site.BombDamage-p.Relief);
                    site.Separatism=Math.Max(0,site.Separatism-p.Coercion);
                }
                else if(m.Reconstruction<0)
                {
                    site.Separatism=Math.Min(100,site.Separatism+p.Coercion);
                    site.WarDamage=Math.Min(1,site.WarDamage+p.Relief/12);
                    site.RebellionMonths=Math.Max(0,site.RebellionMonths-1);
                }
            }
            e.ResearchBonus=m.Research;
            m.Wages=m.Jobs*e.Gdp/Math.Max(1,e.Working)/12;
            double basket=0;
            foreach(var good in cat.Goods)
                if(good.Id is "oil" or "food" or "gas") basket+=s.Market.Price[good.Index]/Math.Max(double.Epsilon,good.BasePrice);
            double shock=m.LastBasket>0?Math.Clamp(basket/m.LastBasket-1,-1,1):0;
            m.LastBasket=basket;
            double pressure=p.NormalInflation+shock-m.Rate*p.RateStep;
            m.Inflation=m.Months==1?p.NormalInflation:m.Inflation+(pressure-m.Inflation)*p.StressPass;
            // The existing sovereign rating already prices ordinary debt. Add only excess debt risk.
            m.Currency=1/(1+Math.Max(-p.ReleaseShare,m.Inflation-p.NormalInflation+Math.Max(0,e.DebtRatio-1)*p.RateStep));
            e.RateShift=m.Rate*p.RateStep+Math.Max(0,1-m.Currency-p.RateStep)*p.StressPass-(m.Minister==0?p.RateStep:0);
            if(Meridian.Sim.Finance.FinanceSystem.Get(sim,id) is {} fin)
            {
                // The finance system owns inflation, the currency and the policy-rate pass-through (Alpha 6.6).
                m.Inflation=fin.Inflation;m.Currency=fin.Currency;
                e.RateShift=fin.FloatingShift-(m.Minister==0?p.RateStep:0);
            }
            e.OutputDrag=(m.Mobilized>t?p.PolicyDrag:0)+(m.Tax==1?p.PolicyDrag:0);
            e.PolicyRevenue=m.Tax switch{1=>(e.Manufacturing+e.Services)*p.PolicyDrag/12,-1=>e.Gdp*p.PolicyDrag*p.ReleaseShare/12,_=>0};
            if(m.Tax<0 || m.Statute=="welfare")
                foreach(var group in pol.Factions) group.Satisfaction=Math.Min(100,group.Satisfaction+p.ApprovalCost/12);
            if(m.Principal>0)
            {
                m.Principal=Math.Min(m.Principal,e.Debt);
                if(t>=m.Maturity)
                {
                    double paid=Math.Min(m.Principal,Math.Max(0,e.Treasury));
                    Meridian.Sim.Finance.Ledger.Debt(e, "Bond redemption", -paid);Meridian.Sim.Finance.Ledger.Post(e, "Bond redemption", -(paid));
                    double refinanced=m.Principal-paid;
                    if(e.Debt>0) e.InterestRate+=refinanced*p.BondSpread/e.Debt;
                    Report("Bond maturity",$"Repaid ${paid:N3}bn. Rolled ${refinanced:N3}bn into general debt.");
                    m.Principal=0;
                }
            }
            if(m.Months>1) m.CashFlow=e.Treasury-m.LastTreasury;
            m.LastTreasury=e.Treasury;
            Equipment(sim,n,m,p);
            if(!s.IsHuman(id) && m.Months>1) GovernAi(sim,n,m,p,t);
        }
        w.Revision++;
    }

    private static void GovernAi(Simulation sim,NationState n,Ministry m,PolicyBook p,int t)
    {
        bool war=MilitaryModel.AtWar(sim.State,n.Id);
        var dip=DiplomacyParams.For(sim.Content);
        double reserve=dip.AiInfluenceReserve;
        if(DiplomacyModel.TreatyCount(sim.State,"alliance",n.Id)<dip.AiAlliancesMax &&
            DiplomacyModel.MilitaryRivalsOf(sim.State,n).Any())
            reserve+=dip.CostAlliance;
        bool Act(string key,int site=0,int firm=0)
        {
            var cmd=new Enact{Nation=n.Id,Key=key,Province=site,Firm=firm};
            var quote=Quote(sim,n.Id,key,site,firm);
            if(quote==null || quote.Reason!=null || quote.Influence>0 && n.Diplomacy.Influence<reserve+quote.Influence)return false;
            cmd.Apply(sim);return true;
        }
        if(m.Proposal is {Lobbied:false} b && b.Due==t+1 && Vote(n,m,p)<p.WhipTarget && Vote(n,m,p)+p.VoteBonus>=p.WhipTarget)Act("lobby");
        if(!m.StockOrder && sim.State.Affairs.Reserves.ContainsKey(n.Id) && n.Economy.Treasury>n.Economy.Gdp*p.TreasuryBuffer)
            Act("refill");
        if((t+n.Id)%p.Term!=0)return;
        var e=n.Economy;
        bool cash=e.Treasury>e.Gdp*(p.TreasuryBuffer+p.PlantCost) && e.DefaultMonthsLeft==0;
        if(m.Mandate==null)Act(war?"stability":e.DebtRatio>1?"debt":n.Id%2==0?"science":"growth");
        if(m.Minister<0) Act(war?"Defence":e.DebtRatio>1?"Treasury":"Science");
        if(cash && Vote(n,m,p)>=p.WhipTarget)Act(war?"procurement":Bills[(t/p.Term+n.Id)%Bills.Length]);
        if(war && cash && n.Military.Manpower<p.ReserveCall*n.Military.ManpowerMax) Act("mobilize");
        if(war && m.Reconstruction==0)Act(cash?"relief":"security");
        if(m.Inflation>p.NormalInflation+p.RateStep)Act("tighten");
        else if(m.Rate!=0)Act("neutral");
        if(e.Balance<0 && m.Tax==0)Act(e.DebtRatio>1?"corporate":"progressive");
        if(!cash && war && e.DefaultMonthsLeft==0 && e.DebtRatio<1 && e.Treasury<e.Gdp*p.PlantCost)Act("bonds");
        if(!cash || n.Capital<1)return;
        // Try a single affordable offer to an established trading partner.
        if(!war && n.Diplomacy.Influence>=reserve+DiplomacyActions.Cost(dip,"research"))
        {
            foreach(var other in TradeActions.Partners(sim.State.Market,n.Id).OrderBy(x=>x))
            {
                if(!DiplomacyActions.Valid(sim.State,other) || DiplomacyModel.Opinion(sim,n.Id,other)<p.AccordScore)continue;
                string support=sim.State.Nation(other).Economy.DefaultMonthsLeft>0?"grant":"none";
                var deal=new Negotiate{Nation=n.Id,Other=other,Kind="research",Support=support};
                if(deal.Validate(sim)!=null)continue;
                deal.Apply(sim);
                break;
            }
        }
        string project=war?"arsenal":WorksTypes[(t/p.Term+n.Id)%(WorksTypes.Length-2)];
        var partner=sim.State.Corporations.Corporations.FirstOrDefault(c=>c.Home==n.Id);
        // An ambition for food or science builds its own works, in the most populous province that lacks them.
        int place=n.Capital;
        string? wanted=war?null:Ideas.Ambitions.AiGoal(sim,n) switch{"food"=>"food","science"=>"academy",_=>null};
        if(wanted!=null)
        {
            var free=sim.State.Provinces.Where(x=>x.Owner==n.Id && x.Controller==n.Id && Quote(sim,n.Id,wanted,x.Id)?.Reason==null)
                .OrderByDescending(x=>x.Working).ThenBy(x=>x.Id).FirstOrDefault();
            if(free!=null){project=wanted;place=free.Id;}
        }
        if(partner==null || !Act(project,place,partner.Id))Act(project,place);
    }
}
