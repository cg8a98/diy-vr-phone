# PC games on the headset: PC setup (ALVR + SteamVR)

For Carlos. No programming needed. Three parts: **A** you can do today, **B** an optional test you can do today, **C** waits for a later app version.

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

## C. Waits for a later app version: our own PC mode

This part does not work yet. The app code and the connection layer are in, but the streaming library has to be built once on GitHub (Actions, "ALVR client core") and the picture from the PC comes in a following ticket. The Home menu tile "PC games (trial)" exists and switches the connection on.

When it is ready, the steps will be:
1. Install our newest app build on the phone. Open it. In the Home menu, Apps group, choose **PC games (trial)**. In this trial the PC receives your head movement, but **no picture comes back to the headset yet**.
2. The status line says "looking for your PC on the Wi-Fi". On the PC, open the ALVR Dashboard. After a few seconds the phone appears in the **Connections** list as a new device.
3. The status line says "waiting for approval on the PC". On the PC press **Trust** next to the phone's entry. Only a phone you press Trust for can connect.
4. Status changes to "connected". Start a SteamVR game from the Dashboard or from Steam.

**How you will know it worked:** the status line says "connected, sending your head movement", SteamVR on the PC shows a headset that moves when you turn and walk.

While PC mode is on, the camera view, hand tracking and plane detection are switched off to save heat and battery. They come back by themselves when you switch PC mode off or leave the app. Only your head position goes to the PC. Camera pictures, hands and room data never leave the phone.

## USB cable

- **ALVR itself:** its official USB support is an ADB port-forward meant for the Quest headset (the PC talks to the headset through a cable). It is not a documented option for plain Android phones.
- **For our phone:** USB tethering (phone settings, "USB tethering") makes the cable behave like a small network. That is an ordinary network as far as ALVR is concerned, so it may work and would charge the phone at the same time. **This is untested** with our app; we try it once video is in. The milestone plan keeps "USB cable link that charges the phone" as an optional extra.
