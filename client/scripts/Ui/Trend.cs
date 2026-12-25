using Godot;

namespace Meridian.Client.Ui;

/// <summary>A bounded record of monthly observations. No interpolation over missed months.</summary>
internal partial class Trend : Control
{
    private readonly List<(int Month, double Value)> _values = new();
    private string _name = "";
    private Func<double, string> _format = null!;

    internal void Configure(Node body, string name, Func<double, string> format)
    {
        _name = name;
        _format = format;
        CustomMinimumSize = new(0, 29);
        body.AddChild(this);
        Tooltips.Attach(this, () => _values.Count == 0 ? null :
            string.Join("\n", _values.TakeLast(12).Select(v => $"{v.Month/12}-{v.Month%12+1:00}   {_format(v.Value)}")));
    }

    internal void ClearHistory()
    {
        _values.Clear();
        QueueRedraw();
    }

    internal void Observe(int month, double value)
    {
        if (_values.Count > 0 && month < _values[^1].Month) _values.Clear();
        if (_values.Count > 0 && month == _values[^1].Month)
        {
            if (_values[^1].Value == value) return;
            _values.RemoveAt(_values.Count - 1);
        }
        _values.Add((month, value));
        _values.RemoveAll(v => v.Month < month - 11);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_values.Count == 0) return;
        var end = _values[^1];
        var start = _values[0];
        var text = _values.Count == 1 ? $"{_name} trend begins next month" :
            $"{_name}  ·  {end.Month - start.Month + 1} mo    {_format(start.Value)} → {_format(end.Value)}";
        DrawString(UiTheme.Regular, new(0,19), text, HorizontalAlignment.Left, -1, 13, UiTheme.Muted);
        if (_values.Count == 1) return;
        double low = _values.Min(v => v.Value), high = _values.Max(v => v.Value);
        float left = UiTheme.Regular.GetStringSize(text, fontSize:13).X + 18;
        if (left >= Size.X - 30) return;
        Vector2 previous = default;
        int last = -1;
        foreach (var (month, value) in _values)
        {
            var point = new Vector2(Mathf.Lerp(left, Size.X-5, (month-start.Month)/(float)(end.Month-start.Month)),
                high == low ? 14 : 24 - 20*(float)((value-low)/(high-low)));
            if (month == last + 1) DrawLine(previous, point, UiTheme.Gold, 2, true);
            DrawCircle(point, 2, UiTheme.Text);
            previous = point;
            last = month;
        }
    }
}
