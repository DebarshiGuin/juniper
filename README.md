<div align="center">
  <img src="wwwroot/assets/mark.svg" width="52" alt="">
  <h1>Juniper</h1>
  <p><strong>Appointment booking and staff scheduling for a small advisory practice</strong></p>
  <p>
    <a href="https://github.com/DebarshiGuin/juniper/actions/workflows/ci.yml"><img alt="Build, test and deployment status" src="https://github.com/DebarshiGuin/juniper/actions/workflows/ci.yml/badge.svg?branch=main"></a>
    <img alt="ASP.NET Core 10" src="https://img.shields.io/badge/ASP.NET_Core-10-512BD4?style=flat">
    <img alt="Entity Framework Core" src="https://img.shields.io/badge/EF_Core-10-10684f?style=flat">
    <img alt="SQLite and SQL Server" src="https://img.shields.io/badge/SQLite_%2B_SQL_Server-163e38?style=flat">
    <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/License-MIT-42664c?style=flat"></a>
  </p>
</div>

<!-- juniper-links -->
**[Live demo](https://juniper.doasp.net/)** · [Run locally](#run-locally) · [Architecture](docs/architecture.md) · [API](docs/api.md) · [Deployment](docs/deployment.md)
<!-- /juniper-links -->

Visitors can choose an advisor, book a 30-minute appointment and cancel with a private reference. Staff manage appointments and block time on the same calendar.

**Try the demo** · [Book a session](https://juniper.doasp.net/#booking) using fictional details such as `visitor@example.com`. Times are shown in Alberta local time. Save the reference on the confirmation screen, then [cancel the booking](https://juniper.doasp.net/#manage) to free the slot. The demo sends no email.

![Juniper home page with the next available appointment and a link to choose a time](docs/images/home.png)

If two people choose the same slot, the database accepts one reservation. The API returns **409 Conflict** to the other visitor and the booking page refreshes the available times.

## Explore the app

| Customer booking | Staff availability |
| :--- | :--- |
| [![Session picker, available times and contact form](docs/images/booking.png)](docs/images/booking.png) | [![Advisor availability with a blocked slot](docs/images/hours.png)](docs/images/hours.png) |
| Choose a service, compare openings and save the confirmation code. | Block or release a half hour without overwriting an existing appointment. |

<details>
<summary><strong>View the staff dashboard</strong> · filters, appointment counts and cancellation</summary>

![A staff schedule containing nine fictional appointments](docs/images/schedule.png)

</details>

## Engineering decisions

| Problem | Implementation |
| --- | --- |
| Concurrent bookings | Customer appointments and staff blocks use one filtered unique index on advisor and start time. Cancelling frees the slot and preserves the record. |
| Account-free cancellation | The server issues a random 128-bit reference, stores its SHA-256 digest and supports repeat cancellation without affecting a later booking. |
| Staff access | A one-hour session cookie, authorization checks and a required header protect staff actions. Guest mode masks visitor names and email addresses. |
| Time zones | Scheduling uses Alberta wall time. The server converts the current instant to `America/Edmonton`. Browser tests run in `Asia/Kolkata` to catch unwanted date conversions. |

The frontend uses HTML, CSS and JavaScript modules. ASP.NET Core Minimal APIs serve the interface and JSON endpoints from one origin. Entity Framework Core supports SQLite for local development and SQL Server for hosting.

## Run locally

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), then run this from the directory containing `Juniper.csproj`.

```sh
dotnet run --urls http://localhost:5080
```

1. Open [Juniper](http://localhost:5080) and book a future weekday using fictional details. Save the reference from the confirmation page.
2. Open [the staff workspace](http://localhost:5080/staff.html). The local username is `staff`. The first launch generates a password in `App_Data/staff-password.txt`.
3. Find the appointment, then cancel it from [Manage booking](http://localhost:5080/#manage). Check that the time is available again.

The public demo keeps staff access restricted. To explore the staff dashboard without a password, run the seeded demo locally.

<details>
<summary>Run a seeded staff demo or a Docker container</summary>

In PowerShell, start a new process with demo access enabled.

```powershell
$env:Demo__Enabled = "true"
dotnet run --urls http://localhost:5080
```

On macOS or Linux, use `Demo__Enabled=true dotnet run --urls http://localhost:5080`. Open the staff page and select **Try the staff demo**. Guests can edit sample data and block time on the shared calendar. Keep demo data separate from other databases.

For a disposable container, run the following commands.

```sh
docker build -t juniper .
docker run --rm -p 127.0.0.1:5080:8080 -e Demo__Enabled=true juniper
```

</details>

## Tests and deployment

The [API suite](tests/integration.py) launches temporary SQLite instances and checks competing requests, staff permissions and cancellation. The [Playwright suite](tests/browser.py) exercises both roles in Chromium at desktop and mobile widths.

```sh
python tests/integration.py
python -m pip install playwright
python -m playwright install chromium
python tests/browser.py
```

Run the API suite first to build the Release binaries. The tests require Python 3.10 or later.

[GitHub Actions](.github/workflows/ci.yml) tests pull requests and pushes to `main`. After the checks pass on `main`, a Windows runner publishes the app to IIS on MonsterASP.NET using Web Deploy. See the [deployment guide](docs/deployment.md) for configuration and verification.

## License and credits

[MIT](LICENSE). Juniper reimplements scheduling workflows from Prairie Bookings. The original license notice is retained. [Photography and font credits](docs/assets.md).
