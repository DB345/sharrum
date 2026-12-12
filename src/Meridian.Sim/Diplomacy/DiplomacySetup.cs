namespace Meridian.Sim.Diplomacy;

/// <summary>Builds the 1999 diplomatic world: blocs, treaties, historic opinions, the Council's permanent seats, influence and rivals.</summary>
public static class DiplomacySetup
{
    public static void Initialize(Simulation sim)
    {
        var s = sim.State;
        var cat = DiplomacyCatalog.For(sim.Content);
        var p = DiplomacyParams.For(sim.Content);
        var w = s.Diplomacy;
        int today = s.Clock.Date.DayNumber;
        w.StartDay = today;

        // Internal 1999 references → nation ids (never shown).
        var byRef = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var c in sim.Map.Countries)
        {
            var n = s.Nations.FirstOrDefault(x => x.StartCountry == c.Id && x.Exists);
            if (n is not null) byRef[c.RealRef] = n.Id;
        }
        int Id(string r) => byRef.TryGetValue(r, out var id) ? id : 0;

        foreach (var n in s.Nations) n.Diplomacy.Influence = p.InfluenceStart;

        foreach (var b in cat.Blocs)
        {
            var members = b.Members.Select(Id).Where(x => x > 0).Distinct().OrderBy(x => x).ToList();
            if (members.Count < 2) continue;
            int leader = Id(b.Leader);
            var bloc = new BlocState
            {
                Id = w.NextId++, Name = b.Name, Short = b.Short, Kind = b.Kind, Color = b.Color, Description = b.Description, Members = members,
                Leader = members.Contains(leader) ? leader : 0, Continents = b.Continents.ToList(), Subregions = b.Subregions.ToList(),
                MutualDefense = b.MutualDefense, CommonMarket = b.CommonMarket, DemocracyOnly = b.DemocracyOnly, Unanimous = b.Unanimous,
                Opinion = b.Opinion, Research = b.Research, Founded = today,
            };
            if (bloc.Leader == 0) bloc.Leader = DiplomacyActions.NewLeader(s, bloc);
            w.Blocs.Add(bloc);
        }

        foreach (var t in cat.Treaties)
        {
            int a = Id(t.A), b = Id(t.B);
            if (a == 0 || b == 0 || a == b) continue;
            if (!DiplomacyCatalog.Directed(t.Kind) && a > b) (a, b) = (b, a);
            int years = t.Kind switch { "non_aggression" => p.NonAggressionYears, "research" => p.ResearchYears, _ => 0 };
            w.Treaties.Add(new Treaty { Kind = t.Kind, A = a, B = b, Since = today, Until = years > 0 ? today + (int)(years * 365.25) : 0 });
        }
        w.Treaties.Sort((x, y) => x.A != y.A ? x.A.CompareTo(y.A) : x.B != y.B ? x.B.CompareTo(y.B) : string.CompareOrdinal(x.Kind, y.Kind));

        foreach (var h in cat.History)
        {
            int a = Id(h.A), b = Id(h.B);
            if (a != 0 && b != 0 && a != b) w.History.Add(new HistoricOpinion { A = Math.Min(a, b), B = Math.Max(a, b), Opinion = h.Opinion });
        }

        w.Council.Permanent = cat.Permanent.Select(Id).Where(x => x > 0).ToList();
        w.Council.NextSessionDay = today + (int)Math.Round(p.CouncilSessionMonths * 30.44);
        DiplomacyModel.Touch(s);

        // Rivals: the trade setup's stand-in is replaced by a choice that also weighs history and alliances.
        foreach (var n in s.Nations) DiplomacyActions.AssignRivals(s, n.Id, Array.Empty<(string, int)>());
        var rivals = s.Nations.Where(n => n.Exists).Select(n => (n.Id, DiplomacyActions.BestRivals(sim, n.Id))).ToList();
        foreach (var (id, list) in rivals)
        {
            DiplomacyActions.AssignRivals(s, id, list);
            s.Nation(id).Diplomacy.RivalsChangedDay = today; // the 1999 choice stands until the first review
        }
        DiplomacyModel.Touch(s);
        s.EconomyRevision++;

        DiplomacySystem.ApplyEffects(sim);
    }
}
