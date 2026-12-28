# DeskPilot for Windows

## DeskPilot 8.5.0

[Launch](release/DeskPilot-8.5.0/DeskPilot.exe) | [Setup](release/DeskPilot-8.5.0/START-HERE.txt) | [Validation](release/VALIDATION-8.5.0.md) | [Activity](release/RUN-8.5.0.txt)

Broader coverage. Menus and dropdown lists are part of the view, password boxes are covered instead of ending the task, and unresponsive or missing programs no longer stop a run.

## DeskPilot 8.4.0

[Launch](release/DeskPilot-8.4.0/DeskPilot.exe) | [Setup](release/DeskPilot-8.4.0/START-HERE.txt) | [Validation](release/VALIDATION-8.4.0.md) | [Activity](release/RUN-8.4.0.txt)

Focus on finishing tasks. Mouse movement, new dialogs, page title changes and button wording no longer end a run. It saves files, writes formulas and completes requested final steps without confirmation.

## DeskPilot 8.3.0

[Launch](release/DeskPilot-8.3.0/DeskPilot.exe) | [Windows x64](release/DeskPilot-8.3.0-Windows-x64.zip) | [Setup](release/DeskPilot-8.3.0/START-HERE.txt) | [Validation](release/VALIDATION-8.3.0.md) | [Activity](release/RUN-8.3.0.txt) | [Answers](release/ANSWERS-8.3.0.txt)

DeskPilot completed the original Disney request without help in all four release runs. One finished under 45 seconds. That run used an official starting ticket price and two on-site hotel tables. It gave less detail per park than the 8.2 reference. The fastest run with four separate peak ticket prices and two hotel tables took 58.75 seconds. The under-45 result is a best case, and full detail at that speed remains unproven.

The mean fell from the archived 64.12 s baseline to 53.49 s across four trials (16.6% less time). Average tokens including cache reads fell from 495,700 to 297,099 (40.1% less). The new build supports checked keyboard navigation, paired reading through a native wheel scroll, and recovery from an early ungrounded answer. It retains Terra Medium via Codex, Fast, Balanced and Hybrid vision.

## DeskPilot 8.2.0

[Launch](release/DeskPilot-8.2.0/DeskPilot.exe) | [Windows x64](release/DeskPilot-8.2.0-Windows-x64.zip) | [Setup](release/DeskPilot-8.2.0/START-HERE.txt) | [Validation](release/VALIDATION-8.2.0.md) | [Activity](release/RUN-8.2.0.txt)

The goal was to get closer to human and Skydive speed while retaining Terra Medium via the Codex subscription, Hybrid vision, native Windows input and result verification. Tested all five improvement areas. Streaming now starts eligible cursor approaches while further commands arrive. Actual button presses and key input wait for the completed plan. Desktop video stays local and Terra receives selected frames. Codex Fast is the startup preference and may use more allowance. Use End session, then Settings > Inference > Standard to conserve allowance.

The three Chrome tasks averaged 24.88 seconds on Fast against the archived 36.74 seconds on 8.1.4. Standard took 27.54 seconds. All nine browser answers and the mouse-only Calculator task passed. The five measured Calculator click intervals averaged 285 ms. These results do not establish a human or Skydive speed comparison.

## DeskPilot 8.1.4

[Launch](release/DeskPilot-8.1.4/DeskPilot.exe) | [Windows x64](release/DeskPilot-8.1.4-Windows-x64.zip) | [Setup](release/DeskPilot-8.1.4/START-HERE.txt) | [Validation](release/VALIDATION-8.1.4.md) | [Activity](release/RUN-8.1.4.txt)

Target at least twice the wheel speed and 20% less total time on matched tasks while keeping Terra Medium, Hybrid vision and verified completion. All three fixed browser requests passed on both builds. Total time fell from 46.30 to 36.74 seconds. Median wheel readiness was 376 ms against an estimated baseline of at least 1,697 ms. See validation for sample limits, the slower individual task, editor checks and travel research.

## DeskPilot 8.1.3

[Launch DeskPilot 8.1.3](release/DeskPilot-8.1.3/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-8.1.3-Windows-x64.zip) | [Setup](release/DeskPilot-8.1.3/START-HERE.txt) | [Validation](release/VALIDATION-8.1.3.md) | [Activity](release/RUN-8.1.3.txt)

Successful interactions reset the consecutive recovery counters. Long tasks can recover from unrelated page changes and use the last model call to report partial findings when retry or planning limits are reached. See validation for the live Chrome replay and regression checks.

## DeskPilot 8.1.2

[Launch DeskPilot 8.1.2](release/DeskPilot-8.1.2/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-8.1.2-Windows-x64.zip) | [Setup](release/DeskPilot-8.1.2/START-HERE.txt) | [Validation](release/VALIDATION-8.1.2.md) | [Activity](release/RUN-8.1.2.txt)

Editing requests can now preserve the remaining content without switching the entire request to observation mode. The final live sample covered two sessions with browser research and document editing. See the report for the original failure and validation limits.

## DeskPilot 8.1.1

[Launch DeskPilot 8.1.1](release/DeskPilot-8.1.1/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-8.1.1-Windows-x64.zip) | [Setup](release/DeskPilot-8.1.1/START-HERE.txt) | [Validation](release/VALIDATION-8.1.1.md) | [Activity](release/RUN-8.1.1.txt)

Stale views trigger a fresh observation of the same eligible window. Terra reviews proposed results and can gather more evidence. Hybrid is the default. Settings > Live vision > Snapshots uses individual window captures with the same native mouse and keyboard controls. Close any older DeskPilot session before starting this version.

## DeskPilot 8.1.0

[Launch DeskPilot 8.1](release/DeskPilot-8.1.0/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-8.1.0-Windows-x64.zip) | [Setup](release/DeskPilot-8.1.0/START-HERE.txt) | [Validation](release/VALIDATION-8.1.0.md) | [Activity](release/RUN-8.1.0.txt)

Terra Medium plans from the current window, the request and recent actions. Every eligible app uses the same visual loop. DeskPilot performs native mouse and keyboard input, interrupts a batch when the target changes, and returns updated images. Auto mode and Auto context start enabled. Keep sensitive data out of view. The selected model can receive images of the active window. Explicit screenshot transfers replace the clipboard.

The current source and checks are under src and tests. The lab directory and older release folders contain historical material. For the 8.1 benchmark and the slower result on the multi-app task see the validation report.

## DeskPilot 8.0.0

[Launch DeskPilot](release/DeskPilot-8.0.0/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-8.0.0-Windows-x64.zip) | [Setup](release/DeskPilot-8.0.0/START-HERE.txt) | [Validation](release/VALIDATION-8.0.0.md) | [Activity](release/RUN-8.0.0.txt)

Terra Medium and Hybrid can use the current view, transfer a selected region, adjust an on-screen guide, and create new Word, Excel and PowerPoint drafts from one request. Keep Auto and Auto context enabled. Review drafts before saving. Image transfers replace the clipboard. See the validation notes for limitations and the tested Office environment.

## DeskPilot 7.8.7

[Launch DeskPilot](release/DeskPilot-7.8.7/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-7.8.7-Windows-x64.zip) | [Setup](release/DeskPilot-7.8.7/START-HERE.txt) | [Validation](release/VALIDATION-7.8.7.md)

Auto now reassesses eligible public research after the first search and after each small batch of actions. It can investigate a source, change search terms or finish early. See the setup notes for limits and query privacy.

## DeskPilot 7.8.6

[Launch DeskPilot](release/DeskPilot-7.8.6/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-7.8.6-Windows-x64.zip) | [Setup](release/DeskPilot-7.8.6/START-HERE.txt) | [Comparison](release/VALIDATION-7.8.6.md) | [Observed timeline](release/OBSERVATIONS-7.8.6.txt)

Auto mode starts eligible public research in a normal browser without a preference questionnaire. Queries go to Google using the address bar. The model can choose numbered public search results to inspect in additional tabs. Browser content and images are shared with the selected model. No step pop-ups in Auto. An unverified or sensitive action may be left pending. Turn off Auto for interactive review. Use Esc to stop.

## DeskPilot 7.8.5

[Launch DeskPilot](release/DeskPilot-7.8.5/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-7.8.5-Windows-x64.zip) | [Setup](release/DeskPilot-7.8.5/START-HERE.txt) | [Validation](release/VALIDATION-7.8.5.md)

Quit the previous workspace before launching this build. Auto mode matches multi-word site names in explicit website requests and supports .tech. With Auto context enabled, follow-ups can adopt a new address on the selected browser tab. A browser interaction interrupted by a change of page, tab or focus keeps the conversation available. Sensitive or ambiguous actions can still require review.

## DeskPilot 7.8.4

[Launch DeskPilot](release/DeskPilot-7.8.4/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-7.8.4-Windows-x64.zip) | [Setup](release/DeskPilot-7.8.4/START-HERE.txt) | [Validation](release/VALIDATION-7.8.4.md)

Terra Medium remains the default. Activity shows automatic recovery during browser tasks. An interrupted search can continue after the same field and typed text are verified twice. On eligible lookups, DeskPilot can recheck incomplete answers and read further down the page before requesting a link review. These retries share a limit of three per browser subtask. Additional model calls consume tokens. Esc stops the task.

## DeskPilot 7.8.3.1

[Launch DeskPilot](release/DeskPilot-7.8.3.1/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-7.8.3.1-Windows-x64.zip) | [Setup](release/DeskPilot-7.8.3.1/START-HERE.txt) | [Benchmark](release/benchmark-7.8.3.1.html) | [Results and sources](release/VALIDATION-7.8.3.1.md)

Settings → Model offers Terra Medium (default), Haiku Medium, Terra Low and Haiku API (Medium). End the current session to change models. Activity records effort, pace, vision mode and time limit alongside usage. The [CSV](release/benchmark-7.8.3.1.csv) separates first attempts from diagnostic repeats.

## DeskPilot 7.8.3

[Launch DeskPilot](release/DeskPilot-7.8.3/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-7.8.3-Windows-x64.zip) | [Setup](release/DeskPilot-7.8.3/START-HERE.txt) | [Live tests and limitations](release/VALIDATION-7.8.3.md)

The main bar defaults to GPT-6.1 Terra Medium via the ChatGPT sign-in in the Windows x64 npm Codex CLI (tested with 0.180.0). Settings → Model also provides Claude Code Haiku and Haiku API. End a session to switch. Terra uses isolated ephemeral app-server threads with no tools. An unavailable model or incompatible Codex CLI stops the request. There is no automatic API fallback. See the [app-server protocol](https://developers.openai.com/codex/app-server/) and [Codex sign-in options](https://developers.openai.com/codex/auth/).

The main web worker prefers a normal Chrome profile for new sites. In a fresh session, it can create a new tab in an existing window. Ask for incognito explicitly for private browsing. Both Auto mode and Auto context start enabled. The selected model can receive screenshots and visible text from signed-in pages. Review evidence before relying on model conclusions.

## Historical evaluation build 7.6p

[Launch 7.6p](release/DeskPilot-7.6p/DeskPilot.exe) | [Windows x64 package](release/DeskPilot-7.6p-evaluation-Windows-x64.zip) | [Setup](release/DeskPilot-7.6p/START-HERE.txt) | [Results and misses](release/VALIDATION-7.6p.md) | [Compare a timed run](release/compare-7.6p.html)

The 7.6p evaluation scored 7/7 on public sites in 73.90 seconds with 61,962 reported tokens. It verified all eight archived routes at 5.23 times historical median throughput. The per-activity goal remains open. Supervise real tasks. Use the folder name because the title bar still says 7.6.

## Earlier evaluations

[7.6n evaluation](release/VALIDATION-7.6n.md) | [Windows x64 test package](release/DeskPilot-7.6n-evaluation-Windows-x64.zip) | [Compare your own times](release/compare-7.6n.html)

The n round was the fastest fully correct live run, with 7/7 in 72.04 seconds and 69,691 tokens. The archive scored 7/8. See the separate follow-up records for subsequent changes to long scrolls and chapter lookups.

[7.6l evaluation](release/VALIDATION-7.6l.md) | [Windows x64 evaluation package](release/DeskPilot-7.6l-evaluation-Windows-x64.zip) | [Compare your times](release/compare-7.6l.html)

The l round recovered 7/7 live with 57,466 tokens in 80.70 seconds. It missed an archived target after scrolling. The 7.6e build below was the last earlier build that passed both suites.

[7.6k evaluation](release/VALIDATION-7.6k.md) | [Evaluation package](release/DeskPilot-7.6k-evaluation-Windows-x64.zip) | [Compare your times](release/compare-7.6k.html)

The j round achieved 7/7 in 75.07 seconds. The k build corrected two extra sites but dropped to 6/7 live and 7/8 verified archived routes. The 7.6p round later passed both suites.

## Earlier 7.6e build

[Launch 7.6e](release/DeskPilot-7.6e/DeskPilot.exe) · [Windows x64 package](release/DeskPilot-7.6e-evaluation-Windows-x64.zip) · [Setup](release/DeskPilot-7.6e/START-HERE.txt) · [Results and limitations](release/VALIDATION-7.6e.md) · [Compare your times](release/compare-7.6e.html)

The 7.6e supervised run verified 7/7 public destinations and headings in 85.01 seconds with 69,875 tokens. The revised named-article worker reached 8/8 at 5.76 times historical median throughput. Per-activity timing targets remain open. Use the 7.6e folder to distinguish this build from the earlier 7.6 app. Prior results follow for comparison. The old standalone visual probe could load a 7.3 timing DLL. Use the new hash-checked label results.

# DeskPilot 7.6 evaluation for Windows

[Open 7.6](release/DeskPilot-7.6/DeskPilot.exe) · [Windows x64 package](release/DeskPilot-7.6-evaluation-Windows-x64.zip) · [Setup](release/DeskPilot-7.6/START-HERE.txt) · [Measurements](release/VALIDATION-7.6.md) · [Compare your times](release/compare-7.6.html)

The 7.6 goal is open. Haiku and Hybrid live vision completed eight archived article tasks at 5.40× the historical median human throughput. Six of seven public website attempts passed in the evaluation round. Timing targets for scrolling, interpretation, fresh decisions and navigation remain open. The comparison page uses only times you enter. Keep the desktop supervised.

The activity log now separates mouse movement, source inspection, Haiku response time and native text entry. A private public-page session can hover over a verified navigation menu, follow a previously chosen destination, or look for a unique topic below the viewport. The assistant still has to inspect each visible target before a click.

# DeskPilot 7.5 for Windows

[Open DeskPilot](release/DeskPilot-7.5/DeskPilot.exe) · [Windows x64 ZIP](release/DeskPilot-7.5-Windows-x64.zip) · [Setup and controls](release/DeskPilot-7.5/START-HERE.txt) · [Results and limitations](release/VALIDATION-7.5.md)

**Navigate to a named article.** Start a fresh session with Hybrid selected. Try this request on a public site.

> Open https://en.wikipedia.org/wiki/Canada in Edge. Find the article titled "Ottawa" and report its main heading.

Haiku chooses links from the current document. DeskPilot scrolls and checks the live destination before clicking. It can send link names from below the fold as well as selected images to Haiku. This mode requires a new private browser window. Keep private data out of view. F8 pauses and Esc stops.

On four archived article tasks repeated twice, 7.5 verified 8/8 destinations at 5.06× the historical median-human pace. This narrow result does not establish a general speedup. Seven live public lookups matched 7.4’s answers. The separate live Ottawa example took 36.34 seconds. [Reproduce the article benchmark](lab/README-7.5.md).

## DeskPilot 7.4 archive

[Open DeskPilot](release/DeskPilot-7.4/DeskPilot.exe) · [Windows x64 ZIP](release/DeskPilot-7.4-Windows-x64.zip) · [Setup and controls](release/DeskPilot-7.4/START-HERE.txt) · [Benchmarks and limitations](release/VALIDATION-7.4.md)

**Haiku and Hybrid live vision.** Try “Open https://docs.python.org/3/ in Edge. Find the standard library module for reading and writing CSV data and report its main heading.” Give the destination goal and let Haiku choose the route. Keep private content out of view. Selected images and visible text can go to your provider. F8 pauses, Esc stops.

7.4 checks possible link positions locally while Haiku decides. The action log reports the time between consecutive browser inputs. Across seven public website tasks, the median gap fell from 2.63 s in the timing build of 7.3 to 2.18 s in 7.4. Both produced seven supported answers. This was a small supervised test in private Edge.

## DeskPilot 7.3 archive

[Open DeskPilot](release/DeskPilot-7.3/DeskPilot.exe) · [Windows x64 ZIP](release/DeskPilot-7.3-Windows-x64.zip) · [Setup and controls](release/DeskPilot-7.3/START-HERE.txt) · [Tests and benchmarks](release/VALIDATION-7.3.md)

**Haiku and Hybrid live vision.** Try “Open https://www.debian.org/ in Edge. Find the page explaining how to get help using Debian and tell me its main heading.” Leave the choice of links to Haiku. Selected text and images can go to your provider. Supervise the pointer, keep sensitive data off the page, use F8 to pause and Esc to stop.

Eight goal-only requests in private Edge took 76.33 seconds in 7.3 versus 99.80 seconds in 7.2. Both gave eight supported answers on the same pages. W3C accounted for most of the time saved. Each 7.3 task reports scan and navigation wait times in the Inspection line. See the benchmark for results by site and limitations.

## DeskPilot 7.2 archive

[Open DeskPilot](release/DeskPilot-7.2/DeskPilot.exe) · [Windows x64 ZIP](release/DeskPilot-7.2-Windows-x64.zip) · [Setup and controls](release/DeskPilot-7.2/START-HERE.txt) · [Benchmark and limitations](release/VALIDATION-7.2.md)

**Haiku and Hybrid live vision.** In a fresh session, try “Open https://www.gnu.org/ in Edge. Find the page defining free software and tell me its main heading.” Haiku chooses the route. Supervise the pointer and keep private information out of view. Selected images and text go to the model. F8 pauses and Esc stops.

On ten public websites, 7.2 completed nine requests and 7.1 completed five. The five shared successes took 42.09 seconds versus 66.71 seconds. Across nine runs per build without a human review pause, total elapsed time fell 6.3%. The compact navigator targets heading and name lookups in a managed private browser. Results can vary with the page, network and model.

## DeskPilot 7.1 archive

[Open DeskPilot](release/DeskPilot-7.1/DeskPilot.exe) · [Windows x64 ZIP](release/DeskPilot-7.1-Windows-x64.zip) · [Setup and controls](release/DeskPilot-7.1/START-HERE.txt) · [Benchmark and limitations](release/VALIDATION-7.1.md)

**Haiku with Hybrid live vision.** Quoted navigation and explicit app observations can use a single model call. Ask for a task in natural language. F8 pauses, Esc stops and End session clears context. Keep sensitive content out of view. Browser views can be shared with your Haiku provider. Use authorized sites and supervise the pointer.

Eight matched trials took 40.78 seconds with 7.1 and 58.30 seconds with 6.5. The comparison covers two websites and two Windows apps. A broader request still used four calls. See the benchmark for timing variability, accuracy and visual tests.

## DeskPilot 7.0 archive

[Open DeskPilot](release/DeskPilot-7.0/DeskPilot.exe) · [Windows x64 ZIP](release/DeskPilot-7.0-Windows-x64.zip) · [Setup and controls](release/DeskPilot-7.0/START-HERE.txt) · [Benchmarks and limitations](release/VALIDATION-7.0.md)

Choose **Hybrid**, **Contact sheet** or **Individual frames** under Live vision. Try “Open https://www.iana.org/ in Edge. Click "Domain Names", then click "Root Zone Management". Tell me the final page heading.” Keep the pointer free. F8 pauses and Esc stops.

Windows Graphics Capture feeds a bounded local buffer. Only selected views go to Haiku at decision time. Avoid sensitive material throughout the task. Connected Chrome uses one checked screenshot per decision. Desktop images require window sharing approval. The private browser supports all three modes.

Hybrid passed the most visual checks. Version 6.5 completed the matched routine tasks faster with fewer tokens. Keep 6.5 available for static browsing. The 7.0 build adds a native dependency built by the project with PowerShell 7, MSVC x64 and the Windows SDK with C++/WinRT. The ZIP includes the compiled library.

## DeskPilot 6.5 archive

[Open DeskPilot](release/DeskPilot-6.5/DeskPilot.exe) · [Windows x64 ZIP](release/DeskPilot-6.5-Windows-x64.zip) · [Setup and controls](release/DeskPilot-6.5/START-HERE.txt) · [Results and limits](release/VALIDATION-6.5.md)

Send a text request in English or Portuguese. Haiku can compare offers across six managed browser tabs and use the results in a named application. For example, try “Compare the page titles of https://www.iana.org/ and https://www.python.org/ in separate tabs. Cite each.” Then try “Return to tab 1 and read the title.”

Choose a 3, 6, 15 or 30 minute limit. **F8** pauses. **Esc** stops. **End session** clears the conversation. Keep the pointer free and supervise. Selected page images and visible data can be shared with your Haiku provider. Keep confidential material out of view. Use authorized sites and verify the evidence before acting on comparisons.

## DeskPilot 5.8 archive

[Launch DeskPilot](release/DeskPilot-5.8/DeskPilot.exe) · [Windows x64 ZIP](release/DeskPilot-5.8-Windows-x64.zip) · [Guide](release/DeskPilot-5.8/START-HERE.txt) · [Live benchmarks](release/VALIDATION-5.8.md)

For supported web requests, Haiku proposes a first action while DeskPilot prepares the browser. Local visual checks run throughout active page work. Selected screenshots still go to Haiku for visual decisions. Try “Open https://www.python.org/ in Edge and search the site for "asyncio". Report the heading of the search results page.” Keep the pointer free. **F8** pauses, **Esc** stops.

## DeskPilot 5.7 archive

[Launch DeskPilot](release/DeskPilot-5.7/DeskPilot.exe) · [Windows x64 ZIP](release/DeskPilot-5.7-Windows-x64.zip) · [Guide](release/DeskPilot-5.7/START-HERE.txt) · [Timing and validation](release/VALIDATION-5.7.md)

Haiku can plan up to three named web links together. Each follow-up link must appear once on the expected page, pass local checks and stay on the same host. The assistant can also check several price quotes while navigating. Try “Open https://www.iana.org/ in Edge. Click Domain Names, then click Root Zone Management. Tell me the final page heading.” The conversation reports time between grouped clicks. Use **F8** to pause or **Esc** to stop.

## DeskPilot 5.6 archive

[Launch DeskPilot](release/DeskPilot-5.6/DeskPilot.exe) · [Windows x64 ZIP](release/DeskPilot-5.6-Windows-x64.zip) · [Guide](release/DeskPilot-5.6/START-HERE.txt) · [Validation](release/VALIDATION-5.6.md)

To use an existing session, choose **Use Chrome tab**, switch to the desired HTTPS page in Chrome, press **Ctrl + Shift + F9**, review the local preview and choose **Connect tab**. During tasks Haiku receives visible content, potentially including account information. Use a page you can share. **Disconnect** ends the session and leaves Chrome open. Without a connection, general website browsing still requests a private window.

For comparisons, ask Haiku to record prices before changing filters. Quotes are checked against the visible page. Availability, fee totals and exhaustive coverage are unverified.

## DeskPilot 5.5 archive

[Start DeskPilot](release/DeskPilot-5.5/DeskPilot.exe) or [extract the Windows x64 package](release/DeskPilot-5.5-Windows-x64.zip). For general browsing enter a public domain or HTTPS address in the conversation box. Try “In Chrome open www.iana.org and click Domain Names. Tell me the new page title and URL.” Edge is the default. Keep the mouse and keyboard free, use **F8** to pause and **Esc** to stop.

[Setup, privacy and limits](release/DeskPilot-5.5/START-HERE.txt) · [Live test results](release/VALIDATION-5.5.md)

## DeskPilot 5.4 archive

[Run the assistant](release/DeskPilot-5.4/DeskPilot.exe) or [extract the Windows x64 package](release/DeskPilot-5.4-Windows-x64.zip). Type a request. Press **F8** to pause, **Resume** to continue or send a replacement instruction. **Esc** stops the session. See [the user guide](release/DeskPilot-5.4/START-HERE.txt) for requirements and [live tests](release/VALIDATION-5.4.md) for coverage and limitations.

## DeskPilot 4.1 archive

[Open DeskPilot 4.1](release/DeskPilot-4.1/DeskPilot.exe) or extract the [Windows package](release/DeskPilot-4.1-Windows-x64.zip). Try “Open Calculator and switch to Scientific mode.” Recognized routine controls work automatically. Esc stops the session. See [supported apps and review behavior](release/DeskPilot-4.1/START-HERE.txt) and [Windows test results](release/VALIDATION-4.1.md).

## DeskPilot 4.0 archive

Open [the assistant](release/DeskPilot-4.0/DeskPilot.exe) or extract [the Windows package](release/DeskPilot-4.0-Windows-x64.zip). Type a request in one conversation and press Enter. Haiku chooses the steps. For an open window, review the image first. If prompted, switch to the desired window and press Ctrl+Shift+J. Esc stops the session. See [setup and privacy](release/DeskPilot-4.0/START-HERE.txt) and [evidence and limitations](release/VALIDATION-4.0.md).

## DeskPilot 3.4 archive

Open [DeskPilot 3.4](release/DeskPilot-3.4/DeskPilot.exe) or extract the [Windows package](release/DeskPilot-3.4-Windows-x64.zip). Select Haiku, **Find & fill**, then **Run practice**. The practice pages are local. Leave the pointer free, use **Esc** to stop and **Close review** to finish. No form is submitted. The separate public reader remains read-only.

Watch the [User ID](release/Videos/11-User-ID.mp4), [Member ID](release/Videos/12-Member-ID.mp4) and [missing ID](release/Videos/13-Missing-ID.mp4) runs. See [test results and limits](release/VALIDATION-3.4.md).

## Arquivo da versão 3.3

Abra [DeskPilot 3.3](release/DeskPilot-3.3/DeskPilot.exe) ou extraia o [pacote com vídeo e medições](release/DeskPilot-3.3-Windows-x64.zip). Use **Start session** e **Continue** para perguntas relacionadas. **Stop session** encerra o contexto e exibe o total. Esc encerra uma leitura. O detalhamento aparece em **PLAN & ACTIVITY**. O valor de tabela do Claude Code não indica quanto resta da assinatura.

Veja o [guia](release/DeskPilot-3.3/LEIA-ME.txt), a [validação](release/VALIDACAO-3.3.md), os [tokens por pergunta](release/tokens-3.3.csv) e a [consulta ao livro de Rust](release/Videos/10-Rust-3.3.mp4).

## Arquivo da versão 3.2

Abra [DeskPilot 3.2](release/DeskPilot-3.2/DeskPilot.exe) ou extraia o [pacote com os vídeos](release/DeskPilot-3.2-Windows-x64.zip). Escolha **Start session**, faça uma pergunta e use **Continue** para manter a conversa. **Stop session** encerra a sessão e limpa o contexto local. Esc interrompe uma leitura. Consulte o [guia](release/DeskPilot-3.2/LEIA-ME.txt) e as [medições e testes](release/VALIDACAO-3.2.md).

## Arquivo da versão 3.1

Use [DeskPilot 3.1](release/DeskPilot-3.1/DeskPilot.exe) ou extraia o [pacote com os vídeos](release/DeskPilot-3.1-Windows-x64.zip). Abra **Browse**, escolha a coleção, escreva uma pergunta e selecione **Start reading**. Esc interrompe a leitura. Esta versão aplica o prazo da consulta também durante o movimento do ponteiro.

Consulte o [guia](release/DeskPilot-3.1/LEIA-ME.txt) e a [validação dos limites e da navegação](release/VALIDACAO-3.1.md). Veja as consultas ao [Godot](release/Videos/05-Godot.mp4) e ao [livro de Rust](release/Videos/06-Rust.mp4).

## Arquivo da versão 3.0

Abra o [aplicativo](release/DeskPilot-3/DeskPilot.exe) ou extraia o [pacote com vídeos](release/DeskPilot-3-Windows-x64.zip). Use **Browse** para fazer uma pergunta livre em uma das quatro coleções públicas. O Haiku recebe uma nova imagem a cada etapa, decide onde clicar ou rolar e busca uma resposta com fonte. Pressione **Esc** para interromper.

Consulte o [guia](release/DeskPilot-3/LEIA-ME.txt) e a [validação](release/VALIDACAO-3.md). Veja as consultas reais no [site do Python](release/Videos/03-Python.mp4) e no [livro de Rust](release/Videos/04-Rust.mp4). A navegação usa WebView2 em janela separada, sem extensão. O site recebe a identificação do leitor automatizado.

## Arquivo da versão 2

Abra [DeskPilot.exe](release/DeskPilot-2/DeskPilot.exe) ou extraia o [pacote para Windows x64](release/DeskPilot-Windows-x64.zip). Consulte o [guia de uso](release/DeskPilot-2/LEIA-ME.txt) e o [relatório de validação](release/VALIDACAO.md).

O DeskPilot usa comandos de texto e controles nativos do Windows. **Watch demo** mostra o ponteiro em ação. **Browser Lab** executa dois exercícios locais no navegador. Em sites externos, **Guide me** indica o próximo passo e você clica.

- [Viagens com Haiku](release/Videos/01-Roteiros-Haiku.mp4)
- [Digitação e arraste de cartão](release/Videos/02-Quadro-Arrastar.mp4)

O código do aplicativo fica em `src` e os testes em `tests`. A extensão abaixo é um projeto anterior independente. O DeskPilot funciona sem ela.

## Waypoint for Edge and Chrome

A text command palette for browser navigation. It uses the browser's extension features and a local command parser. There is no AI account, speech capture, background agent or hosted backend.

## Install

1. In Edge, open `edge://extensions`. In Chrome, open `chrome://extensions`.
2. Enable Developer mode, choose **Load unpacked** and select the **Waypoint** directory containing `manifest.json`. Keep that folder in place.
3. Use **Alt+Shift+K** on a normal web page, or select Waypoint from the Extensions menu. Reassign a conflicting shortcut under `edge://extensions/shortcuts` or `chrome://extensions/shortcuts`.

## Try it

| Type this and press Enter | What happens |
| --- | --- |
| `open example.com` | Open a web address in a new tab. |
| `search for hiking trails` | Send the query to your default search engine. |
| `open link pricing` | Review matching web links and their destinations. Use Tab and Enter to choose one. |
| `find Pricing` or `click Pricing` | Scroll to and mark matching controls for you to click. |
| `show links`, `show buttons`, `show fields` | Mark visible items. Press Esc on the page to clear. |
| `scroll down`, `up`, `top`, `bottom` | Move through the page. |
| `back`, `forward` | Navigate the current tab's history. |

The extension never simulates mouse input, enters form values, submits forms or solves access challenges. A link you choose opens as an ordinary web address. Check the destination first. Page labels can be misleading. Follow each site's rules.

## Permissions and limits

- **activeTab** and **scripting** allow matching and marking content on the tab where you invoke Waypoint. No permanent site access is requested.
- **search** sends explicit web searches to the browser's default provider. Normal web requests and your browser's history work as usual.
- Waypoint checks labels and headings in the main page. Browser internal pages, embedded frames, some custom widgets and nested scrolling regions may be inaccessible. Markers expire after 15 seconds or on pointer press.
- The command vocabulary above is fixed. Keep sensitive information out of commands.

## Verification

With Node.js, playwright-core and Chromium installed, set CHROMIUM_EXE to the browser executable and run `node tests/check.mjs` from this directory. Playwright is for tests only. The suite loads the packaged source in a temporary profile and exercises the page logic on a local fixture. For the popup-to-tab integration test it creates a separate copy with loopback access because a headless popup has no toolbar gesture.

Remove Waypoint from the browser's Extensions page to uninstall.
