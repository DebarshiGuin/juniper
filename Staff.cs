using Microsoft.EntityFrameworkCore;
using static Calendar;

static class Staff
{
    public static bool Guest(HttpContext ctx) => ctx.User.IsInRole("Guest");
    public static object Identity(HttpContext ctx) => new { username = ctx.User.Identity!.Name, guest = Guest(ctx) };

    public static async Task<IResult> List(HttpContext ctx, Schedule db, string from, string to,
        int? providerId, string? status)
    {
        if (!Day(from, out var first) || !Day(to, out var last) || first > last || (last-first).Days > 365
            || providerId.HasValue && !Known(providerId.Value)
            || status is not (null or "all" or "active" or "cancelled" or "completed"))
            return Error("Check the advisor, status and dates. Select up to one year.");
        var visits = await db.Reservations.AsNoTracking().Where(x => x.Service != null &&
            x.Start >= first && x.Start < last.AddDays(1) && (!providerId.HasValue || x.Advisor == providerId))
            .OrderBy(x => x.Start).ToListAsync();
        var guest = Guest(ctx);
        var now = Now;
        var rows = visits.Select(v => new {
            v.Id, providerId = v.Advisor, serviceId = v.Service, startsAt = v.Start,
            customerName = guest && !v.Sample ? "Website visitor" : v.Label,
            email = guest && !v.Sample ? "" : v.Email,
            status = v.Released ? "cancelled" : v.Start <= now ? "completed" : "active",
            canCancel = !v.Released && v.Start > now && (!guest || v.Sample)
        }).ToList();
        return Results.Ok(new {
            counts = new { total = rows.Count, upcoming = rows.Count(x => x.status == "active"),
                completed = rows.Count(x => x.status == "completed"), cancelled = rows.Count(x => x.status == "cancelled") },
            appointments = rows.Where(x => status is null or "all" || x.status == status)
        });
    }

    public static async Task<IResult> Change(int id, bool block, HttpContext ctx, Schedule db)
    {
        var row = await db.Reservations.SingleOrDefaultAsync(x => x.Id == id);
        if (row == null || (row.Service == null) != block || Guest(ctx) && !row.Sample)
            return Error("That reservation is unavailable to this account.", 404);
        return await Release(row, db);
    }

    public static async Task<IResult> Blocks(HttpContext ctx, int providerId, string date, Schedule db)
    {
        if (!Known(providerId) || !Day(date, out var day) || !InRange(day)) return Error("Check the date and advisor.");
        var guest = Guest(ctx);
        var now = Now;
        var blocks = await db.Reservations.Where(x => x.Service == null && x.Advisor == providerId && !x.Released &&
            x.Start >= day && x.Start < day.AddDays(1)).OrderBy(x => x.Start)
            .Select(x => new { x.Id, startsAt = x.Start, reason = guest ? "Blocked in the demo" : x.Label,
                canRelease = x.Start > now && (!guest || x.Sample) }).ToListAsync();
        return Results.Ok(new { blocks });
    }

    public static async Task<IResult> Block(HttpContext ctx, BlockRequest input, Schedule db)
    {
        var guest = Guest(ctx);
        var reason = guest ? "Blocked in the demo" : input.Reason?.Trim();
        if (!ValidLabel(reason) || !ValidSlot(input.ProviderId, input.StartsAt, out var start))
            return Error("Choose a valid future slot and a short reason.");
        var row = new Reservation { Advisor = input.ProviderId, Start = start, Label = reason!, Sample = guest };
        if (!await db.Claim(row)) return Conflict();
        return Results.Json(new { row.Id, startsAt = start }, statusCode: 201);
    }
}
