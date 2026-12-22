# Handoff

Updated: 2026-12-22 by PM

## Current phase and milestone
Phase 6 (Build), "December sprint": the owner has extra usage until 2027-01-03 and asked to build ahead of his tests. Milestone 1 is accepted. Milestones 2 (Hands) and 3 (Room) are built and wait for his acceptance tests. VR Home, Milestone 4 (Cinema) and Milestone 5 (PC VR) are being built.

- Last release the owner tested: v0.1.124. The newest one is on the GitHub releases page.
- His test list is a live page outside git (link in project memory, `december-sprint`). Every merged feature gets an entry there; read his results there first.
- Until 2027-01-03 the PM may squash-merge once CI is green and the diff is reviewed. After that the owner merges again.

## State per ticket
| Ticket | Pull request | Status |
|---|---|---|
| 2.1-2.6, 1.24 | #50-#83 | Merged. Pinch fixes in v0.1.124 wait for his five-button test |
| 3.1-3.3 scan, markers, align | #75 #76 #78 | Merged, wait for his marker and align tests |
| 3.4 accuracy tool | - | In progress; the tape values are typed in on the phone and never reach git |
| 3.5 boundary | #85 | Merged. `RoomBoundary` API: Raycast, RandomFreePoint, SetProbe |
| 3.6 + 3.7 depth warnings, camera peek | #90 | Merged |
| 3.8 re-skin proof of concept | #94 | Merged |
| 4.1 cinema player | #87 | Merged |
| 4.2 Jellyfin | #92 | In progress |
| 5.1 PC VR trial | #91 | In progress. Connection and head pose only; the picture is the next ticket |
| 7.x heat control | #89 | Merged. A 30 fps step is still open (needs frame-time-dependent pose prediction) |
| VH.0 UI kit and home menu | #88 | Merged |
| VH.0b menu tiles, manifest check | - | In progress |
| VH.1 notifications | #86 | Merged |
| VH.2 phone app window trial | #93 | Merged; needs Shizuku on the phone. The owner decides whether to try it |
| VH.3 app windows | - | In progress, built ahead of the trial's result |
| VH.4 typing, VH.5 home space | - | After VH.3 |

## Controller map (Xbox)
- START: home menu (A selects, right stick scrolls, B closes). Every feature without its own button is a tile there (`HomeMenu.Register`). Do not claim new buttons.
- L1 + R1 held = cinema: Y pick a video, A play/pause, B stop, D-pad left/right seek, up/down distance (with left trigger: size), X 3D mode, right trigger swap eyes.
- X camera view. Left stick click: five-button test. Right stick click: plane patches. D-pad UP: lens tool; hold 1 s with the lens tool closed = align mode (A save, B cancel). D-pad DOWN: clear cubes. D-pad LEFT: room frame show/hide (hold = recalibrate). D-pad RIGHT: room test cube.
- Hands only: pinch and hold about 1 s at empty space opens the menu, a short pinch selects, pinch and drag scrolls.
- Placing cubes is off until "Pinch places cubes" is switched on (menu, Tools).

## Gotchas
- Unity can't be opened in the cloud container; CI (GameCI) is the compiler, 20-30 minutes per run. Every new file needs a .meta.
- `il2cpp` can crash with "Segmentation fault" (exit code 139) without any compiler error. Re-run the failed job once before looking for a cause.
- GitHub GraphQL is blocked: use `gh api` REST. CI artifact downloads and remote branch deletion are blocked.
- An .androidlib with its own build.gradle must set sourceSets (manifest, res, java) or its files are ignored.
- `*.png` is LFS-tracked and the LFS verify call fails from the container; make textures in code.
- Scene-building code needs an EditMode test that runs it. A destroyed Unity object is not null for NUnit: use `Assert.IsTrue(x == null)`. `OnDestroy` does not run in EditMode.
- UnityWebRequestTexture is not in the project; use `Texture2D.LoadImage`.
- Native Rust code (ALVR) aborts the whole app on a panic; C# try/catch does not help. Check preconditions before the call.
- Passthrough is mono at infinity; near virtual objects won't align perfectly until depth reprojection. Camera image age is about 170 ms.
- Never commit scan files, room measurements or personal data.

## Paused workers
None.

## Next steps (in order)
1. Finish the tickets marked in progress, then PC VR picture, VH.4 and VH.5.
2. The owner works through the live test list; fix what fails first.
3. When nothing can be built without his results, agree new scope with him.
