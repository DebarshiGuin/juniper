# How a slot is reserved

[Project overview](../README.md) · [API reference](api.md)

Juniper schedules one advisor per appointment at one location. The customer and staff interfaces both read availability from the same ASP.NET Core application. Staff can reserve time for a break using the same underlying resource that a customer books.

## Scheduling in India

All visitors and staff see the Kolkata calendar. The API converts UTC to Indian Standard Time using `Asia/Kolkata` on Linux and `India Standard Time` on Windows. It compares the resulting clock time against the stored slot. A slot such as `09:30` always means 9:30 am IST, even on a phone abroad. The browser formats dates using `en-IN` and does not convert the slot a second time. Creation timestamps remain UTC.

## When two requests overlap

```mermaid
sequenceDiagram
    participant C as Customer
    participant A as API
    participant D as Database
    participant S as Staff
    C->>A: Reserve 10 am
    S->>A: Block 10 am
    A->>D: Insert customer appointment
    D-->>A: Reservation saved
    A-->>C: 201 and private reference
    A->>D: Insert staff block
    D-->>A: Unique key conflict
    A-->>S: 409 and refreshed availability
```

The diagram shows one possible order. The first successful insert wins whether it comes from a visitor or staff member. Both use the same index in [Schedule.cs](../Schedule.cs).

```sql
CREATE UNIQUE INDEX IX_Reservations_Advisor_Start
ON Reservations (Advisor, Start)
WHERE Released = 0;
```

This SQL illustrates the EF Core index. The application creates it as part of the initial schema. Every session occupies exactly 30 minutes and every start must be on the half hour. Longer sessions would need an overlap check across multiple slots.

## Lifecycle and privacy

1. The browser requests available slots. A visible opening is provisional until the database accepts the reservation.
2. The API checks the requested service, advisor, contact details and time. A successful write returns a private cancellation code once.
3. Cancellation resolves a code to the original row by digest. The server marks that row as released. A second cancellation with the same code leaves a replacement reservation untouched.
4. Staff queries omit time blocks from appointment totals. Upcoming and completed counts are computed from the start time. Guest queries hide visitor details and restrict changes to demo records.

## Boundaries

- [Program.cs](../Program.cs) configures routing, authentication, credentials and rate limits.
- [Schedule.cs](../Schedule.cs) contains slot rules, the catalog, EF Core mappings and booking operations.
- [Staff.cs](../Staff.cs) implements staff filtering, cancellation and time blocks.
- [wwwroot](../wwwroot) contains the browser clients and local assets.

The design assumes a single application instance and a single staff identity. Restarting the process ends active sessions. Appointment contact information is stored in the selected database, so access and retention require care. Only the cancellation reference is hashed. The default schema initializer does not migrate existing tables. Plan database changes separately from application deployments.
