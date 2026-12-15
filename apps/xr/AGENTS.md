# Unity and Quest

Open `apps/xr` as the Unity project. Unity manages its own dependencies in `Packages/`. Paths below are relative to this project.

- Keep project-specific Unity code in `Assets/ToioPlaygroundSDK`. Avoid modifying third-party SDKs unless necessary.
- Quest uses tracked hands only. Do not add controller input, controller fallbacks, or controller prompts. Keep mouse and keyboard controls confined to desktop simulation.
- The app creates the Quest rig, hands, and passthrough at runtime. Do not add a second rig to the scene.
- For desktop checks, use Play Mode in `Assets/ToioPlayground/Playground.unity`. See the [Unity setup](../../README.md#unity-setup) for details.
- Do not build APKs or deploy to the headset unless requested.
