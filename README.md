# MoodTracker

A private mood + meds/supplements tracker built with **Blazor WebAssembly** and **Supabase**.

## Features
- Email/password auth (Supabase Auth)
- Daily check-in: mood (1-5), optional context tags, optional note, meds checklist
- Year mood heatmap + month-friendly history timeline
- Insights: streaks, 30-day average/trend, 30-day med adherence, simple context patterns
- Meds management (add/edit/archive/restore, schedule label)
- Settings: reminders, light/dark/system theme, JSON/CSV export, validated JSON import, delete-all-data
- PWA basics: web manifest + offline shell service worker

## Setup

### 1. Prerequisites
- .NET SDK 10.0+ (project currently targets `net10.0`)
- A Supabase project

### 2. Create/update the database schema
1. Open your Supabase project SQL editor.
2. For a fresh setup, run [`supabase/schema.sql`](supabase/schema.sql).
3. For an existing database, apply migrations in [`supabase/migrations/`](supabase/migrations/) in filename order (then keep `schema.sql` as the canonical snapshot).
4. Confirm RLS is enabled on `settings`, `meds`, `entries`, `entry_meds`, `tags`, and `entry_tags`.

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
- Browser reminders are best-effort: they require notification permission and the app to be open (no background push).
- Data access is scoped per user via Supabase RLS policies.

## Project docs
- [`plan.md`](plan.md) - product/implementation plan
- [`implemented.md`](implemented.md) - original MVP implementation record
- [`implemented_2.md`](implemented_2.md) - vNext implementation record
- [`supabase/schema.sql`](supabase/schema.sql) - database schema + RLS policies
