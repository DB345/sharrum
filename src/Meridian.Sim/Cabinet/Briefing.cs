using Meridian.Sim.Core;
using Meridian.Sim.Corporations;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Technology;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Cabinet;

public record Section(string Name,string Line,string Detail);
public record Response(string Label,string Effects,string? Blocked);
public record DecisionCard(int Id,string Title,string Story,string Due,Response[] Responses);
public record Briefing(int Day,Section[] Report,DecisionCard? Pending,Dispatch[] News,bool Hold,Site[] Sites,
    Terms[] Plans,Portfolio[] Portfolio,Offer[] Incoming,int Years,int Limit)
{
    public static Briefing? Build(Simulation sim,int id,Site[]? cached)
    {
        var s=sim.State;
        if (!Corp.Alive(s,id) || !sim.Content.Documents.ContainsKey("cabinet.json")) return null;
        var d=s.Cabinet.Offices.GetValueOrDefault(id) ?? new Office();
        var r=Rules.For(sim);
        var n=s.Nation(id);
        DecisionCard? card=null;
        if (d.Pending is {} c)
        {
            var e=r.Events[c.Index];
            card=new(c.Id,e.Title,e.Story,CabinetSystem.DateOf(c.Due),e.Options.Select(o=>
            {
                var p=r.Policies[o.Policy];
                return new Response(o.Label,CabinetSystem.Effects(n,p,CabinetSystem.Month(s),r),CabinetSystem.Block(n,p));
            }).ToArray());
        }
        var plans=Ventures.Plans(r);
        var portfolio=s.Cabinet.Projects.Where(k=>k.Sponsor==id).Select(k=>new Portfolio(
            $"{sim.Map.Province(k.Province).Name} · {s.Nation(k.Host).Name} · {GoodsCatalog.For(sim.Content).Goods[k.Good].Name}",
            Corp.Get(s,k.Firm)?.Name ?? "Closed",plans[k.Mode].Name,k.Paid,k.Dividend,k.Shipped,CabinetSystem.DateOf(k.Until))).ToArray();
        return new(d.ReportDay,d.Report.ToArray(),card,d.News.ToArray(),d.HoldReady,
            cached ?? Ventures.Sites(sim,id).OrderBy(x=>x.Country,StringComparer.Ordinal).ThenByDescending(x=>x.Earnings).ToArray(),
            plans,portfolio,s.Cabinet.Offers.Where(x=>x.Site.Host==id || x.Sponsor==id).ToArray(),r.ProjectYears,r.MaxProjects);
    }
}

public record Figures(double Revenue,double Expenses,double Net,double Debt,double Gdp,double Treasury,
    double Losses,double LastLoss,int Training,double Funding,int Wars,int Battles,double Influence,int Allies,
    int Shortages,int Projects,double Approval,double Legitimacy,int Demands,double Research,int Known,double Progress,
    int[] Relations,int[] Enemies,int[] Learned)
{
    public static Figures Read(Simulation sim,NationState n)
    {
        var s=sim.State;
        int id=n.Id;
        var e=n.Economy;
        var m=n.Military;
        var prev=s.Cabinet.Offices.GetValueOrDefault(id)?.Previous;
        var opponents=s.Nations.Where(x=>x.Exists && MilitaryModel.AtWar(s,id,x.Id)).Select(x=>x.Id).ToArray();
        return new(e.Revenue,e.Expenses,e.Balance,e.Debt,e.Gdp,e.Treasury,m.LossesTotal,m.LossesTotal-(prev?.Losses ?? m.LossesTotal),
            m.Training.Count,Math.Min(m.Funding,Math.Min(m.NavyFunding,m.AirFunding)),MilitaryModel.WarsOf(s,id).Count,
            s.Military.Battles.Count(b=>b.Attackers.Concat(b.Defenders).Any(a=>MilitaryModel.Army(s,a)?.Owner==id)),
            n.Diplomacy.Influence,s.Nations.Count(x=>x.Exists && x.Id!=id && DiplomacyModel.Allied(s,id,x.Id)),
            n.Trade.Shortage.Count(x=>x>=Rules.For(sim).Shortage),s.Cabinet.Projects.Count(k=>k.Sponsor==id),
            n.Politics.Approval,n.Politics.Legitimacy,n.Politics.Factions.Count(x=>x.Demand>=0),
            n.Tech.ResearchPoints,n.Tech.Known.Count(x=>x),n.Tech.Progress.Sum(),
            s.Nations.Select(x=>x.Id==id || !x.Exists ? 0 : (int)Math.Round(DiplomacyModel.Opinion(sim,x.Id,id))).ToArray(),
            opponents,Enumerable.Range(0,n.Tech.Known.Length).Where(i=>n.Tech.Known[i]).ToArray());
    }

    public Section[] Compare(Figures b,Simulation sim,NationState n)
    {
        var s=sim.State;
        string D(double now,double was,string unit="") => $"{now:N2}{unit} ({now-was:+0.##;-0.##;0})";
        string I(int now,int was) => $"{now} ({now-was:+0;-0;0})";
        var shift=Enumerable.Range(0,Math.Min(Relations.Length,b.Relations.Length)).Where(i=>Relations[i]!=b.Relations[i])
            .OrderByDescending(i=>Math.Abs(Relations[i]-b.Relations[i])).Take(2).Select(i=>$"{s.Nation(i+1).Name} {Relations[i]-b.Relations[i]:+0;-0;0}");
        var shortages=GoodsCatalog.For(sim.Content).Goods.Where(g=>n.Trade.Shortage[g.Index]>=Rules.For(sim).Shortage)
            .OrderByDescending(g=>n.Trade.Shortage[g.Index]).Take(3).Select(g=>g.Name);
        var tech=Learned.Except(b.Learned).Select(i=>TechCatalog.For(sim.Content).Techs[i].Name);
        var threats=Enemies.Select(i=>s.Nation(i).Name);
        return [
            new("Economy",$"Revenue {D(Revenue,b.Revenue)}   ·   Spending {D(Expenses,b.Expenses)}   ·   Net {D(Net,b.Net)}",
                $"GDP {D(Gdp,b.Gdp)}   ·   Growth {(b.Gdp>0 ? Gdp/b.Gdp-1 : 0):+0.00%;-0.00%;0%}   ·   Debt {D(Debt,b.Debt)}   ·   Cash {D(Treasury,b.Treasury)}"),
            new("Military",$"Personnel lost {I((int)LastLoss,(int)b.LastLoss)}   ·   In training {I(Training,b.Training)}   ·   Battles {I(Battles,b.Battles)}",
                $"Lowest service funding {D(Funding*100,b.Funding*100,"%")}   ·   Wars {I(Wars,b.Wars)}   ·   {string.Join(", ",threats.DefaultIfEmpty("At peace"))}"),
            new("Diplomacy",$"Allies {I(Allies,b.Allies)}   ·   Influence {D(Influence,b.Influence)}",
                "Largest opinion shifts   "+string.Join("   ·   ",shift.DefaultIfEmpty("None"))),
            new("Industry",$"Foreign investments {I(Projects,b.Projects)}   ·   Material shortages {I(Shortages,b.Shortages)}",
                "Priority shortages   "+string.Join(", ",shortages.DefaultIfEmpty("None"))),
            new("Politics",$"Approval {D(Approval,b.Approval,"%")}   ·   Legitimacy {D(Legitimacy,b.Legitimacy)}   ·   Demands {I(Demands,b.Demands)}",
                "Next deadline   "+n.Politics.Factions.Where(x=>x.Demand>=0).OrderBy(x=>x.DemandDeadline).Select(x=>GameDate.FromDayNumber(x.DemandDeadline).ToString()).FirstOrDefault("None")),
            new("Technology",$"Known {I(Known,b.Known)}   ·   RP / year {D(Research,b.Research)}   ·   Accumulated RP {D(Progress,b.Progress)}",
                "Breakthroughs   "+string.Join(", ",tech.DefaultIfEmpty("None this month")))
        ];
    }
}
