using Meridian.Sim.Cabinet;
using Meridian.Sim.Commands;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Affairs;

public sealed partial class Statecraft
{
    public List<Package> Offers {get;set;}=new();
    public List<Package> Deals {get;set;}=new();
}

public sealed record Package(int From,int To,string Kind,string Support,int End,double Amount,double Fees,double Score);
public sealed record Terms(Package Package,string? Problem,bool Human);

[CommandType("statecraft.negotiate")]
public sealed class Negotiate : IPlayerCommand
{
    public int Nation {get;set;}
    public int Other {get;set;}
    public string Kind {get;set;}="trade";
    public string Support {get;set;}="none";
    public string Action {get;set;}="offer";
    public string? Validate(Simulation sim)
    {
        var s=sim.State;
        if(!DiplomacyActions.Valid(s,Nation)||!DiplomacyActions.Valid(s,Other)||Other==Nation)return "Choose another country.";
        if(Action=="offer")return Accords.Quote(sim,Nation,Other,Kind,Support).Problem;
        var pending=s.Affairs.Offers.FirstOrDefault(x=>x.To==Nation && x.From==Other);
        if(pending==null || Action is not ("accept" or "decline"))return "No such offer.";
        return Action=="accept"?Accords.Quote(sim,Other,Nation,pending.Kind,pending.Support,pending).Problem:null;
    }
    public void Apply(Simulation sim)
    {
        var s=sim.State;
        var w=s.Affairs;
        var p=PolicyBook.For(sim);
        w.Revision++;
        if(Action!="offer")
        {
            var pending=w.Offers.First(x=>x.To==Nation && x.From==Other);
            w.Offers.Remove(pending);
            if(Action=="accept")Accords.Sign(sim,pending);
            else CabinetSystem.Log(sim,Other,"Diplomacy","Offer declined",s.Nation(Nation).Name+" rejected our terms.");
            return;
        }
        var quote=Accords.Quote(sim,Nation,Other,Kind,Support);
        if(!quote.Human) Accords.Sign(sim,quote.Package);
        else
        {
            w.Offers.Add(quote.Package);
            CabinetSystem.Log(sim,Other,"Diplomacy","New proposal from "+s.Nation(Nation).Name,"Review the "+Kind+" package under World • Talks within "+p.ResponseMonths+" months.");
        }
    }
}

public static class Accords
{
    public static readonly string[] Treaties=["trade","research","non_aggression","guarantee","access"];
    public static readonly string[] Support=["none","grant","loan"];
    public static Terms Quote(Simulation sim,int from,int to,string kind,string support,Package? pending=null)
    {
        var s=sim.State;var p=PolicyBook.For(sim);var n=s.Nation(from);
        var terms=s.Affairs;
        int t=Governance.Month(s);
        double amount=pending?.Amount??(n.Economy.Gdp*(support=="grant"?p.Aid:support=="loan"?p.Loan:0));
        double cost=kind=="trade"?p.DealCost:DiplomacyActions.Cost(DiplomacyParams.For(sim.Content),kind);
        double score=DiplomacyModel.Opinion(sim,to,from)+(support=="grant"?p.AccordScore:support=="loan"?p.CreditScore:0);
        bool human=s.IsHuman(to);
        var package=new Package(from,to,kind,support,t+p.ResponseMonths,amount,cost,score);
        Terms Result(string? error)=>new(package,error,human);
        bool Pair(Package x)=>(x.From==from && x.To==to)||(x.From==to && x.To==from);
        if(!Treaties.Contains(kind)||!Support.Contains(support))return Result("Unknown terms.");
        if(MilitaryModel.AtWar(s,from,to)||TradeActions.AreRivals(s,from,to))return Result("Hostile powers cannot sign.");
        if(pending==null && terms.Offers.Any(Pair))return Result("Proposal pending.");
        if(terms.Deals.Any(Pair))return Result("Current package still active.");
        if(n.Economy.Treasury<amount)return Result("Insufficient cash.");
        if(n.Diplomacy.Influence<cost)return Result("Insufficient influence.");
        if(kind=="trade")
        {
            if(TradeActions.HasAgreement(s.Market,from,to))return Result("Already trading under an agreement.");
            foreach(int id in new[]{from,to})
                if(TradeActions.AgreementCount(s.Market,id)>=TradeActions.MaxAgreements(TradeParams.For(sim.Content),s.Nation(id).Economy))
                    return Result(s.Nation(id).Name+" has no free trade slots.");
        }
        else if(DiplomacyActions.TreatyProblem(sim,kind,from,to) is string issue)return Result(issue);
        if(kind=="research" && DiplomacyModel.TreatyCount(s,kind,to)>=DiplomacyParams.For(sim.Content).ResearchMaxAgreements)return Result("Partner research slots full.");
        if(!human && score<p.AccordScore)return Result("Partner wants better terms.");
        return Result(null);
    }

    internal static void Sign(Simulation sim,Package q)
    {
        var s=sim.State;var p=PolicyBook.For(sim);
        var n=s.Nation(q.From);var other=s.Nation(q.To);
        if(q.Kind=="trade"){TradeActions.Sign(s,q.From,q.To);n.Diplomacy.Influence-=q.Fees;}
        else DiplomacyActions.Sign(sim,q.Kind,q.From,q.To);
        Meridian.Sim.Finance.Ledger.Post(n.Economy, "Diplomatic packages", -(q.Amount));
        Meridian.Sim.Finance.Ledger.Post(other.Economy, "Diplomatic packages", (q.Amount));
        s.Affairs.Deals.Add(q with {End=Governance.Month(s)+p.AccordMonths});
        DiplomacyActions.AddModifier(s,q.To,q.From,"bilateral_package",p.Trust,p.Decay);
        foreach(int id in new[]{q.From,q.To})
        {
            s.Affairs.Get(id).Deals++;
            CabinetSystem.Log(sim,id,"Diplomacy","Agreement signed",n.Name+" and "+other.Name+" • "+q.Kind+" • "+q.Support+$" ${q.Amount:N3}bn.");
        }
        s.EconomyRevision++;DiplomacyModel.Touch(s);
    }

    internal static void Settle(Simulation sim,int t,PolicyBook p)
    {
        var s=sim.State;
        bool Valid(Package q)=>DiplomacyActions.Valid(s,q.From)&&DiplomacyActions.Valid(s,q.To);
        s.Affairs.Offers.RemoveAll(x=>x.End<=t||!Valid(x)||MilitaryModel.AtWar(s,x.From,x.To));
        foreach(var q in s.Affairs.Deals.ToArray())
        {
            if(q.End>t && Valid(q))continue;
            s.Affairs.Deals.Remove(q);
            if(q.Support!="loan" || !Valid(q))continue;
            var debtor=s.Nation(q.To);
            var due=q.Amount*(1+p.BondSpread);
            double payment=Math.Min(due,Math.Max(0,debtor.Economy.Treasury));
            Meridian.Sim.Finance.Ledger.Post(debtor.Economy, "Package instalments", -(payment));
            Meridian.Sim.Finance.Ledger.Post(s.Nation(q.From).Economy, "Package instalments", (payment));
            if(payment<due)DiplomacyActions.AddModifier(s,q.From,q.To,"arrears",-p.Breach,p.Decay);
            foreach(int id in new[]{q.From,q.To})CabinetSystem.Log(sim,id,"Diplomacy",payment<due?"Loan shortfall":"Loan repaid",$"{debtor.Name} paid ${payment:N3}bn of ${due:N3}bn due.");
            DiplomacyModel.Touch(s);
        }
    }
}
