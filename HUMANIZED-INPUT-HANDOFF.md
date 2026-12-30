# Humanized input continuation

## Mission for the next engineer

Finish the new Humanized input mode until repeated local tests demonstrate smooth,
bounded, accelerating/decelerating pointer travel; natural click/key holds;
incremental, variably spaced scrolling that changes the target; and accurate text
entry with context-sensitive, nonuniform timing. Reading pauses are already tied
to fresh browser observations and overlap inference. Preserve those properties,
the original speed modes, and all existing focus, cancellation, privacy, and
screenshot safeguards. Treat this as an input-quality and reliability task.
Do not weaken validation or replace native Windows input with synthetic UI calls.

## Scope and state

Work only on branch `8.6-humanized`; commit `9d6dec5` is the untouched 8.6.0 baseline.
All implementation is uncommitted. Do not reset or clean the worktree: it contains
untracked user archives and historical folders unrelated to this work.

The project adds a fourth/default `Pace.Humanized` mode. Existing Quick, Balanced,
and Detailed behavior should stay unchanged. `src/HumanInput.cs` owns randomized
motion and timing. `src/Desktop.cs`, `src/Hands.cs`, `src/InputPacing.cs`, and
`src/VisionSession.cs` integrate it. `src/WindowContext.cs` permits only the
`DeskPilot.Tests` executable to use the in-process UI fixture.

Current additions include curved pointer paths, variable click/key holds,
incremental wheel ticks, character-sensitive typing delays, separate URL typing
cadence, and reading delays overlapped with model inference. No release package
has been produced. Version is 8.6.1 and instance slot is `Workspace.Humanized`.

## Validation commands

```powershell
dotnet build tests/DeskPilot.Tests.csproj -c Release --no-restore
& "tests\bin\Release\net10.0-windows\DeskPilot.Tests.exe"
& "tests\bin\Release\net10.0-windows\DeskPilot.Tests.exe" --settings-check
& "tests\bin\Release\net10.0-windows\DeskPilot.Tests.exe" --input-check
```

The full regression suite previously passed all 346 checks; rerun after changes.
The settings check passed and confirms Humanized is the default.

`--input-check` is the critical live test. It records actual cursor positions,
SendInput event timing, scroll effects, and typed text in a synthetic foreground
WinForms target. The fixture now runs a WinForms message loop, uses its real UI
thread, supplies a real captured frame, and hides the caret around click/scroll
capture. Do not bypass Desktop.Pointer or Desktop.Keyboard to make it pass.

## Current blocker

The latest completed live run passed pointer motion (59 samples, 17 px max
observed jump, deceleration confirmed), actual click (120 ms hold), and five
separate wheel events. It failed only the fixture's scroll-position assertion.
Removing the redundant `ShowCaret` restore and waiting 250 ms did not resolve it.
Next inspect whether the synthetic field's selection/caret is forcing its viewport
back to the bottom before measurement. A dedicated scroll fixture or native
`EM_GETFIRSTVISIBLELINE` before/after would isolate this without changing input code.

The pointer path has undergone several live-test iterations. Current
`HumanInput.Path` caches spatially bounded points along a cubic curve, skips
redundant sub-8px curve samples, applies smoothstep easing, and advances at most
one cached point per call. `Desktop.Move` permits elapsed fractions beyond 1 in
Humanized mode so final points are not skipped. Verify this carefully: endpoint
handling and timer stalls previously caused large jumps or a canceled stroke.

No complete typing result has yet been obtained. Occasional initial `desktop.Look`
failures come from transient fixture focus. Retry with the desktop undisturbed
and/or reacquire the fixture context/frame immediately before each stage. Do not
weaken production focus checks.

The live fixture requires >20 motion samples, maximum observed displacement <45
pixels, and lower displacement near the end than near the beginning. It then
requires a single held click, five separate wheel events that really scroll with
nonuniform intervals, and exact typed text with varied per-character gaps.

## Next steps

1. Finish/fix pointer delivery until the live motion checks pass repeatedly, not
   just once. Preserve exact endpoints and existing cancellation/focus safeguards.
2. Complete real wheel and typing checks. Keep focus and screenshot verification;
   do not solve fixture artifacts by removing production safeguards.
3. Add deterministic dense-path tests for short/long strokes and delayed timer
   samples. Current `path.At` tests alone did not catch endpoint/timer artifacts.
4. Rerun all 346 regression checks, settings, and live input checks. Remove any
   temporary diagnostics, then commit only source/test changes (never archives).
5. Only after those checks pass, create the separate humanized release package.
6. For a stronger end-to-end trial, use the built UI with a harmless text/scroll
   page. Keep the desktop undisturbed during input tests. No external website is
   needed for the local behavioral validation.
