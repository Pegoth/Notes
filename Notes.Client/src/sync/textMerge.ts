import { diff3Merge } from "node-diff3"
import { keepsRows, mergeTicksAndTables } from "@/sync/tableMerge.ts"

/**
 * Merges plain text line by line (diff3, like `git merge`), and where that finds a conflict or gives a table's row another meaning, tick boxes and tables in smaller pieces.
 * @returns The merged text, or undefined when both sides changed the same or adjacent lines, or the same cell of a table, differently.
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
      return mergeTicksAndTables(base, local, server)
    }

    lines.push(...region.ok)
  }

  const merged = lines.join("\n")
  return keepsRows(merged, local, server) ? merged : mergeTicksAndTables(base, local, server)
}
