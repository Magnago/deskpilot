# DeskLab | Windows controller comparison

## Purpose

Evaluate Humanized over complete work sessions using the real Terra Medium visual planner and local sample data. Assess each version on the same sequence. This study tests the controller and planner together. Keep human-subject studies and physical robot validation separate.

## Apparatus and controls

Use a Windows x64 desktop with the .NET 10 SDK, Windows Desktop Runtime, MSVC x64 tools and Windows SDK with C++/WinRT, PowerShell 7, Python 3 and Chrome. Real planning requires the signed-in Windows Codex CLI and consumes account allowance. Expect many calls and substantial cached context. Keep the desktop clear and supervise it. Do not enter personal data or interact with unrelated windows during a run. Escape cancels the browser test. Interference and focus changes may also interrupt the controller.

Each invocation creates a new temporary Chrome profile and uses a page served on loopback. Browser host resolution is limited to loopback. The planner receives application images, the generic case request, previous context and action receipts. It has no DOM access or direct actuation. The harness authorizes a small set of editing keys, text limited to letters, digits and spaces, pointer operations inside the page region, visual inspection and completion. The controller's normal focus and input checks still apply. The fixture supplies the expected results to its own scorer only. Do not start the live stages concurrently.

## Cases

One work order contains seven cases.

1. Select the named route among four controls.
2. Read a table and file the lightest material.
3. Switch from Notes to Stock, calculate a total and enter the digits.
4. Open Log and read a tag from a scrollable list.
5. Copy a dispatch note exactly.
6. Replace the destination in a partially completed entry, preserving all other characters.
7. Complete a dispatch note after an injected interruption. The field disables after five characters for 1.6 seconds.

The work order changes destinations, values, ordering, tag positions, names and tab layout. The sequence is deterministic across arms. The planner receives one case at a time. One controller session stays alive throughout the trial. After each seven-case order the trial restarts the model connection to limit context growth. The controller keeps its recent history, behavior state and current window. Its history includes a bounded sample of earlier results, so a later case is a return visit.

## Commands

From the source root run the following in PowerShell 7. The build script checks a clean extraction. Use a fresh output path for each build.

```powershell
./Build-Humanized.ps1 -OutputDirectory ./lab-build
$tests = './lab-build/extracted/tests/bin/Release/net10.0-windows/DeskPilot.Tests.exe'
& $tests --browser-check lap --record humanized-lap.json
& $tests --browser-check balanced-lap --record balanced-lap.json
```

A lap is seven cases. For a sustained trial use the following commands, observing one run through completion before starting the next. Redirect output to separate logs. A nonzero exit and unfinished cases must remain in the study record.

```powershell
& $tests --browser-check circuit --record candidate.json *> candidate.log
& $tests --browser-check balanced-circuit --record balanced.json *> balanced.log
```

For the previous controller, extract the 8.8.0-preview.1 source archive separately. Copy only tests/BrowserTrial.cs, tests/Circuit.cs, tests/DeskPilot.Tests.csproj and study/DeskLab.html from the candidate into corresponding directories there. Leave that controller's src and native trees unchanged. Build the previous tests project with dotnet build -c Release and run its test executable with the same circuit arguments, recording previous.json and previous.log. Keep the same physical desktop, display scaling, keyboard layout, CLI model and browser size in every condition. Preserve original records with date, version and condition. Counterbalance order in replications.

```powershell
python -B study/circuit_report.py previous.json balanced.json candidate.json -o comparison.md
```

## Measurement rules

The trial finishes the current case after 900 seconds of controller time, stops after at most 84 cases and has a 1,150 second outer safety timeout. A run shorter than 900 seconds fails the duration criterion. An incorrect submission is counted even if the controller reports success. If the page does not advance exactly once or input remains held, the test stops. Page measurements are aggregate counts, timings and distances, without raw keys or text. The runner's local console log can contain its own generated sample answers. Use this only for the included synthetic data.

Report throughput and unmatched cases separately. For the matched comparison, use the longest common case prefix and include all errors. Timing for each case includes the planner and a fresh report from the page. Browser time starts when the case becomes visible and includes any previous case review. The first input metric covers clicks, wheel events or typing. Movement is sampled only in the exercise area. Report missing measurements separately from zeros. Per-case keyboard statistics use printable keys, and correction counts cover Backspace and Delete. Resume time runs from re-enabling the field until the next printable key. A click or selection before that key is part of recovery time.

Compare the first and last complete matched work orders by elapsed case time. Interpret timing alongside correctness and model latency. The layout, letters typed, scroll distance and inference costs vary. Speed alone cannot establish learning or fatigue. This controlled local exercise does not cover unrestricted web use, hardware dynamics or perceived human likeness.
