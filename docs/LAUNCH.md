# VelvetShot launch kit (zero / low budget)

Copy-paste ready posts, directory blurbs, and a day-by-day plan.  
**Spend nothing until organic stars, issues, or downloads move.** Ads come after that — if ever.

Assets to attach everywhere: the hero GIF at [`docs/images/velvetshot-hero.gif`](images/velvetshot-hero.gif), banner [`docs/images/velvetshot-banner.png`](images/velvetshot-banner.png), and social card [`docs/images/velvetshot-social-preview.png`](images/velvetshot-social-preview.png).

Canonical links:

| What | URL |
|---|---|
| Repo | https://github.com/niimbu/clipshot |
| Latest release | https://github.com/niimbu/clipshot/releases/latest |
| One-line install | `irm https://raw.githubusercontent.com/niimbu/clipshot/main/install.ps1 \| iex` |
| Hero GIF (raw) | https://raw.githubusercontent.com/niimbu/clipshot/main/docs/images/velvetshot-hero.gif |

---

## 0. Before any post (10 minutes — do this first)

GitHub’s API from this agent **cannot** edit About (403). You must set it in the UI:

1. Open https://github.com/niimbu/clipshot → gear on the **About** box (right sidebar).
2. **Description** (paste exactly):

   ```
   VelvetShot — hotkey → region → annotate → copy. Local-only Windows screenshots. MIT.
   ```

3. **Website**:

   ```
   https://github.com/niimbu/clipshot/releases/latest
   ```

4. **Topics** (add all):

   `velvetshot` · `screenshot` · `windows` · `windows-11` · `wpf` · `annotation` · `screen-capture` · `screenshot-tool` · `tray-app` · `productivity` · `open-source` · `dotnet` · `mit-license`

5. Confirm the README hero GIF loads on the public repo page.
6. Star the repo yourself if you haven’t (social proof starts at >0).
7. Optional: enable **Discussions** (Settings → General → Features) for launch Q&A.

---

## 1. Positioning (use the same line everywhere)

**One-liner**

> VelvetShot — press a key, mark the shot, paste it. Local-only Windows screenshots.

**Why it exists**

> Snipping Tool is thin on annotate. ShareX is a toolkit. VelvetShot is the calm middle: hotkey → region → annotate → Space to copy. No account, no upload, MIT.

**Do / don’t**

| Do | Don’t |
|---|---|
| Lead with the GIF loop | Lead with feature lists |
| Be honest vs Snipping Tool / ShareX / Greenshot | Trash competitors |
| Say Windows 10/11, local-only, MIT | Promise Store / signing if not live yet |
| Reply to every comment for 48h | Ghost the thread after posting |
| One primary CTA: GitHub Releases | Scatter 5 download mirrors |

---

## 2. Launch calendar (Europe/Madrid)

Pick a **Tue–Thu**. Avoid Mondays and Fridays for HN / PH.

| When (Madrid) | Channel | Action |
|---|---|---|
| **T−1 evening** | GitHub | About + topics done; GIF verified; this kit open |
| **Launch day 15:00** | Hacker News | Post **Show HN** (below). Stay on the thread |
| **Launch day 16:00** | Reddit r/Windows11 *or* r/software | One post + GIF. Read sidebar rules first |
| **Launch day 17:30** | X / LinkedIn | Short + GIF |
| **Launch day 18:00** | Indie Hackers | Soft launch post |
| **Launch day +1** | Reddit r/opensource *or* r/Windows10 | Second sub only if first wasn’t removed |
| **Launch day +2–3** | Product Hunt | Separate “launch day”; don’t stack with HN same morning |
| **Week 2** | Directories | AlternativeTo, Softpedia, MajorGeeks (below) |

Stagger Reddit: **never** blast five subs in one hour.

---

## 3. Show HN (primary)

**Title**

```
Show HN: VelvetShot – hotkey → region → annotate → copy, local-only on Windows
```

**Body** (paste as-is)

```
I built VelvetShot because I wanted Snipping Tool’s speed with enough annotate
to ship a clear screenshot — without ShareX’s full toolkit.

Loop: global hotkey → drag a region (or every display) → pen / arrows /
numbers / blur → Space copies and closes. Tray app, configurable shortcuts,
no account, no telemetry, MIT. Windows 10/11 x64.

https://github.com/niimbu/clipshot

Install (PowerShell):
  irm https://raw.githubusercontent.com/niimbu/clipshot/main/install.ps1 | iex

Happy to answer anything about the WPF capture path, hotkeys, or why I kept
the surface small.
```

Attach or link the hero GIF in the first comment if the post body strips media:

```
Demo (~10s): https://raw.githubusercontent.com/niimbu/clipshot/main/docs/images/velvetshot-hero.gif
```

**HN etiquette:** no “please upvote”; reply to critiques; if SmartScreen comes up, point at Releases + SignPath-in-progress in docs.

---

## 4. Reddit

Read each sub’s self-promo rules. Prefer **one** strong post over five thin ones.

### r/Windows11 / r/Windows10

**Title**

```
VelvetShot – a small open-source screenshot tool: hotkey, annotate, Space to copy
```

**Body**

```
Built a tray screenshot app for when Snipping Tool’s annotate isn’t enough
and ShareX feels like overkill.

• PrtScn (configurable) → region or all displays
• Pen, arrows, numbers, blur / pixelate on the capture
• Space = copy and close
• Local only, no account, MIT
• Win10/11 x64

GitHub: https://github.com/niimbu/clipshot
Demo GIF is in the README “See it” section.

Happy to take bug reports — Windows version + steps helps.
```

### r/opensource

**Title**

```
VelvetShot: MIT Windows screenshot tool (capture → annotate → copy)
```

**Body** — same bullets; stress MIT + no telemetry; link repo.

### r/software / r/Productivity

Same body; lead with the problem (“I kept bouncing between Snipping Tool and ShareX”).

**If a mod removes a post:** don’t argue in public; try one other sub the next day.

---

## 5. Product Hunt

Schedule for a **Tue–Thu**, Hunter = you (or a friend who uses it). Media: hero GIF + hub + annotate stills from `docs/images/`.

**Name:** VelvetShot  

**Tagline** (≤60 chars):

```
Hotkey → region → annotate → copy. Local Windows screenshots.
```

**Topics:** Productivity, Open Source, Windows, Developer Tools, Screenshots  

**Description**

```
VelvetShot is a free, open-source screenshot tool for Windows 10/11.

Press a global hotkey, drag a region (or grab every display), mark it up
with pen, arrows, numbered steps, blur, or pixelate, then hit Space to
copy and close. It lives in the tray, keeps shortcuts configurable, and
never uploads your shots — no account, no ads, no telemetry.

Built for people who want one calm loop instead of a Swiss-army capture suite.
```

**First comment (maker)**

```
Maker here — VelvetShot started as “Snipping Tool, but I can finish the
annotation before I paste.”

Demo: https://raw.githubusercontent.com/niimbu/clipshot/main/docs/images/velvetshot-hero.gif
Repo / downloads: https://github.com/niimbu/clipshot

What’s working well: region + in-place annotate + Space to copy.
What’s next: recent captures, pin-above-windows, Store listing, code signing.

Would love feedback from anyone who lives in screenshots all day.
```

---

## 6. X (Twitter) / LinkedIn / short video

**X / short post**

```
VelvetShot: hotkey → region → annotate → Space to copy.

Local-only Windows screenshots. No account. MIT.

https://github.com/niimbu/clipshot
```

Attach `velvetshot-hero.gif`.

**LinkedIn** (slightly longer)

```
I shipped VelvetShot — a small open-source screenshot tool for Windows.

The loop is intentional: global hotkey, drag a region, annotate on the
capture, Space to copy. No cloud, no account, MIT.

If you live in Slack/docs/bug reports all day, I’d love a star or a bug report:
https://github.com/niimbu/clipshot
```

**Shorts / Reels / TikTok (15–30s):** export the hero GIF to MP4 (`ffmpeg -i velvetshot-hero.gif -movflags faststart -pix_fmt yuv420p velvetshot-hero.mp4`). Caption = the one-liner. Hook in first 2 seconds: start mid-region-drag if needed.

---

## 7. Indie Hackers

**Title:** Building VelvetShot — a calm Windows screenshot tool  

**Body:** story + loop + link; ask what annotate features people actually use daily. Soft, not a dump of features.

---

## 8. Directories (week 2 — free listings)

### AlternativeTo

- **Name:** VelvetShot  
- **Website:** https://github.com/niimbu/clipshot  
- **Alternatives to:** Snipping Tool, ShareX, Greenshot, Lightshot, Flameshot (Windows)  
- **Short description:**

  ```
  Minimal open-source screenshot tool for Windows: global hotkey, region or
  multi-monitor capture, in-place annotate (pen, arrows, numbers, blur),
  Space to copy. Local-only, no account, MIT.
  ```

### Softpedia / MajorGeeks / SourceForge (optional)

Same short description; download URL = latest `VelvetShot.exe` release asset. Prefer linking to GitHub Releases so updates stay honest.

### Awesome lists

Search GitHub for `awesome-windows` / `awesome-screenshot` and open a polite PR with one line + link once the README is stable.

---

## 9. Reply bank (first 48 hours)

**“How is this different from ShareX?”**

> ShareX is a full automation toolkit (upload destinations, workflows). VelvetShot is one job: capture → mark → copy, locally. If you need a hundred destinations, ShareX wins. If you want a calm loop, VelvetShot.

**“SmartScreen blocked it.”**

> Tagged builds come from this repo’s Actions. Signing via SignPath OSS is in progress; until then Windows may warn on first run. Prefer the one-line installer (clears the download mark) or More info → Run anyway. Details: docs/RELEASING.md.

**“Does it upload screenshots?”**

> No. Captures stay on your PC until you paste or save. Network is only for optional GitHub update checks.

**“Linux / macOS?”**

> Windows-only for now (WPF). No timeline promised; issues welcome if you want to track interest.

---

## 10. Metrics that matter (free)

| Signal | Where |
|---|---|
| Stars / traffic | GitHub Insights → Traffic |
| Downloads | Releases insight + downloads badge on README |
| Quality | Issues opened with repro steps |
| Channels | Which post drove referrers (Traffic → Referring sites) |

Ignore vanity follower counts. Double down on the channel that sends **unique clones / visitors**, not likes.

---

## 11. What this agent cannot do for you

- Edit GitHub **About** / topics (API 403 for the integration token)
- Post to HN, Reddit, Product Hunt, X, or Indie Hackers (needs your accounts)
- Buy ads or PH boosts (don’t — yet)

Everything above is ready to paste. After About is set, start with **Show HN**, then one Reddit post the same afternoon.
