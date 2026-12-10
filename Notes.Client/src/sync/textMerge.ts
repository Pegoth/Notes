import { diff3Merge } from "node-diff3"

/**
 * Merges plain text line by line (diff3, like `git merge`).
 * @returns The merged text, or undefined when both sides changed the same or adjacent lines differently.
 */
export function mergeText(base: string, local: string, server: string): string | undefined {
  if (local === server || server === base) {
    return local
  }
  if (local === base) {
    return server
  }

  const regions = diff3Merge(local.split("\n"), base.split("\n"), server.split("\n"), { excludeFalseConflicts: true })
  const lines: string[] = []
  for (const region of regions) {
    if (region.conflict) {
      return undefined
    }

    lines.push(...region.ok)
  }

  return lines.join("\n")
}
