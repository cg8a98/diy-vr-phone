# Eye cameras: what to look for when buying

You need two identical cameras. Nothing here is about the infrared lights or wiring; those come separately.

## Must have
| What | Why |
|---|---|
| **UVC** ("plug and play", "no driver") | The app only understands this standard USB camera type |
| **No IR-cut filter** ("NoIR", "without IR filter"), ideally black-and-white | The eye is lit with 850 nm infrared, which a normal camera blocks |
| **Sharp at 2 to 5 cm** | Most modules are not. Look for a lens you can screw in and out to refocus, and ask the seller. A blurry pupil ruins the result |
| **MJPEG** at 640x480 or 320x240, 60 pictures a second or more | Two cameras share one cable, and uncompressed video is often slow ([example: 10 a second](https://www.arducam.com/arducam-100fps-global-shutter-usb-camera-board-1mp-720p-ov9281-uvc-webcam-module-with-low-distortion-m12-lens-without-microphones-for-computer-laptop-android-device-and-raspberry-pi.html)) |
| Small board and lens, thin bendable cable | It has to fit beside your eye without touching your face or lashes. Measure your headset first |

## Example types (not recommendations, none tested)
1. **25 x 25 mm black-and-white OV9281 module without IR filter** ([Waveshare spec](https://www.waveshare.com/product/ai/cameras/ov9281-1mp-usb-camera-a.htm): MJPEG, up to 120 a second). Its focus is fixed and the close distance is not stated.
2. **38 x 38 mm OV9281 board** ([Arducam spec](https://www.arducam.com/arducam-100fps-global-shutter-usb-camera-board-1mp-720p-ov9281-uvc-webcam-module-with-low-distortion-m12-lens-without-microphones-for-computer-laptop-android-device-and-raspberry-pi.html): 320x240 and 640x480 at 100, no IR filter). Probably too big, and as sold it is **sharp only from 1 m**, so it would need another lens.
3. **Tiny "endoscope" USB cameras** (a guess): small and made for close-up, but usually colour, with an IR filter and often slower.

## Check on a PC before building it in (buy one first)
1. Plug it in. On Windows open the "Camera" app. **It worked if** you see a picture without installing anything.
2. Hold it 3 cm from your eye. **It worked if** you can see the edge of the pupil sharply.
3. In a dark room, point a TV remote at it and press a button. **It worked if** you see a light flashing. (Remotes use 940 nm, close to our 850 nm.)
4. For the formats list, install the free program OBS, add "Video Capture Device", and look at "Resolution/FPS" and "Video Format". **It worked if** MJPEG and 60 or more are offered.

## Not known yet
- Whether the S23 Ultra can run both at once through your USB-C hub, at what speed, and while charging.
- Whether the hub and cameras draw more power than the phone gives. Battery drain and heat are not measured.
- Whether the app can tell which USB port each camera is in. If not, you may have to swap left and right after replugging.
- Android will probably ask "Allow this USB device?" for each camera every time you plug in.
