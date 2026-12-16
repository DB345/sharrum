using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Godot;
using static Meridian.Sim.Economy.EconomyPresentation;
using Meridian.Sim.Presentation;

namespace Meridian.Client.Ui;

/// <summary>
/// The nations ledger: one sortable row per living nation. Click a column header to sort (again to reverse);
/// double-click a row to jump to its capital. Later phases add columns (GDP, population, military).
/// </summary>
public partial class Ledger : PanelContainer
{
    public event Action<int>? ProvinceClicked;
    public event Action? CloseRequested;

    private WorldSnapshot? _snapshot;
    private int _page;
    private readonly string[][] _titles =
    {
        Columns,
        new[] { "Corporation", "Sector", "Home", "Revenue", "Profit", "Wealth", "Markets", "Concessions" },
        new[] { "Resource", "Price index", "Supply", "Demand", "Traded", "Unmet", "Nations short" },
        new[] { "Bloc", "Type", "Leader", "Members", "Founded", "Area" }
    };
    private Tree _tree = null!;
    private ImmutableArray<LedgerNationRow> _rows;
    private int _sortColumn = 1;
    private bool _descending = true;
    private int _player;
    private static readonly string[] Columns = { "Nation", "Population", "GDP", "Per person", "Tier", "Stability", "Rating", "Era", "Techs", "Provinces", "Capital" };
    private static readonly int[] ColumnWidths = { 150, 95, 95, 90, 125, 75, 60, 120, 55, 80, 120 };
    public const int Width = 1080;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 520);
        var style = new StyleBoxFlat { BgColor = new Color(0.09f, 0.1f, 0.13f, 0.98f), BorderColor = new Color(0.55f, 0.5f, 0.35f) };
        style.SetBorderWidthAll(1);
        style.SetContentMarginAll(10);
        AddThemeStyleboxOverride("panel", style);
        var col = new VBoxContainer();
        AddChild(col);
        var head = new HBoxContainer();
        col.AddChild(head);
        var title = new Label { Text = "LEDGER", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        title.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));
        head.AddChild(title);
        var group = new ButtonGroup();
        foreach (string name in new[] { "Nations", "Corporations", "Resources", "Blocs" })
        {
            int page = group.GetButtons().Count;
            var tab = new Button { Text = name, ToggleMode = true, ButtonGroup = group, ButtonPressed = page == 0, FocusMode = FocusModeEnum.None };
            tab.Pressed += () =>
            {
                _page = page;
                _sortColumn = page switch { 1 or 3 => 3, 2 => 5, _ => 1 };
                _descending = true;
                Rebuild();
            };
            head.AddChild(tab);
        }
        var close = new Button { Text = "Close (L)", FocusMode = FocusModeEnum.None };
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(close);

        _tree = new Tree
        {
            Columns = Columns.Length,
            ColumnTitlesVisible = true,
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
        };
        _tree.ColumnTitleClicked += (column, _) =>
        {
            if (column == _sortColumn) _descending = !_descending;
            else { _sortColumn = (int)column; _descending = column is >= 1 and <= 9; }
            Rebuild();
        };
        _tree.ItemActivated += () =>
        {
            if (_tree.GetSelected()?.GetMetadata(0).AsInt32() is int cap and > 0) { Hide(); ProvinceClicked?.Invoke(cap); }
        };
        col.AddChild(_tree);
        col.AddChild(new Label { Text = "Click to sort. Double-click a nation, company or bloc for its capital. Resource prices use 1999 = 100.", Modulate = new Color(1, 1, 1, 0.6f) });
    }

    public void Update(WorldSnapshot snap)
    {
        bool unchanged = _snapshot != null && _page switch
        {
            1 => ReferenceEquals(_snapshot.CorporationsWorld, snap.CorporationsWorld),
            2 => ReferenceEquals(_snapshot.Market, snap.Market),
            3 => ReferenceEquals(_snapshot.DiplomacyWorld, snap.DiplomacyWorld),
            _ => snap.Ledger == _rows && snap.PlayerNation == _player
        };
        _snapshot = snap;
        if (unchanged && snap.Ledger == _rows && snap.PlayerNation == _player) return;
        _rows = snap.Ledger;
        _player = snap.PlayerNation;
        _capitals = snap.Nations.ToDictionary(n => n.Id, n => n.Capital);
        if (Visible) Rebuild();
    }

    private Dictionary<int, int> _capitals = new();

    public void Rebuild()
    {
        if (_rows.IsDefault) return;
        var titles = _titles[_page];
        _tree.Clear();
        _tree.Columns = titles.Length;
        for (int i = 0; i < titles.Length; i++)
        {
            _tree.SetColumnExpand(i, i == 0 || i == 10 || _page != 0);
            _tree.SetColumnClipContent(i, true);
            _tree.SetColumnCustomMinimumWidth(i, _page == 0 ? ColumnWidths[i] : i == 0 ? 210 : 104);
            _tree.SetColumnTitle(i, titles[i] + (i == _sortColumn ? (_descending ? " ▼" : " ▲") : ""));
        }
        if (_page != 0) { Comparisons(_snapshot!); return; }
        IComparable Key(LedgerNationRow r) => _sortColumn switch
        {
            1 => r.Population,
            2 => r.Gdp,
            3 => r.GdpPerCapita,
            4 => r.Tier,
            5 => r.Stability,
            6 => -r.RatingRank,
            7 => r.Era,
            8 => r.Techs,
            9 => r.Provinces,
            10 => r.Capital,
            _ => r.Name,
        };
        var sorted = _descending
            ? _rows.OrderByDescending(Key).ThenBy(r => r.Name, StringComparer.Ordinal)
            : _rows.OrderBy(Key).ThenBy(r => r.Name, StringComparer.Ordinal);

        var root = _tree.CreateItem();
        foreach (var r in sorted)
        {
            var item = _tree.CreateItem(root);
            item.SetText(0, r.Name);
            item.SetText(1, Meridian.Sim.Economy.EconomyPresentation.People(r.Population));
            item.SetText(2, Meridian.Sim.Economy.EconomyPresentation.Money(r.Gdp));
            item.SetText(3, r.GdpPerCapita.ToString("N0") + " $");
            item.SetText(4, r.TierName);
            item.SetText(5, r.Stability.ToString("+0.00;-0.00;0.00"));
            item.SetText(6, r.Rating);
            item.SetText(7, r.EraName);
            item.SetText(8, r.Techs.ToString("N0"));
            item.SetText(9, r.Provinces.ToString("N0"));
            item.SetText(10, r.Capital);
            foreach (int c in new[] { 1, 2, 3, 5, 8, 9 }) item.SetTextAlignment(c, HorizontalAlignment.Right);
            item.SetTextAlignment(6, HorizontalAlignment.Center);
            item.SetMetadata(0, _capitals.GetValueOrDefault(r.Nation));
            for (int i = 0; i < Columns.Length; i++)
            {
                var breakdown = FigureDetails.Nation(_snapshot!, r, i);
                item.SetTooltipText(i, $"{r.Name}   ·   {Columns[i]}   {item.GetText(i)}\n{Tooltips.Describe(breakdown)}");
            }
            if (r.Nation == _player)
                for (int c = 0; c < Columns.Length; c++) item.SetCustomColor(c, new Color(1f, 0.85f, 0.45f));
        }
    }

    private void Comparisons(WorldSnapshot snap)
    {
        var rows = new List<(int Capital, IComparable[] Cells, string Tip)>();
        if (_page == 1 && snap.CorporationsWorld is { } world)
            foreach (var c in world.Corporations)
                rows.Add((_capitals.GetValueOrDefault(c.Home),
                    [c.Name, world.Sectors[c.Sector].Name, c.Home > 0 ? snap.Nation(c.Home).Name : "Independent",
                        c.Revenue, c.Profit, c.Wealth, c.Presences, c.Concessions], c.Personality + "\n" + Tooltips.Describe(FigureDetails.Company(c))));
        if (_page == 2 && snap.Market is { } market)
            foreach (var g in market.Goods)
                rows.Add((0, [g.Name, g.PriceIndex * 100, g.Supply, g.Demand, g.Traded, g.Unmet, g.NationsShort],
                    $"Price {g.Price:G4} bn per unit • 1999 base {g.BasePrice:G4} • annual volumes\n{Tooltips.Describe(FigureDetails.Market(g))}"));
        if (_page == 3 && snap.DiplomacyWorld is { } diplomacy)
            foreach (var b in diplomacy.Blocs)
                rows.Add((_capitals.GetValueOrDefault(b.Leader), [b.Name, b.Kind, b.LeaderName, b.Members.Length,
                    b.Founded.ToString(), b.Area], Tooltips.Describe(FigureDetails.Bloc(b, snap))));
        var sorted = _descending ? rows.OrderByDescending(r => r.Cells[_sortColumn]) : rows.OrderBy(r => r.Cells[_sortColumn]);
        var root = _tree.CreateItem();
        foreach (var row in sorted.ThenBy(r => r.Cells[0]))
        {
            var item = _tree.CreateItem(root);
            item.SetMetadata(0, row.Capital);
            for (int i = 0; i < row.Cells.Length; i++)
            {
                var cell = row.Cells[i];
                string text = cell is double v ? _page == 1 ? Money(v) : v.ToString("N2") : cell.ToString()!;
                item.SetText(i, text);
                item.SetTooltipText(i, text + "\n" + row.Tip);
                if (cell is int or double) item.SetTextAlignment(i, HorizontalAlignment.Center);
            }
        }
    }
}
