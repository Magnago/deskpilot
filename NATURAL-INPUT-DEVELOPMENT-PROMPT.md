Implement and test the next input-fidelity improvements for DeskPilot’s Humanized mode on branch `8.6-humanized`. Work directly in the repository; do not stop with an analysis or plan.

SCOPE

Inspect `src/HumanInput.cs`, `src/Desktop.cs`, `src/Hands.cs`, `src/InputPacing.cs`, `src/VisionSession.cs`, `src/VisualAction.cs`, `tests/Checks.cs`, and `tests/InputTrial.cs`. Preserve all existing Quick, Balanced, and Detailed behavior and every focus, pointer, cancellation, privacy, screenshot, sensitive-field, Unicode, drag, and duplicate-input safeguard. Never weaken production checks to make a test pass. Keep input native to Windows; do not use JavaScript, DOM manipulation, synthetic UI calls, WebDriver, CDP, Playwright, Selenium, or website-specific logic.

1. POINTER QUALITY

The current pointer implementation uses one cubic-curve construction and one easing formula for almost every stroke. Replace this single-profile behavior with context-dependent movement: direct short strokes, smooth longer approaches, and occasional small terminal corrections or overshoot-and-return when distance and target geometry permit. Vary curvature and acceleration between strokes. Keep short movements smooth, prevent large jumps after delayed timer samples, preserve exact final destinations, and apply all existing interruption checks during every segment. When accessibility data provides a reliable clickable interior, permit endpoints within that interior; never offset a point when its destination is uncertain.

2. SCROLL QUALITY

Reduce repetitive fixed-position, fixed-size scroll bursts. Permit suitable variation in burst length, longer-navigation pauses, and small corrective scrolling based on the observed content. Vary the automatic paired-reading pointer position when safe. Preserve fresh observations, action limits, cancellation, pointer checks, and viewport checks. Do not merely widen the existing wheel-delay distribution while retaining the same structure.

3. KEYBOARD LAYOUT FIDELITY

Add a local browser keyboard diagnostic for letters, shifted symbols, digits, whitespace, accents, emoji, Enter, Tab, and available keyboard layouts. Inspect key/code/location/event ordering and exact delivered text. For characters representable by the active layout, use layout-aware virtual-key/scan-code input with correct modifiers if needed for consistent event properties. Retain Unicode delivery for characters that require it, including surrogate pairs. Preserve shortcuts, key holds, ordered releases, exact text, cancellation, and focus validation.

4. STATEFUL PACING

Replace unrelated delay draws with coherent short-term pacing state for related actions. Distinguish brief orientation, continued entry, scrolling, verification, and page waits. Retain necessary model/page synchronization and fresh observations. Do not add uniform slowness, continuous pointer activity, typing mistakes, or unnecessary corrections.

5. LOCAL VALIDATION

Extend the local browser fixture with pointer targets at different distances and edges, hover-sensitive controls, scrollable regions, and single-line/multiline editors. Record pointer coordinates and intervals, wheel/viewport displacement, keyboard properties, and action timing for repeatable regression comparisons. Add deterministic tests for every new pointer family and correction, timer stalls, safe endpoints, scrolling variation, pacing state, layout conversion, Unicode fallback, exact text, and cancellation during every new phase. Run all existing regression, settings, and live-input checks. Do not contact external sites or create a release package. Keep changes limited to source and tests; do not touch archives, historical releases, lab artifacts, or unrelated files.

DELIVERY

Report files changed, behaviors implemented, tests and results, and remaining limitations. Implement in this order: keyboard diagnostics/layout fidelity, pointer quality, scrolling, stateful pacing, then full regression and local-browser validation.
