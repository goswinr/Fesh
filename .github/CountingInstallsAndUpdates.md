# How installs and updates of Fesh are counted

The standalone app counts its installs and updates with the download counts that GitHub keeps for each file of a release.
There is no server, no database and no ID.
This file describes how it works, where the code is, and what to watch out for.

The short version for users is in the [README](../README.md#counting-installs-and-updates).

## Overview

```mermaid
flowchart LR
    setup["First start after Setup.exe"] -->|downloads| fi["count-install.txt"]
    update["Restart after an update"] -->|downloads| fu["count-update.txt"]
    bots["Bots"] -.->|download all three| fi & fu & fb["count-bots.txt"]
    subgraph rel["GitHub release with the tag counts"]
        fi
        fu
        fb
    end
    rel -->|download counts, read daily| wf["counts.yml workflow"]
    wf -->|commits| br["badges branch:<br>installs.json, updates.json, counts.csv"]
    br -->|read by shields.io| badge["Badges in the README"]
```

1. The app downloads a tiny text file from the release `counts`: one file for an install, another one for an update.
2. GitHub counts each download.
3. Bots download files of releases too. The third file is never downloaded by Fesh, so its count shows about how many downloads are by bots.
4. A daily workflow subtracts the bots and commits the results to the branch `badges`.
5. The badges in the README show these results.

## Where everything is

The line links are permalinks to commit `a5bb65f`, where this was added. The code may have moved since then, so search for the name.

| What | File | Look for | Lines at `a5bb65f` |
|---|---|---|---|
| The download | [Src/Initialize.fs](../Src/Initialize.fs) | `countOnGitHub` | [94-108](https://github.com/goswinr/Fesh/blob/a5bb65f74640e06f46e28252c099c163b0bb7bb9/Src/Initialize.fs#L94-L108) |
| When it is called | [Src/App.fs](../Src/App.fs) | `OnFirstRun` and `OnRestarted` in `runEditorStandalone` | [32-36](https://github.com/goswinr/Fesh/blob/a5bb65f74640e06f46e28252c099c163b0bb7bb9/Src/App.fs#L32-L36) |
| The update check, which triggers the restart after an update | [Src/Initialize.fs](../Src/Initialize.fs) | `checkForNewVelopackRelease` | [18-92](https://github.com/goswinr/Fesh/blob/a5bb65f74640e06f46e28252c099c163b0bb7bb9/Src/Initialize.fs#L18-L92) |
| The daily workflow | [counts.yml](workflows/counts.yml) | the whole file | [1-77](https://github.com/goswinr/Fesh/blob/a5bb65f74640e06f46e28252c099c163b0bb7bb9/.github/workflows/counts.yml) |
| Sources of the three files | [count-install.txt](count-install.txt), [count-update.txt](count-update.txt), [count-bots.txt](count-bots.txt) | | |
| The badges | [README.md](../README.md#counting-installs-and-updates) | "Counting installs and updates" | [135-147](https://github.com/goswinr/Fesh/blob/a5bb65f74640e06f46e28252c099c163b0bb7bb9/README.md?plain=1#L135-L147) |

On GitHub, not in the source:

| What | Where |
|---|---|
| The files that get downloaded | release [counts](https://github.com/goswinr/Fesh/releases/tag/counts) |
| The results | branch [badges](https://github.com/goswinr/Fesh/tree/badges) |
| The history | [counts.csv](https://github.com/goswinr/Fesh/blob/badges/counts.csv) on the branch `badges` |
| The runs of the workflow | [Actions](https://github.com/goswinr/Fesh/actions/workflows/counts.yml) |

The release workflow [release.yml](workflows/release.yml) has no part in this. All versions and all four update channels use the same release `counts`, so a new channel needs no changes.

## In the app

`runEditorStandalone` registers two hooks of [Velopack](https://docs.velopack.io):

```fsharp
VelopackApp.Build()
    .SetAutoApplyOnStartup(false)
    .OnFirstRun(fun _ -> Initialize.countOnGitHub "count-install.txt")
    .OnRestarted(fun _ -> Initialize.countOnGitHub "count-update.txt")
    .Run()
```

Velopack decides which hook to call by an environment variable that it sets when it starts Fesh:

| Hook | Variable | Set by |
|---|---|---|
| `OnFirstRun` | `VELOPACK_FIRSTRUN` | the Setup.exe, when it starts Fesh at the end of an install |
| `OnRestarted` | `VELOPACK_RESTART` | `Update.exe`, when it restarts Fesh after applying an update |

`VelopackApp.Run` deletes both variables before it calls the hooks, so a process that Fesh starts doesn't count again.
A normal start has neither variable and counts nothing.

`countOnGitHub` then downloads this URL, with a timeout of 30 seconds:

```
https://github.com/goswinr/Fesh/releases/download/counts/<file name>
```

It runs on a background thread, so the start of Fesh doesn't wait for it. All errors are ignored. There is no retry.

### What counts and what doesn't

| Case | Counted as |
|---|---|
| Install with the Setup.exe | install |
| Running the Setup.exe again, also to repair or to change the version | another install |
| Silent install, `Setup.exe --silent` | nothing, the Setup.exe doesn't start Fesh then |
| Update from within Fesh, installed or portable | update |
| Update that failed | update, Velopack restarts the old version with the same variable |
| First start of the portable zip | nothing |
| Build from source, `dotnet run` | nothing. Velopack finds no installed version and calls no hooks |
| Fesh hosted in another app, from the NuGet package | nothing. Hosts call `createEditorForHosting`, which doesn't run `VelopackApp` |
| Offline, blocked by a firewall, or Fesh closed before the download ends | nothing |
| Version 0.38.0 and older | nothing, they don't have this code |

### Privacy

The request is a plain download without any data about the user, the machine or the scripts.
As with any download, GitHub sees the IP address. Fesh and its maintainer only see the total.
There is no setting to turn it off.

## The release `counts`

It was created once by hand, on 2026-12-01, in the root of the repo:

```powershell
gh release create counts .github/count-install.txt .github/count-update.txt .github/count-bots.txt --repo goswinr/Fesh --target main --prerelease --title "Download counts" --notes "Not a version of Fesh. The download counts of these files show how often Fesh was installed and updated, see https://github.com/goswinr/Fesh#counting-installs-and-updates"
```

Rules:

- **Don't delete or rename the release, its tag or its files.** The versions that are already installed use these URLs.
- **Don't upload the files again.** That sets the count to 0. To change the text of a file, change only the source in `.github/`.
- **Keep it a pre-release.** Velopack skips pre-releases in the update check, because `checkForNewVelopackRelease` uses `prerelease = false`. And GitHub never shows a pre-release as the latest release.
- **Don't download the files to test something.** That counts too. Reading the counts with the GitHub API doesn't.
- **Don't link to the files directly** in the README or CHANGELOG. `checkLinks.yml` would request them every week, and that may count as a download. The link to the release page is fine.

The update check reads the 10 newest releases and then drops the pre-releases. So `counts` takes one of these 10 places, until enough newer releases push it out. That does no harm.

The tag `counts` doesn't start `release.yml` or `releaseNuget.yml`, because these need a version number as the tag. It did start `checkLinks.yml`, which runs on every tag.

## How GitHub counts

Seen in a test on 2026-12-01, with two old files of the release 0.38.0 that nothing else downloaded:

- A download shows up in the count after about 10 minutes.
- Repeated downloads from the same computer within a few minutes count only once. Three downloads within two minutes were counted as 1, and three within ten minutes as 2. So several people behind the same IP address may count as one, if they update at the same time. GitHub doesn't document this.
- GitHub keeps only the total. There is no history, that's what `counts.csv` is for.

## Bots

Something downloads every file of every release, even of very old ones. The portable zips of the .NET Framework version show how much, since hardly anyone needs an old one:

| Age of the release | Average downloads per file, on 2026-12-01 |
|---|---|
| 1 month | 1 |
| 2 months | 2 |
| 7 months | 4 |
| 12 months | 4 |
| 23 months | 8 |

That's about 0.4 a month for each file, as an upper estimate, because a few of these downloads are real.

This is why there is one fixed release. With count files on each release, 16 versions a year in 4 channels would be 64 new files a year, with roughly 200 downloads by bots. One fixed file gets about 5 a year.

`count-bots.txt` measures this. Subtracting it assumes that bots download all three files equally often. So the result is an estimate, and with small numbers a difference of 1 or 2 means nothing.

## The workflow `counts.yml`

It runs daily at 04:30 UTC, and can be started by hand. It only runs in `goswinr/Fesh`, not in forks. Its only permission is `contents: write`, for the branch `badges`. It uses no actions from others, only `gh` and `git`.

1. It reads the three download counts with the GitHub API. If a file is missing, it stops with an error.
2. It clones the branch `badges`, or starts it on the first run. If GitHub can't be reached, it stops, so that it never starts the branch again by mistake.
3. It writes `installs.json` and `updates.json`, each with the count minus the bots, but never below 0.
4. It writes the line of today to `counts.csv`. A second run on the same day replaces that line.
5. It commits and pushes, if something changed. It never uses `--force`, because that could lose the history.

The branch `badges` has only these files, and none of the source code:

| File | Content |
|---|---|
| `installs.json`, `updates.json` | bots subtracted, in the [format of shields.io](https://shields.io/badges/endpoint-badge), e.g. `{"schemaVersion": 1, "label": "installs", "message": "0", "color": "blue"}` |
| `counts.csv` | one line per day, with the counts as they are on GitHub, **bots included**: `date,installs,updates,bots`. All are totals since December 2026, not the counts of that day |

## The badges

The badges in the README use the endpoint badge of shields.io, which shows the JSON file at a URL:

```markdown
[![installs](https://img.shields.io/endpoint?url=https://raw.githubusercontent.com/goswinr/Fesh/badges/installs.json)](https://github.com/goswinr/Fesh/releases/tag/counts)
```

The normal download badges of shields.io can't subtract the bots.
Showing a badge doesn't change the counts.
The numbers can be a day old, and GitHub and shields.io also cache the images for a while.
"Updates" is not the number of users, because everyone adds 1 with each version.

## Reading the counts by hand

The current counts, bots included:

```powershell
gh api repos/goswinr/Fesh/releases/tags/counts --jq '.assets[] | [.name, .download_count] | @tsv'
```

The history:

```powershell
gh api "repos/goswinr/Fesh/contents/counts.csv?ref=badges" -H "Accept: application/vnd.github.raw"
```

Update the badges now:

```powershell
gh workflow run counts.yml --repo goswinr/Fesh
```

### Numbers per version and channel

The release `counts` doesn't tell versions and channels apart. The files that Velopack uses give a rough idea, bots included:

| File of a release | What a download means |
|---|---|
| `*-Setup.exe` | an install. The Setup.exe contains the package, so it doesn't download the nupkg too |
| `*-Portable.zip` | a download of the portable version |
| `*-delta.nupkg` | an update from a recent version. Someone two versions behind downloads both deltas |
| `*-full.nupkg` | an update without a delta, e.g. with the first release of a channel. `vpk download github` in `release.yml` probably adds one for each release |
| `releases.<channel>.json` | an update check, on each start of Fesh. Only useful for the newest release: each check reads this file from all of the 10 newest releases that have it. Too low, since GitHub merges repeated downloads |

```powershell
(gh api "repos/goswinr/Fesh/releases?per_page=100" | ConvertFrom-Json) | ForEach-Object {
    $a = $_.assets
    function n($pattern) { ($a | Where-Object name -match $pattern | Measure-Object download_count -Sum).Sum }
    [pscustomobject]@{
        Tag      = $_.tag_name
        Date     = ([datetime]$_.published_at).ToString('yyyy-MM-dd')
        Setup    = n 'Setup\.exe$'
        Portable = n 'Portable\.zip$'
        Delta    = n '-delta\.nupkg$'
        Full     = n '-full\.nupkg$'
        Feed     = n '^releases\..*\.json$'
    }
} | Format-Table
```

## If something doesn't work

| Problem | Cause and fix |
|---|---|
| The counts stay at 0 after a release | Check in the release `counts` that all three files are there with these names. Then update your own Fesh and wait 10 minutes: `count-update.txt` should go up by 1 |
| The badges don't change any more | GitHub turns off scheduled workflows in public repos after 60 days without activity. Turn it on again with `gh workflow enable counts.yml --repo goswinr/Fesh` |
| The badges show an error | The branch `badges` or the JSON file is missing. Start the workflow by hand |
| The workflow fails with "is missing on the release counts" | A file of the release was deleted or renamed. Upload it from `.github/` again. Its count starts at 0 |
| The whole release was deleted | Create it again with the command above. The counts start at 0, the old totals are still in `counts.csv`. To keep the totals in the badges, add them in `counts.yml` |
| The repo gets renamed or moved | Change the URL in `countOnGitHub`, the `if:` in `counts.yml`, and the URLs in the README and in this file. Installed versions depend on the redirect from the old name, so don't reuse that name |

## What was tested

- The hooks and the download, on 2026-12-01 in a simulated Velopack install, on .NET 11 and on .NET Framework 4.8. This was with a URL for each release, before the release `counts` existed.
- The script of `counts.yml`, against a local repository: first run, same day, next day, more bots than updates, a missing file, and GitHub not reachable.
- The first run of the workflow on GitHub, and the badges in the README.

Not tested yet: an installed Fesh with the URL of the release `counts`. This needs the first version after 0.38.0.
