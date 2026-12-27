# Updating the running page

The site reads a CSV through the existing Dropbox connection. No Strava API
credentials or subscription are needed.

1. On the [Strava website](https://support.strava.com/en-us/articles/15401919-how-do-i-export-my-strava-data),
   use **Settings → My Account → Download your account → Request download**.
2. Extract `activities.csv` from the emailed archive. Keep the ZIP and raw CSV
   out of Git. Remove any runs you don't want to share, including private runs
   if the export doesn't identify their visibility.
3. Put the CSV in `Website/Running/activities.csv` under the Dropbox app's
   root, alongside the existing `Public` folder. Don't create a shared link.
4. Replace the file to update the site. The next scheduled build reads it, or
   you can run **Build and Publish Site** manually in GitHub Actions.

The CSV replaces the entire running list. The homepage shows the ten newest
runs. The importer reads English Strava exports with the second `Distance`
column (metres) and `Moving Time` (seconds). It ignores non-running activities
and skips restricted rows when `Private`, `Visibility` or `Activity Visibility`
is present. Without those fields, every run in the file is eligible.

To avoid storing a full export in Dropbox, put just these columns in the
same file instead:

```csv
date,kilometres,moving_time
2026-01-01,5.12,00:26:30
```

For local testing, set `RUNS_CSV` to a local CSV path before running either
worker. In CI the feed worker downloads the export once and writes a summary
under `runner.temp` for the fitness worker. A missing or unreadable Dropbox
file falls back to the bundled `runs.csv` archive on the running page.
