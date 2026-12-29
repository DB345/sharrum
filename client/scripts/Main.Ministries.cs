using Meridian.Client.Ui;
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Meridian.Sim.Finance;
using Meridian.Sim.Industry;
using Meridian.Sim.Logistics;

namespace Meridian.Client;

public partial class Main
{
    private string _plant="";
    private (long?,long?,long?) _deskVersions;
    private void Ministries()
    {
        var bar=Row(_page);
        if(_snap!.Industry!=null) Tap(bar,"Factories",()=>OpenDesk("Factories"),"Trace inputs, identify shortages and commission plants.",_tab=="Factories");
        if(_snap.Logistics!=null) Tap(bar,"Readiness",()=>OpenDesk("Readiness"),"Inspect stores, service factors and overseas lift.",_tab=="Readiness");
        if(_snap.Finance!=null) Tap(bar,"Treasury",()=>OpenDesk("Treasury"),"Review the ledger, credit, taxation and monetary policy.",_tab=="Treasury");
    }

    private void Measure(Node host,string title,string value,string tip,double? fill=null)
    {
        var col=Stack(host,3);
        col.SizeFlagsHorizontal=FillDesk;
        var label=Copy(col,title,13,InkLight);
        var number=Copy(col,value,18,Parchment,true);
        foreach(var x in new[]{label,number}) {x.MouseFilter=Control.MouseFilterEnum.Stop; x.TooltipText=tip;}
        if(fill is not double v || !double.IsFinite(v)) return;
        var meter=new ProgressBar{ShowPercentage=false,Value=Math.Clamp(v,0,1)*100,CustomMinimumSize=new Vector2(0,5),TooltipText=tip};
        meter.AddThemeStyleboxOverride("background",new StyleBoxFlat{BgColor=UiTheme.MinistriesBlue22});
        meter.AddThemeStyleboxOverride("fill",new StyleBoxFlat{BgColor=v<0.75?Copper:Teal});
        col.AddChild(meter);
    }

    private void Gate(Node host,string title,Action act,string help,string? block)
    {
        var b=Tap(host,title,act,block??help);
        b.Disabled=block!=null;
        if(block!=null) Copy(host,block,13,Copper);
    }

    private void Factories(IndustryDesk d)
    {
        Ministries();
        var stats=Row(Sheet(_page,true));
        Measure(stats,"Demand met",d.Fill.ToString("P1"),$"Baseline {d.BaselineFill:P1} • Output factor {d.OutputFactor:P1}",d.Fill);
        Measure(stats,"Employment",$"{d.Employment:N0} / {d.LaborPool:N0}",$"Industrial workforce and labour pool • Annual wage ${d.Wage:N0}");
        Measure(stats,"Public works",$"{NationalMoney(d.PublicSpending)}",$"Monthly • Private investment {NationalMoney(d.PrivateInvestment)} • Dividends {NationalMoney(d.Dividends)}");
        var policies=Row(_page);
        Copy(policies,$"Annual wage ${d.Wage:N0}   •   Productivity ×{d.Productivity:N2}",14,InkLight);
        foreach(var p in Enum.GetValues<IndustrialPolicy>())
            Tap(policies,p==IndustrialPolicy.StateLed?"State led":p.ToString(),()=>Issue(new IndustryPolicyCommand{Nation=_seat,Policy=p}),
                p==IndustrialPolicy.Market?"End subsidies.":p==IndustrialPolicy.Targeted?"Subsidise priority industries.":"Discount public construction at the cost of private investment.",d.Policy==p.ToString());
        var halves=Row(_page);
        var list=Stack(halves);
        list.SizeFlagsHorizontal=Control.SizeFlags.Fill;
        list.CustomMinimumSize=new Vector2(222,0);
        var detail=Stack(halves);
        detail.SizeFlagsHorizontal=FillDesk;
        var selected=d.Industries.FirstOrDefault(x=>x.Id==_plant)??d.Industries.OrderBy(x=>x.Fill).FirstOrDefault();
        if(selected==null) return;
        foreach(var x in d.Industries)
            Tap(list,$"{x.Name}   {x.Fill:P0}",()=>{_plant=x.Id;OpenDesk("Factories");},$"Demand met • Constraint: {x.Bottleneck} • Distress {x.Distress:P0}"+(x.Closing?" • Plants closing":""),x==selected);
        var a=selected;
        var box=Sheet(detail,true);
        Copy(box,$"{a.Name}   /   {a.Bottleneck}",20,Parchment,true);
        Copy(box,$"Annual output {NationalMoney(a.Output)}   /   Required {NationalMoney(a.Required)}   /   Capacity {NationalMoney(a.Capacity)}");
        Copy(box,$"Workers {a.Workers:N0}   •   Margin {a.Margin:P1}   •   Public share {a.StateShare:P0}");
        Copy(box,$"Maintenance {NationalMoney(a.Maintenance)}   •   Subsidies {NationalMoney(a.Subsidy)}   •   Expansion {NationalMoney(a.Pipeline)}/yr",14,InkLight);
        var health=Row(box);
        var distress=Stack(health,3);
        distress.SizeFlagsHorizontal=FillDesk;
        var status=a.Rescue ? "Public support active" : a.Closing ? "Plants are closing" :
            a.Trouble.Length>0 || a.Distress>0.15 ? "Under pressure" : "Operating normally";
        var caption=Copy(distress,$"Distress {a.Distress:P0}   •   {status}",14,a.Closing&&!a.Rescue?Copper:Parchment,true);
        caption.MouseFilter=Control.MouseFilterEnum.Stop;
        caption.TooltipText=a.Trouble.Length>0 ? "Causes: "+a.Trouble+". Plants close when distress is high." :
            a.Distress>0 ? "No major source of pressure this month. Past distress can still cause closures." : "This industry pays its way.";
        UiTheme.Meter(distress).Value=a.Distress*100;
        if(a.Rescue||a.Closing||a.Distress>0.15)
        {
            var support=Stack(health,3);
            Gate(support,a.Rescue?"Stop paying":"Keep plants open",()=>Issue(new IndustryRescueCommand{Nation=_seat,Industry=a.Id,On=!a.Rescue}),
                a.Rescue?"End public support. The weakest plants will close.":$"Pay about {NationalMoney(a.RescueCost)} a month until the industry recovers.",a.RescueProblem);
            Copy(support,$"≈ {NationalMoney(a.RescueCost)}/mo",13,InkLight);
        }
        var meters=Row(box);
        Measure(meters,"Inputs",a.Inputs.ToString("P0"),"Material availability. Inspect upstream factories and trade.",a.Inputs);
        Measure(meters,"Labour",a.Labor.ToString("P0"),"Available workers relative to requirements.",a.Labor);
        Measure(meters,"Power",a.Energy.ToString("P0"),"Check generation and fuel in Energy.",a.Energy);
        Measure(meters,"Infrastructure",a.Infrastructure.ToString("P0"),$"Infrastructure factor • Damage {a.Damage:P1}",a.Infrastructure);
        var flows=Row(box);
        Measure(flows,"Imports",a.ImportShare.ToString("P1"),"Main supplier • "+(a.Supplier>0?_snap!.Nation(a.Supplier).Name:"No supplier recorded"),a.ImportShare);
        Measure(flows,"Utilization",a.Utilization.ToString("P1"),"Share of industrial capacity used. Check the limiting input before expanding.",a.Utilization);
        Measure(flows,"Output gap",$"{NationalMoney(a.Required-a.Output)}","Annual requirement minus domestic output. Imports may cover the difference.");
        if(a.Supplier>0)Copy(box,"Main supplier   /   "+_snap!.Nation(a.Supplier).Name,14,InkLight);
        if(a.Good!="") Tap(box,"Trade   /   "+a.Good.Replace('_',' '),()=>OpenSection("Industry"),"Inspect imports and exports.");
        if(a.Equipment!="") Tap(box,"Output   →   "+a.Equipment,()=>OpenDesk("Readiness"),"Inspect national stocks and wartime consumption.");
        foreach(var input in a.Sources)
        {
            if(input.Plant!="") Tap(box,input.Caption,()=>{_plant=input.Plant;OpenDesk("Factories");},"Inspect this upstream producer.");
            else Copy(box,input.Caption,14,InkLight);
        }
        foreach(var q in d.Quotes.Where(q=>q.Industry==a.Id))
        {
            var line=Row(detail);
            Gate(line,$"Build +{NationalMoney(q.Capacity)}",()=>Issue(new IndustryInvestCommand{Nation=_seat,Industry=q.Industry,Size=q.Size}),$"Add annual capacity over {q.Months} months. Payments begin during construction.",q.Problem);
            Copy(line,$"{NationalMoney(q.Cost)} total • {NationalMoney(q.Instalment)}/mo × {q.Months}",14);
        }
        foreach(var p in d.Projects)
        {
            var line=Row(_page);
            Measure(line,p.Industry+" • "+p.MonthsLeft+" mo",$"{NationalMoney(p.Paid)} / {NationalMoney(p.Cost)}","Instalments paid toward this project.",p.Cost>0?p.Paid/p.Cost:0);
            if(p.Public) Tap(line,"Cancel works",()=>Issue(new IndustryCancelCommand{Nation=_seat,Project=p.Id}),"Stop construction. Paid instalments are lost.");
        }
    }

    private void Readiness(LogisticsDesk d)
    {
        Ministries();
        var box=Sheet(_page,true);
        Copy(box,$"{d.LevelName}   /   Procurement {NationalMoney(d.Procurement)}   •   Mobilization {NationalMoney(d.MobilizationCost)}",18,Parchment,true);
        var row=Row(box);
        foreach(var (name,v) in new[]{("Ground",d.LandFactor),("Fleet",d.NavalFactor),("Air",d.AirFactor),("Sustainability",d.Sustainability)})
            Measure(row,name,v.ToString("P1"),name=="Sustainability"?"War endurance constrained by "+d.Limit:"National service effectiveness factor applied by the simulation.",v);
        Copy(box,$"Overseas lift {d.Lift:N2}   /   Demand {d.OverseasDemand:N2}     •     War exhaustion {d.WarExhaustion:N2}");
        Copy(box,string.Join("    ",d.Exhaustion.Select(e=>$"{e.Cause} {e.Points:+0.00;-0.00;0}")),14,InkLight);
        foreach(var o in d.Options)
        {
            var line=Row(_page);
            Gate(line,o.Name,()=>Issue(new MobilizeCommand{Nation=_seat,Level=o.Level}),$"Manpower ×{o.ManpowerFactor:N2} • Civilian conversion {o.CivilianConversion:P1}",o.Problem);
            Copy(line,$"{NationalMoney(o.MonthlyCost)}/mo   •   Military share {o.IndustryShare:P0}   •   Output drag {o.OutputDrag:P1}");
        }
        var gap=Sheet(_page);
        Copy(gap,"Replenishment   /   Shortfall to stock requirement",16,Parchment,true);
        var stocks=Row(gap);
        foreach(var x in d.Supplies)
            Measure(stocks,x.Name,$"{Math.Max(0,x.Requirement-x.Inventory):N2}",$"{x.Unit} needed to meet requirement. Coverage is current inventory divided by requirement.",x.Ratio);
        foreach(var x in d.Supplies)
        {
            var card=Sheet(_page);
            var r=Row(card);
            Measure(r,x.Name+" • "+x.Unit,$"{x.Inventory:N2} / {x.Requirement:N2}","Stock against requirement. The bar stops at full coverage.",x.Ratio);
            Measure(r,"Produced / used",$"{x.Produced:N2} / {x.Used:N2}",$"Last month • Lost in transit {x.Sunk:N2} • Industrial ceiling {x.IndustryLimit:N2}");
            Measure(r,"War cover",double.IsFinite(x.MonthsAtWar)?$"{x.MonthsAtWar:N1} mo":"No burn",$"Estimated wartime consumption {x.WarBurn:N2} per month.");
            if(_snap!.Industry?.Industries.FirstOrDefault(i=>i.Equipment==x.Id) is {} plant)
                Tap(r,plant.Name,()=>{_plant=plant.Id;OpenDesk("Factories");},"Review production bottlenecks and expand capacity.");
        }
    }

    private static SpinBox Entry(Node host,double min,double max,double value,double step,string tip)
    {
        var field=new SpinBox{MinValue=min,MaxValue=max,Step=step,Value=value,TooltipText=tip,CustomMinimumSize=new Vector2(115,0)};
        host.AddChild(field);
        return field;
    }

    private void Treasury(FinanceDesk f)
    {
        Ministries();
        var top=Sheet(_page,true);
        Copy(top,$"{f.Phase}   /   {f.PhaseMonths} mo     •     Output gap {f.OutputGap:P1}     •     Trend growth {f.TrendGrowth:P1}",18,Parchment,true);
        var row=Row(top);
        Measure(row,"Closing cash",$"{NationalMoney(f.Closing)}",$"Opening balance {NationalMoney(f.Opening)}. Review the cash ledger below.");
        Measure(row,"Debt • "+f.RatingName,$"{NationalMoney(f.Debt)}",$"Average rate {f.AverageRate:P2} • Due within 12 months {NationalMoney(f.Due12)}, within 24 months {NationalMoney(f.Due24)}.");
        Measure(row,"Inflation",f.Inflation.ToString("P2"),$"Target {f.Target:P2} • Expected {f.Expected:P2} • Price index {f.PriceLevel:N3}");
        Measure(row,"Currency",f.Currency.ToString("N3"),$"1999 = 1. Higher means stronger import purchasing power. Annual adjustment {NationalMoney(f.CurrencyAdjustment)}.");
        var links=Row(top);
        Tap(links,"Budget and taxes",()=>OpenSection("Economy"),"Change overall tax rate and spending.");
        if(_snap?.Strategy!=null)Tap(links,"Fiscal policy",()=>WorldPage("Treasury"),"Reserve purchases, bond programs, rate bias and tax policy.");
        Tap(links,_realEconomy ? "Financial trends" : "Economic trends",()=>{
            _realEconomy=!_realEconomy;
            OpenDesk("Treasury");
        },"Switch between financial history and GDP growth, population, industrial jobs and gross output. Manual saves retain up to 36 observed months.");
        if(_accounts.Count<2) Copy(top,"Trend lines appear after the second observed month.",14,InkLight);
        else
        {
            var first=_accounts[0].Month;
            var last=_accounts[^1].Month;
            Copy(top,$"{(_realEconomy?"Economy":"Finance")}    /    {first/12}-{first%12+1:00} to {last/12}-{last%12+1:00}    ·    Hover a point for monthly values",14,InkLight);
            var charts=Row(top);
            void Plot(string title,double[] series,Color ink,string format)
            {
                string Value(double n) => format == "money" ? NationalMoney(n) : n.ToString(format);
                var col=Stack(charts);
                col.SizeFlagsHorizontal=FillDesk;
                double lo=series.Min(),hi=series.Max();
                Copy(col,$"{title}   {Value(lo)} – {Value(hi)}",13,ink);
                var plot=new Control{CustomMinimumSize=new Vector2(0,60)};
                col.AddChild(plot);
                var dates=_accounts.Select(x=>x.Month).ToArray();
                Vector2 Point(int i)=>new(4+(plot.Size.X-8)*(dates[i]-dates[0])/(dates[^1]-dates[0]),hi==lo?30:54-48*(float)((series[i]-lo)/(hi-lo)));
                plot.Draw+=()=>{
                    plot.DrawLine(new Vector2(0,55),new Vector2(plot.Size.X,55),InkLight,1);
                    for(int i=1;i<series.Length;i++)
                        if(dates[i]==dates[i-1]+1) plot.DrawLine(Point(i-1),Point(i),ink,2,true);
                    for(int i=0;i<series.Length;i++) plot.DrawCircle(Point(i),2,ink);
                };
                plot.GuiInput+=ev=>{
                    if(ev is not InputEventMouseMotion m) return;
                    int i=Enumerable.Range(0,dates.Length).OrderBy(k=>Math.Abs(Point(k).X-m.Position.X)).First();
                    var hint=$"{dates[i]/12}-{dates[i]%12+1:00} • {title} {Value(series[i])}";
                    string Difference(int previous)
                    {
                        double delta=series[i]-series[previous];
                        if (format=="P2") return $"{delta*100:+0.00;-0.00;0.00} percentage points";
                        return (delta>0?"+":"")+Value(delta);
                    }
                    if(i>0 && dates[i-1]==dates[i]-1) hint+=$"\nPrevious month  {Difference(i-1)}";
                    int year=Array.IndexOf(dates,dates[i]-12);
                    if(year>=0) hint+=$"\nSame month last year  {Difference(year)}";
                    plot.TooltipText=hint;
                };
            }
            if (_realEconomy)
            {
                Plot("GDP growth",_accounts.Select(x=>x.Growth).ToArray(),Teal,"P2");
                Plot("Population (m)",_accounts.Select(x=>x.People).ToArray(),Parchment,"N3");
                Plot("Industry jobs (m)",_accounts.Select(x=>x.Jobs).ToArray(),UiTheme.MinistriesBlue77,"N3");
                Plot("Annual output",_accounts.Select(x=>x.Output).ToArray(),Copper,"money");
                Copy(top,"Jobs count industrial workers. Gross output sums industry output before deducting intermediate inputs.",13,InkLight);
            }
            else
            {
            Plot("Cash",_accounts.Select(x=>x.Cash).ToArray(),Teal,"money");
            Plot("Debt",_accounts.Select(x=>x.Debt).ToArray(),Parchment,"money");
            Plot("Currency",_accounts.Select(x=>x.Currency).ToArray(),UiTheme.MinistriesBlue77,"N3");
            Plot("Inflation",_accounts.Select(x=>x.Inflation).ToArray(),Copper,"P2");
            }
        }
        var bank=Sheet(_page);
        Copy(bank,$"Central bank   /   {f.BankMode}   •   Policy {f.PolicyRate:P2}   •   Real {f.RealRate:P2}   •   Neutral {f.NeutralRate:P2}",17,Parchment,true);
        var rates=Row(bank);
        var rate=Entry(rates,0,60,100*f.PolicyRate,0.01,"Annual policy rate in percent. Higher rates can cool investment and inflation.");
        Tap(rates,"Set manual %",()=>Issue(new SetRateCommand{Nation=_seat,Mode="manual",Rate=rate.Value/100}),"Override automatic policy with the entered annual rate.");
        Tap(rates,"Automatic",()=>Issue(new SetRateCommand{Nation=_seat,Mode="auto"}),"Let the bank respond to inflation and output.",f.BankMode=="auto");
        Copy(rates,$"Monetary drag {f.MonetaryDrag:P2}");
        var money=Row(bank);
        var share=Entry(money,0,f.PrintMax*100,f.Printing*100,0.01,"Annual money creation as a percentage of GDP. Set zero to stop.");
        Tap(money,"Finance % of GDP",()=>Issue(new PrintCommand{Nation=_seat,Share=share.Value/100}),"Adds cash monthly and raises inflation pressure.");
        Copy(money,$"Current {f.Printing:P2}   •   Created {NationalMoney(f.Printed)}   •   Arrears {f.ArrearsMonths} mo");
        var tax=Sheet(_page);
        Copy(tax,$"Tax composition   /   Move up to {f.MixStep:P1} between two sources each month",17,Parchment,true);
        var columns=Row(tax);
        foreach(var t in f.Taxes) Measure(columns,t.Name,$"{t.Share:P1} • {NationalMoney(t.Revenue)}",$"Last month • Collection efficiency {t.Efficiency:P1} • Baseline {t.BaseShare:P1}",t.Share);
        if(f.CanChangeMix && f.Taxes.Length==4)
        {
            var line=Row(tax);
            OptionButton Pick(string tip,int index)
            {
                var pick=new OptionButton{TooltipText=tip};
                foreach(var t in f.Taxes) pick.AddItem(t.Name);
                pick.Selected=index;
                line.AddChild(pick);
                return pick;
            }
            var from=Pick("Reduce this tax share.",0);
            var to=Pick("Increase this tax share.",1);
            var delta=Entry(line,0,f.MixStep*100,Math.Min(f.MixStep,f.Taxes[0].Share)*100,0.01,"Percentage points to transfer.");
            var apply=Tap(line,"Transfer",()=>{
                var mix=f.Taxes.Select(t=>t.Share).ToArray();
                mix[from.Selected]-=delta.Value/100;
                mix[to.Selected]+=delta.Value/100;
                Issue(new TaxMixCommand{Nation=_seat,Income=mix[0],Corporate=mix[1],Consumption=mix[2],Customs=mix[3]});
            },"Transfer percentage points without changing the overall rate.");
            void ValidateMix()
            {
                var source=f.Taxes[from.Selected];
                var target=f.Taxes[to.Selected];
                var points=delta.Value/100;
                string? reason=from.Selected==to.Selected?"Choose a different receiving tax.":
                    points<=0?"Enter a positive transfer in percentage points.":
                    points>source.Share?$"{source.Name} has only {source.Share:P2} available to transfer.":null;
                apply.Disabled=reason!=null;
                apply.TooltipText=reason??$"{source.Name} {source.Share:P2} → {source.Share-points:P2}\n{target.Name} {target.Share:P2} → {target.Share+points:P2}\nUses this month's transfer. The total tax rate stays fixed. Collection efficiency affects receipts.";
            }
            from.ItemSelected+=_=>ValidateMix();to.ItemSelected+=_=>ValidateMix();delta.ValueChanged+=_=>ValidateMix();ValidateMix();
        }
        else Copy(tax,"Tax shares are locked until next month.");
        if(_snap!.PlayerEconomy is {} economy)
        {
            var budget=Sheet(_page);
            var banner=Row(budget);
            Copy(banner,$"Monthly balance   /   {NationalMoney(economy.Balance)}",18,Parchment,true);
            Tap(banner,"Edit budget",()=>OpenSection("Economy"),"Set spending and the overall tax rate.");
            var pair=Row(budget);
            foreach(var group in new[]{economy.Income,economy.Expenses})
            {
                var col=Stack(pair);
                col.SizeFlagsHorizontal=FillDesk;
                Copy(col,$"{group.Title}    {group.Total:N3}",15,Teal,true);
                double total=group.Lines.Sum(x=>Math.Abs(x.Value));
                foreach(var item in group.Lines.Where(x=>x.Value!=0).OrderByDescending(x=>Math.Abs(x.Value)))
                {
                    var shareOfFlows=Math.Abs(item.Value)/total;
                    var entry=Copy(col,$"{item.Label}    {item.Value:N3}    ·    {shareOfFlows:P1}",14);
                    entry.MouseFilter=Control.MouseFilterEnum.Stop;
                    entry.TooltipText=$"Monthly amount in billions. Magnitude divided by all absolute flows in this column ({total:N3}).";
                    Ribbon(col,shareOfFlows,group.Title==economy.Income.Title?Teal:Copper);
                }
            }
            Copy(budget,$"12-month outlook   •   Operating balance {NationalMoney(f.AnnualBalance)}   •   Principal due {NationalMoney(f.Due12)}",16,Parchment);
            Copy(budget,"Assumes unchanged monthly revenue and spending. Principal is shown separately because it can be refinanced.",14,InkLight);
        }
        var credit=Sheet(_page);
        Copy(credit,$"Refinancing   /   New issues {f.IssueYears} years at {f.IssueRate:P2}",17,Parchment,true);
        double peak=f.Maturities.Select(m=>m.Market+m.Official+m.Facility).DefaultIfEmpty(0).Max();
        if(peak>0)Copy(credit,"Principal by year   /   Market · official · facility    /    Longest bar is the largest maturity",13,InkLight);
        foreach(var m in f.Maturities)
        {
            Copy(credit,$"Year {m.Year}    Market {NationalMoney(m.Market)}    Official {NationalMoney(m.Official)}    Facility {NationalMoney(m.Facility)}    {m.AverageRate:P2}");
            if(peak<=0)continue;
            var bar=new Control{CustomMinimumSize=new Vector2(0,9),SizeFlagsHorizontal=FillDesk,
                TooltipText=$"Total due {NationalMoney(m.Market+m.Official+m.Facility)}. A maturity may be refinanced. See credit conditions below."};
            credit.AddChild(bar);
            bar.Draw+=()=>{
                bar.DrawRect(new Rect2(0,0,bar.Size.X,9),UiTheme.MinistriesBlue8);
                float origin=0;
                foreach(var (amount,ink) in new[]{(m.Market,Teal),(m.Official,Parchment),(m.Facility,Copper)})
                {
                    float w=(float)(amount/peak)*bar.Size.X;
                    if(w>0)bar.DrawRect(new Rect2(origin,0,w,9),ink);
                    origin+=w;
                }
            };
        }
        var facility=f.Facility;
        Copy(credit,$"{facility.Name}   •   Available {NationalMoney(facility.Available)}   •   Quota {NationalMoney(facility.Quota)}",16,Teal);
        if(facility.InProgramme)
            Copy(credit,$"{(facility.Suspended?"Suspended":"Active")} • {NationalMoney(facility.Disbursed)} of {NationalMoney(facility.ProgrammeAmount)} • {facility.MonthsLeft} months • Military cap {facility.MilitaryCap:P1}, social cap {facility.SocialCap:P1}, tax floor {facility.TaxFloor:P1}");
        else Gate(Row(credit),$"Apply for {NationalMoney(facility.Offer)}",()=>Issue(new FundCommand{Nation=_seat}),"Conditional financing imposes military and social spending caps and a tax floor.",facility.Block);
        Gate(Row(credit),$"Restructure • {f.RestructureHaircut:P0} haircut",()=>{
            var dialog=new ConfirmationDialog{Title="Restructure sovereign debt",DialogText="Reduce eligible principal and delay repayment? Creditworthiness and creditor relations will suffer."};
            AddChild(dialog);
            int nation=_seat;
            dialog.Confirmed+=()=>{if(_seat==nation) Issue(new RestructureCommand{Nation=nation});};
            dialog.VisibilityChanged+=()=>{if(!dialog.Visible) dialog.QueueFree();};
            dialog.PopupCentered();
        },"Review consequences before confirming. Facility debt is protected.",f.RestructureBlock);
        foreach(var loan in f.Loans) Copy(credit,$"{(loan.Owed?"Pay":"Collect from")} {loan.Name}   •   {NationalMoney(loan.Principal)} at {loan.Rate:P2}   •   {loan.DueInMonths} months");
        foreach(var offer in f.Offers)
        {
            Copy(credit,$"{offer.Name} offers {NationalMoney(offer.Amount)} at {offer.Rate:P2} for {offer.Years} years • Expires in {offer.ExpiresInMonths} months");
            Copy(credit,string.Join("   ",offer.Assessment.Select(a=>$"{a.Label} {a.Value:+0.0;-0.0;0}")),14,InkLight);
            var reply=Row(credit);
            foreach(bool yes in new[]{true,false}) Tap(reply,yes?"Accept":"Decline",()=>Issue(new AnswerLoanCommand{Nation=_seat,Offer=offer.Id,Accept=yes}),yes?"Borrow on the terms shown.":"Reject without borrowing.");
        }
        if(f.LendingLimit>=0.001)
        {
            Copy(credit,$"Offer credit   /   Up to {NationalMoney(f.LendingLimit)} at {f.LendingRate:P2}   •   Enter billions and years");
            var line=Row(credit);
            var country=new OptionButton{TooltipText="Borrower • The host checks diplomatic eligibility and acceptance.",FitToLongestItem=false,CustomMinimumSize=new Vector2(200,0)};
            line.AddChild(country);
            foreach(var n in _snap!.Nations.Where(n=>n.Exists && n.Id!=_seat).OrderBy(n=>n.Name)) country.AddItem(n.Name,n.Id);
            var amount=Entry(line,0.001,f.LendingLimit,Math.Min(1,f.LendingLimit),0.001,"Principal in billions. Cash leaves on acceptance.");
            var years=Entry(line,1,15,5,1,"Years until repayment.");
            var offerLoan=Tap(line,"Offer loan",()=>Issue(new LendCommand{Nation=_seat,Borrower=country.GetSelectedId(),Amount=amount.Value,Years=(int)years.Value}),"A borrower may decline. Default can cost you principal.");
            offerLoan.Disabled=country.ItemCount==0;
            if(offerLoan.Disabled) offerLoan.TooltipText="There is no other existing country to receive this loan.";
        }
        else Copy(credit,"Lending requires free treasury funds and a government outside default.",14,InkLight);
        var book=Sheet(_page);
        Copy(book,$"Monthly cash ledger   /   {NationalMoney(f.Opening)} → {NationalMoney(f.Closing)}",18,Parchment,true);
        foreach(var l in f.Ledger.Where(l=>l.Amount!=0)) Copy(book,$"{l.Label}   {NationalMoney(l.Amount, true)}   {(l.Recurring?"recurring":"one-off")}",15,l.Amount>0?Teal:Copper);
        Copy(book,"Changes in principal",16,Parchment,true);
        foreach(var l in f.DebtMoves) Copy(book,$"{l.Label}   {NationalMoney(l.Amount, true)}");
        Copy(book,$"Unexplained cash {NationalMoney(f.Unexplained)}   •   Debt {NationalMoney(f.UnexplainedDebt)}",14,InkLight);
    }
}
