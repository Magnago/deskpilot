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
