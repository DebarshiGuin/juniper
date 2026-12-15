# HTTP API

[Project overview](../README.md) · [Reservation design](architecture.md)

All endpoints are relative to the site origin. POST requests accept JSON. Times use Indian Standard Time (`Asia/Kolkata`, UTC+05:30) without a UTC suffix. A date is an ISO calendar date. The window runs from today through 30 days ahead, weekdays from 09:00 to 16:30 inclusive.

## Customer routes

| Method | Route | Purpose |
| --- | --- | --- |
| GET | `/api/catalog` | Read services, advisors, time zone and date bounds |
| GET | `/api/next` | Find the earliest opening across all advisors |
| GET | `/api/availability?providerId=1&date=YYYY-MM-DD` | Read half-hour slots for an advisor |
| POST | `/api/bookings` | Create an appointment |
| POST | `/api/bookings/cancel` | Cancel using the private reference |

### Try the full round trip locally

With the app running on port 5080, this PowerShell example books the current first opening and cancels it. The final cancellation leaves a history record. Only use a disposable local database.

```powershell
$api = 'http://localhost:5080/api'
$slot = Invoke-RestMethod "$api/next"
if (-not $slot.id) { throw 'No opening in the current window.' }
$visit = @{
    providerId = $slot.id
    serviceId = 1
    startsAt = ([datetime]$slot.time).ToString('yyyy-MM-ddTHH:mm:ss')
    customerName = 'Demo Visitor'
    email = 'visitor@example.com'
} | ConvertTo-Json
$receipt = Invoke-RestMethod "$api/bookings" -Method Post -ContentType 'application/json' -Body $visit
$cancel = @{ reference = $receipt.reference } | ConvertTo-Json
Invoke-RestMethod "$api/bookings/cancel" -Method Post -ContentType 'application/json' -Body $cancel
```

A booking returns HTTP 201. HTTP 409 indicates an unavailable slot. Refresh availability before trying another time. Invalid input returns 400. A missing reference lookup returns 404. The API can return 429 if too many requests arrive in one rate-limit window.

## Staff routes

All staff POST requests require `X-Staff-Request: 1`. Login and demo entry issue the session cookie. Other routes require a signed-in staff or guest session.

| Method | Route | Purpose |
| --- | --- | --- |
| POST | `/api/staff/login` | Sign in with username and password |
| POST | `/api/staff/demo` | Enter guest mode when enabled |
| GET | `/api/staff/session` | Read session identity |
| POST | `/api/staff/logout` | Invalidate the session |
| GET | `/api/staff/appointments` | Filter by from, to, optional providerId and status |
| POST | `/api/staff/appointments/{id}/cancel` | Cancel an eligible appointment |
| GET | `/api/staff/blocks` | List blocks by providerId and date |
| POST | `/api/staff/blocks` | Reserve a start time with an internal reason |
| POST | `/api/staff/blocks/{id}/release` | Release an eligible time block |

See [the integration tests](../tests/integration.py) for request bodies and response checks.
