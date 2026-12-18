using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Meridian.Sim;
using Meridian.Sim.Commands;
using Meridian.Sim.Persistence;
using Meridian.Sim.Presentation;

namespace Meridian.Client;

/// <summary>One request in flight. Only the Godot thread consumes completed frames.</summary>
internal sealed class CampaignLink : IDisposable
{
    private readonly HttpClient _http;
    private readonly Queue<ICommand?> _orders = new();
    private Task<CampaignFrame>? _request;
    private sealed record Hover(ICommand Command, TaskCompletionSource<MovementPreview> Reply);
    private Hover? _queued, _sent;
    private double _delay;

    // A quick sweep across the map replaces waiting previews. Real orders have priority.
    public Task<MovementPreview> Preview(ICommand command)
    {
        _queued?.Reply.TrySetCanceled();
        _queued = new Hover(command, new(TaskCreationOptions.RunContinuationsAsynchronously));
        return _queued.Reply.Task;
    }
    private int _revision = -1;
    public WorldSnapshot? World { get; private set; }
    public PlayerView? Status { get; private set; }
    public string? Message { get; private set; }
    public bool Failed { get; private set; }

    public CampaignLink(Uri host, string key, string content)
    {
        _http = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = false
        }) { BaseAddress = host, Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.Add("X-Seat", key);
        _http.DefaultRequestHeaders.Add("X-Content", content);
    }

    public void Send(ICommand? command)
    {
        if (World == null || Failed) return;
        if (command == null && _orders.Contains(null)) return;
        _orders.Enqueue(command);
    }

    private async Task<CampaignFrame> Fetch(PlayerOrder order)
    {
        using var response = await _http.PostAsJsonAsync("/campaign", order, SimJson.Campaign).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidOperationException("Check your seat code.");
        if (response.StatusCode == HttpStatusCode.Conflict) throw new InvalidOperationException("Host and client content must match.");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<CampaignFrame>(SimJson.Campaign).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Empty host response.");
    }

    public void Pump(double delta)
    {
        if (_request != null)
        {
            if (!_request.IsCompleted) return;
            try
            {
                var frame = _request.GetAwaiter().GetResult();
                if (_sent != null)
                {
                    if (frame.Preview != null) _sent.Reply.TrySetResult(frame.Preview);
                    else _sent.Reply.TrySetCanceled();
                }
                if (Failed || frame.Status.Revision != _revision || frame.Status.Error != null)
                    Message = frame.Status.Error;
                if (Status != null && Status.Date != frame.Status.Date && _orders.Count > 0)
                {
                    _orders.Clear();
                    Message = "Month changed. Review pending orders.";
                }
                Failed = false;
                Status = frame.Status;
                World = frame.World ?? World;
                _revision = Status.Revision;
            }
            catch (Exception e)
            {
                _sent?.Reply.TrySetCanceled();
                _queued?.Reply.TrySetCanceled();
                _queued = null;
                Failed = true;
                _orders.Clear();
                Message = e.Message;
            }
            _request = null;
            _sent = null;
            _delay = Failed ? 3 : 1;
        }
        _delay -= delta;
        if (_orders.TryDequeue(out var command))
            _request = Fetch(new PlayerOrder(command == null ? "ready" : "command", _revision, Command: command));
        else if (_queued != null && !Failed)
        {
            _sent = _queued;
            _queued = null;
            _request = Fetch(new PlayerOrder("preview", _revision, Command: _sent.Command));
        }
        else if (_delay <= 0)
            _request = Fetch(new PlayerOrder("view", _revision));
    }

    public void Dispose()
    {
        _sent?.Reply.TrySetCanceled();
        _queued?.Reply.TrySetCanceled();
        _http.Dispose();
    }
}
