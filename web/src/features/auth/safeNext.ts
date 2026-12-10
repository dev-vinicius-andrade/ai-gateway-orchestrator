/**
 * The post-login destination, only when it is a same-origin relative path:
 * starts with "/", not "//" or "/\" (protocol-relative in browsers), and has
 * no control characters. Anything else becomes "/".
 */
export function safeNext(next: string | null | undefined): string {
  if (!next || !next.startsWith("/")) return "/";
  if (next.startsWith("//") || next.startsWith("/\\")) return "/";
  if (/[\u0000-\u001f\u007f]/.test(next)) return "/";
  return next;
}

/** /login, remembering `path` as the destination when given. */
export function loginPath(path?: string): string {
  return path === undefined ? "/login" : `/login?next=${encodeURIComponent(path)}`;
}
