using System.Net;
using System.Text.Json;
using Meridian.Sim.Persistence;
using System.Security.Cryptography;
using Meridian.Sim;
using Meridian.Sim.Content;

namespace Meridian.Headless;

internal static class MultiplayerHost
{
    public static int Run(string[] args, string contentDir)
    {
        if (args.Length is < 2 or > 3 || !IPAddress.TryParse(args.ElementAtOrDefault(2) ?? "127.0.0.1", out var address)
            || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            Console.Error.WriteLine("Usage: --host nationId,nationId[,more...] [local-IP]");
            return 2;
        }
        var sim = Simulation.NewGame(ContentLoader.Load(contentDir), 1);
        MultiplayerSession session;
        try
        {
            session = new MultiplayerSession(sim, args[1].Split(',').Select(x => int.TryParse(x, out int n) ? n : 0).ToArray());
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
        var keys = sim.State.HumanNations.ToDictionary(_ => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(address, 5080);
            k.Limits.MaxRequestBodySize = 16384;
        });
        builder.Services.AddResponseCompression();
        using var app = builder.Build();
        app.UseResponseCompression();
        using var reader = new StreamReader(typeof(MultiplayerHost).Assembly.GetManifestResourceStream("Meridian.Headless.Lobby.html")!);
        string html = reader.ReadToEnd();
        app.MapGet("/", () => Results.Content(html, "text/html"));
        app.MapPost("/play", (HttpContext ctx, PlayerOrder? order) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            if (!keys.TryGetValue(ctx.Request.Headers["X-Seat"].ToString(), out var id)) return Results.Unauthorized();
            return Results.Ok(session.Visit(id, order?.Action == "view" ? null : order));
        });
        app.MapPost("/campaign", async (HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            if (!keys.TryGetValue(ctx.Request.Headers["X-Seat"].ToString(), out var id)) return Results.Unauthorized();
            if (ctx.Request.Headers["X-Content"].ToString() != sim.Content.ContentHash) return Results.Conflict();
            try
            {
                var order = await ctx.Request.ReadFromJsonAsync<PlayerOrder>(SimJson.Campaign);
                if (order == null) return Results.BadRequest();
                return Results.Json(session.Exchange(id, order), SimJson.Campaign);
            }
            catch (JsonException) { return Results.BadRequest(); }
        });
        app.Start();
        Console.WriteLine($"Private campaign at {app.Urls.First()} — share each secret only with its player.");
        foreach (var (key, id) in keys) Console.WriteLine($"{sim.State.Nation(id).Name} [{id}] {key}");
        app.WaitForShutdown();
        return 0;
    }
}
