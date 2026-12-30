# Showing DeskPilot at the university

**Introduce the machine as a robot.** The Windows controller moves the real pointer and sends keyboard input. The planner receives selected window images. The times in the study come from a local instrumented exercise. They do not describe how a volunteer or a physical arm performed.

## A short demonstration of returning to a task

Follow the setup below and use the source test in WORKFLOWS.md under Window returns and input delivery. Show the audience the original quantity. When the robot checks the price, the exercise updates the order in the background. Have the audience predict the subtotal using the new quantity. Watch which value the robot uses on return, whether the note keeps its spaces and whether the final review visits all three windows. Run each mode on a fresh copy. Compare the time spent waiting for the planner and the number of decisions alongside the total time. This exercise uses temporary Windows forms and a live planner.

## Before the audience arrives

1. Use a dedicated Windows x64 study account with .NET Desktop Runtime 10. Extract the entire Windows archive. Keep only disposable material open, and keep notifications, passwords, personal documents and unrelated windows out of the session.
2. For a real planner run, use the configured Codex CLI account with permission to send the sample images. Check the available usage allowance. The comparison uses Terra Medium, **Standard** inference, Hybrid vision and Human mode. Use Settings > Mode to choose Robot for the same exercise on fresh samples. The robot skips simulated timing and still checks the application. Keep the planner and inference settings identical. Choose Standard explicitly if Fast is selected. A time limit applies to one request. Several requests in one session can span the demonstration.
3. Supervise the run. Test Escape before showcasing it. F8 pauses in the app when available. Escape ends a live trial. Physical keyboard or mouse activity can pause automation in the application. The lab takeover monitor cancels on physical input or browser focus loss. Stop the production session before taking over. Inspect partial work before resuming.
4. For the automated exercise, use the test executable compiled from the matching source archive. Follow [the Windows protocol](CONTINUITY.md). Preflight with the seven-case smoke run on the demonstration machine. Keep the report available as an offline backup with actual recorded outcomes.

## Compare the two modes in three minutes

Start with a disposable blank draft. In **Settings → Mode**, choose **Human**. Ask the robot to type “Go Aspen by noon”, then ask it to “Replace only Aspen with Delta, preserving the rest.” Watch how the pointer approaches the field, whether the text stays intact during the change and what happens before the next task. Confirm the final line reads “Go Delta by noon”. Repeat on a fresh draft with **Robot**. Keep the model and inference setting the same. Show the elapsed request time and model time in Activity. They can overlap, so use the event logs to compare the controller directly.

For a reproducible local alternative without model calls, run the two document checks and the two workflow checks from the source build. Use the same command with and without the final argument `robot`. The browser `edges` test also exercises both modes on a local page. End each trial before starting another. Physical takeover, Escape or an unexpected focus change ends a supervised input trial.

## A 35–45 minute program

| Time | What the audience can watch | What to explain |
|---|---|---|
| 0–3 min | Show the working badge and open a harmless draft. Ask for a short note and one narrow correction. | The robot distinguishes planning, typing and checking. A long gap may be model latency. It has no reason to move the pointer while it waits. |
| 3–5 min | Run the workflow and document checks separately. | These are scripted Windows checks. Watch the chart selection, private transfer, menu, edited file, changed drop target and resize. The form intercepts sample clipboard shortcuts so the existing system clipboard stays private. |
| 5–36 min | Run the candidate continuity exercise once, supervised. Keep the task window in front. | The planner receives one case at a time. Contrast the way it scans a table with the way it enters a note. Look for evidence checks after the page pauses. The robot label is on the local page. The application badge belongs to the interactive app. |
| 36–42 min | Open the interactive comparison and inspect an interrupted case, an amendment and a late reading task. | Compare model time, first action, recovery and final correctness. A fast run or correct answer alone cannot establish human resemblance. |

For a rehearsal without model calls use the local workflow and document checks and the recorded comparison. Label the prerecorded results as such. To show one continuous planner session, run the timed exercise uninterrupted. The two shorter forms and any separate app requests are independent demonstrations.

## Useful prompts in the application

- “In this sample draft replace only Aspen with Delta. Keep the dates, quantities and surrounding text. Show me the result.”
- “Compare the weights in these sample records. Tell me which is lighter and verify the units. Do not edit the document.”
- “Take a screenshot of only the chart and copy it to the clipboard.” Use this only with a disposable clipboard. This explicitly replaces its contents.
- “Take a screenshot of the chart and paste it into the blank local draft.” Use a compatible local image editor. A temporary paste requires an empty clipboard and a verified editable target. Treat an unsupported editor or an unavailable clipboard as a handoff. Inspect the result before continuing.

## Image insertion demonstration

Use the [private RichEdit trial](WORKFLOWS.md#image-insertion-trial) to demonstrate the two modes on the same local example. The test intercepts Ctrl+V and inserts a sample image in a Windows RichEdit document. Watch the line above and below it. The delayed case paints later. The two-copy and damaged-text cases deliberately simulate editor faults. A safe stop is expected in both. The test leaves the system clipboard alone.

In the application, keep the image at native size and entirely visible. The controller checks for an existing copy, rechecks the destination and verifies one rendered match. An unconfirmed paste can still have changed the document. Inspect before retrying. Use a separate disposable study account for tests involving the actual clipboard or an Office application.

## Stopping and diagnosis

A wrong target, unexpected focus or a protected control is a reason to stop. Leave the user in control and inspect the actual document, cursor, selection and held inputs. A delivered key does not establish that a file was saved. Check the file and its neighbors. Do not restart an interrupted entry from the beginning without inspecting it. Keep failed run logs separate from completed runs. The source archive includes optional simulated device tests. A physical robot needs its own independent emergency stop, sensor verification and a separate supervised validation.
