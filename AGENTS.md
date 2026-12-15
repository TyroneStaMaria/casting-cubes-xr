# Casting Cubes XR

Casting Cubes is a single-user research prototype for exploring storytelling with toio robots in a browser simulator and on Meta Quest.

## Keep changes small

- Solve the requested problem with the simplest local change. Skip unrelated cleanup, speculative abstractions, and infrastructure for hypothetical scale.
- Handle failures we’ve seen or can reasonably expect during a demo. Preserve safeguards against unintended robot motion. Skip defensive checks and fallbacks for unlikely edge cases.
- Choose the smallest check that demonstrates the change works, then stop. A documentation edit usually needs only a diff review. For a UI change, try the affected interaction.
- Skip full builds and broad test runs unless requested or a concrete failure points to a wider issue.

## Workspace

For TypeScript work, use Node.js 24 and the pinned pnpm version. Run pnpm from the repository root and keep one shared lockfile. On a fresh checkout, use `pnpm install --frozen-lockfile`.

Read the guide for the area you’re changing. The simulator and backend run independently of Unity.

- [Web simulator](apps/simulator/AGENTS.md) — React, Vite, and SVG
- [Backend](apps/server/AGENTS.md) — Node.js and Effect HttpApi
- [Shared API contracts](libs/contracts/AGENTS.md) — Effect Schema
- [XR prototype](apps/xr/AGENTS.md) — Unity, Quest, and physical robots
