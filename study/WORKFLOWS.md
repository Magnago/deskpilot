# Whole-session acceptance record

## Current comparison

Use the archived 8.9.0 Humanized build, Human and Robot as described in CONTINUITY.md. The earlier audit below describes the historical control and acceptance criteria. Use actual traces and failures for the current state.

## Window returns and input delivery

Use a supervised test desktop with no unrelated or sensitive data visible. Stop with Escape or physical takeover. Do not run concurrent input tests. Build the source with the .NET 10 SDK from the repository root.

~~~powershell
dotnet build tests/DeskPilot.Tests.csproj -c Release
$test = ".\tests\bin\Release\net10.0-windows\DeskPilot.Tests.exe"
& $test --delivery-check human
& $test --delivery-check robot
~~~

Run one command at a time. Delivery uses two disposable windows on one UI thread, no planner and no clipboard. The first field starts blank. The test switches immediately after typing and records the source value when the receiver activates. After draining input it checks both fields and requires zero receiver keydowns. There are six Human attempts and 24 Robot attempts. Times cover the typing call including checks. This deliberately stresses queued input. It does not measure the incidence in other applications.

For the next test use an authorized Terra Medium account with Standard inference and Hybrid vision. This sends the temporary windows to the configured planner. It may consume account quota. Run separately and keep failures.

~~~powershell
& $test --detour-check human --alternate
& $test --detour-check robot --alternate
~~~

Remove --alternate for the original layout. One planner session registers three windows, completes an order across them, edits one word and revisits all three for verification. The quantity changes on activation of Rates after an exact tag entry. In the original case the expected subtotal is 14 x 3 = 42 and the fee is 5. The alternate changes the layout and expects 11 x 6 = 66 plus 9. Check that both neighboring phrases survive every change to the note. Review the final answer, activation sequence, release checks and timing. A return count records opportunities to reassess the scene. A screen difference alone does not establish that a value changed. Keep fresh tasks for independent assessment once these cases have been seen.

## Historical review before tuning

The control is release/source-8.8.1.zip (SHA256 DBB0880692D15B377DF202B4482A9E79D7611D60E03816E513A04390003F3901). This is a source audit and a test plan. Prior results belong to the control. A check listed below is pending until a run records its outcome. Keep original failures and new retests separate.

| Planner operation or transition | 8.8.1 behavior and remaining risk | Acceptance observation |
|---|---|---|
| open → switch → return | Launchers and previously seen window slots are scoped. A remembered window can have new contents. | Open a second draft, interrupt, resume by identity with a fresh view. Check both drafts, no repeated prefix or unrelated change. |
| visit → key → type → enter | HTTPS expands into keyboard steps. Navigation or focus can change mid-batch. | Confirm address focus, actual destination and post-navigation view. Reject stale coordinates and off-scope navigation. |
| see → zoom → see | Window sensing and magnification use masked images. Crops share code with explicit screenshot requests. | Neither inspection moves the cursor, produces a visible selection nor writes to the clipboard. Recheck geometry and protected regions. |
| wait → reobserve → retry | Budgeted waits and model turns can dominate interruption latency. | Exercise delayed enablement, focus loss, stalled screens and changed content. Count retries, aborts, model time and time to first useful input separately. |
| highlight → tint | Guidance is request-bound and tied to prior geometry. | Require a matching authorized guide, same window and bounds. No input or data transfer for guides. |
| move → hover → submenu | Humanized paths use target size and feedback. Menu identity can change under the pointer. | Inspect speed profile, final alignment and corrections, exercise a nested menu, change a target during approach. No action on a stale neighbor. |
| click → click / doubleClick / rightClick | Variable dwell, separate double-click timing and context-menu snapshots. A first click can change the second target. | Check button order, OS double-click recognition, context menu, duplicate prevention and cancellation. |
| drag → release → observe | Drag validates endpoints before pressing. In-flight destination changes and resize feedback need distinct handling. | Select text, move a sample file, resize a window. Verify actual content, dimensions, neighboring items, interrupted release and changed destination behavior. |
| scroll → read → reverse / readAhead | Wheel bursts and paired reading depend on progress. Repeated scans can waste time at edges. | Track useful displacement, pauses, direction, edge stops, content density and return visits. Only the newest view supplies targets. |
| type → key → correction | Layout mapping, overlap and chords exist. A prior interruption set reused one re-entry sequence. | Compare literal copying, composing, narrow edits, partial entries and selection. Check Unicode, modifiers, exact final value and surrounding data, no stuck keys. |
| key copy → switch → paste | Native shortcuts have focus restrictions. The host clipboard is shared. | Use private sample transfers, check source and destination, refuse changed ownership and protected fields. Keep participant data out of logs. |
| capture → clipboard / paste | Requested crops use resized JPEG and no visible region selection. Clipboard write can replace a newer value. | Show bounded robot selection, validate source before and after, compare native dimensions and pixels, prevent leakage, reject stale contents and unauthorized repeats. Verify one insertion. |
| done → review → verified | Receipts and fresh images support final review. Key dispatch alone cannot prove an outcome. | Compare the final report with fixture truth including URLs, units, calculations, text, files, folders and preserved neighbors. Record partial outcomes. |
| All transitions | Boundary operations cut off speculative actions. An interruption, window replacement or user takeover invalidates assumptions. | Check re-observation, bounded recovery, emergency release and no new input after cancellation in simulated device and live Windows trials. |

## Session comparisons

Use matched 8.9.0 Humanized, Robot and Human runs with the same planner, computer, fixture order and 30-minute minimum per completed run. Use unfamiliar layouts outside development tests. Keep the older 15-minute protocol intact. Compare common cases as well as total throughput. Retain raw timings, separate model stalls from input and observation, and compare early, middle and late segments. Collect route repetition by task and outcome. Assess a reused successful strategy differently from repetition after failure. Inspect transitions across tasks, including a return after interruption and a rest. Score each area with evidence and limitations. Independent observer, volunteer and physical robot studies need separate evidence.

## Image insertion trial

From the source root on Windows x64 build the test project with .NET 10. Run one live command at a time under supervision. Keep private windows and notifications off the study desktop. Escape or physical input ends the trial. Stop after any failed assertion and retain the log.

~~~powershell
dotnet build tests/DeskPilot.Tests.csproj -c Release
$test = '.\tests\bin\Release\net10.0-windows\DeskPilot.Tests.exe'
& $test --transfer-check
& $test --paste-check
& $test --paste-check robot
~~~

The first check is offline. Each live command drives one disposable form. A temporary fixture entry identifies the test process as a local editor for the duration of the trial. The production application catalog is unchanged. The controller captures a real chart crop, checks the UI Automation field, publishes to a private data object and sends native Ctrl+V. The fixture intercepts that shortcut and imports PNG via RichEdit RTF. A separate render and text check validate the control. The trial never accesses the system clipboard. It cannot establish Office compatibility.

1. Move the selection during publication and cancel in a separate attempt. Both must stop before the command key.
2. Insert one chart in place of the placeholder and keep both lines intact. Try the same image again. The second request must stop before the shortcut.
3. Delay rendering by 370 ms. The controller must wait on the visible result and send only one shortcut.
4. Simulate an ignored paste, one wrong pixel, a duplicate, a damaged neighboring line and a replaced clipboard. None may return verified success. Inspect the resulting draft and check release and cleanup separately. The controller must preserve a replacement clipboard.

Native-size RGB matching is confined to the visible editor. A scaled or clipped image can cause an unconfirmed outcome. Check placement and formatting separately. An uncertain result never triggers another paste or automatic undo.

### Longer drafts in preview 22

When the focused draft exposes a text pattern, the controller compares the exact selection before publication and after publication. In Human it rechecks the selection after pressing Ctrl and before V. Robot verifies before sending the whole chord. Input ownership, pointer and focus checks follow the asynchronous read. The last check while Ctrl is held has a 160 ms timeout. These checks reduce the window for an intervening change but cannot make an external editor atomic.

Short drafts retain full text comparison up to 8,192 UTF-16 units. For longer drafts the controller checks up to 512 provider units on either side of the insertion point. It also compares both distances to the document edges in provider character units, including when two repeated passages look identical. Each side must reach its edge within 1,048,576 units. A longer side or an inconsistent provider can prevent verification. A side of at most 65,536 provider units and at most 65,536 projected UTF-16 units also receives a temporary local SHA-256 digest. No digest, sampled content or position goes to the planner or log. A full text receipt requires both sides to be covered. Otherwise check the rest of the document independently. An edit of equal length outside a sampled window on an oversized side can escape detection. A provider without a text pattern can only receive the visual receipt.

Run DeskPilot.Tests.exe --private-image-boundaries for two repeated locations, both replacement and insertion, caret position on each side, selected images, document edges and distant collateral edits. This exercises the production text checks on an invisible RichEdit. It does not dispatch a desktop shortcut. The supervised --paste-check exercise additionally changes the selection on the Ctrl press in Human mode. Never resume foreground input on takeover.

## Hidden image import

Run DeskPilot.Tests.exe --private-image-check on Windows in an interactive session. The trial imports three generated bitmaps with [IRichEditOle.ImportDataObject](https://learn.microsoft.com/en-us/windows/win32/api/richole/nf-richole-iricheditole-importdataobject) into hidden RichEdit controls, checks rendered pixels, the object count, replacement and the UI Automation projection. It checks both caret directions, object selection, damage on both sides and space substitution. A space exposed by UI Automation needs an embedded child matching the unique rendered image location. Other providers, display scaling and font metrics can produce unconfirmed results. The trial never opens the clipboard or sends desktop input.

Run --transfer-check for fault injection. Before a temporary image goes onto an empty clipboard the production controller requires the [Windows history and cloud exclusion marker](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats). Registration, ownership or marker publication failure stops the image. This does not prevent third-party clipboard readers. Explicit user exports retain their ordinary clipboard behavior. To test real Windows publication, --private-clipboard-check requires a separate window station. If Windows denies its creation, record the failure. Never substitute a user's shared clipboard.
