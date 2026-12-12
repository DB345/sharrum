using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Godot;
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
        var title = new Label { Text = "NATIONS LEDGER", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        title.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));
        head.AddChild(title);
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
        for (int i = 0; i < Columns.Length; i++)
        {
            _tree.SetColumnExpand(i, i == 0 || i == 10);
            _tree.SetColumnClipContent(i, true);
            _tree.SetColumnCustomMinimumWidth(i, ColumnWidths[i]);
        }
        _tree.ColumnTitleClicked += (column, _) =>
        {
            if (column == _sortColumn) _descending = !_descending;
            else { _sortColumn = (int)column; _descending = column is >= 1 and <= 9; }
            Rebuild();
        };
        _tree.ItemActivated += () =>
        {
            if (_tree.GetSelected()?.GetMetadata(0).AsInt32() is int cap and > 0) ProvinceClicked?.Invoke(cap);
        };
        col.AddChild(_tree);
        col.AddChild(new Label { Text = "Click a column to sort. Double-click a nation to view its capital.", Modulate = new Color(1, 1, 1, 0.6f) });
    }

    public void Update(WorldSnapshot snap)
    {
        if (snap.Ledger == _rows && snap.PlayerNation == _player) return;
        _rows = snap.Ledger;
        _player = snap.PlayerNation;
        _capitals = snap.Nations.ToDictionary(n => n.Id, n => n.Capital);
        if (Visible) Rebuild();
    }

    private Dictionary<int, int> _capitals = new();

    public void Rebuild()
    {
        if (_rows.IsDefault) return;
        for (int i = 0; i < Columns.Length; i++)
            _tree.SetColumnTitle(i, Columns[i] + (i == _sortColumn ? (_descending ? " ▼" : " ▲") : ""));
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

        _tree.Clear();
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
            if (r.Nation == _player)
                for (int c = 0; c < Columns.Length; c++) item.SetCustomColor(c, new Color(1f, 0.85f, 0.45f));
        }
    }
}
