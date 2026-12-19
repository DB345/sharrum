using Meridian.Sim.Commands;
using Meridian.Sim.Corporations;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Cabinet;

public sealed class Project
{
    public int Sponsor { get; set; }
    public int Host { get; set; }
    public int Province { get; set; }
    public int Good { get; set; }
    public int Firm { get; set; }
    public int Mode { get; set; }
    public int Until { get; set; }
    public double Share { get; set; }
    public double Supply { get; set; }
    public double Dividend { get; set; }
    public double Shipped { get; set; }
    public double Paid { get; set; }
}

public record Site(int Host, int Province, int Good, int Firm, string Country, string Place, string Resource,
    string Company, double Output, double Bid, double Earnings, double Score, double Best);
public record Portfolio(string Place, string Company, string Mode, double Paid, double Earned, double Shipped, string Ends);
public record Offer(int Id, int Sponsor, Site Site, int Mode, int Due);
public record Terms(string Name, double Cash, double Influence, double Profit, double Priority, double Opinion, double Boost);

[CommandType("cabinet.invest")]
public sealed class BackBid : IPlayerCommand
{
    public int Nation { get; set; }
    public int Host { get; set; }
    public int Province { get; set; }
    public int Good { get; set; }
    public int Firm { get; set; }
    public int Mode { get; set; }
    public double Limit { get; set; }
    public string? Validate(Simulation sim) => Ventures.Check(sim,this,out _);
    public void Apply(Simulation sim) => Ventures.Submit(sim,this);
}

[CommandType("cabinet.bidReply")]
public sealed class BidReply : IPlayerCommand
{
    public int Nation { get; set; }
    public int Id { get; set; }
    public bool Accept { get; set; }
    public string? Validate(Simulation sim)
    {
        var offer = sim.State.Cabinet.Offers.Find(x=>x.Id==Id && x.Site.Host==Nation);
        if (offer==null) return "Offer expired.";
        return Accept ? Ventures.Check(sim,Ventures.Order(offer.Sponsor,offer.Site,offer.Mode),out _,Id) : null;
    }
    public void Apply(Simulation sim)
    {
        var s=sim.State;
        var o=s.Cabinet.Offers.Single(x=>x.Id==Id);
        s.Cabinet.Offers.Remove(o);
        if (Accept) Ventures.Submit(sim,Ventures.Order(o.Sponsor,o.Site,o.Mode),true);
        else CabinetSystem.Log(sim,o.Sponsor,"Industry","Bid declined",o.Site.Country + " declined the project in " + o.Site.Place);
        s.EconomyRevision++;
    }
}

/// <summary>Governments sponsor eligible firms. Hosts still control concessions. Priority is served out of actual surpluses in TradeModel.</summary>
public static class Ventures
{
    public static Terms[] Plans(Rules r) =>
    [
        new("Guarantee",r.GuaranteeCost,0,r.Margin,r.Preferred,0,r.ScoreBoost),
        new("Joint venture",r.PartnerCost,0,r.PartnerShare,r.PartnerSupply,r.JointOpinion,1+r.PartnerCost),
        new("Apply pressure",0,r.PressureCost,0,r.PartnerSupply,r.PressureOpinion,1+r.GuaranteeCost)
    ];

    public static BackBid Order(int sponsor, Site site,int mode) => new()
    {
        Nation=sponsor, Host=site.Host, Province=site.Province, Good=site.Good, Firm=site.Firm, Mode=mode, Limit=site.Bid
    };

    private static bool Eligible(Simulation sim,int sponsor,CorporationState c)
    {
        var s=sim.State;
        return (c.Home==sponsor || Corp.Relation(CorporationParams.For(sim.Content),c,sponsor)>Rules.For(sim).MinRelation)
            && !Corp.Banned(s,sponsor,c.Id);
    }

    private static IEnumerable<Site> At(Simulation sim,int sponsor,int host,int province,int good,double capacity)
    {
        var s=sim.State;
        if (host==sponsor || !Corp.Alive(s,host) || MilitaryModel.AtWar(s,sponsor,host) || capacity<=0) yield break;
        var bids=Corp.Bids(sim,host,good,capacity);
        foreach (var b in bids)
        {
            var c=Corp.Get(s,b.Corp)!;
            if (!Eligible(sim,sponsor,c)) continue;
            yield return new(host,province,good,c.Id,s.Nation(host).Name,sim.Map.Province(province).Name,
                GoodsCatalog.For(sim.Content).Goods[good].Name,c.Name,capacity,b.Amount,
                Corp.ConcessionIncome(CorporationParams.For(sim.Content),s,good,capacity),b.Score,bids[0].Score);
        }
    }

    public static IEnumerable<Site> Sites(Simulation sim,int sponsor)
    {
        var s=sim.State;
        var closed=s.Corporations.Concessions.Select(k=>(k.Province,k.Good)).Concat(
            s.Cabinet.Offers.Select(o=>(o.Site.Province,o.Site.Good))).ToHashSet();
        var sectors=CorporationCatalog.For(sim.Content).Sectors;
        var interests=s.Corporations.Corporations.Where(c=>Eligible(sim,sponsor,c)).SelectMany(c=>sectors[c.Sector].Goods).ToHashSet();
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner<=0 || pr.Owner==sponsor || pr.Owner!=pr.Controller || pr.Flooded) continue;
            foreach (var d in pr.Deposits)
                if (interests.Contains(d.Good) && !closed.Contains((pr.Id,d.Good)))
                    foreach (var option in At(sim,sponsor,pr.Owner,pr.Id,d.Good,d.Capacity)) yield return option;
        }
    }

    public static string? Check(Simulation sim,BackBid b,out Site? site,int ignore=0)
    {
        site=null;
        var s=sim.State;
        if (!Corp.Alive(s,b.Nation) || b.Province<=0 || b.Province>s.Provinces.Count || !double.IsFinite(b.Limit)) return "Invalid bid.";
        var p=s.Province(b.Province);
        if (b.Host!=p.Owner || p.Controller!=b.Host || p.Flooded || b.Mode is <0 or >2) return "Site unavailable.";
        var r=Rules.For(sim);
        if (s.Cabinet.Projects.Count(k=>k.Sponsor==b.Nation)+s.Cabinet.Offers.Count(k=>k.Sponsor==b.Nation && k.Id!=ignore)>=r.MaxProjects) return "Portfolio full.";
        if (s.Corporations.Concessions.Any(k=>k.Province==b.Province && k.Good==b.Good) ||
            s.Cabinet.Offers.Any(k=>k.Id!=ignore && k.Site.Province==b.Province && k.Site.Good==b.Good)) return "Site taken.";
        var d=p.Deposits.FirstOrDefault(x=>x.Good==b.Good);
        if (d==null) return "No such deposit.";
        site=At(sim,b.Nation,b.Host,b.Province,b.Good,d.Capacity).FirstOrDefault(x=>x.Firm==b.Firm);
        if (site==null || site.Bid>b.Limit+1e-9) return "Bid changed. Review the current quote.";
        var t=Plans(r)[b.Mode];
        if (s.Nation(b.Nation).Diplomacy.Influence<t.Influence) return "Insufficient influence.";
        if (t.Cash>0 && s.Nation(b.Nation).Economy.Treasury<t.Cash*site.Bid) return "Insufficient treasury.";
        return null;
    }

    public static void Submit(Simulation sim,BackBid b,bool approved=false)
    {
        if (Check(sim,b,out var site)!=null || site==null) return;
        var s=sim.State;
        var r=Rules.For(sim);
        var t=Plans(r)[b.Mode];
        int m=CabinetSystem.Month(s);
        if (s.IsHuman(b.Host) && !approved)
        {
            s.Cabinet.Offers.Add(new(s.Cabinet.NextOffer++,b.Nation,site,b.Mode,m+r.Deadline));
            CabinetSystem.Log(sim,b.Host,"Industry","Foreign investment offer",site.Company+" seeks rights in "+site.Place+". Review in Investments.");
            CabinetSystem.Log(sim,b.Nation,"Industry","Awaiting host approval",site.Place+" · No funds committed yet.");
            s.EconomyRevision++;
            return;
        }
        var sponsor=s.Nation(b.Nation);
        sponsor.Diplomacy.Influence-=t.Influence;
        bool won=approved || (site.Score*t.Boost>=site.Best && DiplomacyModel.Opinion(sim,b.Host,b.Nation)>-r.Stress);
        if (t.Opinion<0 || won && t.Opinion>0)
            DiplomacyActions.AddModifier(s,b.Host,b.Nation,"foreign_investment",t.Opinion,r.OpinionDecay);
        if (won)
        {
            double paid=t.Cash*site.Bid;
            Meridian.Sim.Finance.Ledger.Post(sponsor.Economy, "Sponsored resource projects", -(paid));
            Meridian.Sim.Finance.Ledger.Post(s.Nation(b.Host).Economy, "Sponsored resource projects", (paid));
            Corp.Award(sim,b.Host,b.Province,b.Good,b.Firm);
            var d=s.Province(b.Province).Deposits.First(x=>x.Good==b.Good);
            var max=GoodsCatalog.For(sim.Content).Deposit(b.Province,b.Good)?.Potential ?? 0;
            d.Capacity+=Math.Max(0,Math.Min(max-d.Capacity,d.Capacity*t.Cash));
            s.Cabinet.Projects.Add(new(){Sponsor=b.Nation,Host=b.Host,Firm=b.Firm,Province=b.Province,Good=b.Good,Mode=b.Mode,
                Until=m+12*r.ProjectYears,Share=t.Profit,Supply=t.Priority,Paid=paid});
            CabinetSystem.Log(sim,b.Host,"Industry","Concession awarded",$"{site.Company} · {site.Place} · +{paid+site.Bid:N3} bn");
        }
        CabinetSystem.Log(sim,b.Nation,"Industry",won?"Bid secured":"Bid rejected",site.Company+" · "+site.Place+" · "+site.Resource+
            (won?$" · {t.Name} until {CabinetSystem.DateOf(m+12*r.ProjectYears)}.":". No cash paid. Diplomatic costs still apply."),site.Province);
        DiplomacyModel.Touch(s);
        s.EconomyRevision++;
    }

    public static bool Active(GameState s,Project k) => k.Until>CabinetSystem.Month(s) && Corp.Alive(s,k.Sponsor)
        && s.Province(k.Province).Owner==k.Host && Corp.Get(s,k.Firm)!=null &&
        s.Corporations.Concessions.Any(c=>c.Corp==k.Firm && c.Province==k.Province && c.Good==k.Good && c.Nation==k.Host);

    public static void Monthly(Simulation sim,Rules r)
    {
        var s=sim.State;
        int m=CabinetSystem.Month(s);
        foreach (var k in s.Cabinet.Projects.Where(k=>!Active(s,k)).ToArray())
        {
            CabinetSystem.Log(sim,k.Sponsor,"Industry","Project closed",sim.Map.Province(k.Province).Name+" · Contract expired or ownership changed.");
            s.Cabinet.Projects.Remove(k);
        }
        foreach (var o in s.Cabinet.Offers.Where(o=>o.Due<=m || !Corp.Alive(s,o.Sponsor) || !Corp.Alive(s,o.Site.Host)
            || s.Province(o.Site.Province).Owner!=o.Site.Host || s.Corporations.Concessions.Any(k=>k.Province==o.Site.Province && k.Good==o.Site.Good)).ToArray())
        {
            s.Cabinet.Offers.Remove(o);
            CabinetSystem.Log(sim,o.Sponsor,"Industry","Bid closed",o.Site.Place+" · No funds transferred.");
        }
        // One rotating AI sponsor per month. Avoid making a human government's decision for it.
        if (s.Nations.Count==0) return;
        var sponsor=s.Nations[m%s.Nations.Count];
        if (!sponsor.Exists || s.IsHuman(sponsor.Id) || sponsor.Economy.Treasury<=0 ||
            !s.Corporations.Corporations.Any(c=>c.Home==sponsor.Id)) return;
        var pick=Sites(sim,sponsor.Id).Where(x=>!s.IsHuman(x.Host) && x.Score*(1+r.PartnerCost)>=x.Best)
            .OrderByDescending(x=>TradeActions.Need(sponsor.Trade,x.Good)).ThenByDescending(x=>x.Earnings).FirstOrDefault();
        if (pick!=null) Submit(sim,Order(sponsor.Id,pick,1));
    }
}
