# DeskPilot | Lab device integration

The application currently uses Windows cursor positioning and SendInput. No device is discovered, loaded, advertised or armed by this build. The optional interface is internal to the controller. A lab integration must supply an implementation in code to a Human or Robot session. Both use readiness, feedback and emergency release. The legacy speeds reject the device.

## Contract

- Sense returns readiness and a measured pointer position in physical desktop pixels. Calibrate against the Windows display, including multiple monitors and negative offsets. A driver must report unavailable when its measurement is stale or uncertain.
- MoveTo receives one bounded trajectory sample. It must honor cancellation, never continue a queued stroke independently and report a failure when the commanded sample cannot be delivered.
- Dispatch receives the existing ordered controller events and must acknowledge the count actually delivered. Desktop.Input uses the Windows x64 input layout. Kind 0 carries button or wheel flags and signed wheel units. Kind 1 carries a virtual key, a scan code or UTF-16 unit and key flags. Refuse unsupported encodings before pressing anything. The callback must not retain keystrokes or replay events.
- ReleaseOwned is idempotent and must release only holds attributable to this device. Implement a local watchdog and independent stop on the equipment. Host cancellation cannot release a mechanism with a blocked driver, broken link or disconnected power supply.

DeviceLink checks readiness and sensor agreement within two pixels of the observed Windows cursor on each dispatch. If the reported state disagrees, it stops that request and calls ReleaseOwned. It also stops on incomplete delivery. The same target, field, layout, focus and foreground checks remain in Windows. No automatic switch to native output follows an uncertain physical dispatch. The session releases the link at the end of each request.

## Control during a request

In Auto mode a dedicated STA thread handles the existing header-only device notifications after the submit button or key is up. The controller checks cancellation at dispatch. A pending OS call can still finish, and Windows can reject a release. The native writer records releases owed by acknowledged presses. It suppresses new action batches on cancellation and retries outstanding releases as the request unwinds. A final failure is surfaced to the operator. A lost contact on an external device still needs a local watchdog.

The controller also rejects unexpected pointer changes during active planning and waits briefly for an eligible foreground owner when focus changes passively. It will not raise the old window during that recovery. Explicitly requested launches and window choices still activate their targets. The device notification check uses no payload. A header with a zero device handle alone is inconclusive. Check actual hardware, touchpads, remote sessions and the intended desktop configuration separately.

Run DeskPilot.Tests.exe --takeover-trial for the simulated message pump, cancellation, loss of the listener and acknowledged partial writes. It uses a private control without registering for real input. Run --grip-faults to test interrupted drags. The optional --takeover-planner sends two fixed text-only prompts to Terra, interrupts one during streaming, then prepares a new model session. It does not exercise the Windows Resume button. These tests neither measure physical response times nor prove end-to-end takeover. Run the live protocol only under direct supervision on disposable material. Stop on actual intervention and inspect partial work before continuing.

## Evidence and remaining work

The fake device exercises normal movement, wheel, key and button delivery, refusal when not ready, disagreement while a key is held, partial delivery, cancellation during drag and rejection in Balanced. These are controller contract tests. There is no claim that a motor can attain the requested timing or accuracy. No physical prototype was connected.

Before hardware use, review the specific actuator's workspace limits, force limits, calibration, loss-of-power behavior, watchdog and independent emergency stop with the lab supervisor. Characterize response lag and position error on a separate test bench. Establish the supported key mapping, whether the mechanism can hold multiple keys safely, and the response to a dropped acknowledgement. Validate each operation on harmless sample data before running full tasks.

## Dragging and resize, preview 27

Human and Robot compare the source and destination from before approach with the controls at landing. If either control lacks usable identity information, stop before pressing. A drag needs capture by a control in the expected window or a native sizing loop. The foreground, cursor and capture are checked during travel. Do not transfer a drag to a new control. If ownership is uncertain the controller ends the plan and attempts release. It sends Escape for a changed destination only while the original capture and foreground can still be confirmed. Escape is an application request. It does not guarantee rollback. Inspect the result before retrying. The same window's original size and edge grip constrain both modes. A resize has a bounded readiness wait of 450 ms at a checkpoint. A window that previews an outline until release may not meet this requirement.

After building the tests in Release, run DeskPilot.Tests.exe with --grip-geometry for all eight edge and corner directions or --grip-faults for simulated feedback, release, capture and interruption checks. No foreground input is used. To reproduce the optional Chrome test, copy study/browser_grip.cjs next to the evidence package.json and package-lock.json, run npm ci --ignore-scripts in that directory, then run node browser_grip.cjs PATH_TO_DeskPilot.Tests.exe with Node 24 and Chrome installed. The test uses a disposable browser and one offline page per trial. Fixed synthetic pointer targets and browser capture stand in for Windows accessibility and native ownership. Only the test helper uses this protocol. Full desktop and hardware tests remain separate supervised work.
