# Backend

Run `pnpm dev:server` from the repository root for watch mode. Node.js executes TypeScript directly, so use erasable TypeScript syntax and explicit `.ts` extensions for relative imports.

- Implement Effect HttpApi handlers here. Define endpoint schemas in [the shared contracts package](../../libs/contracts/AGENTS.md).
- For a route change, call the affected endpoint. The default address is `http://127.0.0.1:3000`. A successful `GET /health` only confirms the server is running.
