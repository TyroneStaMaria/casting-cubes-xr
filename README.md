# casting-cubes-xr

A single-user toio playground for Meta Quest 3 and 3S. Open this folder in Unity **6000.3.30f1**. The SDK is already imported. Unity needs Git to fetch the pinned UniTask package on a fresh machine.

## Desktop simulation

1. Open `Assets/ToioPlayground/Playground.unity` and press **Play**. Leave **Connect Type** on **Auto** in **Toio Manager**. Wait for **2 connected**. OpenXR can report an unavailable headset while the simulator runs.
2. Hold the left mouse button and loop around one or more cubes. Release to select them. Hold the right button and drag to preview the move, then release to send it. Press **Space** or choose **Stop all** to stop.
3. Open **Tools > toio > Live Inspector** to see connections and positions.

## Quest build and first run

1. Install Android Build Support with its SDK, NDK and OpenJDK. In **File > Build Profiles**, switch to **Android**. With Playground open, choose **Tools > toio > Quest > Build Fast APK** for headset testing. Install `Builds/ToioPlayground-Dev.apk` on the headset.
2. Once installed on a headset, **Auto** uses Bluetooth. Place two powered cubes on the simple Position ID playmat. Allow Nearby devices and press each cube’s button in the order you want to assign the rover roles.
3. Quest uses tracked hands only. Tap a button with your index fingertip or point and pinch to choose **Move mat**, **Touch two corners**, or **Scan board QR**. For corners, touch the top left and then the top right with your index fingertip, pinching at each. QR scanning requests spatial data access. Check the outline, optionally **Save** the alignment on this headset, then choose **Use this board**.

### If the Quest says “No cubes connected”

1. Turn each cube off and back on with the bottom power button. Look for a flashing blue light. [Yellow and green flashing](https://toio.github.io/toio-spec/en/docs/how_to_use_cube/) means the cube is in standalone PlayGround mode and cannot accept Bluetooth connections.
2. The app scans once at startup. If you powered the cubes on later, finish mat alignment, choose **Use this board**, then **Connect** under **Cubes**. This starts a fresh scan and clears any previous assignments.
3. Wait for **Press a cube button to claim the next role**. Press each cube’s top button once, or choose **Claim next** for each cube. **0 assigned** means at least one cube has already connected.

For a Bluetooth diagnostic, run `adb logcat -s BlePlugin` during a retry. **Scan complete. Unique devices** counts distinct devices matching the toio service before the app tries to connect. A positive count confirms discovery only.

### Repeat builds

- In **File > Build Profiles**, keep **Development Build** checked for **Build and Run** or **Patch and Run**. Both use the same fast compiler settings as **Build Fast APK**. Reuse the same output path and avoid **Clean Build** so Unity can reuse compiled files in `Library/Bee`.
- The first build after changing compiler settings or switching between release and development can take longer. Development builds share more generic code and disable native optimizations, so frame times can differ on the headset.
- For release or performance measurements, choose **Tools > toio > Quest > Build APK** for `Builds/ToioPlayground.apk`, or uncheck **Development Build** in Build Profiles. Both APKs use `com.tyrone.toioquestxr`.

## Robot status and settings

The two buttons in the upper right stay where they first appear in the room. Tap a button or point and pinch to toggle its window. Both buttons stay available during calibration and while either window is open. In the desktop simulator, click the same buttons at the top right.

- The **robot** icon shows each role, its X and Y coordinates in mat dots, and battery percentage. **Off mat** means the cube is connected but has no current position. **Offline** means the role has no connected cube. A dash means the battery level is unknown. The app requests an initial reading from each real cube and uses subsequent battery updates. Simulated cubes report 100%.
- The **sliders** icon shows or hides calibration or cube settings. After **Use this board**, choose **Slower** or **Faster** to adjust all robots together, including robots already moving. Speed defaults to [toio’s maximum effective motor setting of 115](https://toio.github.io/toio-spec/en/docs/ble_motor/). Tap **Slower** once for 110, then adjust in steps of 10 down to 30. Each cube respects its own limit, and the app remembers your choice.

### Moving the Quest window

The calibration and cube menus share a window that stays in place as you move around. Point at the thin bar below it, pinch and move your hand, then release. You can also pinch the bar directly. It brightens when you’re in reach and turns mint while you hold it. If you walk behind the window, grab the bar to turn the window toward you.

Choose **Close** or tap the sliders again to hide the window and leave block editing. The window keeps its position during the session if it’s still nearby and in view. Otherwise it opens within reach again. Brief messages appear at the far edge of the mat.

## Move the mat

Choose **Move mat** during setup or **Align board → Move mat** after calibration. You can adjust the outline without connected cubes.

1. Choose **Center pin**. Pinch the gold handle when it turns white, carry the pin until its tip rests at the physical mat center, then open your fingers. The tip sets both position and height while your hand stays above the table. **Cancel pin** keeps your previous position. Use **Lower 5 mm** or **Raise 5 mm** for small corrections, or **Bring here** to recover a lost outline.
2. Reach for a gold handle floating about 15 cm above a corner. Its stem points to the exact corner on the table. When the handle turns white, pinch and slide it to move the mat. It turns mint while held. You can also pinch inside the outline within 8 cm of the surface.
3. Keep one handle pinched and pinch the opposite handle with the other hand. Move and turn your hands together to align the mat. Release either pinch to finish. Height and size stay fixed. The arrow marks the top edge.
4. For a fixed pivot, pinch within 8 cm of the mat and drag a cube’s colored ring onto its base. Reach higher to grab the gold handles. The first corner holds still while you reach for the opposite one. Turn the mat around the white ring to line up a second cube or another measured position. Drag empty space inside the mat to reset the pivot.
5. **Apply** keeps the preview and **Cancel** discards it. Choose **Save** to remember the alignment on this headset, then **Use this board** to start.

In desktop Play Mode, left-drag inside the mat to move it or drag a corner to rotate it.

## Select and move cubes on Quest

Start with either hand open. A white cursor appears when your fingertip is within 12 cm of the mat.

1. Pinch and trace a loop around one or more cubes. The line turns mint when it forms a loop, and rings preview which cubes it encloses. Release to select them. Each selected ring takes its cube’s color.
2. Make a fist with your palm up to 18 cm above the mat and drag to preview the move. Your hand takes on a subtle teal tint when the fist is recognized. Each target moves by the same distance, keeping the spacing between cubes. Open your hand to send the displayed targets. The cubes stay selected for another drag.
3. If a target turns red, bring it back inside the usable area before opening your hand. Releasing with any red target or losing hand tracking cancels the whole move. Open your hand and try again.

Trace a new loop to replace the selection, or use **Select all** and **Deselect** on the menu.

The Android bootstrap creates the rig, hands and passthrough from **Toio MR Setup**. Keep one setup and leave the rig out of the hierarchy. Keep standard URP post-processing enabled for the DX11 Editor and leave Meta’s on-tile recommendation ignored.
