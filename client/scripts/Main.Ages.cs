using System;
using System.Collections.Immutable;
using System.Linq;
using Godot;
using Meridian.Client.Ui;
using Meridian.Sim.Ages;
using Meridian.Sim.Presentation;
using Meridian.Sim.Technology;

namespace Meridian.Client;

/// <summary>World, Ages page: the rule of the age, water, orbit, who leads the world projects, and the century reviews.</summary>
public partial class Main
{
    private int _seenReviews=-1;
    private bool _needReview;
    private string? _startPage; // command line, for pictures

    /// <summary>A new review opens by itself, once, and stops the clock.</summary>
    private void TrackAges(WorldSnapshot snap)
    {
        int count=snap.Ages?.Reviews.Length??0;
        if(_seenReviews>=0 && count>_seenReviews)
        {
            _needReview=true;
            if(_link==null) _runner.Paused=true;
        }
        _seenReviews=count;
    }

    private void ShowAges(WorldSnapshot snap)
    {
        if(snap.Ages is not {} a) { Copy(_page,"Nothing to show yet.",15); return; }
        var head=Sheet(_page,true);
        Copy(head,a.EraName,24,Parchment,true);
        Copy(head,a.Rule,15);
        bool fresh=a.Reviews.Length>0 && a.Reviews[^1].Year==snap.Date.Year;
        if(fresh) ShowReview(a,a.Reviews[^1]);

        if(a.Regimes.Length>0)
        {
            Copy(_page,"WHO DECIDES     /     Can change once every five years",15,Parchment,true);
            foreach(var r in a.Regimes)
            {
                var row=Row(Sheet(_page,r.Current));
                var text=Stack(row,2);
                Copy(text,r.Name,17,r.Current?Parchment:null,true);
                Copy(text,r.Description,14,InkLight);
                string cost=(r.Legitimacy!=0?$"   ·   {r.Legitimacy:+0;-0} legitimacy":"")+(r.Approval!=0?$"   ·   {r.Approval:+0;-0} approval":"")+(r.Risk>0?$"   ·   {r.Risk:P0} a year risk of a public failure":"");
                if(r.Effects.Length>0) Copy(text,string.Join("   ·   ",r.Effects)+cost,14,Teal);
                if(!r.Current) Order(row,"Choose",()=>Issue(new SetRegimeCommand{Nation=_seat,Regime=r.Index}),r.Problem);
            }
            Copy(_page,$"Machines have taken {a.Unemployment:P1} of all jobs. Retraining and basic income are under Trade (X), Workforce."+(a.Failures>0?$"   The algorithms have failed in public {a.Failures} times.":""),14,a.Unemployment>.05?Copper:InkLight);
        }

        if(a.WorksProblem!="early")
        {
            Copy(_page,"WATER",15,Parchment,true);
            var card=Sheet(_page);
            var row=Row(card);
            Figure(row,"Water we have",a.Water.ToString("P0"),a.Water<.9?Copper:Teal,"Share of what our people and factories need.");
            Figure(row,"Farm output lost",a.WaterLoss.ToString("P1"),a.WaterLoss>.01?Copper:Teal);
            Figure(row,"Water works",$"{a.Works} of {a.WorksMax}");
            Order(row,a.Building>0?$"{a.Building} months left":$"Build   ·   {NationalMoney(a.WorksPrice)}",()=>Issue(new BuildWaterCommand{Nation=_seat}),a.WorksProblem);
            Ribbon(card,a.Water,a.Water<.9?Copper:Teal);
        }

        if(a.Stakes.Length>0)
        {
            Copy(_page,$"ORBIT     /     We hold {a.Held} of the {a.Limit} places our economy can run     /     {NationalMoney(a.OrbitPrice)} each",15,Parchment,true);
            foreach(var k in a.Stakes)
            {
                var card=Sheet(_page,k.Ours>0);
                var row=Row(card);
                var text=Stack(row,2);
                Copy(text,$"{k.Name}    ·    {k.Free} of {k.Total} free"+(k.Ours>0?$"    ·    {k.Ours} ours":""),17,k.Ours>0?Parchment:null,true);
                Copy(text,k.Description+"   "+string.Join("   ·   ",k.Effects),14,InkLight);
                Order(row,"Claim",()=>Issue(new OrbitCommand{Nation=_seat,Kind=k.Id}),k.Problem);
                if(k.Holders.Length==0) continue;
                var rivals=new HFlowContainer{SizeFlagsHorizontal=FillDesk};
                rivals.AddThemeConstantOverride("h_separation",6);
                card.AddChild(rivals);
                foreach(var h in k.Holders)
                {
                    var b=Tap(rivals,$"{h.Name}  {h.Count}",()=>Issue(new OrbitCommand{Nation=_seat,Kind=k.Id,Target=h.Nation}),
                        h.Problem??$"Try to take one of their places: {h.Chance:P0} chance. Either way they get a cause for war against us.");
                    b.Disabled=h.Problem!=null;
                }
            }
        }

        if(a.LostLand>0)
        {
            Copy(_page,$"LOST TO THE SEA     /     {a.LostLand} provinces",15,Parchment,true);
            foreach(var x in a.Land)
            {
                var row=Row(Sheet(_page));
                Copy(row,$"Buy {x.Name} from {x.Seller}    ·    {NationalMoney(x.Price)}",15);
                Tap(row,"Locate",()=>LocateWorld(x.Province));
                Order(row,"Buy",()=>Issue(new BuyLandCommand{Nation=_seat,Province=x.Province}),x.Problem);
            }
        }

        Copy(_page,"WORLD PROJECTS     /     The member that has paid the most leads, and gains half as much again",15,Parchment,true);
        foreach(var p in a.Projects.Where(p=>p.Status=="building" || p.Status=="unstarted" && p.StartProblem==null))
        {
            var card=Sheet(_page,p.Member);
            var row=Row(card);
            Copy(row,p.Name+(p.Status=="unstarted"?"    ·    Not started":$"    ·    {p.Progress:P0}"+(p.Leader==""?"":$"    ·    {p.Leader} leads with {p.LeaderShare:P0}")+(p.Member?$"    ·    We paid {p.OurShare:P0}":"")),15,null,true);
            if(p.Status=="unstarted") Order(row,"Start",()=>Issue(new StartProjectCommand{Nation=_seat,Project=p.Id}),p.StartProblem);
            else if(!p.Member) Order(row,"Join",()=>Issue(new JoinProjectCommand{Nation=_seat,Project=p.Id}),p.JoinProblem);
            else Order(row,p.Pushing?"Stop paying extra":"Pay extra to lead",()=>Issue(new PushProjectCommand{Nation=_seat,Project=p.Id,Enabled=!p.Pushing}),p.PushProblem,p.Pushing);
            if(p.Status=="building") Ribbon(card,p.Progress,Teal);
        }
        Tap(_page,"All world projects",()=>OpenSection("Technology"));
        var past=fresh?a.Reviews.Take(a.Reviews.Length-1).ToArray():a.Reviews.ToArray();
        if(past.Length>0)
        {
            Copy(_page,"EARLIER REVIEWS",15,Parchment,true);
            foreach(var r in past.Reverse()) ShowReview(a,r);
        }
        if(a.News.Length>0) Copy(Sheet(_page),string.Join("\n",a.News),14,InkLight);
    }

    private void Order(Node row,string label,Action act,string? problem,bool on=false)
    {
        var b=Tap(row,label,act,problem??"",on||problem==null);
        b.Disabled=problem!=null;
        b.SizeFlagsVertical=Control.SizeFlags.ShrinkCenter;
    }

    private void ShowReview(AgeDesk a,ReviewView r)
    {
        var card=Sheet(_page,true);
        Copy(card,$"THE WORLD IN {r.Year}",26,Parchment,true);
        var picture=new ReviewMap{CustomMinimumSize=new(0,250),SizeFlagsHorizontal=FillDesk,MouseFilter=Control.MouseFilterEnum.Ignore};
        picture.Show(r.Owners,id=>_map.ProvinceCentre(id),id=>_snap!.Nation(id).Color);
        card.AddChild(picture);
        var cols=Row(card,22);
        var powers=Stack(cols,4);
        double top=r.Powers.Length>0?r.Powers[0].Share:1;
        foreach(var p in r.Powers)
        {
            string from=p.StartRank==0?"new":p.StartRank==p.Rank?"as before":$"was {p.StartRank}";
            Copy(powers,$"{p.Rank}   {p.Name}    ·    {p.Share:P0}    ·    {from}",15,p.Nation==_seat?Parchment:null,true);
            Ribbon(powers,p.Share/Math.Max(1e-9,top),new Color(p.Color).Lightened(.25f));
        }
        var words=Stack(cols,5);
        foreach(var line in r.Lines) Copy(words,line,14);
        if(r.Ours.Length>0)
        {
            Copy(card,"OUR OWN STORY",15,Parchment,true);
            Copy(card,string.Join("  ",r.Ours),15);
        }
    }
}

/// <summary>A small picture of who held what: every province as a dot in its owner's colour.</summary>
public partial class ReviewMap : Control
{
    private (Vector2 At,Color Tone)[] _dots=[];

    public void Show(ImmutableArray<int> owners,Func<int,Vector2> centre,Func<int,string> colour)
    {
        var at=Enumerable.Range(1,owners.Length).Select(centre).ToArray();
        if(at.Length==0) return;
        float x0=at.Min(p=>p.X),x1=at.Max(p=>p.X),y0=at.Min(p=>p.Y),y1=at.Max(p=>p.Y);
        _dots=at.Select((p,i)=>(new Vector2((p.X-x0)/Math.Max(1,x1-x0),(p.Y-y0)/Math.Max(1,y1-y0)),
            owners[i]>0?new Color(colour(owners[i])).Lightened(.12f):UiTheme.AgesBlue29)).ToArray();
        _aspect=(x1-x0)/Math.Max(1,y1-y0);
        QueueRedraw();
    }
    private float _aspect=2;

    public override void _Draw()
    {
        DrawStyleBox(UiTheme.Box(UiTheme.AgesBlue9,UiTheme.AgesBlue25,6,1,0,0),new Rect2(Vector2.Zero,Size));
        var box=Size-new Vector2(24,20);
        if(box.X<=0 || box.Y<=0) return;
        var size=box.X/box.Y>_aspect?new Vector2(box.Y*_aspect,box.Y):new Vector2(box.X,box.X/_aspect);
        var from=(Size-size)/2;
        float r=Math.Max(1.6f,size.X/230);
        foreach(var (at,tone) in _dots) DrawCircle(from+at*size,r,tone);
    }
}
