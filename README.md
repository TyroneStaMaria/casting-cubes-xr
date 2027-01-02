# casting-cubes-xr

A single-user toio playground for Meta Quest 3 and 3S. The pnpm workspace lives at the repository root and the Unity project lives in `apps/xr/`.

## Workspace

| Location | Purpose |
| --- | --- |
| `apps/xr/` | Unity desktop simulation and Quest runtime |
| `apps/simulator/` | Standalone 2D web simulator using React, Vite, and SVG |
| `apps/server/` | Node.js backend using Effect HttpApi |
| `libs/contracts/` | Shared API contracts |
| `libs/story/` | Shared mat geometry, route planning and story memory for the browser and XR service |

Use Node.js 24 and the pnpm version pinned in `package.json`. Run pnpm commands from the repository root.

```sh
pnpm install --frozen-lockfile
pnpm -r list --depth -1
```

## Web simulator

Run `pnpm dev` to start the simulator and backend together. Open the local URL printed by Vite (usually [127.0.0.1:5173](http://127.0.0.1:5173/)). Use `pnpm dev:simulator` to run just the browser app.

The browser controls movement. It sends the mat and rover state to the backend up to four times per second during motion and refreshes it every ten seconds while idle. Click **Connected** to inspect the latest snapshot. If the backend is unavailable, **Local only** appears and the controls keep working. The simulator retries every five seconds and sends the current state when it reconnects.

- In **Human-led**, teach reusable movements and let the AI choose how to perform a story. You can teach and preview movements offline.
- In **LLM-led**, follow the director’s cues to perform **The Three Little Pigs** with four cubes. Each move starts with your gesture.
- Use **Robots** above the playmat to choose 2–6 robots while idle. Adding robots uses free spaces. Reducing the count removes the highest numbers first. The remaining robots stay in place, and the story and taught movements are preserved.
- In **Rovers**, drag a rover to reposition it, or click the mat or enter X and Y to preview a destination. Press **Enter** or **Move** to start. The speed slider applies to every rover. **Copy state** copies the mat dimensions and all rover positions, headings, and statuses as JSON.
- Press **Esc** or **Stop all** to cancel landmark placement or interrupt a recording, preview, AI request, or movement. **Space** also stops playback outside text and number inputs. **Reset** restores starting positions and the default speed, clears the story history, and keeps the robot count, opening, landmark layout and saved movements.

The mat uses the Unity scene’s dot coordinates. Destinations range from X 120 to 380 and Y 164 to 336. Headings increase clockwise from 0° pointing right. Manual destinations use straight paths. The simulator checks the mat boundary and rover clearance throughout each move.

Run `pnpm build:simulator` for a production build in `apps/simulator/dist/`. Run `pnpm typecheck` to check the workspace.

### LLM-led storytelling

Set the API key as described under [Human-led storytelling](#human-led-storytelling) and run `pnpm dev`. Choose **LLM-led → Start story**. Cubes 1–3 play the three pigs and cube 4 plays the wolf. This mode has its own mat and needs no taught movements.

1. Read the direction. The highlighted outline shows the general location. The dot suggests one clear spot.
2. **Lasso** the named cube with a left-drag loop. Select just that cube.
3. For the **fist** gesture, right-drag to preview a move and release to send it. On a touchscreen, trace a loop, then drag with one finger. Use short drags to go around other cubes. A red preview means the move is blocked.
4. When the cube finishes a drag near the highlighted place, read the passage below the mat. Its center can be up to 10 dots outside the outline. The next direction loads automatically. **Esc** or **Stop all** stops a move or cancels a request. **Reset** starts this mode over without changing your Human-led setup.

The 12 passages follow [Joseph Jacobs’s telling](https://www.gutenberg.org/files/7439/7439-h/7439-h.htm). The wolf eats the first two pigs. Leave their cubes parked at their houses. Hill Road stands for the trips to the turnip field, apple tree and fair. The coordinator consults the same environment, narrator and character agents as Human-led. They choose how to stage each passage from the available positions. Only the user moves the cubes.

### Human-led storytelling

For AI storytelling, copy [apps/server/.env.example](apps/server/.env.example) to `apps/server/.env` and set `OPENAI_API_KEY`. The file is ignored by Git. The browser defaults to [GPT-6.1 Terra](https://developers.openai.com/api/docs/models/gpt-6.1-terra) with low reasoning effort. XR defaults to `gpt-6-luna` with reasoning disabled. If your existing `.env` sets `OPENAI_MODEL`, add `OPENAI_XR_MODEL=gpt-6-luna` to use the faster XR default while keeping your browser model. Otherwise XR inherits `OPENAI_MODEL` when set. Use a [Responses API model with Structured Outputs](https://developers.openai.com/api/docs/guides/structured-outputs/). Start or restart both apps with `pnpm dev`.

1. In **Human-led**, choose **Add presets** to start with **Step forward** (35 dots), **Make room** (25 dots back), **Look left** and **Look right** (quarter turns), **Turn away** (a half turn) and **Hesitate** (a short step with a pause). You can preview, edit or remove each one. Adding presets skips names already in use. To add your own movement after the presets, choose **Teach**. Select **Move** and drag the cube along its heading, **Rotate** and drag the round handle around the cube, or **Draw** and drag the cube itself. Hold still to include a pause. Small wobbles in an otherwise straight line are corrected on release. Curves and return paths keep their shape. You can also enter a distance or angle. Negative values mean backward or left.
2. Pick a suggested movement name or type your own to hint at its purpose. The first suggestions work offline. **Suggest with AI** asks for three more ideas based on the movement and your story opening. Pick one to fill the editable field, or leave it blank to use the name shown there. **Preview** tries the movement without changing the mat state. Choose **Save movement**, then **Teach** to add another. Any rover can use a saved movement relative to its current heading.
3. Start with **Old MacDonald’s farm** or write your own opening. Both stories last 12 turns. On the farm, a voice in the fog calls the wrong name. The animals have until dark to reach the **Gate** one at a time in rover order. The panel shows the active animals in order and checks off each arrival. Choose **Farm fable** to restore the opening after editing it.
4. Leave **Auto** selected or pick one or more cube numbers. The first cue loads in the background once you have an opening and a movement. Choose **Proceed** to read **Up next**, then press **Next** when you want the characters to move. Their cubes light up and start together. Each performs up to three taught movements. The caption and **Story so far** highlight the current steps.
5. When all performers arrive, the turn counts once and selection returns to **Auto**. The next cue loads while you read and waits for **Next**. Changing the cast, opening, movements or landmarks automatically updates the cue. **Stop story** cancels a request, waiting cue or movement and keeps the current positions and completed turns. Choose **Resume** to load another cue or **Retry** after an error. In the farm story, turn 3 records the animal’s choice to call back or use a silent sign.
6. Custom stories build toward a resolution on turn 11 and a closing line on turn 12. At **The end**, **Start over** resets the rovers and history while keeping the opening, cast, layout and taught movements. Editing the opening clears the history and cast. **New story** also clears the opening and layout. Saved movements last until you reload the page.

In your own story, the first turn assigns a character or moving object to each rover. Names appear on the mat, in the caption and in **Story so far**. Each performer has a colored ring and route. The lead character speaks for the turn.

The simulator gives underused drawings priority, even when a drawing fits only as a solo movement. It favors combinations that change the scene, skips consecutive turns that cancel out or duplicate a single taught turn, and avoids sequences from the last three turns when alternatives fit. Individual spins and drawn loops remain available. If only the previous turn fits, the ready message flags the repeat. Teach another movement or press **Next** to repeat it.

The **Gate** starts halfway along the top edge of the usable mat, in the direction the animals initially face. Drag it left or right along that edge. Reaching its outline stands in for reaching a destination at the far end of the farm. The rovers stay inside the existing safety margin. If you remove the Gate, place it again before playing. The **Barn** is for making decisions together, the **Haystack** for finding shelter and the **Pond** for sharing water. Custom stories start with an empty mat. The first story response gives the numbered markers names and purposes. Only placed landmarks can affect a turn.

Drag a landmark from the tray or select one and tap where it should go. With the keyboard, focus a landmark, use the arrow keys to position it and press **Enter**. Drag an outline to move it or use **×** in the tray to remove it. Keep a gap between outlines. Tap a placed landmark to guide the lead rover on the next turn. Tap it again to clear the selection. Arranging the mat never starts a rover. **New story** clears the layout.

Only the next animal in the roll call can enter the Gate. It must start outside and finish a story turn with its center inside. Helpers can move together outside while they wait. **Auto** gives the previous animal a turn to clear the Gate and keeps its check mark. Selecting the next animal or tapping the Gate can bring its turn forward. Other landmarks allow passing through, approaching or turning to face them.

The planner also checks the distance between rovers throughout each route, including stationary characters. Coming within 65 dots can create a meeting. When several pairs interact, the planner favors the characters involved in the opening problem and the latest decision. The caption and **Story so far** show the encounter alongside the movement. Departures are tracked separately, so a character can leave the Pond and approach the Haystack in one turn.

Teaching and **Preview** ignore other rovers. You can draw through a rover or end on top of it. The teal guide shows the gesture you save. During the story, the guide shows the actual route, including detours around other rovers. The planner aims for 15 extra dots beyond the 33-dot minimum between rover centers and can reduce that extra gap in tight spaces. Playback still blocks off-mat paths, occupied endpoints and routes with no safe passage.

Before each turn the browser checks the performers’ routes together, including where a rover waits after finishing early. If your selected group has no safe option, no rover starts. The browser sends the current mat, relevant movements, your selections and safe combinations with predicted end poses and landmark visits. A drawn path has up to 64 timed samples. The browser checks the returned group against the offered combinations and keeps checking for collisions during playback.

One coordinator reads the opening, cast, completed turns and unresolved need. It chooses whom to consult. The environment agent looks for opportunities on the mat, the narrator suggests how to advance the story, and individual characters decide how to act or react. These calls run independently in parallel. The coordinator can ask one more round of questions before choosing a whole group and drafting the narration. Each turn uses several model calls with `store: false`.

If a model reply is incomplete or inconsistent, the server asks that agent to correct it once. The coordinator can continue with the other proposals if one specialist is unavailable. If it still can’t produce a valid turn, playback pauses before anyone moves. Choose **Retry** to prepare again from the last completed turn. The server terminal reports the turn and agent involved in rejected replies.

The browser commits the event and character memories when everyone arrives. Each character remembers its own movements and sees performers who come within 65 dots during the turn. Only the addressed character within that range hears a private line, even if its agent was never called. Sheep can hear Duck offer a turn at the Pond and still need water. Each character gets its own observations, goals, feelings, beliefs and relationships. A stop keeps the current poses and discards the draft, including any new names. Removing a rover sets its role and memory aside until it rejoins. Clearing the history or reloading the page clears character memory.

At dusk the farm ending uses the recorded Gate visits. Old MacDonald celebrates an in-order finish, or the story names the animals still waiting.

### Review a story

After every completed browser turn, the backend updates a timestamped Markdown file in `logs/stories/` at the repository root. Git ignores this folder. **Reset**, **Start over** and **New story** keep previous files. To keep a separate copy, open **Story so far** while paused and choose **Download log**. If autosave fails, download the log before clearing the story or closing the page.

Each log pairs the opening and narration with the performers, named steps, start and end poses (X, Y, heading), landmark purposes and visits, speed, model calls and token totals. It lists who saw each movement and who heard the words. Private character profiles stay out of the log. An encounter includes the other character, starting, closest and ending distances in dots, and any shared landmark. Drawings include the original timed samples. The **Decision** entry records the character’s motive, action, effect on another character, any sacrifice and what remains unresolved. Farm logs include the chosen signal and the final Gate arrivals. The last turn adds a count of solo and shared turns and how often each movement was used. Previews and interrupted turns stay out of the log. Saving uses no AI calls.

## Backend

Run `pnpm dev:server` to restart the server automatically when source files change. Use `pnpm start:server` to run it without watching files. Both commands run TypeScript directly in Node.js. Run `pnpm typecheck` separately to check the server and shared API contract.

The server listens on `127.0.0.1:3000` by default. Set the `HOST` and `PORT` environment variables to override the address or port.

- [GET /health](http://127.0.0.1:3000/health) returns `{"status":"ok"}`.
- `PUT /simulator/state` replaces the single in-memory snapshot with the same JSON shown by **Copy state**.
- [GET /simulator/state](http://127.0.0.1:3000/simulator/state) returns the latest snapshot or `null` before the first update. Restarting the server clears the snapshot.
- `POST /story/movement-names` accepts `{ story, movement, avoid }` and returns three suggestions in `names`. The editor sends the opening, one movement with its current or default name, and up to 12 names to avoid. Only **Suggest with AI** and **More AI ideas** request names. Set `OPENAI_NAMING_MODEL` to change the naming model (default `gpt-6-luna`) independently of story playback.
- `PUT /story/log` saves the current review as `{ filename, markdown }`. Filenames follow `story-YYYY-MM-DDTHH-MM-SS.sssZ.md` in UTC.
- `POST /story/direct` takes four live poses in `rovers` and a JSON string in `session` (initially `{"history":[],"characters":[]}`). It returns the lead `rover`, landmark `goal`, suggested `spot`, direction, narration, cast, map and proposed session. The browser gets the original single-cube passages. Unity sends `ensemble: true` on every request for a generated telling and a `performers` list with a `rover`, `goal` and `spot` for each participant, lead first. The endpoint uses the XR model setting and returns no routes.
  - After everyone arrives, send the proposed session with all four measured poses in `arrival`. Keep that snapshot for retries even if the live `rovers` move. It determines who witnessed each action. Stop after the passage where `number` equals `total`. For a generated story, `total` is the turn limit until the closing passage sets the actual length.
- `PUT /story/xr/setup` shares one opening, farm setting, landmark layout and up to 12 taught movements in memory. The browser leaves its presets out. `GET /story/xr/setup` reads that setup or returns `null`. Restarting the server clears it.
- `POST /story/xr/prepare` takes the setup with at least one movement, one or more present cubes (`id`, `x`, `y`, `heading`), selected performers, target and last completed session. Each `id` is the fixed cube number. The returned `cast` uses index `id - 1`, with empty slots for unassigned custom roles. XR normally uses one model request per turn, with a separate private character decision on farm turn 3. The model sees up to eight samples per drawing. The planner uses the complete movements and returns synchronized routes with the proposed narration, cast and landmarks. Unity accepts the returned session only after the whole group arrives.
- `POST /story/next` accepts `{ story, history, state, library, choices }`. The optional `beatNumber` runs from 1 to 12. Send active character memories in `characters`, the selected performers and target in `guidance`, and placed landmarks in `zones` with each marker’s `id`, `x`, `y` and current `occupants`. Each choice is an array of performers, lead first. Use the same group size for all choices. Each entry has a `rover` ID, one to three `primitives`, an `end` pose and optional `origin`, `departure`, `visit`, `proximity` and `witnesses` fields.
  - The response includes `narration`, `actions`, `change`, proposed `perspectives`, optional spoken `words`, and the `model`. The optional `usage` totals calls and input and output tokens for the turn. After successful playback, append the shared event to `history` and update private memories separately. If the AI is unavailable, the server returns a `503`.
  - For `farm`, place the Gate (zone 1), keep the first response’s `plot` and retain each completed action’s `visit` in history. The performing animal’s agent chooses the signal on turn 3. Keep that response’s `gateSignal` with its `change` in history after playback completes. Later turns use the recorded signal to develop the mystery. Custom stories return four `landmarks`, matching `purposes` and a `cast` in rover ID order on the first call. Send these on later calls, including only active rovers in the cast. The server extends the cast when new rovers join.
- [GET /openapi.json](http://127.0.0.1:3000/openapi.json) returns the OpenAPI specification generated from [the shared Effect HttpApi contract](libs/contracts/src/api.ts).

Vite forwards browser requests under `/api/` to `http://127.0.0.1:3000/`, stripping the prefix. A separate static host needs the same proxy for connected mode.

Define endpoint schemas in `libs/contracts/src/api.ts` and implement their handlers in `apps/server/src/main.ts`.

## Unity setup

In Unity Hub, add `apps/xr/` as a local project and open it with Unity **6000.3.30f1**. If Hub still lists the repository root, use the new `apps/xr/` entry. The SDK is already imported. Unity needs Git to fetch the pinned UniTask package on a fresh machine. You can use Unity without installing Node.js or pnpm.

All `Assets/`, `Builds/`, and `Library/` paths below are relative to `apps/xr/`.

## Unity desktop simulation

1. Open `Assets/ToioPlayground/Playground.unity` and press **Play**. Leave **Connect Type** on **Auto** in **Toio Manager**. Wait for **4 connected**. OpenXR can report an unavailable headset while the simulator runs.
2. Hold the left mouse button and loop around one or more cubes. Release to select them. Hold the right button and drag to preview the move, then release to send it. Press **Space** or choose **Stop all** to stop.
3. Open **Tools > toio > Live Inspector** to see connections and positions.

## Perform a story in Unity or on Quest

1. Set the API key on the computer as described under [Human-led storytelling](#human-led-storytelling). For Quest on a trusted local network, add `HOST=0.0.0.0` to `apps/server/.env` before starting the server. This lets other devices reach the unauthenticated API. Run `pnpm start:server` from the repository root or `pnpm dev` to use the browser as well. Desktop Play Mode uses `http://127.0.0.1:3000`.
2. Connect Quest to the same network as the computer. In the Playground scene, check **Toio Playground → Quest Development Server** against the computer’s LAN address (`http://<PC-IP>:3000`). Use [Build Fast APK](#quest-build-and-first-run) and install it again whenever the address changes. No USB connection is needed for stories. For release builds, set **Story Server** to a reachable HTTPS base URL. Unity appends `/story/direct` for LLM-led or `/story/xr/` for Human-led.
3. On Quest, align the simple mat and choose **Use this board**. Desktop Play Mode starts aligned. Place the cubes inside the playable area, at least 33 dots apart. Open settings (the **sliders** icon) and find **Story & session**.

If Quest cannot connect, compare the address in the error with the computer’s current IPv4 address (`ipconfig` on Windows). Open `http://<PC-IP>:3000/health` in the Quest browser to check that the running server is reachable over Wi-Fi. A DHCP reservation on the router can keep the computer’s address stable between demos.

### LLM-led in Unity and on Quest

Wait for **4 connected**, then choose **LLM-led → Prepare**. Keep all four cubes on the mat. **#1–3** play the pigs and **#4** plays the wolf. No teaching is needed.

The outlines are location guides. Place props where the audience can see them, near or across an outline, straddling the mat edge or entirely off the mat. The app tracks the cubes. Use **Edit blocks** to mark any part of a prop that could obstruct a route on the mat.

The AI directs a new telling of **The Three Little Pigs**. The houses and cast stay familiar. The AI invents the dilemma, decides how the characters respond and writes each passage using the completed story and current positions. It chooses who moves together and where. You stage each move. The story closes in 7–12 turns, with one final passage after the conflict is resolved.

1. Look just beyond the far edge of the mat for the cue. Amber numbers mark the requested cubes. Matching mint numbers show suggested spots. Two pigs might head for different houses in the same drag. The **robot** icon shows all four roles and connections.
2. **Lasso all the requested cubes in one loop**, leaving everyone else out. On Quest, pinch, trace the loop and release. On desktop, left-drag the loop. A red loop means a cube is missing or an extra cube is inside.
3. **Make a fist** above the mat and drag. The group keeps its spacing. Check every route and target ring, then open your hand to move. On desktop, right-drag and release. Routes can bend around cubes and marked blocks. A red preview cancels the whole move on release.
4. Move each cube near its highlighted landmark. The numbered spots are suggestions. Each cube’s center can stop up to 10 dots outside the outline. If anyone stops short, the group stays selected for another drag. The reader reveals one passage when everyone arrives.
5. The next direction loads while you read. Choose **Show cue** when ready, then lasso again. Before selecting, choose **Reread** to return to the latest passage. **Earlier** steps back through completed passages and **Latest passage** returns to the current one. Browsing never moves the cubes.

**Stop** stays at the lower left. Use your free hand on Quest or press **Space** on desktop to cancel a request or interrupt a move. Choose **Retry** and lasso again. **Exit story** or closing the reader with the sliders icon keeps completed passages for the current session. If the path is cut off, choose **Stop → Exit story**, make room, then reopen **LLM-led**. Choose **Show cue** to continue from a saved passage or **Prepare** for the first turn. After a completed turn, choose **Stop → Restart** or **Restart** at the end to begin again from the current positions.

### Human-led in Unity and on Quest

1. Place one or more connected cubes on the mat. Farm roles stay with their cube numbers, even when a cube leaves and returns. **#1 is Cow, #2 is Duck, #3 is Pig and #4 is Sheep.** Choose **Human-led** under **Story & session**. [Teach and save a movement](#teach-on-the-mat), then choose **Teach another** or **Start story**. The opening appears just beyond the far edge of the mat. Open the **robot** icon to check roles and connections.
2. For a custom story, write the opening in the browser, place landmarks and choose **Share with XR**. From **Movements** in Unity, choose **Setup → Load browser**, wait for the loaded message, then choose **Open story**. This starts a fresh story with the shared opening and layout. It keeps your XR movements and adds browser demonstrations with new names until the library is full. Browser presets stay in the browser. **Farm fable** restores the farm and keeps your movements.
3. **Auto** chooses from the cubes currently tracked inside the playable area. The Gate skips absent animals and remembers completed arrivals. In **Setup → Cast & map**, pick performers by number. Cubes marked **away** are unavailable. To add a landmark, choose it with the arrows, select **Place** and pinch above the mat, or click in desktop Play Mode. **Target** guides the next turn toward a placed landmark. Choose **Done**.
4. The cue loads automatically while you read the opening or latest passage. Choose **Proceed** to read the proposed passage. Amber numbers mark the performers. Check the mint paths or turn arcs and any highlighted landmark. **Reread** hides the cue and returns to the opening or latest completed passage. Only **Next** starts the performance.
5. Once the whole group arrives, the passage stays visible and the performers stay lit while the next cue loads. Choose **Proceed** when you're ready. **Earlier** steps back through completed passages to the opening. **Latest passage** returns to the current one. For long text, use **Prev** and **More** within a passage. Reading never moves the cubes. After turn 12 the lights go out.

**Stop** stays at the lower left while a cue loads, while it waits and during movement. It cancels the turn and switches off the lights. **Space** also stops in desktop Play Mode. Moving a cube invalidates a waiting cue. If a cube joins or leaves, the turn stops. After a stop or error, choose **Retry** to load a fresh cue from the last completed turn with the present cast.

To change the cast or movements while a turn is pending, choose **Stop → Setup**. **Setup → Movements** opens teaching and preview. **Setup → Exit story** or the **sliders** icon closes the reader and keeps completed passages for **Human-led → Resume story**. **Setup → Start over** clears the history and keeps the positions, movements and layout.

### Teach on the mat

**Human-led** opens teaching when the movement library is empty. From **Movements**, choose **Teach another**. Bring a lasso selection from **Cubes** or draw a loop on the teaching screen.

1. **Select** by pinching and tracing a loop. Release when the rings highlight the right cubes. One cube gives you a solo movement. Two or more give you a group. A new lasso clears the draft.
2. **Move** by making a fist above the mat. The hand turns teal. Drag and open your hand to finish a straight move. With one cube, the amber ghost marks the endpoint. Drag again from anywhere on the mat to extend the path from that point. With a group, each drag replaces the previous move and keeps the cubes spaced apart.
3. **Turn** by spreading and loosely curling your fingers, palm down. When the hand turns amber, sweep it in an arc around the white ring at the center of the selection. You can relax the claw as you sweep. To finish, straighten your fingers and hold your hand open until the amber tint clears (about 0.2 seconds). Each cube turns in place by the same angle, rounded to 5°, up to a full turn in either direction.

In desktop Play Mode, left-drag a loop to select, right-drag to move or add a point, or hold **Shift** and right-drag an arc to turn. A turn replaces the draft. **Undo point** removes the last leg of a solo path. **Clear** starts over with the same selection.

Each numbered point adds a straight leg. Waiting between drags adds no pause. A red ghost or lost tracking discards only the unfinished leg. A red group target cancels the whole drag. A path can have up to 63 points after the start and 30 seconds of travel.

**Preview moves the selected cubes** from their current poses. Teaching and saving leave them still. Check every guide and clear the mat first. A blocked or off-mat route prevents the entire preview. **Stop preview** stops all participants and keeps your draft. The guides follow the new poses. Previews work offline and leave the story at its last completed turn.

Use **Another name** to cycle through suggestions and **Save** to keep the movement for this session. A solo movement is relative to the cube’s heading and can be reused by any cube. In **Movements**, lasso one cube to preview a saved solo on it. A group movement remembers the selected cube numbers and always uses the full group. XR accepts up to 12 movements.

## Quest build and first run

1. Install Android Build Support with its SDK, NDK and OpenJDK. In **File > Build Profiles**, switch to **Android**. With Playground open, choose **Tools > toio > Quest > Build Fast APK** for headset testing. Install `Builds/ToioPlayground-Dev.apk` on the headset.
2. On the headset, **Auto** uses Bluetooth. Power on the cubes, place them on the simple Position ID playmat and allow **Nearby devices** when prompted. The app connects and assigns the four rovers automatically by [Bluetooth name](https://toio.github.io/toio-spec/en/docs/ble_communication_overview/). No button press is needed.
3. Quest uses tracked hands only. Tap a button with your index fingertip or point and pinch to choose **Move mat**, **Touch two corners**, or **Scan board QR**. For corners, touch the top left and then the top right with your index fingertip, pinching at each. QR scanning requests spatial data access. Check the outline, optionally **Save** the alignment on this headset, then choose **Use this board**.

| Rover | Cube ID (case-sensitive) |
| --- | --- |
| 1 | `i3J` |
| 2 | `46r` |
| 3 | `t8j` |
| 4 | `e0L` |

### If a rover stays offline

1. Turn each cube off and back on with the bottom power button. Look for a flashing blue light. [Yellow and green flashing](https://toio.github.io/toio-spec/en/docs/how_to_use_cube/) means the cube is in standalone PlayGround mode and cannot accept Bluetooth connections.
2. Check the IDs under **Looking for** against the cubes’ Bluetooth names. The app retries missing cubes automatically and keeps the other rover numbers fixed. It skips unknown IDs and leaves a role offline if two devices advertise its ID.
3. If Bluetooth permission was denied, allow **Nearby devices** in Quest settings. After **Use this board**, choose **Connect** under **Cubes** to restart the connection session.

For a Bluetooth diagnostic, run `adb logcat -s BlePlugin` during a retry. **Scan complete. Unique devices** counts distinct devices matching the toio service before the app tries to connect. A positive count confirms discovery only.

### Repeat builds

- In **File > Build Profiles**, keep **Development Build** checked for **Build and Run** or **Patch and Run**. Both use the same fast compiler settings as **Build Fast APK**. Reuse the same output path and avoid **Clean Build** so Unity can reuse compiled files in `Library/Bee`.
- The first build after changing compiler settings or switching between release and development can take longer. Development builds share more generic code and disable native optimizations, so frame times can differ on the headset.
- For release or performance measurements, choose **Tools > toio > Quest > Build APK** for `Builds/ToioPlayground.apk`, or uncheck **Development Build** in Build Profiles. Both APKs use `com.tyrone.toioquestxr`.

## Robot status and settings

The two buttons in the upper right stay where they first appear in the room. With either hand, tap a button or point and pinch to toggle its window. When you aim both hands at the menu, a ring shows where each hand is pointing. A press or window drag stays with the hand that started it. If tracking drops, open your fingers before pinching again. Both buttons stay available during calibration and while either window is open. In the desktop simulator, click the same buttons at the top right.

- The **robot** icon shows each role, its X and Y coordinates in mat dots, and battery percentage. **Off mat** means the cube is connected but has no current position. **Offline** means the role has no connected cube. A dash means the battery level is unknown. The app requests an initial reading from each real cube and uses subsequent battery updates. Simulated cubes report 100%.
- The **sliders** icon shows or hides calibration or cube settings. After **Use this board**, choose **Slower** or **Faster** to adjust all robots together, including robots already moving. Speed defaults to [toio’s maximum effective motor setting of 115](https://toio.github.io/toio-spec/en/docs/ble_motor/). Tap **Slower** once for 110, then adjust in steps of 10 down to 30. Each cube respects its own limit, and the app remembers your choice.

### Moving the Quest window

The calibration and cube menus share a window that stays in place as you move around. Point at the thin bar below it, pinch and move your hand, then release. You can also pinch the bar directly. It brightens when you’re in reach and turns mint while you hold it. If you walk behind the window, grab the bar to turn the window toward you.

Choose **Close** or tap the sliders again to hide the window and leave block editing. The window keeps its position during the session if it’s still nearby and in view. Otherwise it opens within reach again. Brief messages appear at the far edge of the mat.

## Move the mat

Choose **Move mat** during setup or **Align board → Move mat** after calibration. You can adjust the outline without connected cubes.

1. Choose **Center pin**. Pinch the gold handle when it turns white, carry the pin until its tip rests at the physical mat center, then open your fingers. The tip sets both position and height while your hand stays above the table. **Cancel pin** keeps your previous position. Use **Lower 5 mm** or **Raise 5 mm** for small corrections, or **Bring here** to recover a lost outline.
2. Reach for a gold handle floating about 15 cm above a corner. Its stem points to the exact corner on the table. When the handle turns white, pinch and slide it to move the mat. It turns mint while held. You can also pinch inside the outline within 8 cm of the surface.
3. To turn in place, form a loose, palm-down claw above the mat and twist like a dial. Open your hand to finish. To move and turn together, pinch opposite handles with both hands. Release either pinch to finish. Height and size stay fixed. The arrow marks the top edge.
4. For a fixed pivot, pinch within 8 cm of the mat and drag a cube’s colored ring onto its base. Use the claw or pinch opposite handles to turn around the white ring and line up a second cube. Drag empty space inside the mat to reset the pivot.
5. **Apply** keeps the preview and **Cancel** discards it. Choose **Save** to remember the alignment on this headset, then **Use this board** to start.

In desktop Play Mode, left-drag inside the mat to move it or drag a corner to rotate it.

## Select and move cubes on Quest

Start with either hand open. A white cursor appears when your fingertip is within 12 cm of the mat.

1. Pinch and trace a loop around one or more cubes. The line turns mint when it forms a loop, and rings preview which cubes it encloses. Release to select them. Each selected ring takes its cube’s color.
2. Make a fist with your palm up to 18 cm above the mat and drag to preview the move. Your hand takes on a subtle teal tint when the fist is recognized. Each target moves by the same distance, keeping the spacing between cubes. Open your hand to send the displayed targets. The cubes stay selected for another drag.
3. Check the lines and rings. The cubes take a straight route when possible and turn together to go around obstacles. If a target is occupied, the rings can shift together to a nearby clear spot. An off-mat target or a blocked route turns the preview red. Releasing with a red preview or losing hand tracking cancels the whole move.

**Cubes** and **LLM-led** plan around tracked cubes and blocks placed with **Edit blocks**. Mark physical obstacles on the mat before moving. The app cannot see unmarked objects. If the route becomes blocked during travel, the cubes stop. Check the mat before starting another drag.

Trace a new loop to replace the selection, or choose **Deselect** to clear it.

The Android bootstrap creates the rig, hands and passthrough from **Toio MR Setup**. Keep one setup and leave the rig out of the hierarchy. Keep standard URP post-processing enabled for the DX11 Editor and leave Meta’s on-tile recommendation ignored.
