using System.Text;
using Meridian.Sim.Content;
using static Meridian.Sim.Economy.EconomyPresentation;

namespace Meridian.Sim.Presentation;

public static class CampaignReport
{
    public static string Narrative(ContentDatabase content, string kind, string facts)
    {
        if (!content.Documents.TryGetValue("events.json", out var stories) || !stories.TryGetProperty(kind, out var story))
            return facts;
        return $"{facts}\n\n{story.GetString()}";
    }

    public static string Summary(WorldSnapshot snap, int followed = 0)
    {
        var rows = snap.Ledger.OrderByDescending(r => r.Gdp).ThenBy(r => r.Nation).ToArray();
        var text = new StringBuilder();
        text.AppendLine($"{snap.Date}    ·    {rows.Length} nations");
        text.AppendLine($"World population {People(rows.Sum(r => r.Population))}    ·    GDP {Money(rows.Sum(r => r.Gdp))}");
        var id = snap.PlayerNation > 0 ? snap.PlayerNation : followed;
        if (id > 0 && id <= snap.Nations.Length)
        {
            text.AppendLine();
            int rank = Array.FindIndex(rows, r => r.Nation == id);
            if (rank < 0) text.AppendLine($"{snap.Nation(id).Name} no longer holds territory.");
            else
            {
                var r = rows[rank];
                text.AppendLine($"{r.Name}    ·    GDP rank {rank + 1} of {rows.Length}");
                text.AppendLine($"{People(r.Population)} people    ·    {r.Provinces} provinces    ·    {r.Techs} technologies");
                text.AppendLine($"GDP {Money(r.Gdp)}    ·    {r.GdpPerCapita:N0} per person    ·    Credit {r.Rating}");
            }
        }
        text.AppendLine().AppendLine("Largest economies");
        foreach (var row in rows.Take(5)) text.AppendLine($"{row.Name}    {Money(row.Gdp)}");
        if (rows.Length != 0)
        {
            text.AppendLine().AppendLine($"Largest population    {rows.MaxBy(r => r.Population)!.Name}");
            text.AppendLine($"Highest GDP per person    {rows.MaxBy(r => r.GdpPerCapita)!.Name}");
        }
        return text.ToString().TrimEnd();
    }
}
