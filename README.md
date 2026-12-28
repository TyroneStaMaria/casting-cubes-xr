# casting-cubes-xr

A single-user toio playground for Meta Quest 3 and 3S. The pnpm workspace lives at the repository root and the Unity project lives in `apps/xr/`.

## Workspace

| Location | Purpose |
| --- | --- |
| `apps/xr/` | Unity desktop simulation and Quest runtime |
| `apps/simulator/` | Standalone 2D web simulator using React, Vite, and SVG |
| `apps/server/` | Node.js backend using Effect HttpApi |
| `libs/contracts/` | Shared API contracts |

Use Node.js 24 and the pnpm version pinned in `package.json`. Run pnpm commands from the repository root.

```sh
pnpm install --frozen-lockfile
pnpm -r list --depth -1
```

## Web simulator

Run `pnpm dev` to start the simulator and backend together. Open the local URL printed by Vite (usually [127.0.0.1:5173](http://127.0.0.1:5173/)). Use `pnpm dev:simulator` to run just the browser app.

The browser controls movement. It sends the mat and rover state to the backend up to four times per second during motion and refreshes it every ten seconds while idle. Click **Connected** to inspect the latest snapshot. If the backend is unavailable, **Local only** appears and the controls keep working. The simulator retries every five seconds and sends the current state when it reconnects.

- In **Human-led**, teach reusable movements and let the AI choose how to perform a story. You can teach and preview movements offline.
- Use **Robots** above the playmat to choose 2–6 robots while idle. Adding robots uses free spaces. Reducing the count removes the highest numbers first. The remaining robots stay in place, and the story and taught movements are preserved.
- In **Rovers**, drag a rover to reposition it, or click the mat or enter X and Y to preview a destination. Press **Enter** or **Move** to start. The speed slider applies to every rover. **Copy state** copies the mat dimensions and all rover positions, headings, and statuses as JSON.
- Press **Esc** or **Stop all** to cancel landmark placement or interrupt a recording, preview, AI request, or movement. **Space** also stops playback outside text and number inputs. **Reset** restores starting positions and the default speed, clears the story history, and keeps the robot count, opening, landmark layout and saved movements.

The mat uses the Unity scene’s dot coordinates. Destinations range from X 120 to 380 and Y 164 to 336. Headings increase clockwise from 0° pointing right. Manual destinations use straight paths. The simulator checks the mat boundary and rover clearance throughout each move.

Run `pnpm build:simulator` for a production build in `apps/simulator/dist/`. Run `pnpm typecheck` to check the workspace.

### Human-led storytelling

For AI storytelling, copy [apps/server/.env.example](apps/server/.env.example) to `apps/server/.env` and set `OPENAI_API_KEY`. The file is ignored by Git. The server defaults to `gpt-5.4-mini`. Set `OPENAI_MODEL` to use another [Responses API model with Structured Outputs](https://developers.openai.com/api/docs/guides/structured-outputs/). Start or restart both apps with `pnpm dev`.

1. In **Human-led**, teach a movement. Choose **Move** to drag a rover forward or backward along its heading, **Rotate** to drag the ring around it, or **Draw** to trace a path with pauses. You can also enter a distance or angle. Negative values mean backward or left.
2. Optionally name the movement to suggest its purpose, such as *Sneak* or *Look around*. **Preview** tries it on the selected rover without changing the mat state. Choose **Save movement**, then **Teach** to add another. Any rover can use a saved movement relative to its current heading.
3. Start with **Old MacDonald’s farm** or write your own opening. In the built-in rhyme, the robots take turns as a cow, duck, pig, sheep, horse and hen. Over nine verses they help a shy mouse join the dance. Each verse ends with the dancer’s call and *E-I-E-I-O!* The song repeats if you continue. Editing the opening switches to your own story. Choose **Farm rhyme** to restore the song.
4. Choose **Play story**. The AI combines two or three taught movements into a single narrated action for one rover whenever possible. For example, *Forward → Turn right → Forward* takes a corner. The caption and **Story so far** highlight the current step. Each step starts where the previous one ended, facing the new direction.
5. Playback pauses after up to three actions. For your own story, the narrator uses each group of three actions to follow a character’s goal, a complication and a payoff. Open **Movements** to change the library or choose **Continue story** for up to three more actions. Stopping cancels the rest of the sequence, leaves the rovers in place and keeps only completed actions. Editing the opening clears the history. **New story** also clears the opening and resets the mat. Saved movements last until you reload the page.

The simulator gives underused drawings priority, even when a drawing fits only as a solo movement. It favors varied combinations and avoids sequences from the last three actions when alternatives fit. If only the previous action fits, playback pauses so you can teach another movement or explicitly repeat it with **Continue story**.

The mat starts without landmarks. Drag the barn, gate, haystack or pond from below the mat, or select one and tap where it should go. With the keyboard, focus a landmark in the tray, use the arrow keys to position it and press **Enter**. For your own opening, place numbered markers the same way. The first story response names them without moving them.

Use as many or as few landmarks as you like. Drag an outline to move it or use **×** in the tray to remove it. Keep a gap between outlines. Tap a placed landmark before **Play story** or **Continue story** to guide the next action. Tap it again to clear the selection. Arranging the mat never starts a rover. **New story** clears the layout.

Rovers can cross the outlines freely. The planner checks the actual path and counts a rover as having arrived when its center ends inside the outline. If a selected place is out of reach, the rover can pass through it, approach it or turn to face it. With no suitable taught movement, the simulator asks you to choose another place or teach another movement. Leave the choice open to let the animals visit favorite places or continue a journey.

Teaching and **Preview** ignore other rovers. You can draw through a rover or end on top of it. The teal guide shows the gesture you save. During the story, the guide shows the actual route, including detours around other rovers. The planner aims for 15 extra dots beyond the 33-dot minimum between rover centers and can reduce that extra gap in tight spaces. Playback still blocks off-mat paths, occupied endpoints and routes with no safe passage.

Before each action the browser sends the opening, up to eight completed actions, the current mat state, the relevant movement definitions and safe sequences with predicted end poses and landmark visits. A drawn path has up to 64 timed samples. With `store: false`, OpenAI selects a farm verse built from the taught steps or selects and narrates an action for a custom story. The browser checks the selection against the offered sequences and continues checking for collisions during playback.

## Backend

Run `pnpm dev:server` to restart the server automatically when source files change. Use `pnpm start:server` to run it without watching files. Both commands run TypeScript directly in Node.js. Run `pnpm typecheck` separately to check the server and shared API contract.

The server listens on `127.0.0.1:3000` by default. Set the `HOST` and `PORT` environment variables to override the address or port.

- [GET /health](http://127.0.0.1:3000/health) returns `{"status":"ok"}`.
- `PUT /simulator/state` replaces the single in-memory snapshot with the same JSON shown by **Copy state**.
- [GET /simulator/state](http://127.0.0.1:3000/simulator/state) returns the latest snapshot or `null` before the first update. Restarting the server clears the snapshot.
- `POST /story/next` accepts `{ story, history, state, library, choices }` and returns `{ rover, primitives, narration }` for one action. The optional `beatNumber` counts from 1 so the narrator can keep its place when history reaches eight actions. Setting `farm` requests a rhyming couplet and the selected animal’s chorus. Custom stories return four `landmarks` on the first call. Send those names on later calls. Each choice has a rover ID, one to three primitive names, an end pose and optional `origin` and `visit` fields. The response includes the chosen visit when present. If the AI is unavailable, the server returns a `503`.
- [GET /openapi.json](http://127.0.0.1:3000/openapi.json) returns the OpenAPI specification generated from [the shared Effect HttpApi contract](libs/contracts/src/api.ts).

Vite forwards browser requests under `/api/` to `http://127.0.0.1:3000/`, stripping the prefix. A separate static host needs the same proxy for connected mode.

Define endpoint schemas in `libs/contracts/src/api.ts` and implement their handlers in `apps/server/src/main.ts`.

## Unity setup

In Unity Hub, add `apps/xr/` as a local project and open it with Unity **6000.3.30f1**. If Hub still lists the repository root, use the new `apps/xr/` entry. The SDK is already imported. Unity needs Git to fetch the pinned UniTask package on a fresh machine. You can use Unity without installing Node.js or pnpm.

All `Assets/`, `Builds/`, and `Library/` paths below are relative to `apps/xr/`.

## Unity desktop simulation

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
