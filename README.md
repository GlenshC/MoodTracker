# MoodTracker

A private mood + meds/supplements tracker built with **Blazor WebAssembly** and **Supabase**.

## Features (MVP)
- Email/password auth (Supabase Auth)
- Daily check-in: mood (1-5), optional note, meds checklist
- Year mood heatmap (GitHub-style)
- Insights: streaks, 30-day average/trend, 30-day med adherence
- Meds management (add/edit/archive/restore)
- Settings: reminder time, browser notification permission, JSON export

## Setup

### 1. Prerequisites
- .NET SDK 10.0+ (project currently targets `net10.0`)
- A Supabase project

### 2. Create the database schema
1. Open your Supabase project SQL editor.
2. Run [`supabase/schema.sql`](supabase/schema.sql).
3. Confirm RLS is enabled on `settings`, `meds`, `entries`, and `entry_meds`.

### 3. Configure the app
Edit `src/MoodTracker/wwwroot/appsettings.json`:

```json
{
  "Supabase": {
    "Url": "https://YOUR_PROJECT.supabase.co",
    "AnonKey": "YOUR_SUPABASE_ANON_KEY"
  }
}
```

Use your project's URL and anon/publishable key. Do not commit real project credentials.

### 4. Run locally
```bash
dotnet run --project src/MoodTracker/MoodTracker.csproj
```

Then open the local URL shown in the terminal.

## Notes
- Entries are stored by local date (`YYYY-MM-DD`) to avoid timezone drift.
- Browser reminders are best-effort: they require notification permission and the app to be open.
- Data access is scoped per user via Supabase RLS policies.

## Project docs
- [`plan.md`](plan.md) — product/implementation plan
- [`implemented.md`](implemented.md) — what’s implemented and next agenda
- [`supabase/schema.sql`](supabase/schema.sql) — database schema + RLS policies
