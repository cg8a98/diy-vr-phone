# Handoff

Updated: 2026-12-29 by PM

## Current phase and milestone
Phase 6 (Build), "December sprint": the owner has extra usage until 2027-01-03 and asked to build ahead of his tests. Milestone 1 is accepted. Milestones 2 (Hands) and 3 (Room) are built and wait for his acceptance tests. VR Home, Milestones 4 (Cinema), 5 (PC VR) and 7 (heat) are built too and wait for his tests. So are Milestones 6 (big screen for flat PC games), 8 (eye tracking software, 8.1-8.3) and 9.1 (foveated rendering). On 2026-12-22 the owner paused new features until he has tested and given feedback; bug fixes are allowed (2026-12-29).

- Last release the owner tested: v0.1.124. The newest one is on the GitHub releases page.
- His test list is a live page outside git (link in project memory, `december-sprint`). Every merged feature gets an entry there; read his results there first.
- Until 2027-01-03 the PM may squash-merge once CI is green and the diff is reviewed. After that the owner merges again.

## State per ticket
| Ticket | Pull request | Status |
|---|---|---|
| 2.1-2.6, 1.24 | #50-#83 | Merged. Pinch fixes in v0.1.124 wait for his five-button test |
| 3.1-3.3 scan, markers, align | #75 #76 #78 | Merged, wait for his marker and align tests |
| 3.4 accuracy tool | #96 | Merged. The tape values are typed in on the phone and never reach git |
| 3.5 boundary | #85 | Merged. `RoomBoundary` API: Raycast, RandomFreePoint, SetProbe |
| 3.6 + 3.7 depth warnings, camera peek | #90 | Merged |
| 3.8 re-skin proof of concept | #94 | Merged |
| 4.1 cinema player | #87 | Merged |
| 4.2 Jellyfin | #92 | Merged |
| 5.1 PC VR connection and head pose | #91 | Merged. The ALVR library is built and cached by the workflow "ALVR client core" |
| 5.2 PC VR picture | #98 | Merged |
| 7.1 heat control, 7.2 longer sessions | #89 #99 | Merged. `BusyRegistry.Set(key, bool)` keeps the 30 fps step and the idle dimmer away from films and games |
| VH.0 UI kit, home menu, tiles, manifest check | #88 #95 | Merged |
| VH.1 notifications | #86 | Merged |
| VH.2 phone app window trial | #93 | Merged; needs Shizuku on the phone. The owner decides whether to try it |
| VH.3 app windows | #97 | Merged, built ahead of the trial's result |
| VH.4 typing, controller ownership | #100 #101 | Merged |
| VH.4c input audit | #103 | Merged. `InputSourceAuditTests` lists every reader of the controller and of pinches |
| VH.5 home space | #102 | Merged |
| 7.3 smoothness | #105 | Merged. `PerFrameCostTests` forbids scene searches and LINQ in per-frame code |
| 6.1 big screen for flat PC games | #108 | Merged. Not proven on the phone: One UI allowing the virtual controller, and the streaming app seeing it |
| 8.1 eye tracking maths | #107 | Merged. Tested on drawn eyes only; a full pupil search takes 4-5 ms on a PC, following 0.7 ms |
| 8.2 USB eye cameras, buying guide | #106 | Merged. No camera has been tried yet; the owner has bought none |
| 8.3 calibration, live view, eye pointer | #109 | Merged. Works with drawn "test eyes" without cameras |
| 1.25 lens correction direction (bug since 1.4) | #111 | Merged. Menu tile "Lens correction" switches new / old |
| 9.1 sharper eye pictures, foveated rendering | #110 | Merged. Eye textures are 1.3x with the corrected lens direction (heat and eco: 1.0). Foveation ("Sharp centre") is Off until the owner tries it; never run on the phone yet |
| 1.26 bug round from the virtual devices | #115 | Merged. Menu no longer blocked by the test cube, markers retried, log errors, overlaps |
| 11.1 SolidWorks model viewer | #114 | Built and reviewed, NOT merged: waits for the owner's yes |

## Controller map (Xbox)
- START: home menu (A selects, right stick scrolls, B closes). Every feature without its own button is a tile there (`HomeMenu.Register`). Do not claim new buttons.
- L1 + R1 held = cinema: Y pick a video, A play/pause, B stop, D-pad left/right seek, up/down distance (with left trigger: size), X 3D mode, right trigger swap eyes.
- X camera view. Left stick click: five-button test. Right stick click: plane patches. D-pad UP: lens tool; hold 1 s with the lens tool closed = align mode (A save, B cancel). D-pad DOWN: clear cubes. D-pad LEFT: room frame show/hide (hold = recalibrate). D-pad RIGHT: room test cube.
- Hands only: pinch and hold about 1 s at empty space opens the menu, a short pinch selects, pinch and drag scrolls.
- Placing cubes is off until "Pinch places cubes" is switched on (menu, Tools).

## Gotchas
- A new manifest entry needs a line in `scripts/apk-manifest-expected.txt`; CI checks the built APK against it. A home menu status text may be 19 characters at most (`Tests/EditMode/HomeTiles`).
- A feature that takes the controller uses `ControllerModal.Take(this)` and `Release(this)`. There is no shared on/off switch any more.
- An uncaught exception on a Java background thread kills the whole app: use `SafeTask`. `scripts/test-shell-java.sh` tests the plain Java parts.
- Merges in quick succession: only the newest waiting main build runs, so not every merge gets its own release.
- Unity can't be opened in the cloud container; CI (GameCI) is the compiler, 20-30 minutes per run. Every new file needs a .meta.
- `il2cpp` can crash with "Segmentation fault" (exit code 139) and Gradle can fail to download. The APK job tries twice by itself and leaves a warning; if both attempts fail, look for a real cause.
- GitHub GraphQL is blocked: use `gh api` REST. CI artifact downloads and remote branch deletion are blocked.
- An .androidlib with its own build.gradle must set sourceSets (manifest, res, java) or its files are ignored.
- `*.png` is LFS-tracked and the LFS verify call fails from the container; make textures in code.
- Scene-building code needs an EditMode test that runs it. A destroyed Unity object is not null for NUnit: use `Assert.IsTrue(x == null)`. `OnDestroy` does not run in EditMode.
- UnityWebRequestTexture is not in the project; use `Texture2D.LoadImage`.
- Native Rust code (ALVR) aborts the whole app on a panic; C# try/catch does not help. Check preconditions before the call.
- Passthrough is mono at infinity; near virtual objects won't align perfectly until depth reprojection. Camera image age is about 170 ms.
- Eye pictures stay in memory: never saved, logged or sent. Only calibration numbers are stored, on the phone.
- Foveation cannot be switched off on a texture, so switching it off makes new eye textures. `CrashGuard` keeps it off after a crash. Its C file has its own test (`Plugins/Android/Foveation/Tests~/run.sh`), which CI does not run.
- The big screen's virtual controller needs Android 15 or newer on the phone and has no rumble.
- Never use `GameObject.CreatePrimitive` (its collider class can be stripped from the app); use `Core/SimpleMesh`. `GazeRay` lets UI win over anything in front of it: give UI built by hand a `GazeUi`.
- An Android emulator on a PC can run the app only with the camera denied: ARCore is x86 there and our app is ARM, so with the camera allowed it crashes. A virtual gamepad through `adb shell uinput` works.
- Never commit scan files, room measurements or personal data.

## Paused workers
None.

## Next steps (in order)
1. The owner works through the live test list, the lens correction first; fix what fails first.
2. No new features until he gives feedback or asks for more; new scope is agreed with him before it is started.
3. Before any infrared light is wired: eye-safety calculation and LED resistor values by the PM, wiring photos reviewed.
4. Still open, not urgent: the ALVR library is not aligned for 16 KB memory pages (the S23 Ultra does not need it).
