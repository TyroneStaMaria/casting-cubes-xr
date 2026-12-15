# Shared API contracts

Define HTTP endpoints, payloads, responses, and errors here using Effect HttpApi and Effect Schema. Keep handlers and Node.js dependencies in `apps/server` so browser code can import the contract.

The server generates `/openapi.json` from these definitions. For a type change, `pnpm --filter @casting-cubes/server typecheck` checks the contract through its consumer.
