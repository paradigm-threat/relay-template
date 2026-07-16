import { markdownHtmlFromGetContext } from '@relay/md';
import { resolveIpfsFromGetContext, fetchIpfsBytesFromGetContext } from '@relay/ipfs';
import { queryWidth, optimizeRasterFromGetContext } from '@relay/image';
import { ssrClientHookFromGetContext } from '@relay/ssr';

// =============================================================================
// server.hooks.get — CleverScript (.cs) dynamic GET hook
// =============================================================================

function wantsSiteShell(ctx) {
  try {
    if (ctx.embedMarkdownRequest === true) return true;
  } catch (e) {}
  try {
    if (ctx.siteShellRequest === true) return true;
  } catch (e) {}
  return false;
}

export default function run(ctx, next) {
  /* Explicit opt-in: SSR client GET hook for browser HTML, ?embed=1, or repo-host `/`. */
  if (wantsSiteShell(ctx)) {
    var ssr = ssrClientHookFromGetContext(ctx, {
      clientHookPath: "hooks/client/get.jsx"
    });
    if (ssr !== null) { return ssr; }
  }

  /* .md → HTML */
  var html = markdownHtmlFromGetContext(ctx);
  if (html !== null) { return html; }

  /* Default resolver: .relay/assets/{relPath}.ipfs (centralDir) */
  var maxW = queryWidth(ctx);
  if (maxW !== null) {
    var bytes = fetchIpfsBytesFromGetContext(ctx);
    if (bytes !== null) {
      var webp = optimizeRasterFromGetContext(ctx, bytes, { width: maxW });
      if (webp !== null) { return webp; }
    }
    return next();
  }

  var file = resolveIpfsFromGetContext(ctx);
  if (file !== null) { return file; }

  return next();
}

// WHEN THIS RUNS
//   Relay serves files from Git first. If the requested URL path is *not* a blob/tree
//   in the repo on the current branch, the gateway may invoke this hook instead (see
//   `server.hooks.get.path` in your repo `.relay.yaml`). Raster resize runs only when
//   this hook calls `queryWidth` + `optimizeRasterFromGetContext` — not from gateway `?w=`.
//
// ENTRYPOINT
//   export default function run(ctx, next)
//
//   `ctx` — object built by the gateway. Commonly useful fields:
//     relPath       — repo-relative path requested (slashes, no leading slash per relay)
//     branch, repo — branch name and bare-repo slug for this HTTP host
//     query         — parsed query-string object (strings); use queryWidth(ctx) for resize width
//     requestHeaders — sanitized snapshot of inbound headers (Cookie, Authorization, etc. stripped)
//     contentType   — MIME for the attempted path when known
//     bodyBase64    — present when the gateway is resizing a raster (decode in Rust, not here)
//     commitSha, blobOid — Git object ids when applicable (e.g. resize path)
//     embedMarkdownRequest — true when the resolved blob is markdown and the client asked for a
//     site shell (`?embed=1` or Accept: text/html). The hook decides whether to call `@relay/ssr`.
//     siteShellRequest — true for repo-host `/` (no path). Same SSR opt-in as embedMarkdownRequest.
//
//   `next` — a function injected only for GET hooks. Calling `return next()` asks the gateway
//   to serve `ctx.relPath` as a normal file response (Rust reads the blob): UTF‑8/text vs
//   base64 by content type, or a structured JSON 404 body if the blob is missing. Prefer
//   `next()` for “walk the tree” semantics; avoid wrapping the whole hook in try/catch to
//   simulate 404s.
//
// LIBRARIES AVAILABLE (virtual modules — no npm)
//
//   import { resolveIpfsFromGetContext, fetchIpfsBytesFromGetContext } from '@relay/ipfs'
//     resolveIpfsFromGetContext(ctx) — default: .relay/assets/{relPath}.ipfs
//     resolveIpfsFromGetContext(ctx, { sources: ["inline","manifest"], ... }) for legacy layout
//     fetchIpfsBytesFromGetContext(ctx, ipfsOpts?) — bytes object for optimizeRaster; no HTTP wrapper
//
//   import { queryWidth, optimizeRasterFromGetContext } from '@relay/image'
//     queryWidth(ctx) / queryWidth(ctx, { keys: ["maxWidth","w"] }) — width from ctx.query only
//     optimizeRasterFromGetContext(ctx, bytes?, { width }) — WebP resize; does not fetch IPFS
//
//   import { toWebp } from '@relay/image'
//     Lower level: `(base64String, maxWidth?) => base64WebpString`. Full decode/encode still
//     runs in Rust; you assemble the `{ kind:'file', ... }` object yourself if you use this.
//
//   import { ssrClientHookFromGetContext } from '@relay/ssr'
//     Explicit SSR opt-in. Call it only on routes your site wants server-rendered. It executes the
//     client GET hook with Platform::Web, returns a complete HTML document with hydration assets,
//     and returns null if rendering fails so your hook can choose its own fallback.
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
