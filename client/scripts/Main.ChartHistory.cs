using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Godot;
using File = System.IO.File;

namespace Meridian.Client;

/// <summary>Last observed monthly values for the current seat. Only the local viewer reads this cache.</summary>
public partial class Main
{
    private sealed record Observation(int Month, double Cash, double Debt, double Inflation, double Currency,
        double Growth, double People, double Jobs, double Output);
    private sealed record ChartHistory(string Fingerprint, int Nation, Observation[] Months);
    private static ChartHistory? _pendingHistory;
    private readonly List<Observation> _accounts = new();
    // A LAN host may offer the same country and month as the paused local game.
    private (int Nation, Observation[] Months)? _parkedLocal;
    private bool _realEconomy;

    private static string Fingerprint(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }

    private static bool WriteHistory(string path, int nation, Observation[] months)
    {
        var file = path + ".charts.json";
        try
        {
            if (nation <= 0 || months.Length == 0) { File.Delete(file); return true; }
            var cache = new ChartHistory(Fingerprint(path), nation, months);
            File.WriteAllBytes(file + ".tmp", JsonSerializer.SerializeToUtf8Bytes(cache));
            File.Move(file + ".tmp", file, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    private static ChartHistory? ReadHistory(string path)
    {
        var file = path + ".charts.json";
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length > 65536) return null;
            var cache = JsonSerializer.Deserialize<ChartHistory>(File.ReadAllBytes(file));
            if (cache?.Months is not { Length: >0 and <=36 } || cache.Fingerprint != Fingerprint(path)) return null;
            int previous = 0;
            foreach (var point in cache.Months)
            {
                if (point == null || point.Month <= previous) return null;
                previous = point.Month;
            }
            return cache;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    private void TrackAccounts()
    {
        var s = _snap!;
        if (s.Finance is not {} f || s.PlayerEconomy is not {} e || s.Industry is not {} industry) return;
        int month = s.Date.Year*12+s.Date.Month-1;
        if (_pendingHistory is {} history)
        {
            _pendingHistory = null;
            if (history.Nation == s.PlayerNation && history.Months[^1].Month <= month)
                _accounts.AddRange(history.Months);
        }
        if (_accounts.Count>0 && _accounts[^1].Month>month) _accounts.Clear();
        var entry = new Observation(month,f.Closing,f.Debt,f.Inflation,f.Currency,e.Growth,
            e.Population/1e6,industry.Employment/1e6,industry.Industries.Sum(x=>x.Output));
        if (_accounts.Count>0 && _accounts[^1].Month==month) _accounts[^1]=entry;
        else _accounts.Add(entry);
        if (_accounts.Count>36) _accounts.RemoveAt(0);
    }
}
