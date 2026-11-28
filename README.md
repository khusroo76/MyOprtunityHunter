# OpportunityHunter

A personal console tool for **Md. Akmal Hussain**, an independent digital transformation consultant based in
New Delhi, India (18+ years: TOGAF, enterprise architecture, AWS/Azure cloud, AI/ML, BFSI/retail/supply chain,
PSU RFP authoring).

It has two modules: a **Problem Radar** that collects evidence-backed problems for content and proposal
backgrounds, and a **proposal hunter** that drafts, renders and emails one proposal.

## Modules

The tool opens with a menu and then does exactly one of these:

| Choice | Module | What you get | Emails? |
| --- | --- | --- | --- |
| `1` (default) | **Problem Radar** | Verified, data-backed problems for one industry and market, printed and written to `./output/problem_radar_*.md` | Never |
| `2` | **Proposal hunt** | One opportunity, one JSON proposal, a review loop, DOCX + PPTX, and one email after you type `ok` | Only after `ok` |
| `3` | Exit | Leaves immediately | No |

```
OpportunityHunter
Problem Radar for content, plus one opportunity, one proposal, sent only after your explicit 'ok'.

Configuration loaded.

What do you want to do?
  1) Problem Radar: find data-backed problems for content and proposals
  2) Hunt an opportunity and draft a proposal
  3) Exit

Choose 1, 2 or 3 [1]:
```

Press Enter to accept the default (`1`). `quit` and `exit` also leave the menu, and a closed standard input
(for example `dotnet run < /dev/null`) behaves like `3`, so an unattended run cannot start a paid DeepSeek call.

## Problem Radar

Menu choice `1` builds a shortlist of problems that a **named report or survey actually measured**, for one
industry and one market, scored against your background. It is the raw material for LinkedIn posts, client
conversations and proposal backgrounds.

It asks two questions, with your usual answers as defaults (the numbered options come from `Industries` and
`Regions` in `appsettings.json`; the built-in defaults are shown here):

```
Industry:
  1) BFSI
  2) Retail/QSR
  3) Supply chain
  4) Enterprise IT modernization
Industry [1]:
Region:
  1) India
  2) UAE
  3) KSA
Region [1]:
```

Type a number, press Enter for the first option, or type any other word (for example `Travel` or `GCC`) to use
your own label.

How it refuses to invent problems:

1. **The prompt sets research rules, not copywriting rules.** DeepSeek is told to act as a research analyst and
   given hard rules: only problems that appear in real, named reports or surveys; every problem must cite the
   report name with its year plus one specific number (percentage, sample size or year); if no real data point
   exists the problem must be left out; report names and statistics must never be invented. It also bans
   `In today's rapidly evolving...` style hooks.
2. **A different search angle each run.** One of `challenge`, `barrier`, `failure rate`, `survey report` or
   `adoption gap` is picked at random and combined with the industry and region, so re-running the same pair
   surfaces different evidence instead of the same three findings.
3. **A post-parse evidence filter.** Any entry with a blank `data_point`, a blank `description`, **or a `source`
   that contains no digit (no year)** is dropped, and the console reports how many were discarded. This is the
   cheapest guard against a fabricated citation.
4. **Parse failures degrade quietly.** A reply that is not a JSON array (prose, an object, a truncated array)
   prints `[warning] DeepSeek did not return a usable JSON array ...` and produces no problems — no crash and no
   half-written file.

What you get:

- `=== PROBLEM RADAR — BFSI / India ===` on the console, highest match score first, each entry showing source,
  data point, why it matches you and the suggested hook.
- `./output/problem_radar_{industry}_{region}_{yyyyMMdd}.md`, for example
  `problem_radar_Retail-QSR_KSA_20261128.md` (non-alphanumeric characters in the labels become `-`). Plain
  Markdown, no HTML: one `## {description}` heading per problem with `Source`, `Data point`,
  `Match score {n}/100`, `Why it matches me` and `Suggested LinkedIn hook` bullets.
- Exit code `1` and no file when nothing survives the evidence check, so an empty result is never mistaken for a
  successful radar.

Every entry must arrive in this shape (`snake_case`, raw array, no fences):

```json
{
  "description": "string",
  "source": "report name + year",
  "data_point": "specific number",
  "industry": "string",
  "region": "string",
  "match_rationale": "tie to TOGAF/cloud/AI/ML/app rationalization",
  "match_score": 0,
  "suggested_hook": "one-line LinkedIn opening"
}
```

Your background — 18+ years of TOGAF and enterprise architecture, AWS/Azure, AI/ML, BFSI/retail/QSR/supply
chain/travel/PSU, India/UAE/KSA, and the 30% FTE, 30% infrastructure cost, 25% TCO and 55% incident proof points —
is baked into the prompt as `ProblemRadarService.ConsultantProfile`; edit it there when the profile changes.

**Limit worth knowing:** the model has no live web access, so citations come from its memory. Spot-check every
report name and number before you publish one. The file is a shortlist to verify, not a source of truth.


## What the proposal module does

1. **Hunts one opportunity.** It asks DeepSeek (`deepseek-chat`) for one realistic digital transformation
   consulting brief for the home market (the first entry of `Regions`, `India` by default), favouring the domains
   in `Industries` and framed around one job site sampled from `JobSites`. The brief uses five labelled fields:
   `Client`, `Background`, `Core Requirements`, `Budget Range`, `Deadline`. The job site is a label in the prompt
   only — there is still no live portal search, and the console says so.
2. **Drafts a proposal as JSON.** It sends that brief back to DeepSeek with hard rules: do not fabricate
   deliverables, prices or timelines, mark unknowns as `[TO BE CONFIRMED]`, leave `pricing` and `terms` as
   `[TO BE COMPLETED BY ME]`, keep the tone plain, and return only one JSON object with the keys `title`,
   `client`, `date`, `executive_summary`, `our_approach`, `deliverables`, `timeline`, `pricing`, `terms`.
   Markdown code fences are stripped if the model adds them anyway.
3. **Hands you the draft.** The console prints `=== PROPOSAL DRAFT ===` with a readable rendering of the parsed
   JSON, then waits. Type feedback to get a `=== REVISED PROPOSAL ===` (the whole JSON is rewritten), type `ok`
   to proceed, or type `quit` to leave without sending.
4. **Generates the documents.** After you type `ok` it writes `./output/proposal_{yyyyMMdd_HHmmss}.docx` and
   `./output/proposal_{yyyyMMdd_HHmmss}.pptx`, then prints both absolute paths. See
   [Document Output](#document-output).
5. **Sends one email.** Only after you type `ok`, it emails a short text summary plus both files through Gmail
   SMTP (MailKit) to the recipient chosen for that run, using the proposal title as the subject.

The proposal module never sends automatically: no scheduler, no retry loop and no background job. The Problem
Radar never sends anything at all — it only prints and writes Markdown.

## Prerequisites

- **.NET 8 SDK** (`dotnet --version` should report 8.x or newer). The project targets `net8.0` and sets
  `RollForward=LatestMajor`, so it also runs on a newer installed runtime if the 8.x runtime is absent.
- **DeepSeek API key** from <https://platform.deepseek.com>.
- **Gmail account** with 2-step verification enabled and a generated **app password**. A normal Gmail password
  will not work with SMTP.
- **NuGet access for the first restore.** `dotnet restore` downloads `Openize.OpenXML-SDK` and `ShapeCrawler`
  together with their native dependencies (SkiaSharp, Magick.NET), which take a few tens of megabytes.

## How to generate a Gmail app password

1. Sign in to the Google account you want to send from.
2. Turn on **2-Step Verification** (<https://myaccount.google.com/security>). App passwords are unavailable
   without it.
3. Open <https://myaccount.google.com/apppasswords>.
4. Create an app password (name it something like `OpportunityHunter`).
5. Copy the 16-character password. Google shows it in four groups of four; spaces are ignored, and the app
   strips them for you.

## How to fill appsettings.json

Create your local file from the example (it is ignored by git, so your secrets never get committed):

```bash
cp appsettings.example.json appsettings.json
```

Then edit `appsettings.json`:

| Key | What to put there |
| --- | --- |
| `DeepSeekApiKey` | Your DeepSeek key, e.g. `sk-...` |
| `GmailAddress` | The Gmail address that sends the email, e.g. `akmal@gmail.com` |
| `GmailAppPassword` | The 16-character Google app password (not your Gmail password) |
| `ClientEmail` | **Optional.** A default recipient. Leave it as `""` to be asked for an address at every run. |
| `Industries` | **Optional.** The domains offered by the Problem Radar menu, in display order. Defaults: `["BFSI", "Retail/QSR", "Supply chain", "Enterprise IT modernization"]`. |
| `Regions` | **Optional.** The markets offered by the Problem Radar menu. The **first** entry is also the market used for the opportunity brief. Defaults: `["India", "UAE", "KSA"]`. |
| `JobSites` | **Optional.** The portals that frame the simulated opportunity brief; one is sampled per run. Defaults: `["GeM", "CPPP", "Upwork"]`. No live search happens yet. |

The three list keys are optional and accept a JSON array or a single comma-separated string
(`"Industries": "BFSI, Retail/QSR"`). Entries are trimmed, blanks dropped, duplicates removed
case-insensitively, and order preserved. Leave a key out — or leave it as `[]` — to use the built-in defaults;
a key that is present but has no usable entry (for example `["", "  "]`) is reported as a configuration error.

```json
{
  "DeepSeekApiKey": "sk-...",
  "GmailAddress": "akmal@gmail.com",
  "GmailAppPassword": "abcd efgh ijkl mnop",
  "ClientEmail": "",
  "Industries": ["BFSI", "Retail/QSR", "Supply chain"],
  "Regions": ["India", "UAE"],
  "JobSites": ["GeM", "CPPP"]
}
```

At startup `AppConfig.Load()` validates the three required values. If one is missing, blank, still contains the
example placeholder (`sk-your-key-here`, `your-email@gmail.com`, `your-16-char-app-password`), or the app password
is not 16 characters after removing spaces, the program stops with a clear error and exit code `1` before making
any network call. `ClientEmail` is the exception: blank, absent or still a placeholder all mean "no default, ask
me", so the file never has to change between clients. A `ClientEmail` that is present but not a plausible address
is still reported as an error.

## Choosing the recipient

For menu choice `2`, the recipient is a **per-run value**, not a fixed setting. It is resolved in this order:

| Order | Source | How |
| --- | --- | --- |
| 1 | Command line | `dotnet run -- --to priya@acme.com`, `dotnet run -- --to=priya@acme.com`, or `dotnet run -- priya@acme.com` |
| 2 | `appsettings.json` | `"ClientEmail": "priya@acme.com"` — used only when non-empty |
| 3 | Prompt at startup | Typed when asked: `Type the client email for this proposal, or 'quit' to exit:` |

Whatever wins is printed before the hunt starts, after you pick choice `2`:

```
Choose 1, 2 or 3 [1]: 2

Recipient: priya@acme.com (from command line)
```

and the review loop accepts a `to <email>` command, so you can retarget after reading the draft:

```
Type 'ok' to send, 'quit' to exit, 'to <email>' to change the recipient, or type revision feedback:
to audit@acme.com
Recipient changed to audit@acme.com.
```

Only input that starts with `to ` **and contains an `@`** is read as a recipient change, so feedback such as
`to make the proposal shorter` still goes to DeepSeek as a revision request. An invalid flag or a malformed
argument exits `1` with a usage line before any network call.

## Setup on macOS

The project is plain .NET 8 — no Xcode, no Visual Studio, no service to install.

```bash
# 1. Install the SDK (either way)
brew install --cask dotnet-sdk
# or download the "macOS Arm64" / "macOS x64" installer from https://dotnet.microsoft.com/download/dotnet/8.0

# 2. Check it
dotnet --version          # 8.0.x or newer

# 3. Project folder
cd ~/Documents/MyWork/MyAgent_01/MyOprtunityHunter
cp appsettings.example.json appsettings.json
chmod 600 appsettings.json        # optional: keep the secrets private to your account
open -e appsettings.json          # fill in the three real values, save, close

# 4. Restore once, then run
dotnet restore
dotnet run                        # menu: 1 = Problem Radar, 2 = proposal hunt
dotnet run -- --to priya@acme.com # proposal hunt with the recipient already set
```

macOS notes:

- Run `dotnet run` **from the project folder**: both `appsettings.json` and `output/` are resolved from the
  current directory, so running the built DLL from elsewhere will not find your configuration.
- `open output` shows the generated files in Finder; the documents open in Pages/Word/Keynote/PowerPoint normally.
- Certificate revocation checking is disabled for the Gmail SMTP connection on macOS only (see
  Troubleshooting) because Gmail publishes only a CRL that .NET on macOS cannot complete; the certificate chain,
  host name and expiry are still validated.
- No admin rights, no open ports, no background processes: it is one console process that exits when done.

## How to run

```bash
dotnet run
```

Typical session:

```
OpportunityHunter
Problem Radar for content, plus one opportunity, one proposal, sent only after your explicit 'ok'.

Configuration loaded.

What do you want to do?
  1) Problem Radar: find data-backed problems for content and proposals
  2) Hunt an opportunity and draft a proposal
  3) Exit

Choose 1, 2 or 3 [1]: 2

Recipient: priya@acme.com (from appsettings.json)

=== OPPORTUNITY ===
Client: ...
Background: ...
Core Requirements: ...
Budget Range: ...
Deadline: ...

Drafting a proposal...

=== PROPOSAL DRAFT ===

Loan Origination Consolidation Proposal
Client: ...
Date: 2026-11-27

EXECUTIVE SUMMARY
...

DELIVERABLES
- ...

TIMELINE
- Discovery: 2 weeks

PRICING
[TO BE COMPLETED BY ME]

TERMS
[TO BE COMPLETED BY ME]

Type 'ok' to send, 'quit' to exit, 'to <email>' to change the recipient, or type revision feedback:
ok
Generating documents...

DOCX: /absolute/path/to/output/proposal_20261127_184156.docx
PPTX: /absolute/path/to/output/proposal_20261127_184156.pptx

Email sent to priya@acme.com with 2 attachment(s).
```

Review loop behaviour (menu choice `2`):

| You type | What happens |
| --- | --- |
| `ok` | Both documents are generated into `./output/`, the two absolute paths are printed, then the email goes out to the resolved recipient with them attached and the program prints `Email sent to {recipient} with N attachment(s).` and exits `0`. |
| `quit` | Prints `Exiting without sending.` and exits `0`. No email is attempted. |
| `ok` in any casing, e.g. `OK` | Treated the same as `ok`. |
| `to <email>`, e.g. `to audit@acme.com` | Changes the recipient for this run, prints `Recipient changed to ...`, and re-prompts. Nothing is drafted or sent. An invalid address prints a warning and keeps the previous recipient. `to` on its own prints a usage hint. |
| `to make it shorter` | Still revision feedback: text starting with `to ` only counts as a recipient change when it contains an `@`. |
| anything else | Treated as revision feedback: the current JSON is sent back with your feedback, DeepSeek returns the complete revised JSON, and it is printed under `=== REVISED PROPOSAL ===`. If that reply cannot be parsed, the previous proposal is kept and a warning is printed. |
| an empty line | Re-prompted; the draft is untouched. |

Exit codes:

| Code | When |
| --- | --- |
| `0` | Menu choice `3`, `quit` at a prompt, a successful send, or a Problem Radar file that was written. |
| `1` | Configuration unusable, a malformed `--to`, a failed DeepSeek call, an unusable proposal or radar reply, no problem surviving the radar evidence check, or an email that could not be sent. |

A failed send prints the full exception message and **does not** report success. A document generation failure
never changes the exit code by itself: it prints a warning, the other file (or a text-only email) is still sent.

## Run it once a day on macOS

The repo ships a `launchd` installer that publishes a self-contained build and runs the **Problem Radar** every day
at 08:00 local time:

```sh
zsh deploy/install-macos.sh                                # 08:00 daily
RADAR_HOUR=6 RADAR_MINUTE=30 zsh deploy/install-macos.sh    # 06:30 daily
```

It answers the industry and region prompts with option `1` (the first entry of `Industries` / `Regions` in
`appsettings.json`), writes `output/problem_radar_<industry>_<region>_<yyyymmdd>.md`, and never sends email. The
proposal module stays interactive on purpose: it will not send without an explicit `ok`.

Where the files land, why the runtime lives in `~/Library/Application Support/OpportunityHunter`, how to change the
time, the retry settings, the logs and the uninstall steps are all in [`deploy/DEPLOY.md`](deploy/DEPLOY.md).

## How to test safely

- Set `ClientEmail` to **your own address** first, and use a Gmail account whose app password you control.
- Start with menu choice `1` (Problem Radar) when you only want to exercise DeepSeek: it writes a Markdown file and
  never touches email.
- Nothing leaves the machine until you type `ok`, so you can iterate revisions as long as you like.
- To rehearse the send path without emailing a client, run `dotnet run -- --to your-own@gmail.com` and keep
  `ClientEmail` empty in `appsettings.json` — the address is then typed (or passed) per run and never stored.
- To check configuration and wiring only, run the program and type `quit` at the first prompt (or at the email
  prompt when `ClientEmail` is empty).

## Document Output

After you type `ok`, the approved proposal is rendered twice and **both files are attached to the email**.

| File | Library | Contents |
| --- | --- | --- |
| `./output/proposal_{yyyyMMdd_HHmmss}.docx` | Openize.OpenXML-SDK | Centred title block (title, client, date), section headings for Executive Summary, Our Approach, Deliverables, Timeline, Pricing and Terms, deliverables as a bulleted list, and the timeline as a Phase/Duration table. |
| `./output/proposal_{yyyyMMdd_HHmmss}.pptx` | ShapeCrawler | Six 16:9 slides: title, Executive Summary, Our Approach, Deliverables, Timeline (table), and Pricing and Terms. |

- The `output/` directory is created on demand and is **gitignored**, so generated documents never reach the
  repository.
- Both absolute paths are printed immediately after `Generating documents...`.
- When a slide would carry too much text it is shortened with `...` and the slide says
  `... Full text is in the attached DOCX.` That happens for body text over 700 characters, more than 7 bullets,
  or more than 7 timeline rows. The DOCX always carries the full text.
- If either file cannot be written, the error is printed and the send still happens with the other file, or
  text-only when both fail. Document generation never blocks the send.
- Element-level failures inside Openize or ShapeCrawler are printed as `[warning] DOCX: ...` or
  `[warning] PPTX: ...`, and the rest of the document is still written.

Two formatting limits come from the libraries rather than from this project:

- **No forced page break.** Openize exposes no page-break primitive, so the title page is a centred cover block
  at the top of page one instead of a physically separate page.
- **Literal bullet characters in the DOCX.** The Openize default template ships a numbering part without abstract
  numbering definitions, so `Paragraph.IsBullet` emits no visible marker (verified: no `w:numPr` in the output).
  Deliverables therefore use a literal `•` character. The PPTX bullets are real PowerPoint bullets.

Versions are pinned in `OpportunityHunter.csproj`: `Openize.OpenXML-SDK` 25.7.0 and `ShapeCrawler` 0.79.4.
ShapeCrawler 0.80 and later ship only a `net10.0` asset, which a `net8.0` project cannot consume (NU1202), so
0.79.4 is the newest release that still ships a `netstandard2.0` asset. Both libraries are MIT licensed.

## Project layout

| File | Responsibility |
| --- | --- |
| `Program.cs` | Orchestration only: load config, show the module menu, resolve the recipient, run the Problem Radar or hunt one opportunity, parse the JSON proposal, review loop, generate documents, send. |
| `AppConfig.cs` | Strongly typed `record` for the settings (with an optional default recipient and the optional `Industries` / `Regions` / `JobSites` lists), validated loading from `appsettings.json`, and the shared email sanity check. |
| `DeepSeekClient.cs` | Thin `HttpClient` wrapper around `https://api.deepseek.com/v1/chat/completions` (`deepseek-chat`), one public `ChatAsync`. |
| `ProblemItem.cs` | `sealed record` for one evidence-backed problem: description, source, data point, industry, region, match rationale, match score and suggested hook. |
| `ProblemRadarService.cs` | Research prompt with the anti-fabrication rules and the baked-in profile, `snake_case` JSON parsing that strips code fences, and the evidence filter (data point required, source must carry a year). |
| `ProblemRadarWriter.cs` | Renders a radar to plain Markdown, highest match score first, creating `./output/` when it is missing. |
| `ProposalService.cs` | Builds the opportunity prompt, the JSON proposal prompt and the JSON revision prompt. |
| `ProposalDocument.cs` | `ProposalDocument` and `TimelinePhase` records, the tolerant `Parse` (strips code fences, validates required fields), `ToJson`, `ToPlainText` and `ToEmailBody`. |
| `DocumentService.cs` | Renders the proposal to DOCX (Openize.OpenXML-SDK) and PPTX (ShapeCrawler), guarding each element so one failure only warns. |
| `EmailService.cs` | MailKit Gmail send over `smtp.gmail.com:587` with STARTTLS, from `Md. Akmal Hussain`; plain text plus optional DOCX/PPTX attachments. |
| `Opportunity.cs` | `record Opportunity` with Client, Background, Core Requirements, Budget Range, Deadline, plus label parsing. |
| `appsettings.example.json` | Template with placeholder values; copy it to `appsettings.json`. |
| `deploy/` | macOS daily-run installer, `launchd` wrapper and deployment notes (`deploy/DEPLOY.md`). Not part of the .NET build. |
| `.gitignore` | Keeps `appsettings.json`, `bin/`, `obj/` and `output/` out of git. |

## What is NOT implemented yet

- **Live source verification for the radar.** The named reports are never opened or fetched: citations come from
  the model's memory and the only automatic check is "the source contains a year". Verify a report before quoting
  it publicly.
- **Web search.** The radar's "search query" is a prompt line, not a search engine call, so it cannot discover a
  report the model has never seen.
- **Radar history and dedupe.** Each run writes a new dated file; there is no comparison with the previous radar and
  no de-duplication across runs. Scheduling is not built into the app either — `deploy/install-macos.sh` only wraps
  the radar in a daily `launchd` job.
- **Real tender data source.** The opportunity is simulated by the model. There is no GeM or CPPP search, no
  scraping and no portal integration (this is marked `TODO` in `Program.cs`).
- **PDF output.** Only DOCX and PPTX are generated. There is no PDF conversion step.
- **Branding and templates.** Documents use the libraries' default look: no logo, no custom theme, no colour
  palette.
- **Multi-opportunity batch runs.** One invocation hunts exactly one opportunity and sends at most one email.
- **Persistence.** No database or history: once the process exits, the draft is gone unless you saved it.
- **OAuth / Google Workspace SSO.** Gmail SMTP app passwords only.
- **Retries and rate-limit handling.** A failed DeepSeek call is reported, not retried automatically.

## Troubleshooting

| Symptom | Likely cause and fix |
| --- | --- |
| `Configuration file 'appsettings.json' was not found` | Run `cp appsettings.example.json appsettings.json` from the project folder and fill it in. |
| `still contains the example placeholder value` | A key still holds the example text; replace it with your real value. |
| `'Industries' is present but has no usable entries` | The list key exists but every entry is blank or not a string. Use `["BFSI", "Retail/QSR"]` or remove the key. |
| `[error] '...' is not a plausible email address` | A `--to` argument or typed address is malformed. Use one `@` and a dotted domain, e.g. `priya@acme.com`. |
| `'GmailAppPassword' must be the 16-character Google app password` | Use the app password from <https://myaccount.google.com/apppasswords>, not your Gmail login password. |
| `DeepSeek returned HTTP 401` | The API key is wrong, revoked, or has no credit. |
| `535-5.7.8 Username and Password not accepted` | App password is wrong, or 2-step verification is disabled on the Google account. |
| `An incomplete certificate revocation check occurred` | MailKit checks certificate revocation by default, but Gmail's SMTP certificate now publishes only a CRL that .NET on macOS cannot complete. `EmailService` therefore disables that check on macOS only (`client.CheckCertificateRevocation = !OperatingSystem.IsMacOS()`); the chain, host name and expiry are still validated. If you see this on another platform, the CRL/OCSP endpoint was unreachable at that moment. |
| `dotnet: command not found` | Install the .NET 8 SDK from <https://dotnet.microsoft.com/download>. |
| `[warning] DOCX: could not add ...` | One Word element failed inside Openize. The rest of the document is still written and attached; the warning names the element. |
| `[warning] PPTX: could not add ...` | One slide or shape failed inside ShapeCrawler. The other slides are still saved and attached. |
| `DOCX generation failed; continuing without it` | The file could not be written, usually a permissions problem on `./output/`. The email still goes out with the PPTX, or text-only. |
| `DeepSeek did not return a usable proposal JSON` | The reply was not the required JSON object, or a required field was empty. The message lists the offending fields; rerun or fix the prompt. |
| `[warning] Dropped N problem(s) with no data point ...` | The radar removed entries that had no number or no dated source. Expected: the surviving entries are the cited ones. |
| `[warning] DeepSeek did not return a usable JSON array ...` | The radar reply was not a JSON array, so no file was written. Re-run (a fresh search angle is used), or pick a narrower industry/region. |
| `No problem with a named source and a real data point came back` | The radar kept no entry and wrote nothing; the run exits `1`. Re-run or choose another industry/region. |
| `[error] Problem Radar search failed` | The DeepSeek HTTP call itself failed (401, network, timeout). The message includes the status and body. |

