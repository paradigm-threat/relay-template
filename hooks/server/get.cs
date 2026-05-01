import { optimizeRasterFromGetContext } from '@relay/image';

// =============================================================================
// server.hooks.get — CleverScript (.cs) dynamic GET hook
// =============================================================================
//

export default function run(ctx, next) {
  var optimized = optimizeRasterFromGetContext(ctx);
  /* CleverScript: Statement::Return inside if/for blocks is ignored; use one tail return + ternary. */
  return optimized !== null ? optimized : next();
}

// WHEN THIS RUNS
//   Relay serves files from Git first. If the requested URL path is *not* a blob/tree
//   in the repo on the current branch, the gateway may invoke this hook instead (see
//   `server.hooks.get.path` in your repo `.relay.yaml`). Raster requests with sizing
//   query params can also intersect this hook depending on relay behavior — see Relay
//   docs: relay-gateway/docs/SERVER_HOOKS.md (section "Dynamic GET").
//
// ENTRYPOINT
//   export default function run(ctx, next)
//
//   `ctx` — object built by the gateway. Commonly useful fields:
//     relPath       — repo-relative path requested (slashes, no leading slash per relay)
//     branch, repo — branch name and bare-repo slug for this HTTP host
//     query         — parsed query-string object (strings); `?w=` / `width=` may appear as numbers on ctx too
//     requestHeaders — sanitized snapshot of inbound headers (Cookie, Authorization, etc. stripped)
//     contentType   — MIME for the attempted path when known
//     bodyBase64    — present when the gateway is resizing a raster (decode in Rust, not here)
//     commitSha, blobOid — Git object ids when applicable (e.g. resize path)
//     w             — max width hint (number) when `?w=` / `width=` is valid (1…8192)
//
//   `next` — a function injected only for GET hooks. Calling `return next()` asks the gateway
//   to serve `ctx.relPath` as a normal file response (Rust reads the blob): UTF‑8/text vs
//   base64 by content type, or a structured JSON 404 body if the blob is missing. Prefer
//   `next()` for “walk the tree” semantics; avoid wrapping the whole hook in try/catch to
//   simulate 404s.
//
// LIBRARIES AVAILABLE (virtual modules — no npm)
//
//   import { optimizeRasterFromGetContext } from '@relay/image'
//     High-level raster path: if the request qualifies (raster MIME + sizing, etc.), returns
//     a ready-made hook object { kind:'file', contentType:'image/webp', bodyBase64, headers }
//     with resize + WebP + optional disk cache done in Rust. Otherwise returns null so you can
//     fall through — e.g. `return next()`.
//
//   import { toWebp } from '@relay/image'
//     Lower level: `(base64String, maxWidth?) => base64WebpString`. Full decode/encode still
//     runs in Rust; you assemble the `{ kind:'file', ... }` object yourself if you use this.
//
//   import { readFile, readFileBase64 } from '@relay/git'
//     Read any path visible in the *current hook branch tip* inside the repo. `readFile` returns
//     a UTF‑8-ish string (lossy); `readFileBase64` returns raw bytes as base64. Use when you
//     synthesize responses without calling `next()`.
//
//   There is no usable `Relay` global on the server — use the `@relay/*` imports below.
//   Unknown `import … from '@relay/…'` modules fail at load time. GET hooks do not load
//   arbitrary other packages — only what the gateway exposes.
//
// RESPONSE SHAPE
//   Return a plain object consumed by relay-gateway (`get_hook_http.rs`): typically
//     { kind:'file', contentType, bodyUtf8 | bodyBase64, status?, headers? }
//     { kind:'dir', … } for directory-shaped JSON payloads
//   The gateway merges `X-Relay-Branch` / `X-Relay-Repo` after your headers. Uncaught
//   CleverScript errors become HTTP 500 with JSON diagnostics (technical detail for operators).
//
// CLEVERSCRIPT NOTES
//   Use `!==` / `===` for null checks (CleverScript rejects `!=` with null). Keep hot paths thin;
//   do heavy lifting via `@relay/image` helpers or Rust `next()`, not giant string munging here.
//
// =============================================================================
