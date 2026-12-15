# ToioQuestXR

A single-user toio playground for Meta Quest 3 and 3S. Open this folder in Unity **6000.3.30f1**. The SDK is already imported. Unity needs Git to fetch the pinned UniTask package on a fresh machine.

## Desktop simulation

1. Open `Assets/ToioPlayground/Playground.unity` and press **Play**. Leave **Connect Type** on **Auto** in **Toio Manager**. Wait for **2 connected**. OpenXR can report an unavailable headset while the simulator runs.
2. Select a rover and click the mat, drag it to a destination, or choose **Draw** and trace a route. Press **Space** or choose **Stop all** to stop.
3. Open **Tools > toio > Live Inspector** to see connections and positions.

## Quest build and first run

1. Install Android Build Support with its SDK, NDK and OpenJDK. In **File > Build Profiles**, switch to **Android**. With Playground open, choose **Tools > toio > Quest > Build Fast APK** for headset testing. Install `Builds/ToioPlayground-Dev.apk` on the headset.
2. Once installed on a headset, **Auto** uses Bluetooth. Place two powered cubes on the simple Position ID playmat. Allow Nearby devices and press each cube’s button in the order you want to assign the rover roles.
3. Quest uses tracked hands only. Tap a button with your index fingertip or point and pinch to choose **Drag mat**, **Touch two corners**, or **Scan board QR**. For corners, touch the top left and then the top right with your index fingertip, pinching at each. QR scanning requests spatial data access. Check the outline, optionally **Save** the alignment on this headset, then choose **Use this board**.

### If the Quest says “No cubes connected”

1. Turn each cube off and back on with the bottom power button. Look for a flashing blue light. [Yellow and green flashing](https://toio.github.io/toio-spec/en/docs/how_to_use_cube/) means the cube is in standalone PlayGround mode and cannot accept Bluetooth connections.
2. The app scans once at startup. If you powered the cubes on later, finish mat alignment, choose **Use this board**, then **Connect** under **Cubes**. This starts a fresh scan and clears any previous assignments.
3. Wait for **Press a cube button to claim the next role**. Press each cube’s top button once, or choose **Claim next** for each cube. **0 assigned** means at least one cube has already connected.

For a Bluetooth diagnostic, run `adb logcat -s BlePlugin` during a retry. **Scan complete. Unique devices** counts distinct devices matching the toio service before the app tries to connect. A positive count confirms discovery only.

### Repeat builds

- In **File > Build Profiles**, keep **Development Build** checked for **Build and Run** or **Patch and Run**. Both use the same fast compiler settings as **Build Fast APK**. Reuse the same output path and avoid **Clean Build** so Unity can reuse compiled files in `Library/Bee`.
- The first build after changing compiler settings or switching between release and development can take longer. Development builds share more generic code and disable native optimizations, so frame times can differ on the headset.
- For release or performance measurements, choose **Tools > toio > Quest > Build APK** for `Builds/ToioPlayground.apk`, or uncheck **Development Build** in Build Profiles. Both APKs use `com.tyrone.toioquestxr`.

## Drag the mat

Choose **Drag mat** during setup, or **Align board → Drag mat** to adjust an existing position. You can do this without any cubes.

1. On Quest, choose **Touch center**, touch the physical mat center with your index fingertip and pinch to set its position and height. Use **Lower 5 mm** or **Raise 5 mm** to fine-tune the height. **Bring here** brings a lost outline back in front of you.
2. Pinch inside the outline within 8 cm of the preview and move one hand to slide the mat. Open your fingers to release. The arrow points to the top edge.
3. Pinch a gold corner and keep holding it. Pinch the diagonally opposite gold ring with your other hand. Turn both hands around the white pivot. Release either pinch to stop. The mat keeps its height and size. In desktop Play Mode, use the left mouse button to drag the interior or turn a corner.
4. For an optional cube reference, drag an assigned cube’s colored ring over its base to pin the pivot there. Put a second cube far away, or move the same cube to another spot. Turn the mat until the second position lines up. Drag empty space to return the pivot to the center.
5. **Apply** returns to the alignment menu. **Cancel** discards the preview. On Quest, choose **Save** to replace the saved position, then **Use this board**.

## Select and move cubes on Quest

After **Use this board**, choose **Move**. Start each gesture with an open hand within 12 cm of the mat. Either hand works.

1. Pinch your thumb and index finger together and trace around one or more cubes. The mint line closes the loop for you. Release the pinch to select the cubes whose centers are inside or on the line. Colored rings show the selection.
2. Make a fist over the mat and drag it in the direction you want the cubes to travel. Each target moves by the same distance, keeping the spacing between cubes. Open your hand to send the displayed targets. The cubes stay selected for another drag.
3. If a target turns red, bring it back inside the usable area before opening your hand. Releasing with any red target or losing hand tracking cancels the whole move. Open your hand and try again.

Pinch a new loop to replace the selection, or use **Select all** and **Deselect** on the menu.

## Quest menu and drawing

- Choose **Adjust menu** beside the preview or aligned mat. Switch sides, bring the panel closer, or adjust its height, tilt and size. **Done** remembers the layout on the headset. **Reset** restores the defaults. The menu follows the mat when you apply or load an alignment.
- Select a single rover and choose **Draw**. Lower either index fingertip onto the mat inside the gold line. Trace a route directly on the table without pinching. Lift your finger to finish and send the selected rover along the route. A tap, leaving the drawing area, or losing tracking cancels the stroke.

The Android bootstrap creates the rig, hands and passthrough from **Toio MR Setup**. Keep one setup and leave the rig out of the hierarchy. Keep standard URP post-processing enabled for the DX11 Editor and leave Meta’s on-tile recommendation ignored.
