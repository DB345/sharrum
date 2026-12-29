using System;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim.Cabinet;

namespace Meridian.Client;

public partial class Main
{
    private Button _prospect=null!;
    private void ShowInvestments(Briefing office)
    {
        var header=Row(_page);
        Copy(header,$"Foreign investment   /   {office.Portfolio.Length} of {office.Limit}",20,Parchment,true);
        Tap(header,"Corporations",()=>{CloseDesk();if(!_corporations.Visible) ToggleCorporations();else Raise(_corporations);});
        Tap(header,"Trade flows",()=>OpenSection("Industry"));
        if (_investmentNote!="") Copy(Sheet(_page,true),_investmentNote,15,Teal,true);
        foreach (var o in office.Incoming)
        {
            var offer=Sheet(_page,true);
            var plan=office.Plans[o.Mode];
            Copy(offer,$"{_snap!.Nation(o.Sponsor).Name}   /   {o.Site.Company}   ·   {o.Site.Place}   ·   {o.Site.Resource}",16,null,true);
            Copy(offer,$"{plan.Name}   ·   Host receives {NationalMoney(o.Site.Bid*(1+plan.Cash))}   ·   Export priority {plan.Priority:P0}   ·   Reply by {CabinetSystem.DateOf(o.Due)}",14,InkLight);
            if(o.Site.Host==_seat)
            {
                var row=Row(offer);
                foreach(bool yes in new[]{true,false})
                    Tap(row,yes?"Award rights":"Decline",()=>Issue(new BidReply{Nation=_seat,Id=o.Id,Accept=yes}));
            }
            else Copy(offer,"Awaiting the host government",14,Teal);
        }
        foreach(var p in office.Portfolio)
        {
            var c=Sheet(_page);
            Copy(c,p.Place+"   /   "+p.Company,16,null,true);
            Copy(c,$"{p.Mode}   ·   Paid {NationalMoney(p.Paid)}   ·   Earned {NationalMoney(p.Earned)}   ·   Priority imports {p.Shipped:0.###} units   ·   Ends {p.Ends}",14,Teal);
        }
        Copy(_page,"Sponsor an eligible home or friendly company. The host keeps its domestic supply. Your share of exportable output gets first call when there is demand and an open trade route.",15,InkLight);
        var filter=Row(_page);
        var input=new LineEdit { PlaceholderText="Filter by country, resource, site or firm",Text=_filter,SizeFlagsHorizontal=FillDesk };
        filter.AddChild(input);
        var choices=Stack(_page);
        int offset=0;
        void List()
        {
            Wipe(choices);
            var sites=office.Sites.Where(x=>($"{x.Country} {x.Place} {x.Company} {x.Resource}").Contains(_filter,StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x=>x.Province==_selectedSite).ToList();
            Copy(choices,$"{sites.Count} open bids   ·   Annual capacity   ·   Cash in billions of dollars",13,Parchment);
            foreach(var x in sites.Skip(offset).Take(8))
            {
                var line=Row(Sheet(choices));
                var col=Stack(line,3);
                Copy(col,$"{x.Country}    /    {x.Place}   ·   {x.Resource}",16,null,true);
                Copy(col,$"{x.Company}   ·   {x.Output:N2} units/year   ·   Firm bid {NationalMoney(x.Bid)}",14,InkLight);
                Tap(line,"Review bid",()=>BidDetail(office,x),"Compare terms and benefits",true);
            }
            if(sites.Count==0) Copy(choices,"No eligible open deposits. Existing concessions cannot be reassigned. Try another host or court a company in the relevant sector.");
            var nav=Row(choices);
            if (offset>0) Tap(nav,"Previous",()=>{offset-=8; List();_deskScroll.ScrollVertical=0;});
            if (offset+8<sites.Count) Tap(nav,"Next",()=>{offset+=8;List();_deskScroll.ScrollVertical=0;});
        }
        input.TextChanged+=text=>{_filter=text;offset=0;List();};
        Tap(filter,"Clear",()=>{input.Text=_filter="";_selectedSite=offset=0;List();});
        List();
    }

    private void BidDetail(Briefing d,Site site)
    {
        Wipe(_page);
        _deskScroll.ScrollVertical=0;
        var c=Sheet(_page,true);
        Copy(c,$"{site.Country.ToUpperInvariant()}    /    {site.Company}    /    {d.Years} YEARS",14,Parchment,true);
        Copy(c,$"{site.Place}   ·   {site.Resource}",24,null,true);
        Copy(c,$"Current capacity {site.Output:N2} units / year. The firm pays the host {NationalMoney(site.Bid)} if awarded. Public funding also goes to the host to expand the site.",15,InkLight);
        foreach(var (t,i) in d.Plans.Select((t,i)=>(t,i)))
        {
            var line=Row(Sheet(_page));
            var col=Stack(line);
            double cost=t.Cash*site.Bid;
            Copy(col,$"{t.Name}    /    {(t.Cash>0?$"{NationalMoney(cost)}":$"{t.Influence} influence")}",17,null,true);
            Copy(col,$"{t.Profit:P0} of company concession income (≈ {NationalMoney(t.Profit*site.Earnings)}/yr now)   ·   {t.Priority:P0} priority supply",14,InkLight);
            Copy(col,(site.Score*t.Boost>=site.Best?"Competitive":"Below leading bid")+"   ·   Host opinion "+t.Opinion.ToString("+0;-0;0")+
                (t.Influence>0?" even if rejected":" on award"),14,site.Score*t.Boost>=site.Best?Teal:UiTheme.Amber);
            var btn=Tap(line,"Submit "+(i+1),()=>{
                _investmentNote="Bid submitted. Review the host response here.";
                Issue(Ventures.Order(_seat,site,i));
                OpenDesk("Investments");
            },t.Name,true);
            btn.Disabled=d.Portfolio.Length+d.Incoming.Count(x=>x.Sponsor==_seat)>=d.Limit ||
                cost>0 && (_snap?.PlayerEconomy?.Treasury??0)<cost || (_snap?.PlayerDiplomacy?.Influence??0)<t.Influence;
            if (btn.Disabled) btn.TooltipText="Check treasury, influence and open portfolio slots.";
        }
        Copy(_page,"The host can refuse. Pressure costs influence even if it fails. Occupation can interrupt dividends and a change of ownership ends the project.",14,InkLight);
        Tap(_page,"Leave it to the private sector",()=>OpenDesk("Investments"));
    }
}
