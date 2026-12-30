# DeskPilot interaction study

## Question

Do people perceive more natural continuity over a session with the new Humanized mode than with Balanced, while both modes maintain task accuracy and safe interruption?

Treat the 9/10 target as a research hypothesis. A staged lab exercise measures a few behaviors. Demonstrating a full session requires additional matched sessions and independent ratings. No volunteer results ship with this project.

## Two separate tests

1. **Short exercise.** Use SessionLab.html, a local page with six fixed tasks. The agent and participant versions use the same visible tasks and measurements. The automated version replaces the consent screen with a start button and posts summaries to a temporary loopback server. It gives the planner a short goal at each transition. Agent elapsed times include screen capture, inference, verification and that handoff. Participant times include reading the displayed instructions. Report these differences. Never interpret a pause as a direct measure of attention or understanding.
2. **Sustained session.** Compare recorded 15–30 minute sessions on the same computer. One scripted endurance run checks input delivery and recovery. It cannot substitute for a session with a real planner, volunteers and observers. Use a clean study account, local sample documents and no personal data.

## Volunteer pilot

- Arrange any required university review and informed consent before recruiting. Start with 10–15 adult volunteers for an exploratory pilot. Decide on a sample size for a confirmatory study separately. Participation and recordings are separate choices.
- Use identical screen scaling, keyboard layout, pointer settings and browser viewport. Check the agent summary's viewport in CSS pixels. Match that with the participant browser at 100% zoom. Use the same hardware. Record deviations.
- Give everyone the same practice on unrelated examples. The six short tasks have a fixed order. Reserve different content and layouts for final evaluation. Counterbalance the order of the longer session tasks and agent modes.
- Open SessionLab.html locally in Chrome. The participant can decline by closing the page. They start their own session and choose whether to save the summary. Closing the page discards unsaved data. No global input recording is used. Do not type private data. Timing patterns can be distinctive. Keep exports private.
- The page records task outcome, skips, time, total pointer travel in the exercise, span of pointer movement, clicks, key duration and interval medians, overlap, corrections, scroll events, direction changes, focus loss and time to resume. The export contains no field values or individual key events. Counts depend on the browser and device. A zero is distinct from an unavailable measurement.
- One JSON file per session. Keep interrupted or missing files in a separate failure log along with the reason. Include failed trials in accuracy totals. Analyze each participant's first complete pilot separately from retests.

## Reproduce the automated side

Use Windows x64, Chrome, .NET 10 SDK and Desktop Runtime, PowerShell 7 and Visual Studio C++ build tools with Windows SDK and C++/WinRT. For the AI trials, use a signed-in Codex CLI with Terra Medium available. Those trials use subscription allowance and share selected screenshots of the local sample page with the planner. The test browser uses a temporary profile. Do not have private information over the test window.

Run these from the source root in PowerShell. The default checks, model simulation and settings checks are offline. The remaining commands take the foreground and use the physical cursor. Run them one at a time with the keyboard and mouse free. The interactive tests close their own test browser.

```powershell
dotnet build tests/DeskPilot.Tests.csproj -c Release
$test = '.\tests\bin\Release\net10.0-windows\DeskPilot.Tests.exe'
& $test
& $test --model-check
& $test --settings-check
& $test --input-check
& $test --browser-check keyboard keys pointer interrupt scroll --record mechanics.json
& $test --browser-check feedback
& $test --browser-check session --record ten-rounds.json
& $test --browser-check endurance --record endurance.json
```

The next three commands use the real AI planner. Keep each run's console output and use new filenames for repeats.

```powershell
& $test --browser-check exam
& $test --browser-check study --record humanized.json
& $test --browser-check balanced-study --record balanced.json
```

The exam uses a table, two text fields and exact click counts. The six-task study checks each transition and the resulting answers, including a forced interruption. When a trial stops early, retain its log and any partial file. Exclude partial files from the completed-session comparison.

## Sustained comparison and scoring

Use an equivalent set of unfamiliar scenarios for both volunteers and the agent. For example, locate two facts in a sample article, compare items in a new layout, transcribe a paragraph into a local editor, resume a partially completed form, and revisit an earlier task. Vary target distance, width and reading difficulty. Change one control while approaching it. Specify correct outcomes and the moment of interruption in advance. Use the same time limit. Count accidental clicks, duplicate edits and lost work separately. A tested observer can stop an unsafe trial.

With separate recording consent, capture only the lab area, without identities, unrelated windows or private information. Keep timing intact. Remove labels that reveal the agent mode. Randomize recording order and assign neutral IDs. At least three independent observers should rate the same set of sessions before they learn their sources. Keep the source column empty until scores are locked, then join the key with Participant, Humanized or Balanced. Use the header in ratings.csv and one row per observer and recording. Never substitute a model or scripted test for a person.

| Domain | Weight | What observers rate |
| --- | ---: | --- |
| Mouse | 15% | Approach, braking, targeting and response to a change |
| Keyboard | 15% | Rhythm, preparation and editing |
| Scroll | 10% | Progress, pauses, reversals and visual continuity |
| Attention | 15% | Whether visible action follows task-relevant evidence |
| Planning | 15% | Coherence of the sequence and decisions |
| Recovery | 10% | Handling interruption and partial work |
| Learning | 10% | Reuse of familiar layouts after checking the current view |
| Continuity | 10% | Consistent behavior at the start, middle and end |

Use a scale of 0–10. Zero means the behavior is absent or incoherent, five means plausible in isolated steps with visible breakdowns, and ten means consistently comparable to the matched human references. Leave an unobservable domain unrated and collect another suitable recording. Do not fill missing scores with zero. The analysis rejects incomplete rows.

Calculate the weighted sum per recording. Take each observer's median for a mode, then the median across observers. Report human reference scores, dispersion, accuracy and all failures. Treat a median of at least 9 as a candidate result only if matched people and multiple independent observers were present, task success is at least as high as the matched human sample, and there are no unintended actions, stuck keys, duplicate submissions or privacy failures. A pilot warrants a provisional statement limited to the tested scenarios. Recheck on a held-out set before generalizing.

## Whole-session scoring workflow

Use the separate [coordinator guide](WHOLE-SESSION.md) and [session register](sessions.csv) for the 15–30 minute comparison. The whole-session tool prepares randomized observer ballots and checks that all observers rated the same recordings. Keep the short exercise exports separate.

## Analyze the short exercise locally

Put only completed DP-Lab-1 JSON files together in a folder. Keep recordings, consent and the clip key separate. Python 3.10 or later is sufficient.

```powershell
python -B study/test_compare.py
python study/compare.py .\completed --out comparison.md
python study/compare.py .\completed --ratings .\scored.csv --out rated-comparison.md
```

The report groups by viewport, excludes paste or focus loss from timing summaries, and retains them in outcome totals. Missing sources receive no rating. The program cannot establish consent, independence, representativeness, safety or external validity. Document each separately.
