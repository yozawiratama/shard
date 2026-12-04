# Security

Every action needs server authorization and resource ownership checks. Never send
tokens/secrets/domain entities as page props. Load data is browser-visible,
including SSR and public prerender. Keep database/keyring/renderer files outside
public static roots. Use HTTPS and proper persistent key storage in deployed BFFs.

Input DTOs reject unknown members and run DataAnnotations; the application still
owns business rules, row/tenant filters and concurrency. Svelte escapes ordinary
expressions. Rich HTML, user-generated URLs and external embeds need application
validation/sanitization. A framework does not make arbitrary C# or JS code safe.

Do not put live secrets in issues, logs, fixtures or repository files. Public
vulnerability reporting contacts will be added with the chosen repository owner.
Until then, report privately to the project owner through your existing channel.
No security review by an independent party has been requested or claimed.
