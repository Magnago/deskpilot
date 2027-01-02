# Changelog

Development notes, newest first. Older entries describe the app as it was then, and mention builds and reports that are not in this repository.

## 8.10.0 preview 129 | Human tells a long text from questions

Human mode now looks at each page to decide how to read it. A long text is read from top to bottom while the page moves up in small steps. Questions are read and answered one at a time. A page with both changes from one to the other where the questions start. The request no longer has to say which it is: "Explain this page" or "Complete this activity" is enough. Lookups, forms that bring their own values and short pages keep their own pace.

The slow reading scroll existed before, but the reading timer understood only a bare plan with a single step. Haiku often writes a sentence before its commands or plans a second look after the scroll, so the page stood still for over a minute and then moved most of a screen at once. Robot is unchanged.

Live with Haiku Medium on the final code, one run each: on a page with a 400-word text and two questions, asked only to "complete this activity", Human read the text, 65 seconds of it while scrolling, answered both questions in order and was right, in 166 seconds. It read a 700-word article to the end, 93 seconds of it while scrolling, and answered correctly in 213 seconds. An earlier build skimmed the text above the questions in 12 seconds, which is fixed. Questions are still recognized by their question mark. Terra and Robot were not run live on this version, and nothing was compared with volunteers.

## 8.10.0 preview 128 | Human answers from the top down

In Human mode, a request to answer questions is now worked through in page order. The model is told to take the questions from the top, scroll a little at a time and submit last. A plan that jumps to the end, scrolls on or answers a lower question while an earlier one is open is sent back once for that question, at most four times in a request, and nothing is clicked. DeskPilot never reorders a plan itself. Requests that give their own order are left alone. It recognizes a question by its question mark, so for others only the instruction applies. Robot is unchanged.

Live with Haiku Medium, one run each: Human answered the four questions in order, all correct, in 189 seconds, and read a 700-word article to the end in 216 seconds. On the 2,800-word test article it was still reading correctly when the 7-minute test limit stopped it; at this pace the whole page takes about a quarter of an hour. Robot completed the questions, the long form and that long article in 14, 24 and 28 seconds. Terra was not tested.

## 8.10.0 preview 127 | Human reads each question

Human looked at most pages for a few seconds, however much text they had, and that look mostly overlapped the model's own thinking time. Short lines such as answer choices were not counted at all, and requests with words such as "submit" had no reading time. Several answers planned together were clicked within a second of each other.

Human now counts the words of each new page on the computer, including short lines, and reads them in the order the task uses them: the text and the first question, a moment to decide, the click, then the next question. Text already read is not read again after scrolling. A worded answer is thought out before typing. The pointer rests meanwhile, and the bar says Reading or Thinking. Only salted numbers that stand for the text are kept, and only for the current request.

- **Questions, reviews, instructions and documents:** about 200 words per minute, then time to decide, longer for longer questions. Documents were read at 238 before.
- **Forms and calculations:** skimmed at 450, at most 20 seconds a page.
- **Searches and lookups:** about a quarter of the words, at most 12 seconds a page.

Reading rates come from Brysbaert's 2019 review of 190 studies (238 words per minute for nonfiction, usually 175 to 300), Carver's rates for careful reading and skimming quoted there (200 and 450), and Nielsen's 2008 estimate that visitors read 20 to 28% of a web page. The time to decide is fitted so that a question with four choices, 37 words in all, takes about 33 seconds in simulation before the click, within the 30 to 45 seconds Kennette and McGuckin expected of college students in online tests. Shorter questions take less. Nothing was compared with volunteers. Robot is unchanged. Live with Haiku Medium, the final build answered a short text with four questions correctly in 203 seconds, with a pause before each answer, and sent a long form in 65 seconds. Four other everyday tasks passed on the build just before it. In the last run the model went to the bottom of the page first and answered the first question last. Robot was not run live on this build.

## 8.10.0 preview 126 | Background mode

A new **Background mode** switch in Settings works with both Human and Robot. During a task DeskPilot puts away its bar, answers, guides and taskbar button, and asks Windows to capture without the yellow border. Nothing appears when the task ends either. The icon by the clock always stays, usually under the hidden icons, and opens the bar with the last answer. Opening it during a task, or pressing F8, pauses the task; Esc still stops it. The pointer, the typing and the apps being used stay on screen. It is off by default.

Human now shares the mouse, as Robot does. Moving the mouse or clicking elsewhere no longer pauses it. Movement waits during a click, scroll or drag, and clicks wait while a text is typed. The small drift of the resting pointer stops as soon as somebody uses the mouse.

Typing no longer pauses a task in either mode. While the window DeskPilot uses is in front, the operator's keys are held back, so they cannot end up in the page or between typed letters. In another window they clicked on they work as usual, and DeskPilot returns after a short pause in the typing. Esc stops the task and F8 pauses it. DeskPilot looks only at which key goes down or up, and stores and sends nothing. If Windows refuses this, typing pauses the task as before.

A click in another program just after the task opened a pop-up window no longer hides that window behind the page. When the task closes a window and another program comes to the front, DeskPilot goes back to the page it came from.

Live with Haiku Medium: with a simulated person moving the mouse, clicking and typing in another program, Human and Robot each completed the pop-up task 4 of 4 times, and Human completed the six everyday tasks. Robot completed the same six in 81 seconds without interference (84 in preview 125, with Terra). Every letter meant for the other program arrived and none reached the page. While Human types, clicks elsewhere are held back, so some need a second try.

## 8.10.0 preview 125 | Human slows down

Since preview 109 the reading pace only applied to requests that ask to read a document. Every other Human task, such as finding a fact or filling in a form, gave each page a short glance that mostly overlapped the model's own thinking time. Typing ran at roughly 50 to 100 words per minute and most clicks followed the pointer within a tenth of a second.

Human now looks over each new page on any task, a few seconds for a full page and a glance for a nearly empty one, types at about two thirds of the earlier speed, moves the pointer more slowly, rests on a control before pressing it and takes a moment between controls. The time estimate starts from the new speeds. Explicit document reading keeps its words-per-minute pace. Robot is unchanged. The values approximate a student at ease with a computer, about 60 words per minute, and have not been compared with volunteers.

The pointer no longer follows one clean curve. Human swings out in wide arcs, sometimes sets off the wrong way or hesitates halfway, and usually misses the control first and comes back. On a recording the earlier curves strayed only 4% from a straight line and still looked straight; the middle case is now about 12%. Typing comes in spurts: each word has its own speed, and now and then the hands stop to think or to look for a key. The pointer still ends exactly on the checked point, drags keep their steady path.

While Human reads or waits for the next decision in a browser, the pointer no longer stands perfectly still. It drifts a little over plain parts of the page, never over links or buttons, and stops for good if the mouse is touched. With **Simulate typos** on, Human now also slips in ordinary web fields: a neighboring key after a random number of letters, sometimes twice in one note and often not for several fields, noticed at once or a few letters later, erased and typed again. Each step waits until the field holds exactly the expected text. Codes, numbers, search lists, address bars, passwords and sensitive requests are excluded.

Human could also freeze after a pop-up window closed, because Windows did not return from the capture of that window. It now waits at most two seconds and continues. Robot still waits without a limit. When a result page changes its title late, Human now looks at it once more, without resubmitting, instead of stopping with a warning.

## 8.10.0 preview 124 | Human browser Find

Chrome can narrow the Find field as it displays the number of matches. Human records that change at the end of typing so a blinking cursor won't cause a false warning about a changed entry. Final confirmation still checks the same field, text, focus and exact bounds.

## 8.10.0 preview 123 | Human browser review

When the final screen differs from the one the model reviewed, Human now uses the same still capture method throughout the second review. This avoids switching between live and still images during that check. It still requires an exact match for an ordinary confirmation and warns if the page keeps changing. Robot retains its existing capture behavior.

The live benchmark now accepts `--human` for site and lab tasks.

## 8.10.0 preview 122 | Shared browser checks

Human now uses the same browser checks as Robot for drag and drop, search fields, exact page links, shifting targets and final answers. Both modes also accept the same Haiku command formats. Human keeps its curved pointer travel, timed key presses, reading pauses and time estimate. Moving the mouse still pauses Human. Robot keeps its fast input and shared mouse.

## 8.10.0 preview 121 | Solid again, and always on top

The frosted glass from preview 120 is gone. The bar and the answer card are solid and share one colour in each theme.

The bar now stays above other windows after a task. Before, it gave up its place while a task ran, and Windows did not let it return when another app was in front. It then disappeared behind the next window you opened, and only the answer card stayed visible. While a task runs, clicks still go through to the page.

## 8.10.0 preview 120 | Frosted glass

The bar and the answer card are now see-through, with a soft live blur behind them, in both themes. Text stays solid enough to read over any page. Windows draws the blur, and DeskPilot never receives those pixels. While a task runs, clicks still go through to the page.

The glass needs Windows 11. The bar and card are solid when "Transparency effects" is off in Windows, in high contrast, or on older versions.

The README has new recordings and pictures.

## 8.10.0 preview 119 | The bar stays, answers float

The small bar is always on screen and never opens the chat by itself. While DeskPilot works, the same bar in the same place shows what it is doing. The history is still one click away, under the chat icon. Esc on an idle bar no longer hides it.

Answers now appear on a card over your apps. It goes where it covers the least, and never over the bar. Drag it anywhere, and the next answer opens there too. It never takes the keyboard. It shows bold text, code, lists and headings instead of their marks, scrolls when the answer is long, and has copy and close buttons. Choosing where to put it only looks at how busy the screen is, on your computer. That picture is not kept or sent. The card leaves the screen when the next task starts. A message about a fault stays until you close it.

Settings has a Theme choice: Dark, Light or System. Dark is the default. The bar, the answer card, the history and the guidance marks always match. The choice is kept in one small file on your computer, `%LOCALAPPDATA%\DeskPilot\look.txt`, and is remembered when you reopen DeskPilot.

A click on the working bar now always pauses the task in Robot mode. Before, a click made at the same moment as one of DeskPilot's own clicks was lost.

## 8.10.0 preview 118 | Haiku replies are no longer thrown away

With Haiku in Robot mode, a reply that has a sentence before its commands, or a single command without a list, is now used. Before, DeskPilot threw the whole reply away and could stop after several in a row, mostly on long forms. This depends on the shape of the reply, not on the website, so it applies to every page. The commands go through the same checks as before. A reply with no commands is still refused and asked for again. Results: [validation](docs/VALIDATION.md).

## 8.10.0 preview 117 | Share the mouse, read faster

In Robot mode you can keep using the mouse while DeskPilot works. Moving it no longer pauses the task. It takes the mouse only for the moment of a click, a scroll, a drag or a short entry, and the pointer then goes back to where you had it. A click you make in exactly that moment is ignored, so click again if one is missed. You can also use the mouse while DeskPilot opens a program. If you click another window, DeskPilot waits until you have finished clicking and returns to its own. Click the status badge, or press F8, to pause and type a change. Typing on the keyboard still pauses the task, so that your text and its text never mix. Human mode still pauses on any movement.

Robot reads long pages in fewer turns. It scrolls a full view at once, always leaving some overlap, and collects several screens before asking the model again. It also stops waiting for short pages, such as confirmations, that used to look empty to it. A reply that asks for extra screens where that is not possible is no longer thrown away.

The Terra Low choice is gone. Terra and Haiku both run at medium effort.

## 8.10.0 preview 116 | Robot is the default

DeskPilot now starts in Robot mode. Human is still one click away in Settings.

## 8.10.0 preview 115 | One DeskPilot on screen

The main bar no longer sits behind the page during a task. Only the status badge shows. The bar returns when the task ends or pauses, or when you choose it in the taskbar.

A message typed during a task now steers it. DeskPilot lets go when you touch the mouse. Click the bar, type the change and press Enter. It keeps the original request and the finished steps, and continues.

## 8.10.0 preview 114 | Drag and drop, exact links and steadier typing in Robot mode

In Chrome and Edge only. Drag and drop works on web pages. Answers cite the page's exact address, read from the browser. A target that a banner pushed up or down is followed when exactly one match exists. Pictures wait until scrolling and drop-down lists have come to rest. Search boxes that the page replaces, and pages that report the cursor late, no longer interrupt typing. A blinking text cursor no longer adds a "page kept changing" note. Results: [validation](docs/VALIDATION.md).

## 8.10.0 preview 113 | Fewer rechecks in Robot mode

Robot recognises the grey hint in an empty browser field as a hint, so it no longer stops to recheck an empty search box. See the twenty-site results.

## 8.10.0 preview 112 | Public website fixes in Robot mode

Robot no longer mistakes its own pointer for the operator after it abandons a click. It can type in search boxes that open a suggestion list. When a page never holds still, such as one with video, an ordinary read returns the twice-reviewed answer with a note. A pause now states its cause in both modes. The three navigation fixes apply to Robot only. Real mouse or keyboard use still stops a run. See the ten-site results.

## 8.10.0 preview 111 | Automatic review in Human mode

Start a fresh Human request on a visible browser page. DeskPilot can infer a review from requests to compare, analyze, reconcile records or answer questions. It uses the existing reading pace and checks for changes in short visible lines. A multi-source request with a matching accessible in-page tab group can activate coverage checks automatically. Activity shows the classification, detected group size, progress, changed-line counts and the final recheck. The forecast estimates app runtime.

This uses English and Portuguese wording and accessibility information. Custom controls, competing groups, unnamed or unrelated tabs and offscreen content may be missed. Sensitive, exact-entry and resumed requests skip automatic discovery. A plain lookup or navigation request keeps the usual behavior. Robot keeps its existing explicit tab handling. See [the local test](study/TAB-REVIEW.md).

## 8.10.0 preview 110 | In-page review

For a new request such as “Read all 3 in-page tabs”, start in the browser with automatic actions on. DeskPilot checks one visible, accessible in-page tab strip and a text panel. Explicit tab reading requests use the existing document reading behavior. Navigation alone does not. Activity reports coverage and the Human forecast includes pending panels. A loading indicator, changed view or repeated selection earns no additional credit. Unresolved coverage holds text entry and completion. This does not verify every click, grant permission to act or prove comprehension. Browser tabs, offscreen controls, custom widgets, multiple strips, private tasks and resumed runs may not support this check.

Try the offline [tab review lab](study/TAB-REVIEW.md) to check delayed panels, a final correction and missing data.

## 8.10.0 preview 109 | Browser feedback

For Chromium panes, DeskPilot checks the nearest scrollable ancestor using the raw Windows accessibility tree. When a pane reports the same position immediately after a wheel tick, DeskPilot gives the browser time to publish its update before rechecking. Robot mode also checks for a settled view when a video feed is available. Neither timeout serves as evidence of movement.

Human mode distinguishes an explicit document read, such as “Read the full report”, from looking up a value or completing a control on a page. Lookups keep normal input, planning and verification without imposing a per-word timer for unrelated visible text. Explicit skip or ignore instructions disable the optional density-based recheck. The distinction uses English and Portuguese wording and may miss other phrasings.

## 8.10.0 preview 108 | Reading diagnostics

For reading tasks of unknown length the badge shows “Estimating…” and then the time for known work. A declared length or a measured extent allows a remaining-time estimate. Activity separates new-view reading from time carried over. The summary distinguishes the reading budget, which overlaps planning, from waiting on the reading routine after planning. A warning reports gestures with unconfirmed pane movement. Input timing and navigation behavior are unchanged.

## 8.10.0 preview 107 | Natural reading pace

Human mode now takes as long as the text on screen needs, about 238 words per minute with small variations. This applies to requests that involve reading, comparing, calculating or reviewing material. Text already read gets a glance. When the next step is a downward scroll, part of the reading happens during the scroll, in small steps with an occasional look back. Original wording of a dozen words or more gets thinking time before typing. Model time counts toward both.

The time display now includes reading. It starts from a stated word count, or updates once the length of a scrollable document is measured. There is no waiting at the end. A task that turns out short finishes early. Wording that repeats is discounted, so repetitive text reads faster. Requests about passwords, sign-in or payment, protected views and unavailable text recognition use the earlier short glance. Robot mode is unchanged.

Final confirmation in a browser field now watches a full blink of the text cursor, up to 1.3 seconds, instead of three observations. It still requires the identical image and field. A field finished after an interrupted entry does not get this allowance, so a correct result can still be reported as unconfirmed.

The time limit now offers 6, 15, 30, 60 and 120 minutes and defaults to 60. This approximates human pacing. It has not been compared with human volunteers.

## 8.10.0 preview 106 | Reading and runtime estimates

Human mode uses local text recognition on eligible shared views for reading, comparison and calculation requests. On dense new passages it can ask the selected model to check the evidence again before leaving or acting. This costs up to two additional planner decisions per request. Repeated passages are discounted. Unavailable text recognition falls back to ordinary planning. Activity reports aggregate word counts and reviews. The time display estimates active program runtime and updates with decisions, loading and actions. It is not a timer, a measure of human effort or evidence that every word was understood. Robot mode skips this extra reading work.

## 8.10.0 preview 105 | Empty browser fields

A focused empty Chromium input can expose a single object marker in its accessibility text. DeskPilot checks for a collapsed caret, no embedded children and an empty value before using the normal empty-field typing checks. This exception applies only before fresh entry. During final verification, a small caret-shaped change in a newly typed browser field can trigger up to three more observations. Confirmation still requires the exact reviewed image and a matching focused field on recovery. Timing estimates are unchanged.

## 8.10.0 preview 104 | Simplified settings

Select Human or Robot and choose a model from the dropdown. Human defaults to natural pace and live time estimates. Robot skips simulated delays. Both wait for applications, model replies and safety checks when required. Automatic actions and window selection start on. Switching modes preserves explicit privacy choices.

In Advanced you can adjust inference, live vision, the default 60-minute time limit, automation, window selection, guides and pinning. Terra Medium defaults to Fast inference, which may use more of your allowance. End the active session to change models.

Human starts with **Simulate typos** enabled for verified Notepad and Microsoft Word prose. It can insert a temporary extra letter even during exact copying, correct it and check the final text. Inspect partial edits if interrupted. Browser typing does not add deliberate mistakes. Robot, passwords and sensitive fields remain excluded. To opt out, turn off Simulate typos in Advanced.

## Window selection

With Auto context on, work in the desired app, click the DeskPilot bar and send your request. DeskPilot checks the preceding window when you send. No selection shortcut is needed. Window images can be shared with the model for the request. Protected, hidden and minimized windows remain ineligible.

For manual selection, turn off Auto context, click Select window, focus the target and press Ctrl+Shift+F9 within 45 seconds. This shortcut is registered only during manual selection. Changing Auto context clears any pending manual pick.

## Live task estimates

Open Settings, choose Human, then send a request as usual. The working bar and floating indicator show approximate time left. Activity shows the initial estimate, updates at planning decisions, and active time at the end. Paused time is excluded. A new request gets a fresh forecast. If the estimate runs out, the display says Updating until more information arrives.

This estimates DeskPilot runtime from request type, wording, explicit counts and document length when given. It then uses observed planning and action durations, queued operations and typing volume. These are local heuristics. The estimator makes no model calls or extra screen captures. It cannot predict unseen pages, verify comprehension or measure human labor.

Auto estimate uses natural pace. It does not change the time limit, grant permission for actions or affect completion. The main interface no longer asks for a pacing target. Robot runs without the forecast.

## Local review estimate

Open Settings > Advanced > Estimate time while idle. Enter a word count or paste non-sensitive text into the separate planning window. It calculates a reading range locally, without sending text to a model, storing a transcript, controlling the desktop or changing a run. Adjust the example speeds to your own reading. Include extra minutes yourself for comparisons, visual checks, research and writing.

Repeated lines are included by default. The optional discount ignores case and normalizes whitespace. Identical wording can still require separate decisions. Lines ending in a question mark are a rough count only. The tool cannot verify comprehension or predict a finish time. The ranges are planning aids and do not measure work performed.

## Earlier builds and controller notes

The following notes describe earlier versions, including manual targets and previous defaults. For the current interface, use the settings above.

A timed Human request beginning with “Read the full report” or “Leia todo o documento” can estimate remaining reading from scroll progress. It also checks explicit word counts. This needs an uninterrupted downward read from the top, a stable Windows scroll pane and consistent estimates from at least three views. The robot only uses the estimate for pacing. It cannot establish coverage. An unavailable scrollbar, a reversal or changing layout can end the adjustment. Activity shows how many views used the estimate.

A timed Human reading task can share the available time across a document when the request begins with an explicit input length, such as “Read this 6,800-word report” or “Leia o relatório de 6.800 palavras”. Each new view uses elapsed time and remaining estimated words. This is an optional pacing hint for a full read. It cannot establish coverage or trigger input. Missing recognition, an interrupted run or a count already exceeded can disable the hint. Short tasks can finish early and heavy work can overrun. On timed comparisons a first Terra click now discounts part of the initial model startup when estimating later checks.

When a recognized comparison explicitly asks for one button click followed by verification, the left-click target must be an identified button at approach, landing and final confirmation. A text or image child can qualify through its direct button parent. An unavailable accessibility role can prevent the click on a custom control.

A comparison can now retain numeric findings if the requested click is unavailable. Following a premature answer, an eligible Terra session can report two to eight named values from one stable screen. A separate read-only calculation using the same model must match every name, unit and value. The reply still says that no click was sent. A changed screen, an ambiguous response or an unavailable check leaves the selection unconfirmed without the figures.

For direct English and Portuguese click instructions, both modes can reject an answer that arrives before any left click was sent. An eligible run gets one fresh look. A second premature answer stops with an unconfirmed selection. For recognized single-click instructions followed by verification, a repeated press is blocked. A dispatched click still needs an on-screen result check. Conditional instructions, questions, sensitive actions and mixed editing requests can fall outside this check. A click earlier in a multi-step task does not establish that the intended item was selected.

When a timed comparison leads to a single ordinary click, Human estimates the pointer journey and leaves room for the click, result and review. It uses recent planner latency to estimate this time. A tighter target no longer stretches a reading pause above the normal estimate. An early finish is possible. Slow decisions or long passages can still exceed the target. The click and its checks follow the usual execution path.

In Settings, choose Human and an optional target beside the mode. Set a longer time limit separately, up to 60 minutes per run. Natural pace remains the default. Robot ignores the target. During reading and comparison, the timed mode estimates new prose using local Windows recognition on protected views. It counts the time already spent planning, recognizes previously read five-word sequences even when lines wrap differently and falls back to ordinary scanning when recognition is unavailable. Routine motion and typing can speed up slightly near the target. New comparison passages receive extra reading time. When the planner proposes a scroll in a timed comparison, Human can reserve time for another passage and a final check. It budgets for at least one more passage on the first scroll and again when the view changes and the next scroll continues in the same direction. If a comparison request names three to six options in English or Portuguese, it can share the remaining reading time across more passages. The initial estimate can also account for a request by the planner to refresh the screen first. This estimate only affects pacing. Each item still requires visible evidence. Reversals and small adjustments after the first passage reserve review time only. A tight target can still be exceeded. A cancelled pause leaves the passage eligible for another read. The target is approximate. A short task finishes early and a slow task may exceed the target. There is no final wait. A resume starts a fresh run.

If Windows does not report a usable scroll extent, an eligible reading gesture can check protected local views between wheel events. Human and Robot stop to inspect when movement is uncertain or the next step could skip content. Local motion checks do not count as reading. If a protected check is unavailable, the gesture is limited to one step. Explicit wheel counts recognized by the controller retain their original delivery. A single large step can still skip material. For eligible Terra browser comparisons with no reported pane, a requested return scroll can cross familiar views within one gesture. It checks the current window and focus and requires fresh views in the exact reverse sequence. Changes stop the return for inspection. At most 24 local image fingerprints are kept across consecutive scroll decisions, with a 30-second inactivity limit.

For requested screenshots of rectangular cards and panels, the edge check can recognize straight, partly covered pixels at fractional display scales. It keeps those pixels and only trims up to three pixels of verified uniform background per side. A requested margin, protected content near the boundary or ambiguous decoration disables trimming. A selection that starts inside the panel still cannot recover missing pixels.

Before a direct cut between two verified plain fields, DeskPilot rechecks the destination immediately before Ctrl+X. If interrupted after dispatch, inspect both fields and the transfer notice. Resume is unavailable for this partial move. No undo or automatic paste is attempted.

For a direct selected-text transfer using Tab or Shift+Tab between visible plain fields, the planner can give a shorter response. It still supplies the requested shortcuts, a point inside the expected field and a provisional reply for review. The point never generates a click. If focus changes unexpectedly after a cut, inspect both fields before continuing.

### Preview 83

In Settings, Human mode offers **Simulate typos**, off by default. This option can add a neighboring letter to ordinary prose in a verified Notepad or Word document, including exact-copy work. The robot checks the caret, erases the extra letter immediately or after finishing the phrase, and verifies the requested text. Choose a local draft. An interruption can leave an unfinished correction. Review the text before continuing. Password fields, browsers, formulas, shortcuts, resumes and Robot mode are excluded.

A delayed correction follows the session's typing rhythm and uses a short run of individual arrow taps. If Windows still reports the exact position and text from just before a keypress, DeskPilot can check again up to three times. It never repeats the key to resolve an uncertain read.

### Preview 81

In Human mode the pre-click pause now starts when the pointer reaches the intended control. Time spent verifying an unchanged control counts toward that pause. The identity check just before pressing and the button hold still run in full. A streamed approach is valid only for its own decision. Robot adds no pause.

### Preview 80

For direct transfers of selected text between two visible plain fields using Tab or Shift+Tab, the planner identifies the intended destination before copying. This is a focus check. It creates no pointer action. The controller checks the field, original value and focus after navigation and requires explicit positioning for a nonempty destination. A stop after cutting does not restore the original text.

### Preview 79

For a bound transfer between two visible plain fields with no positioning key after the click, DeskPilot checks the destination caret immediately after the click and again before pasting. A changed field, focus, text or insertion position stops the transfer. If a cut already happened, inspect the source and clipboard before proceeding.

### Preview 78

The planner has explicit guidance to check the whole comparison entry even when its heading is readable. Keep the sparse-list history check from preview 77. The planner can still miss a clipped item, so verify coverage separately from answer accuracy.

### Preview 77

An already verified reading view can be retained when the next page has sparse content near the margins. This secondary check looks for several separated lines of changed pixels. It applies only to reading history and never enables another input event.

### Preview 76

For an eligible browser comparison, DeskPilot can check whether the main reading area starts at the top or bottom. Two matching Windows accessibility observations supply a direction hint for the first decision. The planner also checks for clipped entries while comparing items. These cues never send input or override the requested direction.

### Preview 75

While comparing distant items in a browser, the planner can request two views within a single scroll. DeskPilot can continue within the existing tick limit only after measuring progress and confirming a stable intermediate view of the same pane. Only the last view supplies current coordinates. A short search or an explicit wheel count uses the ordinary path.

### Preview 74

When reading a measured pane, the controller checks how far the first wheel event moved before continuing. If the app has not responded it samples the position again without sending extra input. Large movements can end a gesture early. Explicit wheel counts retain their own delivery path. A single wheel event can still exceed the visible area.

### Preview 73

A checked copy or cut to another plain text field by click now requires the same destination checks with or without a draft reply. Both modes can omit redundant positioning in an empty field. Human mode can also omit Home, End or Ctrl+A when a fresh check during the click transition confirms the requested position. Robot keeps the planned key in populated fields to avoid an extra read. The paste always requires a fresh check. An interrupted cut can leave text removed from the source. Inspect both fields before continuing.

### Preview 72

Terra can return a shorter plan for an explicit copy or cut of selected text to another visible plain text field. The controller still waits for the complete plan. It checks the original selection, the destination of a proposed click and the insertion point before the paste. Both modes keep the post-transfer review. If a transfer stops after a cut, check the original field and the clipboard before attempting another command. Stopping cannot undo the cut.

### Preview 71

For a single copy or cut of selected text followed by a paste into another visible plain text field, Terra may propose a reply with its initial plan. Both modes require local checks of both fields, a fresh visual review and a stable final view before that proposal can become the answer. If the transfer is interrupted, inspect the source and destination before trying again. Stopping does not undo the cut or paste.

### Preview 70

When an editor exposes its selection, DeskPilot checks that the caret stays beside the inserted screenshot or that the image itself remains selected. Moving to the other side of the image between verification reads also stops confirmation. If verification stops, inspect the draft before attempting another paste. Both modes use the same checks.

### Preview 69

For an explicit single-word replacement, both modes exclude fragments joined by a soft hyphen or invisible joining control. Digits across a nonbreaking, narrow nonbreaking, figure or thin space are treated as parts of one number. Ordinary spaces remain separators. Confirm the occurrence when an editor uses a different convention. A matched closing quote or bracket at the end of the selection may be excluded after checking the word, rank and opening mark. Every selection adjustment requires a fresh read of the entire field.

### Preview 68

For a routine drag between distinct list items, tree items or tabs, Human can shorten travel when the requested point has a generous margin on all sides. The target and release point stay fixed. Resizing, editing, precision requests, uncertain targets and recovery keep the usual timing. Robot still has no artificial drag delays.

### Preview 67

When starting without a prepared Terra session, DeskPilot initializes the isolated thread while checking the target window. Only the model setup and fixed instructions are used in this step. The request and observations still wait for the ordinary planning checks. The same preparation applies after a model restart. Existing warm sessions and result verification stay in place.

In timing reports, terra-init covers the whole initial handshake and can overlap other work. Only terra-wait measures time spent waiting for readiness inside the first decision. Terra-submit covers request preparation through acknowledgement and terra-response runs from acknowledgement to completion. Both include communication overhead. Do not add the handshake to these decision times.

### Preview 66

During sustained work, Human can retain word grouping and key-dependent timing on a stable return to a familiar editor. This requires an acknowledged earlier edit and a confirmed prefix of at least three characters in a plain lowercase transcription. At maximum workload keys still cannot overlap. Unresolved writes, recovery, explicit precision and uncertain views remain guarded. Robot timing is unchanged.

### Preview 65

A premature confirmation after a rejected caret move now gets a correction in the same conversation first. Only a second matching premature confirmation can trigger one separate decision. Both decisions require fresh evidence for that exception. Any earlier typing attempt, missing evidence, changed destination, prior conversation or nonmatching reply prevents the extra review. The original verification and no-submit rules remain in force.

### Preview 64

Human can prepare short groups of words while transcribing a plain lowercase phrase at a verified caret. The pause after a space follows the neighboring words and the remaining preparation capacity. Every space is typed separately and the next key still needs a checked prefix. Unconfirmed work, explicit precision requests and high workload keep the previous boundary behavior. Robot has no added pacing.

For a first, self-contained focused entry request, a rejected Home or End plus the exact text followed by a premature requested answer can trigger one separate decision with the same Terra model. This requires fresh evidence of unchanged focus, content and caret with zero attempts. The original conversation remains open for verification. The usual restrictions on editing and submission still apply.

### Preview 63

When inserting text at a verified caret, Human can use its familiar letter-pair rhythm once the first two characters have been checked. Timing reflects the keys involved, repeated letters, and the start of each word. A pending earlier write, layout trouble or an unconfirmed prefix prevents this change. A second overlapping contact still requires its own verification. Robot keeps the immediate delivery path.

### Preview 62

For supported focused single-line requests, the robot records the original editor and checks a local digest of the text and caret across planning. Before any key is sent it checks the destination again. After rejecting a batch or withholding an early answer, it can tell the planner which decisions were discarded and that the original field is unchanged. This requires a fresh matching observation and no typing attempt. The planner receives no extra editor text from these checks.

### Preview 61

For a focused, quoted line with a no-submit instruction and a short requested reply, the planner can see that the entry is still pending. After a supported insertion, it can review the requested reply alongside a changed full view. The controller checks the original field, complete text and final caret before and after that review. A changed destination or uncertain write can stop the task.

### Preview 60

When inserting a line into an existing supported field, both modes check the text before and after the caret and track the exact inserted prefix. A field that changes while the robot is typing can require inspection. In Human mode a verified prefix can allow one alternating pair of letters to overlap. The controller keeps its usual planning caution after a return. It does not infer permission to resume earlier work. Controls without matching accessibility ranges or beyond the bounded text limit retain their original handling.

For a recognized focused transcription with no submission and an explicit reply, the controller withholds an early answer when no typing command has completed. A single reminder can ask for a fresh look before any attempt. An uncertain attempt never triggers that reminder.

### Preview 59

For a single recognized word replacement, Human and Robot can prepare a short English or Portuguese confirmation from the instruction after the original occurrence and literal have been checked. The controller verifies the edited field and caret before offering it for review. The planner must check a new full view and the controller checks the result again before answering. A restricted view or an interruption can require another observation. No draft authorizes input.

### Preview 58

In Terra sessions, a single screenshot command can include a proposed short answer. The controller only shows this draft to the planner for review after a successful preview or explicit clipboard delivery. It requires a fresh full view matching the original. The planner must still check the receipt and answer. A changed source, interrupted delivery or missing evidence cannot approve the draft. Image insertion follows its existing separate checks.

### Preview 57

For a screenshot of a rectangular card or panel, both modes check its native edges before selecting it. Up to three pixels of uniform surrounding background per side can be removed when all four sides are clear. The controller never enlarges the proposed rectangle. It leaves ambiguous or decorated edges alone and stops the attempted delivery if the original pixels or chosen boundary change during selection. A proposal that already cuts off part of an item can still need a new selection. Inspect the preview before using it.

### Preview 56

An ordinary screenshot request now keeps the native crop in **Chat → Screenshots** without accessing the clipboard for delivery. Open it after the robot finishes. Choose **Save PNG** with a new filename, **Replace clipboard** to copy it, or **Discard**. Preview storage is limited to eight images and 36 million pixels combined. Ending the session, including an emergency stop that ends it, releases unsaved previews. The viewer does not save automatically. Normal screen-sharing permissions for the chosen model still apply.

Use “Copy a screenshot of the chart” to replace the clipboard directly. Use “Take a screenshot of the chart and paste it into the draft” for one verified insertion with the temporary clipboard safeguards. An existing clipboard item can prevent temporary insertion. The English and Portuguese request rules can misinterpret ambiguous wording. Check the actual destination and crop.

### Preview 55

During a comparison or calculation confined to switching between previously observed windows, an isolated wall clock can tick without forcing a new plan. The planner must flag the clock as irrelevant. A local check reads both times, constrains the changed pixels to seconds and checks a third view before proceeding. A different value elsewhere still requires a fresh reading. Shifting labels, changing minutes, animations and unavailable recognition can cause retries or a stop. Confirm important totals against the original sources.

### Preview 54

For recognized comparisons and calculations, both modes recheck the visible source before a planned window switch, app launch or Ctrl+Tab in either direction. A changed frame prompts a fresh reading. Three consecutive changes stop the request. Animations and unrelated updates can also trigger this check. Ask for a return visit if values may change while the source is out of view.

### Preview 53

When an accessible text selection is copied or cut, Human and Robot check the source selection and remember only its length and a local digest for the transfer. Before the shortcut, the controller checks that the selected range is unchanged. After pasting into a supported field, it compares the inserted span, both neighbors and the caret. A mismatch stops the request without repeating the paste. Inspect both fields, especially after a cut. There is no automatic rollback.

This extra verification uses UI Automation on eligible plain text and document controls up to 8192 UTF-16 units. Unsupported fields and file transfers retain clipboard ownership checks and need separate inspection. The check does not establish formatting fidelity or prevent a bad paste before it happens. No clipboard payload is read by the controller for comparison.

### Preview 52

A copy or cut must have readable clipboard metadata. The controller compares the clipboard sequence and owner before sending the command key, then waits only for evidence that the source process produced a new sequence. A competing owner, a missing confirmation or an interruption stops the transfer. Check the source and destination before retrying, especially after a cut. If the receipt becomes invalid, a later paste cannot use it again.

This is a provenance check. It cannot establish clipboard contents or distinguish two simultaneous writers in the same process. A cut may already have removed text even if confirmation times out. The tests simulate metadata and delivery without touching a personal clipboard.

### Preview 51

For a simple word replacement in an already focused editor, the planner can propose a double-click and the exact new word together. The controller checks the focused field before the first button press, reads the selected word after release, and verifies that the selection, requested occurrence and surrounding text still agree before typing. Both modes keep the final result review. Missing initial evidence ends the batch after the click. A changed editor can stop the request. Check any partial work before retrying.

The browser timing study uses a private page and the Windows control study uses owned hidden fields. Neither establishes foreground performance, human equivalence or a new independent rating.

### Preview 50

For a simple English or Portuguese word change, focus the original editor before asking. For example, try “Replace only the second occurrence of north with east.” or “Troque apenas a palavra Norte por Sul.” In both modes a recognized request checks the selection, capitalization, occurrence and replacement, then rechecks the caret and surrounding text after entry. Choose an occurrence when multiple words match. A change of field stops the edit. Inspect partial work after interruption.

Use this on disposable text. The extra check covers a narrow set of single-word requests in accessible fields up to 8192 UTF-16 units. Complex requests use ordinary planner safeguards. Text and caret checks cannot establish that rich formatting survived.

### Preview 49

Human keeps a count of potentially modifying keyboard commands when returning to another window, including cut, paste, undo, redo and character deletion. The count is a reminder to check the current content. It cannot authorize another edit. Both modes now track interrupted delivery of those command keys separately from the modifier. If delivery is uncertain, inspect the result before issuing a new request.

### Preview 48

After a verified local form batch with a provisional final answer, the controller now keeps the original window under read-only review across a wait, a retry or a pause. It can check a changed response once more without sending another press. When no proposal is supplied, the submitted button and field identities guard against an immediate duplicate while allowing work on other controls. If the first answer was based on the unchanged pre-click image, a fresh read-only observation replaces that draft. A stable response still needs the planner to read it, including any rejection.

### Preview 47

When repeated rows exhaust the initial screenshot search, DeskPilot now filters candidate positions using all rows of the image. It still checks every RGB byte before accepting any candidate. Duplicate, damaged and incomplete insertions cannot certify a unique match. Both modes share the same verification and single paste limit.

### Preview 46

Short scrolling regions now reserve extra overlap for fixed bars and partially visible lines. When reading a measured vertical pane, Robot can send individual notches without a pacing timer and check progress between them. This handles controls that interpret a combined delta as a single step. Explicit wheel counts and unmeasured Robot gestures keep their combined event.

### Preview 45

Human can flag small localized changes when returning to a window. These are cues for inspection, never proof of a result. After two exact round trips between the same two views, the planner is asked to reconsider the reading strategy. When a vertical pane reports usable progress, Human reading gestures can pause before a large jump or after repeated stationary feedback. Explicit wheel counts and Robot keep their separate paths.

### Preview 44

After an exact single-line transcription, a short acknowledgement explicitly specified in the request can go straight to visual review. The robot checks the same field and exact value before and after a fresh capture. If the request narrows the task to an already focused entry, prohibits submission and specifies the reply, the controller rejects extra clicks, shortcuts, pastes and repeat entry. An actual search or further question still needs its own work and review.

### Preview 43

After a pause during entry, Resume can continue a short plain text entry only after checking the same window, editor, exact prefix and caret. Only a newly planned exact suffix may be typed. Check an uncertain transfer yourself before a new instruction. Human treats an interrupted write as pending even if the previous screen looks unchanged.

### Preview 42

With Auto mode enabled the robot listens for takeover on a separate Windows message loop. Device presence interrupts the current request. A moved pointer during planning discards the plan. A task dialog can still settle passively. Inspect the result before choosing Resume or sending a new request. Check the device if Windows reports an unconfirmed release. See study/DEVICE.md for limitations and simulated tests.

### Preview 41

Human now coordinates ordinary multiword queries with finger travel and letter repetition. A quoted lookup in a focused plain field can use time already spent deciding. All delivery, focus and content checks remain in place.

Open **Settings → Mode**. Human starts with coordinated movement, typing and reading. Robot skips simulated timing while retaining application readiness checks, explicit waits, cancellation and verification. Both control Windows as a robot. Changing the mode leaves model and inference settings alone. The earlier speed presets remain in the engine for historical comparisons.

Preview 40 starts observation during the hand transition for a verified single-line entry with a read-only review. The original editor and literal are checked again on both sides of the final protected view, even if the planner did not predict the success reply. A changed editor stops confirmation without another keystroke.

Preview 39 adjusts the rhythm and contact time of plain, mapped letters in verified empty fields. Human keeps distinct copy and draft pauses. Robot skips the simulated rhythm. The validation report separates prepared plans, delivered events and the reference sample.

Preview 38 also checks surrounding text again after the last image inspection. A late edit or a lost text provider stops confirmation without issuing another paste.

Preview 38 limits the wait reduction to time consistently available over three consecutive press intervals. It records a count of similar adjacent intervals on long entries without saving the keys. See [the measurement protocol](study/CONTINUITY.md).

Preview 37 lets Human include part of a consistently measured editor readback in the planned interval between presses. Every prefix is still checked. The estimate resets between entries and after a stall. Robot remains unpaced.

Preview 36 reserves early transcription review for one clearly quoted line. It checks the entire literal and keeps review read-only through waits, fresh observations and corrections. Other requests continue through ordinary planning. See [review protocol](study/CONTINUITY.md).

Preview 35 can check a provisional reply against a fresh post-entry image for a single supplied transcription. Confirmation requires the same focused editor, exact value and stable full view. See [review protocol and limitations](study/CONTINUITY.md).

Preview 34 lets the next word start sooner around familiar English and Portuguese function words in a prepared group. The adjustment requires a mapped space in a verified field. It does not change the Robot mode, model, safety checks or the pace of recovery. See [timing study](study/CONTINUITY.md).

Preview 33 validates the insertion point using the native editor's range endpoints. It preserves the original empty editor identity and paragraph convention across a partial entry. Returning still requires an explicit plan and a fresh check. See [recovery tests](study/CONTINUITY.md).

Preview 32 adjusts the timing of common and uncommon letter pairs in simple prose. Empty native editors with compatible accessibility support now get an insertion-point check along with text verification in both modes. See the [timing and interruption studies](study/CONTINUITY.md).

Preview 31 overlaps part of the preparation for a known literal with the current decision. It also checks isolated clock changes during eligible passive reviews. See [test protocol and limits](study/CONTINUITY.md).

Preview 30 compares the final visual answer with a new local view in Human and Robot. A late change triggers a bounded read-only review. Repeated changes, including an unrelated clock, can leave the result unconfirmed. See [verification trials](study/CONTINUITY.md).

Preview 29 rechecks layout, Caps Lock and the requested modifiers before mapped letter delivery. In ordinary verified text, Human can share one Shift press across up to four adjacent capitals. See [layout trials](study/CONTINUITY.md).

Preview 28 requests finer timer resolution while typing verified plain search phrases in Human mode. Both modes check more of a long draft and confirm the image again after examining surrounding text. See [timing and transfer tests](study/CONTINUITY.md).

Preview 27 checks both endpoints before starting a drag and follows the original mouse capture during travel. Human and Robot both wait for matching resize geometry. See [drag tests and limitations](study/DEVICE.md).

Preview 26 keeps recent review counts per window and unresolved editing and scrolling counts per request. A changed view invalidates its earlier review. On a return, inspect the current state before acting. See [return checks](study/CONTINUITY.md).

Preview 25 coordinates typing in verified empty search fields. Per-command summaries separate dispatch cadence from verification and closing time. A disposable Chrome fixture compares delivered prefixes with rendered pixels. See [typing measurements](study/CONTINUITY.md).

Preview 24 uses change notifications from the running video feed to schedule full navigation checks. A protected view is still mandatory for the planner. See [timing measurement and limitations](study/CONTINUITY.md).

Preview 23 observes page readiness before planning or reading ahead. A measured section jump can end the anchor wait earlier. Changing documents suppress the pending wheel action. See [navigation readiness and offline checks](study/CONTINUITY.md).

Preview 22 checks image insertion positions in long drafts even when sections repeat. It compares both sides of the replacement and checks the selection again before sending the paste command. See [verification limits and private trials](study/WORKFLOWS.md).

Preview 21 lets short words flow together while copying and drafting in a verified empty editor. Longer runs can pause for preparation. The private comparison covers English and Portuguese samples. See [timing scope and reproduction](study/CONTINUITY.md).

Preview 20 rechecks the selection and caret during narrow word replacements in supported Windows editors. It preserves common trailing punctuation and spaces, handles combining accents and declines ambiguous boundaries. See the [word trial and its limits](study/CONTINUITY.md).

Preview 19 overlaps some preparation for a short form value with the checked field approach. After the final key release in a verified routine field it can check the value immediately. The button still requires both readbacks, current identity, geometry and focus. See the [private form timing and planner checks](study/CONTINUITY.md).

Preview 18 lets fluent Human typing continue across short sequences of lowercase letters in initially empty fields with verified text. It holds at most two keys simultaneously, checks the prefix before continuing and releases the earlier key before a third press. The space between ordinary words can keep the word tempo. See [typing checks](study/CONTINUITY.md) for the distinction between input timing and visible delivery.

Preview 17 checks nearby text in long drafts and requests exclusion of temporary images from Windows clipboard history and cloud sync. Use the [hidden RichEdit trials](study/WORKFLOWS.md) to check private image import and [typing delivery](study/CONTINUITY.md) without operating the desktop. Neither test certifies a foreground workflow.

Preview 16 smooths fast letter transitions, accounts for repeated keys and hand movement between rows, and scopes finer timer resolution to fluent typing. It checks the final delivered value immediately in eligible empty fields. Use the [recording device and timing analysis](study/CONTINUITY.md) to separate planned intervals from scheduling effects.

Preview 15 lets the planner prepare a provisional answer with the last click of a routine local form. A successful press only opens a review. The planner must verify the exact result on a new view. The controller checks the window identity and compares the full view again after the reply. An ambiguous result requires further inspection. The new form planner test uses synthetic images and sends no Windows input.

Preview 14 coordinates short local browser forms. The planner can explicitly group field selection, literal entry and a requested button click. The controller checks the original controls, blank editor, exact value and focus through the final approach. A changed field or button triggers a fresh review. The normal result check remains. Use the Forms exercise in [the continuity protocol](study/CONTINUITY.md) for live fault tests.

Preview 13 can ask the planner to review a partial browser entry while its editor is temporarily disabled. This is limited to a previously empty field with an exact readable prefix. No movement or key is issued on the conditional proposal until the original field is enabled, the view is checked again and the proposed suffix matches. The fresh caret and progress checks still apply. Changes discard the plan. See [the recovery tests](study/CONTINUITY.md) for limitations.

Preview 12 checks the caret before every further character of a resumed entry in both modes. Human can prepare for a known continuation while returning to the same field. After two confirmed characters it can resume fluent letter runs when the original prefix, layout and editor remain intact. The planner still has to choose the exact continuation. See [the timing protocol](study/CONTINUITY.md) for a separate measurement of interrupted and uninterrupted typing.

Preview 11 lets fluent letter sequences accelerate, with additional preparation at clause boundaries and before longer words when copying or drafting. The controller checks key position even when the last pair overlapped.

Preview 10 increases Human typing speed for a proficient typist while retaining variation, word planning, punctuation and modifier timing. It preserves preview 8 mouse pacing and the Robot path. Timing in a particular application also depends on input verification.

Preview 8 shortens routine Human pointer travel and click pauses. Dragging and cautious recovery keep their previous travel rules. Use the supervised Tempo exercise to compare movement, dwell, press and transition times separately.

Preview 7 lets Human typing preparation continue during a refocus click when a verified caret makes a planned End key unnecessary. An actual End starts a new transition. The suffix still requires a fresh editor, prefix and caret check.

Preview 6 keeps recent views separate by window. Human mode checks for changes on return before preparing a move. Both modes check delivery in supported, initially empty Windows text fields before moving on. See [the three-window test](study/WORKFLOWS.md#window-returns-and-input-delivery).

Preview 5 checks the retained prefix, focus and caret before resuming interrupted browser entry. It can skip a redundant End immediately before an explicitly planned suffix. Human typing preparation now overlaps a preceding click or editing shortcut within the same planned batch. See [the interruption protocol](study/CONTINUITY.md#interruption-and-transition-checks).

The controller also verifies screenshot insertions in the focused, visible editor. A new native-size match and the available neighboring text must agree. If an editor rescales the picture or verification fails, inspect the document before continuing. The 30-minute comparison recorded for preview 3 belongs to that build. See [the paste trial](study/WORKFLOWS.md#image-insertion-trial) for the current scope.

[University demo](study/DEMO.md) | [Matched trials](study/CONTINUITY.md) | Current goal

The last recorded engineering estimate was 8.3/10 for 8.9.0. This preview has no independent rating. The completion threshold is an unrounded 9.5 overall with every category at least 9.0. The numeric check in study/score_gate.py cannot establish independence or assign scores.

## DeskPilot 8.9.0 | University robotics demonstration

[Demonstration guide](study/DEMO.md) | [30-minute comparison](study/CONTINUITY.md) | [Workflow audit](study/WORKFLOWS.md) | [Build and verify](build.ps1)

The working badge identifies the robot and distinguishes planning from input and final review. Humanized keeps its session preferences through breaks. It responds to reading density, repeated visits, fresh evidence and uncertainty. Interrupted web entry can verify an existing prefix after a pause. The controller checks a drag destination during longer movements and before release. Native border resizing has its own geometry check.

User-requested chart selection is visible in Humanized mode. Internal zoom remains a private observation. Requested crops preserve native pixels. Explicit clipboard export can replace the clipboard. A temporary screenshot paste stops if existing contents would be lost. Ordinary Ctrl+V requires a new copy or cut attributable to the same request. Use only sample data and a disposable profile for trials. See the guide for the distinction between the application, instrumented exercises and optional hardware studies.

The controls below are retained as historical context. Rebuild the current source with PowerShell 7 using the verification command in the build section.

## DeskPilot 8.8.1 | Whole-session controller

[Build and verification](build.ps1) | [DeskLab comparison protocol](study/CIRCUIT.md) | [Launch instructions](docs/START-HERE.txt) | Engineering objective

This Windows controller uses the Humanized speed for the academic robotics demonstration. Session state now tracks effort from actions and recovery during breaks, distinguishes calculation from editing and reading, carries the previous planner review across a same-window follow-up and recognizes repeated navigation loops. A changing target prompts a more precise retry. The controller distinguishes a smaller scroll adjustment from an identical repeated gesture, even when the two views look similar. A shortcut checks focus between modifier and command, releasing only the keys the controller has pressed.

Planner cues are advisory. The controller still requires a live target and focus, and the user can stop work with Escape. Timing and effort are engineering approximations. The software sends no extra activity merely to occupy the cursor during inference.

The default path remains native Windows input. An internal IInteractionDevice interface accepts an optional future lab driver in Humanized mode. Sensor disagreement or incomplete delivery stops that request. No hardware driver is bundled. See [device integration](study/DEVICE.md) before connecting any external rig.

### Reproduce the release

Run PowerShell 7 on Windows x64 with .NET 10 SDK, Windows Desktop Runtime, Python 3, Visual Studio C++ x64 tools, Windows SDK with C++/WinRT, and pwsh on PATH.

```powershell
./build.ps1 -OutputDirectory ./lab-build
```

The script creates a new directory, packages allowlisted source files, builds and tests a fresh extraction, publishes the application, and checks both archives and the published DLLs. Use an unused output path for each attempt. It runs offline. Separate [live comparisons](study/CIRCUIT.md) take control of the desktop and consume model allowance. The procedure reproduces the build and tests. Native toolchain versions, paths and timestamps can change binary hashes across builds.

## DeskPilot 8.8.0 preview 1 | Attention and recovery

The active project goal aims for 10/10 whole-session resemblance. The original independent pilot retains its 9/10 threshold. Neither score has been established. Windows preview | Evidence and limitations

In Humanized mode, repeated reviews of the same frame no longer earn a familiarity discount. The session compares coarse color and light/dark patterns in twelve regions and distinguishes local, unrelated and delayed changes. A multi-step batch cannot teach a shortcut from just its last action. These observations guide attention only. They do not establish that an edit succeeded or replace any input check.

Build with the .NET 10 SDK, PowerShell 7, Visual Studio C++ x64 tools and the Windows SDK with C++/WinRT. From the source root, run these offline checks in PowerShell.

```powershell
dotnet build tests/DeskPilot.Tests.csproj -c Release
$exe = '.\tests\bin\Release\net10.0-windows\DeskPilot.Tests.exe'
& $exe
& $exe --settings-check
& $exe --attention-check
& $exe --model-check
python -B -m unittest discover -s study
```

The optional `--scene-planner-check` uses the signed-in Codex CLI and consumes allowance. It sends generated boards to Terra Medium. It has no desktop input or capture path. The timed planner decisions are distinct from physical input and observer ratings.


## DeskPilot 8.7.0 · Humanized session study

Windows build | Setup | Test results | [Study protocol](study/PROTOCOL.md)

Humanized mode now retains timing and coarse screen familiarity across requests until the conversation ends. A local 4 × 3 layout summary, recent activity, task wording, interruptions and visible changes inform pacing and the planner. Familiarity never authorizes input. A layout change can interrupt an approach, and the destination is checked again after the final pause. Eligible plain letters can overlap. For ordinary web fields, Humanized checks the focused accessibility control between characters. If an initially empty field exposes its value, each prefix is checked locally. An interruption discards the remaining batch and asks the planner to inspect partial work. Shortcuts, address entry, spreadsheet text, Unicode and modified characters use separate paths.

The new state is an approximation. Visual density and request wording do not measure comprehension. The movement controller monitors the pointer, samples the target during long approaches and checks again before pressing. It cancels and replans on a target change. There is no eye tracking or physical robot driver. The 9/10 resemblance target is unverified.

Use the [local pilot](study/SessionLab.html) for consenting participants. The [analysis tool](study/compare.py) keeps task measurements separate from observer ratings. No volunteer data is included. See the protocol for the offline checks, live local fixtures, sustained run and optional real-planner trials.

### Earlier work after 8.6.2

Changes to the Humanized speed. It aims to be quick and easy to follow. It does not aim to pass for a person.

- Pointer time follows from the distance and the size of the control. Long moves are quicker, small controls get slightly longer.
- The pause after a new view depends on how much is on it. An empty page barely waits.
- After a click or page load that keeps the window title, work continues once the picture has changed and settled.
- `--browser-check session` repeats complete sessions on a local page with a scripted planner, including interruptions and stop and resume.

Known limits
- An early approach, made while the model is still answering, does not know the control's size yet and uses the normal travel time.
- Pacing starts fresh with every request. Nothing about it is remembered.
- With video off, or when nothing visibly changes, the earlier fixed waits still apply.
- Skipped lines are only noticed when the strip shared by two views holds text. A blank strip gives no answer.
- The session check uses a scripted planner with a fixed delay and one local page in Chrome. It does not measure model quality or real websites.

## DeskPilot 8.5.0

Launch | Setup | Validation | Activity

Broader coverage. Menus and dropdown lists are part of the view, password boxes are covered instead of ending the task, and unresponsive or missing programs no longer stop a run.

## DeskPilot 8.4.0

Launch | Setup | Validation | Activity

Focus on finishing tasks. Mouse movement, new dialogs, page title changes and button wording no longer end a run. It saves files, writes formulas and completes requested final steps without confirmation.

## DeskPilot 8.3.0

Launch | Windows x64 | Setup | Validation | Activity | Answers

DeskPilot completed the original Disney request without help in all four release runs. One finished under 45 seconds. That run used an official starting ticket price and two on-site hotel tables. It gave less detail per park than the 8.2 reference. The fastest run with four separate peak ticket prices and two hotel tables took 58.75 seconds. The under-45 result is a best case, and full detail at that speed remains unproven.

The mean fell from the archived 64.12 s baseline to 53.49 s across four trials (16.6% less time). Average tokens including cache reads fell from 495,700 to 297,099 (40.1% less). The new build supports checked keyboard navigation, paired reading through a native wheel scroll, and recovery from an early ungrounded answer. It retains Terra Medium via Codex, Fast, Balanced and Hybrid vision.

## DeskPilot 8.2.0

Launch | Windows x64 | Setup | Validation | Activity

The goal was to get closer to human and Skydive speed while retaining Terra Medium via the Codex subscription, Hybrid vision, native Windows input and result verification. Tested all five improvement areas. Streaming now starts eligible cursor approaches while further commands arrive. Actual button presses and key input wait for the completed plan. Desktop video stays local and Terra receives selected frames. Codex Fast is the startup preference and may use more allowance. Use End session, then Settings > Inference > Standard to conserve allowance.

The three Chrome tasks averaged 24.88 seconds on Fast against the archived 36.74 seconds on 8.1.4. Standard took 27.54 seconds. All nine browser answers and the mouse-only Calculator task passed. The five measured Calculator click intervals averaged 285 ms. These results do not establish a human or Skydive speed comparison.

## DeskPilot 8.1.4

Launch | Windows x64 | Setup | Validation | Activity

Target at least twice the wheel speed and 20% less total time on matched tasks while keeping Terra Medium, Hybrid vision and verified completion. All three fixed browser requests passed on both builds. Total time fell from 46.30 to 36.74 seconds. Median wheel readiness was 376 ms against an estimated baseline of at least 1,697 ms. See validation for sample limits, the slower individual task, editor checks and travel research.

## DeskPilot 8.1.3

Launch DeskPilot 8.1.3 | Windows x64 package | Setup | Validation | Activity

Successful interactions reset the consecutive recovery counters. Long tasks can recover from unrelated page changes and use the last model call to report partial findings when retry or planning limits are reached. See validation for the live Chrome replay and regression checks.

## DeskPilot 8.1.2

Launch DeskPilot 8.1.2 | Windows x64 package | Setup | Validation | Activity

Editing requests can now preserve the remaining content without switching the entire request to observation mode. The final live sample covered two sessions with browser research and document editing. See the report for the original failure and validation limits.

## DeskPilot 8.1.1

Launch DeskPilot 8.1.1 | Windows x64 package | Setup | Validation | Activity

Stale views trigger a fresh observation of the same eligible window. Terra reviews proposed results and can gather more evidence. Hybrid is the default. Settings > Live vision > Snapshots uses individual window captures with the same native mouse and keyboard controls. Close any older DeskPilot session before starting this version.

## DeskPilot 8.1.0

Launch DeskPilot 8.1 | Windows x64 package | Setup | Validation | Activity

Terra Medium plans from the current window, the request and recent actions. Every eligible app uses the same visual loop. DeskPilot performs native mouse and keyboard input, interrupts a batch when the target changes, and returns updated images. Auto mode and Auto context start enabled. Keep sensitive data out of view. The selected model can receive images of the active window. Explicit screenshot clipboard exports replace the clipboard.

The current source and checks are under src and tests. The lab directory and older release folders contain historical material. For the 8.1 benchmark and the slower result on the multi-app task see the validation report.

## DeskPilot 8.0.0

Launch DeskPilot | Windows x64 package | Setup | Validation | Activity

Terra Medium and Hybrid can use the current view, transfer a selected region, adjust an on-screen guide, and create new Word, Excel and PowerPoint drafts from one request. Keep Auto and Auto context enabled. Review drafts before saving. Explicit clipboard exports can replace the clipboard. See the validation notes for limitations and the tested Office environment.

## DeskPilot 7.8.7

Launch DeskPilot | Windows x64 package | Setup | Validation

Auto now reassesses eligible public research after the first search and after each small batch of actions. It can investigate a source, change search terms or finish early. See the setup notes for limits and query privacy.

## DeskPilot 7.8.6

Launch DeskPilot | Windows x64 package | Setup | Comparison | Observed timeline

Auto mode starts eligible public research in a normal browser without a preference questionnaire. Queries go to Google using the address bar. The model can choose numbered public search results to inspect in additional tabs. Browser content and images are shared with the selected model. No step pop-ups in Auto. An unverified or sensitive action may be left pending. Turn off Auto for interactive review. Use Esc to stop.

## DeskPilot 7.8.5

Launch DeskPilot | Windows x64 package | Setup | Validation

Quit the previous workspace before launching this build. Auto mode matches multi-word site names in explicit website requests and supports .tech. With Auto context enabled, follow-ups can adopt a new address on the selected browser tab. A browser interaction interrupted by a change of page, tab or focus keeps the conversation available. Sensitive or ambiguous actions can still require review.

## DeskPilot 7.8.4

Launch DeskPilot | Windows x64 package | Setup | Validation

Terra Medium remains the default. Activity shows automatic recovery during browser tasks. An interrupted search can continue after the same field and typed text are verified twice. On eligible lookups, DeskPilot can recheck incomplete answers and read further down the page before requesting a link review. These retries share a limit of three per browser subtask. Additional model calls consume tokens. Esc stops the task.

## DeskPilot 7.8.3.1

Launch DeskPilot | Windows x64 package | Setup | Benchmark | Results and sources

Settings → Model offers Terra Medium (default), Haiku Medium, Terra Low and Haiku API (Medium). End the current session to change models. Activity records effort, pace, vision mode and time limit alongside usage. The CSV separates first attempts from diagnostic repeats.

## DeskPilot 7.8.3

Launch DeskPilot | Windows x64 package | Setup | Live tests and limitations

The main bar defaults to GPT-6.1 Terra Medium via the ChatGPT sign-in in the Windows x64 npm Codex CLI (tested with 0.180.0). Settings → Model also provides Claude Code Haiku and Haiku API. End a session to switch. Terra uses isolated ephemeral app-server threads with no tools. An unavailable model or incompatible Codex CLI stops the request. There is no automatic API fallback. See the [app-server protocol](https://developers.openai.com/codex/app-server/) and [Codex sign-in options](https://developers.openai.com/codex/auth/).

The main web worker prefers a normal Chrome profile for new sites. In a fresh session, it can create a new tab in an existing window. Ask for incognito explicitly for private browsing. Both Auto mode and Auto context start enabled. The selected model can receive screenshots and visible text from signed-in pages. Review evidence before relying on model conclusions.

## Historical evaluation build 7.6p

Launch 7.6p | Windows x64 package | Setup | Results and misses | Compare a timed run

The 7.6p evaluation scored 7/7 on public sites in 73.90 seconds with 61,962 reported tokens. It verified all eight archived routes at 5.23 times historical median throughput. The per-activity goal remains open. Supervise real tasks. Use the folder name because the title bar still says 7.6.

## Earlier evaluations

7.6n evaluation | Windows x64 test package | Compare your own times

The n round was the fastest fully correct live run, with 7/7 in 72.04 seconds and 69,691 tokens. The archive scored 7/8. See the separate follow-up records for subsequent changes to long scrolls and chapter lookups.

7.6l evaluation | Windows x64 evaluation package | Compare your times

The l round recovered 7/7 live with 57,466 tokens in 80.70 seconds. It missed an archived target after scrolling. The 7.6e build below was the last earlier build that passed both suites.

7.6k evaluation | Evaluation package | Compare your times

The j round achieved 7/7 in 75.07 seconds. The k build corrected two extra sites but dropped to 6/7 live and 7/8 verified archived routes. The 7.6p round later passed both suites.

## Earlier 7.6e build

Launch 7.6e · Windows x64 package · Setup · Results and limitations · Compare your times

The 7.6e supervised run verified 7/7 public destinations and headings in 85.01 seconds with 69,875 tokens. The revised named-article worker reached 8/8 at 5.76 times historical median throughput. Per-activity timing targets remain open. Use the 7.6e folder to distinguish this build from the earlier 7.6 app. Prior results follow for comparison. The old standalone visual probe could load a 7.3 timing DLL. Use the new hash-checked label results.

# DeskPilot 7.6 evaluation for Windows

Open 7.6 · Windows x64 package · Setup · Measurements · Compare your times

The 7.6 goal is open. Haiku and Hybrid live vision completed eight archived article tasks at 5.40× the historical median human throughput. Six of seven public website attempts passed in the evaluation round. Timing targets for scrolling, interpretation, fresh decisions and navigation remain open. The comparison page uses only times you enter. Keep the desktop supervised.

The activity log now separates mouse movement, source inspection, Haiku response time and native text entry. A private public-page session can hover over a verified navigation menu, follow a previously chosen destination, or look for a unique topic below the viewport. The assistant still has to inspect each visible target before a click.

# DeskPilot 7.5 for Windows

Open DeskPilot · Windows x64 ZIP · Setup and controls · Results and limitations

**Navigate to a named article.** Start a fresh session with Hybrid selected. Try this request on a public site.

> Open https://en.wikipedia.org/wiki/Canada in Edge. Find the article titled "Ottawa" and report its main heading.

Haiku chooses links from the current document. DeskPilot scrolls and checks the live destination before clicking. It can send link names from below the fold as well as selected images to Haiku. This mode requires a new private browser window. Keep private data out of view. F8 pauses and Esc stops.

On four archived article tasks repeated twice, 7.5 verified 8/8 destinations at 5.06× the historical median-human pace. This narrow result does not establish a general speedup. Seven live public lookups matched 7.4’s answers. The separate live Ottawa example took 36.34 seconds. [Reproduce the article benchmark](lab/README-7.5.md).

## DeskPilot 7.4 archive

Open DeskPilot · Windows x64 ZIP · Setup and controls · Benchmarks and limitations

**Haiku and Hybrid live vision.** Try “Open https://docs.python.org/3/ in Edge. Find the standard library module for reading and writing CSV data and report its main heading.” Give the destination goal and let Haiku choose the route. Keep private content out of view. Selected images and visible text can go to your provider. F8 pauses, Esc stops.

7.4 checks possible link positions locally while Haiku decides. The action log reports the time between consecutive browser inputs. Across seven public website tasks, the median gap fell from 2.63 s in the timing build of 7.3 to 2.18 s in 7.4. Both produced seven supported answers. This was a small supervised test in private Edge.

## DeskPilot 7.3 archive

Open DeskPilot · Windows x64 ZIP · Setup and controls · Tests and benchmarks

**Haiku and Hybrid live vision.** Try “Open https://www.debian.org/ in Edge. Find the page explaining how to get help using Debian and tell me its main heading.” Leave the choice of links to Haiku. Selected text and images can go to your provider. Supervise the pointer, keep sensitive data off the page, use F8 to pause and Esc to stop.

Eight goal-only requests in private Edge took 76.33 seconds in 7.3 versus 99.80 seconds in 7.2. Both gave eight supported answers on the same pages. W3C accounted for most of the time saved. Each 7.3 task reports scan and navigation wait times in the Inspection line. See the benchmark for results by site and limitations.

## DeskPilot 7.2 archive

Open DeskPilot · Windows x64 ZIP · Setup and controls · Benchmark and limitations

**Haiku and Hybrid live vision.** In a fresh session, try “Open https://www.gnu.org/ in Edge. Find the page defining free software and tell me its main heading.” Haiku chooses the route. Supervise the pointer and keep private information out of view. Selected images and text go to the model. F8 pauses and Esc stops.

On ten public websites, 7.2 completed nine requests and 7.1 completed five. The five shared successes took 42.09 seconds versus 66.71 seconds. Across nine runs per build without a human review pause, total elapsed time fell 6.3%. The compact navigator targets heading and name lookups in a managed private browser. Results can vary with the page, network and model.

## DeskPilot 7.1 archive

Open DeskPilot · Windows x64 ZIP · Setup and controls · Benchmark and limitations

**Haiku with Hybrid live vision.** Quoted navigation and explicit app observations can use a single model call. Ask for a task in natural language. F8 pauses, Esc stops and End session clears context. Keep sensitive content out of view. Browser views can be shared with your Haiku provider. Use authorized sites and supervise the pointer.

Eight matched trials took 40.78 seconds with 7.1 and 58.30 seconds with 6.5. The comparison covers two websites and two Windows apps. A broader request still used four calls. See the benchmark for timing variability, accuracy and visual tests.

## DeskPilot 7.0 archive

Open DeskPilot · Windows x64 ZIP · Setup and controls · Benchmarks and limitations

Choose **Hybrid**, **Contact sheet** or **Individual frames** under Live vision. Try “Open https://www.iana.org/ in Edge. Click "Domain Names", then click "Root Zone Management". Tell me the final page heading.” Keep the pointer free. F8 pauses and Esc stops.

Windows Graphics Capture feeds a bounded local buffer. Only selected views go to Haiku at decision time. Avoid sensitive material throughout the task. Connected Chrome uses one checked screenshot per decision. Desktop images require window sharing approval. The private browser supports all three modes.

Hybrid passed the most visual checks. Version 6.5 completed the matched routine tasks faster with fewer tokens. Keep 6.5 available for static browsing. The 7.0 build adds a native dependency built by the project with PowerShell 7, MSVC x64 and the Windows SDK with C++/WinRT. The ZIP includes the compiled library.

## DeskPilot 6.5 archive

Open DeskPilot · Windows x64 ZIP · Setup and controls · Results and limits

Send a text request in English or Portuguese. Haiku can compare offers across six managed browser tabs and use the results in a named application. For example, try “Compare the page titles of https://www.iana.org/ and https://www.python.org/ in separate tabs. Cite each.” Then try “Return to tab 1 and read the title.”

Choose a 3, 6, 15 or 30 minute limit. **F8** pauses. **Esc** stops. **End session** clears the conversation. Keep the pointer free and supervise. Selected page images and visible data can be shared with your Haiku provider. Keep confidential material out of view. Use authorized sites and verify the evidence before acting on comparisons.

## DeskPilot 5.8 archive

Launch DeskPilot · Windows x64 ZIP · Guide · Live benchmarks

For supported web requests, Haiku proposes a first action while DeskPilot prepares the browser. Local visual checks run throughout active page work. Selected screenshots still go to Haiku for visual decisions. Try “Open https://www.python.org/ in Edge and search the site for "asyncio". Report the heading of the search results page.” Keep the pointer free. **F8** pauses, **Esc** stops.

## DeskPilot 5.7 archive

Launch DeskPilot · Windows x64 ZIP · Guide · Timing and validation

Haiku can plan up to three named web links together. Each follow-up link must appear once on the expected page, pass local checks and stay on the same host. The assistant can also check several price quotes while navigating. Try “Open https://www.iana.org/ in Edge. Click Domain Names, then click Root Zone Management. Tell me the final page heading.” The conversation reports time between grouped clicks. Use **F8** to pause or **Esc** to stop.

## DeskPilot 5.6 archive

Launch DeskPilot · Windows x64 ZIP · Guide · Validation

To use an existing session, choose **Use Chrome tab**, switch to the desired HTTPS page in Chrome, press **Ctrl + Shift + F9**, review the local preview and choose **Connect tab**. During tasks Haiku receives visible content, potentially including account information. Use a page you can share. **Disconnect** ends the session and leaves Chrome open. Without a connection, general website browsing still requests a private window.

For comparisons, ask Haiku to record prices before changing filters. Quotes are checked against the visible page. Availability, fee totals and exhaustive coverage are unverified.

## DeskPilot 5.5 archive

Start DeskPilot or extract the Windows x64 package. For general browsing enter a public domain or HTTPS address in the conversation box. Try “In Chrome open www.iana.org and click Domain Names. Tell me the new page title and URL.” Edge is the default. Keep the mouse and keyboard free, use **F8** to pause and **Esc** to stop.

Setup, privacy and limits · Live test results

## DeskPilot 5.4 archive

Run the assistant or extract the Windows x64 package. Type a request. Press **F8** to pause, **Resume** to continue or send a replacement instruction. **Esc** stops the session. See the user guide for requirements and live tests for coverage and limitations.

## DeskPilot 4.1 archive

Open DeskPilot 4.1 or extract the Windows package. Try “Open Calculator and switch to Scientific mode.” Recognized routine controls work automatically. Esc stops the session. See supported apps and review behavior and Windows test results.

## DeskPilot 4.0 archive

Open the assistant or extract the Windows package. Type a request in one conversation and press Enter. Haiku chooses the steps. For an open window, review the image first. If prompted, follow the window selection instructions in that version. Esc stops the session. See setup and privacy and evidence and limitations.

## DeskPilot 3.4 archive

Open DeskPilot 3.4 or extract the Windows package. Select Haiku, **Find & fill**, then **Run practice**. The practice pages are local. Leave the pointer free, use **Esc** to stop and **Close review** to finish. No form is submitted. The separate public reader remains read-only.

Watch the User ID, Member ID and missing ID runs. See test results and limits.

## Arquivo da versão 3.3

Abra DeskPilot 3.3 ou extraia o pacote com vídeo e medições. Use **Start session** e **Continue** para perguntas relacionadas. **Stop session** encerra o contexto e exibe o total. Esc encerra uma leitura. O detalhamento aparece em **PLAN & ACTIVITY**. O valor de tabela do Claude Code não indica quanto resta da assinatura.

Veja o guia, a validação, os tokens por pergunta e a consulta ao livro de Rust.

## Arquivo da versão 3.2

Abra DeskPilot 3.2 ou extraia o pacote com os vídeos. Escolha **Start session**, faça uma pergunta e use **Continue** para manter a conversa. **Stop session** encerra a sessão e limpa o contexto local. Esc interrompe uma leitura. Consulte o guia e as medições e testes.

## Arquivo da versão 3.1

Use DeskPilot 3.1 ou extraia o pacote com os vídeos. Abra **Browse**, escolha a coleção, escreva uma pergunta e selecione **Start reading**. Esc interrompe a leitura. Esta versão aplica o prazo da consulta também durante o movimento do ponteiro.

Consulte o guia e a validação dos limites e da navegação. Veja as consultas ao Godot e ao livro de Rust.

## Arquivo da versão 3.0

Abra o aplicativo ou extraia o pacote com vídeos. Use **Browse** para fazer uma pergunta livre em uma das quatro coleções públicas. O Haiku recebe uma nova imagem a cada etapa, decide onde clicar ou rolar e busca uma resposta com fonte. Pressione **Esc** para interromper.

Consulte o guia e a validação. Veja as consultas reais no site do Python e no livro de Rust. A navegação usa WebView2 em janela separada, sem extensão. O site recebe a identificação do leitor automatizado.

## Arquivo da versão 2

Abra DeskPilot.exe ou extraia o pacote para Windows x64. Consulte o guia de uso e o relatório de validação.

O DeskPilot usa comandos de texto e controles nativos do Windows. **Watch demo** mostra o ponteiro em ação. **Browser Lab** executa dois exercícios locais no navegador. Em sites externos, **Guide me** indica o próximo passo e você clica.

- Viagens com Haiku
- Digitação e arraste de cartão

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
