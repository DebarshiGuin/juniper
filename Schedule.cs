using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

record Option(int Id, string Name, string Description);
record Request(int ProviderId, int ServiceId, string? StartsAt, string? CustomerName, string? Email);
record Cancellation(string? Reference);
record BlockRequest(int ProviderId, string? StartsAt, string? Reason);

class Reservation
{
    public int Id { get; set; }
    public int Advisor { get; set; }
    public int? Service { get; set; } // null for time off
    public DateTime Start { get; set; }
    public string Label { get; set; } = "";
    public string? Email { get; set; }
    public string? Digest { get; set; }
    public bool Sample { get; set; }
    public bool Released { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

class Schedule(DbContextOptions<Schedule> options) : DbContext(options)
{
    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var r = model.Entity<Reservation>();
        r.Property(x => x.Label).HasMaxLength(100);
        r.Property(x => x.Email).HasMaxLength(254);
        r.Property(x => x.Digest).HasMaxLength(64);
        r.HasIndex(x => new { x.Advisor, x.Start }).IsUnique().HasFilter("[Released] = 0");
        r.HasIndex(x => x.Digest).IsUnique().HasFilter("[Digest] IS NOT NULL");
        r.HasIndex(x => x.Start);
    }

    public async Task<bool> Claim(Reservation reservation)
    {
        Reservations.Add(reservation);
        try { await SaveChangesAsync(); return true; }
        catch (DbUpdateException ex) when (
            ex.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 2067 } or
                Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            Entry(reservation).State = EntityState.Detached;
            return false;
        }
    }

    public async Task Populate()
    {
        var today = Calendar.Now.Date;
        if (await Reservations.AnyAsync(x => x.Sample && x.Start >= today)) return;
        var names = new[] { "Ananya Roy", "Kabir Khan", "Meera Iyer", "Rohan Das",
            "Zoya Ali", "Arjun Nair", "Ishita Sen", "Kavya Shah", "Aman Singh" };
        var day = today;
        for (int i = 0; i < names.Length; i++)
        {
            if (i % 3 == 0) do { day = day.AddDays(1); } while (!Calendar.Weekday(day));
            await Claim(new Reservation {
                Start = day.AddHours(10 + (i % 3) * 2), Advisor = i % 3 + 1,
                Label = names[i], Email = $"sample{i}@example.com", Service = (i + i/3) % 3 + 1, Sample = true
            });
        }
    }
}

static class Calendar
{
    public const string Zone = "Asia/Kolkata";
    // Reservations store local clock readings. Never use the hosting server's local zone.
    static readonly TimeZoneInfo Local = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "India Standard Time" : Zone);
    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Local);
    public static readonly Option[] Services = [
        new(1, "First consultation", "Starting a home bakery or a small shop? Identify your first customers and plan a trial sale."),
        new(2, "Strategy session", "Compare selling on a marketplace with taking orders directly on WhatsApp. Work out the costs for each."),
        new(3, "Progress review", "Review recent orders, repeat customers and expenses. Pick one change to try next month.")
    ];
    public static readonly Option[] Advisors = [
        new(1, "Nandini Sen", "Nandini helps first-time founders test a business idea with customers in their neighbourhood."),
        new(2, "Arjun Mehta", "Arjun works with independent retailers on pricing, delivery costs and online orders."),
        new(3, "Farah Khan", "Farah helps small teams track repeat orders and plan for busy periods such as Durga Puja.")
    ];
    public static bool Known(int id) => Advisors.Any(x => x.Id == id);
    public static bool Weekday(DateTime day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
    public static bool Day(string? text, out DateTime day) =>
        DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)
        && day.Year is >= 1900 and < 9999;
    public static bool InRange(DateTime day) => day.Date >= Now.Date && day.Date <= Now.Date.AddDays(30);
    public static bool ValidSlot(int advisor, string? input, out DateTime start) =>
        DateTime.TryParseExact(input, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out start)
        && Known(advisor) && InRange(start) && Weekday(start) && start > Now
        && start.Hour is >= 9 and < 17 && start.Minute % 30 == 0 && start.Second == 0;
    public static bool ValidLabel(string? value) =>
        value is { Length: >= 2 and <= 100 } && !value.Any(char.IsControl);
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static IResult Error(string message, int status = 400) => Results.Json(new { message }, statusCode: status);
    public static IResult Conflict() => Error("Someone just reserved that time. Pick another opening.", 409);

    public static async Task<IResult> Next(Schedule db)
    {
        var now = Now;
        var end = now.Date.AddDays(31);
        var taken = await db.Reservations.Where(x => !x.Released && x.Start > now && x.Start < end)
            .Select(x => new { x.Start, x.Advisor }).ToListAsync();
        var occupied = taken.Select(x => (x.Start, x.Advisor)).ToHashSet();
        for (var date = now.Date; date < end; date = date.AddDays(1))
        {
            if (!Weekday(date)) continue;
            for (var t = date.AddHours(9); t.Hour < 17; t = t.AddMinutes(30))
            {
                if (t <= now) continue;
                foreach (var advisor in Advisors)
                    if (!occupied.Contains((t, advisor.Id)))
                        return Results.Ok(new { id = advisor.Id, time = t, date = DateOnly.FromDateTime(date) });
            }
        }
        return Results.Ok(new { id = 0 });
    }

    public static async Task<IResult> Availability(int providerId, string date, Schedule db)
    {
        if (!Known(providerId) || !Day(date, out var day) || !InRange(day))
            return Error("Choose an advisor and a date within the next 30 days.");
        var taken = await db.Reservations.Where(x => x.Advisor == providerId && !x.Released &&
            x.Start >= day && x.Start < day.AddDays(1)).Select(x => x.Start).ToListAsync();
        var now = Now;
        var slots = Enumerable.Range(0, Weekday(day) ? 16 : 0)
            .Select(i => day.AddMinutes(540 + i * 30))
            .Select(t => new { startsAt = t, available = t > now && !taken.Contains(t) });
        return Results.Ok(new { date, providerId, slots });
    }

    public static async Task<IResult> Book(Request input, Schedule db)
    {
        if (!ValidSlot(input.ProviderId, input.StartsAt, out var start) || !Services.Any(x => x.Id == input.ServiceId))
            return Error("Choose a valid service and a future weekday opening.");
        var name = input.CustomerName?.Trim();
        var email = input.Email?.Trim();
        if (!ValidLabel(name)) return Error("Enter a name between 2 and 100 characters.");
        if (email is not { Length: > 3 and <= 254 } || email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) ||
            !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email || !parsed.Host.Contains('.') ||
            parsed.Host.EndsWith(".test", StringComparison.OrdinalIgnoreCase))
            return Error("Use a valid email such as guest@example.com.");
        var reference = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var row = new Reservation { Advisor = input.ProviderId, Service = input.ServiceId, Start = start,
            Label = name!, Email = email, Digest = Hash(reference) };
        if (!await db.Claim(row)) return Conflict();
        return Results.Json(new { reference, startsAt = start, input.ProviderId, input.ServiceId }, statusCode: 201);
    }

    public static async Task<IResult> Cancel(Cancellation input, Schedule db)
    {
        var key = input.Reference?.Trim().ToUpperInvariant();
        if (key?.Length != 32 || !key.All(Uri.IsHexDigit)) return Error("Enter all 32 characters of your reference.");
        var digest = Hash(key);
        var row = await db.Reservations.SingleOrDefaultAsync(x => x.Digest == digest);
        return await Release(row, db);
    }

    public static async Task<IResult> Release(Reservation? row, Schedule db)
    {
        if (row == null) return Error("No matching reservation was found.", 404);
        if (!row.Released)
        {
            if (row.Start <= Now) return Error("Only future reservations can be changed.", 409);
            row.Released = true;
            await db.SaveChangesAsync();
        }
        return Results.Ok(new { message = "Reservation cancelled. The time is available again." });
    }
}
