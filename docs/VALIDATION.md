# DeskPilot Preview 114 | Repeat runs, harder pages and the app window

GPT-6.1 Terra, medium effort, Fast inference, Hybrid vision, Robot mode, throwaway browser profile. Public sites were checked against known facts by text patterns. Local pages were checked against what the server recorded. BBC, weather and OpenStreetMap answers have no independent reference.

## Results

| Test | Package | Result |
|---|---|---|
| 27 tasks, five rounds (19 public sites, 8 local pages) | First 114 build | 126 of 135 |
| Drag and drop, two kinds, five rounds each | Final 114 build | 10 of 10 |
| 26 other tasks from the first test, one round | Final 114 build | 26 of 26 |
| Portuguese and Japanese Wikipedia, one run each | Final 114 build | 2 of 2 |
| App window: Robot, F8, Resume, Esc, window choice | Final 114 build | 10 of 10 checks |
| Edge, small window, 3 zoom steps in and out, Portuguese browser, Japanese site | Development build | 10 of 10 |

The nine failures in the first test were four drag and drop runs and five Google Flights runs. The drag fault was then fixed and is the only product change between the two builds. Google Flights showed its own error page, including after a reload. It completed in the later single run. The cause is not known.

Every link in the 135 runs and the 38 final runs matched the browser's address.

## Speed

For 17 public sites, AI turns fell from 118 in one round of 113 to about 108 per round in 114. Time did not improve measurably. AI replies had a median of 1.18 s before and 1.26 s after, and waiting for scrolling to stop added about 7 s per round.

## Limits

- 134 of 135 and 36 of 38 test windows opened blank and were reopened before DeskPilot started. The cause is unknown. Whether it can happen outside the test is unknown.
- Open Library was not tested on 114. It stopped answering, also to a plain request.
- IKEA, timeanddate, Google Flights and file upload still cause rechecks.
- The "page kept changing" note still appears on some pages that do change, and on some that look still.
- Not tested: real accounts, payments, Firefox and Human mode.

Preview 115 hides the main bar during a task and lets a typed message steer it. The table above is from preview 114. On 115, the app window passed 11 of 11 checks, and steering a half-filled form passed in 2 of 2 runs. The steering test opened the bar from code, not with a physical mouse click.

The build passed 2,380 offline checks and the other packaging checks. The tested DLL matched the package.

## Preview 117

All live runs below used Terra Medium with Fast unless marked. They ran on development builds of 117, and small fixes were made in between. The Codex allowance ran low, so the last checks used Haiku.

| Test | Result |
|---|---|
| 30 tasks, one round (public sites and local pages) | 30 of 30 |
| Reading one long local page, 116 against 117 | about 31 s against 14 to 19 s, same answers |
| Long form, 116 once against 117 four times | 23.2 s against 16.6 to 21.9 s |
| Long form while the mouse moved all the time and clicked another program every 3.5 s, after the last fix | 5 of 5 |
| Short public form in the same way, after the last fix | 3 of 3 |
| Opening a program in the same way | 4 of 4 |
| Clicking the badge or opening the bar, then changing the request (Haiku Medium) | 4 of 4 |

With Haiku Medium on the final code: 6 of 6 other tasks passed, two of them with a busy mouse, and so did the 11 app window checks. The long form passed 2 of 2 without other mouse use and 2 of 4 with it. One of the two failures ended after repeated replies in a wrong format. The other left out the full stop at the end of the notes.

Two busy runs stopped before the last fix, because the window title changed after the form was sent. One of the operator's seven clicks was lost in one run, as it fell in a moment when DeskPilot was typing.

The operator's mouse was simulated by software. A physical mouse was not tested. Human mode was not tested and has none of these changes.

### Haiku Medium and Terra Medium

The same 30 tasks, one run each, on 117 without other mouse use. The Terra round ran on a slightly earlier build of the same day.

| | Terra Medium, Fast | Haiku Medium |
|---|---|---|
| Correct | 30 of 30 | 29 of 30 |
| Time for the 29 tasks both finished | 383 s | 467 s |

Haiku was faster on 6 of those 29 tasks. The one failure was the long form. Haiku wrote a sentence before its commands, and DeskPilot threw the whole reply away. Since 118 DeskPilot keeps the commands, and the long form then passed 5 of 5 with Haiku, with a median of 26.6 s.

On the 118 code, Haiku Medium also passed 10 of 10 runs on 8 pages. Two of them were public practice forms that DeskPilot had not been tested on before, run twice each: one with choices and a time field, one with a date picker. The other six were run once each. Some replies still had no commands at all. DeskPilot asked again and the tasks finished.
