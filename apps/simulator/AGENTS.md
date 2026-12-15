# Web simulator

Keep the 2D simulator usable without the backend, Unity, or hardware. Run `pnpm dev:simulator` from the repository root.

- Keep movement calculations independent of React. Convert pointer positions to mat dots at the SVG boundary.
- Match the XR mat convention. X increases rightward, Y increases downward, and headings increase clockwise from 0° pointing right.
- For movement changes, try the affected action with a rover. Use `pnpm build:simulator` when checking the production bundle.
