# PC games on the headset: PC setup (ALVR + SteamVR)

For Carlos. No programming needed. Three parts: **A** set up the PC, **B** an optional baseline test, **C** play on the headset with our app.

**The one rule:** the ALVR program on the PC and the streaming code in our app must be the same version. Our app is built against **ALVR v20.14.1**. Install exactly that version on the PC. A newer ALVR on the PC will not work with our app.

## A. Install SteamVR and ALVR on the Windows PC (you can do this now)

1. Install **Steam** if it is not installed yet (store.steampowered.com), then sign in.
2. In Steam, open the Store, search for **SteamVR**, and press Install. It is free.
3. Open this page in your browser: `https://github.com/alvr-org/ALVR/releases/tag/v20.14.1` (the official ALVR releases page).
4. Scroll down to **Assets** and download the **Windows** file for the streamer (look for a name containing `streamer` and `windows`, or an installer `.exe`). If several Windows files are listed, take the one named "streamer" or "installer", not "client" and not "launcher".
5. If the file is a `.zip`: right-click it, choose Extract All, and put the folder somewhere simple such as `C:\ALVR`. If it is an installer `.exe`: run it and accept the defaults.
6. Start **ALVR** (the file `ALVR Dashboard.exe`, or the Start menu entry). Windows asks about the firewall: press **Allow** for private networks. This opens a hole in the PC's firewall, not in the phone.
7. The ALVR window ("Dashboard") opens. A setup wizard may start the first time: accept its defaults, and when it offers to register the SteamVR driver, accept.
8. Close the wizard. In the Dashboard, the left menu has **Connections**. Leave the window open.

**How you know it worked:** the ALVR Dashboard is open, its title or the bottom-left corner shows version **20.14.1**, and SteamVR starts when ALVR asks it to (a small SteamVR window appears with a "Headset not detected" or similar message, which is normal before a phone connects).

### Network settings (do this once)
1. Put the PC on a **network cable** to the router. Wi-Fi on the PC is the most common cause of stutter.
2. Put the phone on the router's **5 GHz or 6 GHz** Wi-Fi network. If the router shows one name for both bands, open the phone's Wi-Fi list and pick the name that ends in 5G or 6G; if there is none, ask me and we check the router together.
3. The phone and the PC must be on the **same router and the same Wi-Fi network** (not a guest network, no VPN on either).
4. Stand within one or two rooms of the router for the first test.

**How you know it worked:** the PC is plugged by cable, the phone's Wi-Fi screen shows a 5 GHz or 6 GHz connection (Wi-Fi details, "frequency" 5xxx or 6xxx MHz).

### Leave the microphone off
In the ALVR Dashboard, under **Settings > Audio**, keep **Microphone** switched **off** (it is off by default). Our app has no microphone permission, on purpose. With it switched on, the phone would keep retrying a microphone it may not open.

## B. Optional baseline test today (separate app, not ours)

The open-source PhoneVR app can already stream to ALVR. It only follows head **rotation** (no walking) and works with an older ALVR (v20.8.0 at the time of writing, see its README). If you want to feel the baseline, install the ALVR version its README names on the PC **instead of** v20.14.1, then undo that before part C. If you do not need the baseline, skip this part.

## C. Play on the headset with our app

This is new and has **never run on a real phone yet**. Do the first test with the SteamVR home room, not a game.

### Settings in the ALVR Dashboard (once)
1. Open the ALVR Dashboard and click **Settings** on the left.
2. Tab **Video**, **Preferred codec**: choose **H264** for the first test. (HEVC looks better at the same bitrate; try it later.)
3. Tab **Video**, **Bitrate**: choose **Constant**, **30 Mbps**.
4. Tab **Video**, the two resolution settings (**Transcoding view resolution** and **Emulated headset view resolution**): choose **Low** for the first test, later **Medium**.
5. Tab **Video**, **Preferred framerate**: **60**.
6. Tab **Video**, **Foveated encoding**: switch **off**.
7. Tab **Audio**, **Game audio**: on. **Microphone**: **off**.

**How you know it worked:** the settings stay as you set them after closing and reopening the Dashboard.

### First test: the SteamVR home room
1. Install the newest app build on the phone and open it. Put the phone on the 5 GHz or 6 GHz Wi-Fi.
2. On the PC, open the ALVR Dashboard.
3. In the headset, open the Home menu (START), Apps group, and choose **PC games (trial)**. The tile says "Looking for your PC".
4. On the PC, in **Connections**, press **Trust** next to the phone (only needed the first time).
5. Press **Launch SteamVR** in the Dashboard if SteamVR did not start by itself.
6. Put the headset on. You first see "Waiting for the picture from the PC...", then the SteamVR home room.
7. Turn your head slowly, then quickly. The room should stand still; on a quick turn you may see a black edge for a moment.
8. Walk one step left and right.
9. To stop without a controller: **look down at your feet for 1 second**. A small panel appears; keep looking at **Back to VR Home** until the bar under it is full (about 1.5 seconds). **Keep playing** closes it, and so does looking up. (A controller paired with the phone also works: A on a button, or START.)

**How you know it worked:** both eyes show the home room in depth, it stays put when you turn, and the tile says "Playing".

### Sound, controller, leaving
- **Sound** of the game comes out of the **phone** (its speaker, or Bluetooth or USB headphones paired with the phone). If you want it on the PC instead, switch Game audio off in ALVR.
- **Xbox controller:** pair it with the **PC** for games. Our app does not send controller buttons to the PC. A controller paired with the PC cannot open the headset menu; look down at your feet for 1 second to leave.
- While the PC picture shows, the room scan, planes and placed objects are not drawn. The boundary grid, depth warnings, menus and notifications still are.
- If tracking is lost, a yellow message appears and the camera view comes back until tracking returns.

### If something goes wrong
| You see | Do this |
|---|---|
| "HEVC not possible, set H.264 in ALVR" | Set Preferred codec to H264 (step 2 above), then switch the tile off and on. |
| "switch Foveated encoding off in ALVR" | Step 6 above, then switch the tile off and on. |
| "Waiting for the picture" for more than 20 seconds | Check SteamVR is running on the PC; switch the tile off and on; restart SteamVR. |
| Stutter or blocky picture | Lower bitrate to 20 Mbps and resolution to Low; move closer to the router. |
| "Not available in this build" | Tell me: the streaming library was not packed into that app build. |

While PC mode is on, the camera view, hand tracking and plane detection are switched off to save heat and battery. They come back when you switch PC mode off or leave the app. Only your head position goes to the PC. Camera pictures, hands and room data never leave the phone.

## USB cable

- **ALVR itself:** its official USB support is an ADB port-forward meant for the Quest headset (the PC talks to the headset through a cable). It is not a documented option for plain Android phones.
- **For our phone:** USB tethering (phone settings, "USB tethering") makes the cable behave like a small network. That is an ordinary network as far as ALVR is concerned, so it may work and would charge the phone at the same time. **This is untested** with our app; try it only after the Wi-Fi test works. The milestone plan keeps "USB cable link that charges the phone" as an optional extra.
