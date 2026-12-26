<template>
  <!-- At least the visible height, so a note from the drawer can be dropped anywhere on an empty or short grid -->
  <div
    ref="area"
    class="dashboard-grid__area"
    :class="{ 'dashboard-grid__area--to-drawer': overDrawer }"
    :style="{ minHeight: `${height}px` }"
    @pointerdown.capture="onGridPointerDown"
  >
    <!-- The dashboard's columns across the width; its rows fill the visible height, and the layout may go further down.
         Cards stay where they are put, gaps included; only a card that would overlap another is moved down. -->
    <GridLayout
      v-model:layout="layout"
      class="dashboard-grid"
      :col-num="dashboard.columns"
      :margin="[GAP, GAP]"
      :row-height="rowHeight"
      :vertical-compact="false"
      @layout-updated="onLayoutUpdated"
    >
      <GridItem
        v-for="item in layout"
        :key="item.i"
        :class="{ 'dashboard-grid__incoming': item.i === incomingId }"
        drag-allow-from=".note-card__handle"
        :drag-option="dragOption"
        :h="item.h"
        :i="item.i"
        :is-draggable="item.i !== incomingId"
        :is-resizable="item.i !== incomingId"
        :min-h="1"
        :min-w="1"
        :w="item.w"
        :x="item.x"
        :y="item.y"
        @move="onStart"
        @resize="onStart"
      >
        <NoteCard
          v-if="notesById.get(String(item.i))"
          :group-name="groupNameOf(notesById.get(String(item.i))!)"
          :note="notesById.get(String(item.i))!"
        >
          <template #actions>
            <Tooltip :text="t('toDrawer')">
              <template #activator="{ props: tooltipProps }">
                <v-btn
                  :aria-label="t('toDrawer')"
                  density="comfortable"
                  icon="mdi-arrow-collapse-right"
                  size="small"
                  variant="text"
                  v-bind="tooltipProps"
                  @click="toDrawer(String(item.i))"
                />
              </template>
            </Tooltip>
          </template>
        </NoteCard>
      </GridItem>
    </GridLayout>

    <p v-if="layout.length === 0" class="dashboard-grid__hint text-body-2 text-medium-emphasis">{{ t("emptyGrid") }}</p>
  </div>

  <Teleport v-if="drawerTarget" :to="drawerTarget">
    <DashboardDrawer
      ref="drawerPanel"
      v-model:open="appStore.dashboardDrawerOpen"
      :dragged-id="draggedId"
      :group-names="showGroups ? groupNames : undefined"
      :notes="drawerNotes"
      @drag="onDrawerPointerDown"
      @place="toGrid"
    />
  </Teleport>

  <!-- The note dragged from the drawer, while it isn't over the grid; the grid shows it in its cells there -->
  <Teleport to=".v-application">
    <div
      v-if="ghost"
      class="dashboard-grid__ghost"
      :style="{ left: `${ghost.x}px`, top: `${ghost.y}px` }"
    >
      <NoteCard v-if="notesById.get(ghost.noteId)" compact :note="notesById.get(ghost.noteId)!" />
    </div>
  </Teleport>
</template>

<script setup lang="ts">
  import type { DashboardRecord, NoteRecord } from "@/db/database.ts"
  import { useMediaQuery } from "@vueuse/core"
  import { GridItem, GridLayout, type Layout } from "grid-layout-plus"
  import { provideHighlight } from "@/composables/useHighlight.ts"
  import { useAppStore } from "@/stores/app.ts"
  import { useNotesStore } from "@/stores/notes.ts"
  import { firstFit, MAX_ITEM_Y, type PageLayout, pageLayout, placeTile, replacePage, type Tile } from "@/utils/dashboardLayout.ts"
  import { scrollParent } from "@/utils/scrollParent.ts"

  const props = defineProps<{
    dashboard: DashboardRecord
    // The page's group, or null for the home page
    page: string | null
    // The page's live notes, in their usual order (pinned first): new notes wait in the drawer in this order
    notes: NoteRecord[]
    // The height of the visible notes area, in CSS pixels
    height: number
    // Show each note's group (the home page)
    showGroups?: boolean
    // Where the drawer goes, beside the notes area
    drawerTarget?: HTMLElement | null
  }>()

  const emit = defineEmits<{
    // A card is being moved or resized (true), or that ended (false)
    drag: [dragging: boolean]
  }>()

  // The space between cards, and around them
  const GAP = 12
  // A cell is never lower than this, so a card stays usable at 12 rows on a short window
  const MIN_ROW_HEIGHT = 80
  // A finger holds a note in the drawer this long before it moves, as on the grid (ms)
  const HOLD_DELAY = 200
  // A finger that moves further than this during the hold is scrolling
  const HOLD_TOLERANCE = 8
  // A mouse moves this far before a drag starts, so a click on the handle does nothing
  const START_DISTANCE = 4
  // Auto-scroll starts this close to a scroller's edge, at most this many pixels a frame
  const SCROLL_EDGE = 48
  const MAX_SCROLL_SPEED = 16

  const { t } = useI18n()
  const appStore = useAppStore()
  const notesStore = useNotesStore()
  // On touch screens a move starts after a 200 ms hold, as in the card view, so a swipe on the handle still scrolls
  const touch = useMediaQuery("(pointer: coarse)")
  const dragOption = computed(() => touch.value ? { hold: HOLD_DELAY } : {})
  provideHighlight(computed(() => []))

  const area = useTemplateRef("area")
  const drawerPanel = useTemplateRef("drawerPanel")
  const notesById = computed(() => new Map(props.notes.map(note => [note.id, note])))
  const groupNames = computed(() => new Map(notesStore.liveGroups.map(group => [group.id, group.name])))

  // The rows and the gaps between them, and above and below them, fill the visible height
  const rowHeight = computed(() => Math.max(MIN_ROW_HEIGHT, Math.floor((props.height - GAP * (props.dashboard.rows + 1)) / props.dashboard.rows)))

  // #region Layout
  // Where the page's notes are, as stored
  const model = computed(() => pageLayout(props.dashboard.items.filter(item => item.page === props.page), props.notes.map(note => note.id), props.dashboard.columns))

  // What is shown: the library changes `layout` in place while a card moves. Both follow the model, except during a move or a drag
  const layout = ref<Layout>([])
  const drawer = ref<Tile[]>([])
  const drawerNotes = computed(() => drawer.value.map(tile => notesById.value.get(tile.noteId)).filter(note => note !== undefined))
  // A move or a drag is going on, and the model changed meanwhile
  let busy = false
  let stale = false

  function toLayout(tiles: readonly Tile[]): Layout {
    return tiles.map(({ noteId, x, y, width, height }) => ({ i: noteId, x, y, w: width, h: height }))
  }

  function toTiles(items: Layout): Tile[] {
    return items.map(item => ({ noteId: String(item.i), x: item.x, y: item.y, width: item.w, height: item.h }))
  }

  function show(value: PageLayout) {
    layout.value = toLayout(value.grid)
    drawer.value = value.drawer
  }

  // Changes that arrive during a move wait for its end, so the layout doesn't change under the dragged card
  watch(model, value => {
    if (busy) {
      stale = true
    } else {
      show(value)
    }
  }, { immediate: true })

  function begin() {
    busy = true
    emit("drag", true)
  }

  function finish() {
    busy = false
    emit("drag", false)
    if (stale) {
      stale = false
      show(model.value)
    }
  }

  // Stores the page's whole layout: the grid, and the drawer in its order
  function save(value: PageLayout) {
    show(value)
    void notesStore.updateDashboard(props.dashboard.id, dashboard => ({ items: replacePage(dashboard.items, props.page, value) }))
  }

  function groupNameOf(note: NoteRecord) {
    return props.showGroups && note.groupId ? groupNames.value.get(note.groupId) : undefined
  }

  // The drawer's first note
  function toDrawer(noteId: string) {
    const tile = model.value.grid.find(item => item.noteId === noteId)
    if (!busy && tile) {
      save({ grid: model.value.grid.filter(item => item !== tile), drawer: [tile, ...model.value.drawer] })
    }
  }

  // The first place on the grid where its last size fits
  function toGrid(noteId: string) {
    const tile = model.value.drawer.find(item => item.noteId === noteId)
    if (!busy && tile) {
      const place = firstFit(model.value.grid, tile.width, tile.height, props.dashboard.columns)
      save({ grid: [...model.value.grid, { ...tile, ...place }], drawer: model.value.drawer.filter(item => item !== tile) })
    }
  }
  // #endregion

  // #region Moving on the grid
  // The library moves or resizes a card
  let moving = false

  function onStart() {
    if (!moving) {
      moving = true
      begin()
    }
  }

  // The library reports the layout at the end of each move and resize, and also after its own changes, which aren't saved
  function onLayoutUpdated(updated: Layout) {
    // A card released over the drawer goes there (onGridPointerUp)
    if (!moving || gridDrag?.target !== undefined) {
      return
    }

    moving = false
    finish()
    save({ grid: toTiles(updated), drawer: drawer.value })
  }

  // No text is selected from the press on a card's handle or resize corner to its release. The library's events come too late for this: the browser starts
  // a selection on the press, and they only come once the card reaches another cell.
  function blockSelection() {
    document.body.classList.add("dashboard-pressed")
    window.addEventListener("pointerup", allowSelection, true)
    window.addEventListener("pointercancel", allowSelection, true)
  }

  function allowSelection() {
    document.body.classList.remove("dashboard-pressed")
    window.removeEventListener("pointerup", allowSelection, true)
    window.removeEventListener("pointercancel", allowSelection, true)
  }

  onScopeDispose(allowSelection)

  // A card moved by its handle, followed to see whether it is released over the drawer
  interface GridDrag {
    noteId: string
    pointerId: number
    // The grid before the move, to go back to when the card goes into the drawer
    before: Tile[]
    target?: number
  }

  let gridDrag: GridDrag | undefined
  // A card is over the drawer, so the grid shows no place for it
  const overDrawer = ref(false)

  function onGridPointerDown(event: PointerEvent) {
    const element = event.target as Element | null
    if (event.isPrimary && event.button === 0 && element?.closest(".note-card__handle, .vgl-item__resizer")) {
      blockSelection()
    }

    const noteId = element?.closest(".note-card__handle") ? element.closest<HTMLElement>("[data-note-id]")?.dataset.noteId : undefined
    if (!noteId || gridDrag || drawerDrag || !event.isPrimary) {
      return
    }

    gridDrag = { noteId, pointerId: event.pointerId, before: toTiles(layout.value) }
    window.addEventListener("pointermove", onGridPointerMove, true)
    window.addEventListener("pointerup", onGridPointerUp, true)
    window.addEventListener("pointercancel", onGridPointerUp, true)
  }

  function onGridPointerMove(event: PointerEvent) {
    if (!gridDrag || event.pointerId !== gridDrag.pointerId) {
      return
    }

    // Only once the library moves the card: a touch first waits for the hold
    if (!area.value?.querySelector(".vgl-item--dragging")) {
      return
    }

    onStart()
    gridDrag.target = drawerPanel.value?.targetAt(event.clientX, event.clientY)
    overDrawer.value = gridDrag.target !== undefined
  }

  function onGridPointerUp(event: PointerEvent) {
    if (!gridDrag || event.pointerId !== gridDrag.pointerId) {
      return
    }

    window.removeEventListener("pointermove", onGridPointerMove, true)
    window.removeEventListener("pointerup", onGridPointerUp, true)
    window.removeEventListener("pointercancel", onGridPointerUp, true)
    const cancelled = event.type === "pointercancel"
    // After the library's own end of the move, which reports the layout on this release
    setTimeout(() => {
      const drag = gridDrag
      gridDrag = undefined
      overDrawer.value = false
      drawerPanel.value?.clearTarget()
      const tile = drag?.before.find(item => item.noteId === drag.noteId)
      if (cancelled || drag?.target === undefined || !tile) {
        return
      }

      if (moving) {
        moving = false
        finish()
      }

      // The other cards go back to where they were before the move
      const rest = drawer.value.filter(item => item.noteId !== drag.noteId)
      rest.splice(drag.target, 0, tile)
      save({ grid: drag.before.filter(item => item !== tile), drawer: rest })
    })
  }
  // #endregion

  // #region Dragging from the drawer
  // A note dragged by its handle in the drawer, to another place there or onto the grid
  interface DrawerDrag {
    noteId: string
    pointerId: number
    startX: number
    startY: number
    x: number
    y: number
    started: boolean
    // Runs during a finger's hold
    holdTimer?: ReturnType<typeof setTimeout>
    frame?: number
    // The grid before the drag, which the note is placed into
    before: Tile[]
    // The note's cell on the grid ("x,y"), while it is over the grid
    cell?: string
    // A place in the drawer, the grid, or nowhere (the drag is cancelled)
    target?: number | "grid"
  }

  let drawerDrag: DrawerDrag | undefined
  // The note dragged from the drawer: dimmed there, and shown in its cells while over the grid
  const draggedId = ref<string>()
  const incomingId = ref<string>()
  const ghost = ref<{ noteId: string, x: number, y: number }>()

  function onDrawerPointerDown(event: PointerEvent, noteId: string) {
    if (drawerDrag || gridDrag || busy || !event.isPrimary || (event.pointerType === "mouse" && event.button !== 0)) {
      return
    }

    // Keeps the focus where it is and stops text selection
    event.preventDefault()
    const drag: DrawerDrag = { noteId, pointerId: event.pointerId, startX: event.clientX, startY: event.clientY, x: event.clientX, y: event.clientY, started: false, before: [] }
    drawerDrag = drag
    window.addEventListener("pointermove", onDrawerPointerMove)
    window.addEventListener("pointerup", onDrawerPointerUp)
    window.addEventListener("pointercancel", onDrawerPointerCancel)
    // In the capture phase, so nothing else sees the Esc that cancels
    window.addEventListener("keydown", onDrawerKeydown, true)
    if (event.pointerType !== "mouse") {
      drag.holdTimer = setTimeout(() => {
        drag.holdTimer = undefined
        startDrawerDrag(drag)
      }, HOLD_DELAY)
    }
  }

  function onDrawerPointerMove(event: PointerEvent) {
    const drag = drawerDrag
    if (!drag || event.pointerId !== drag.pointerId) {
      return
    }

    drag.x = event.clientX
    drag.y = event.clientY
    if (!drag.started) {
      const distance = Math.hypot(drag.x - drag.startX, drag.y - drag.startY)
      if (drag.holdTimer !== undefined) {
        if (distance > HOLD_TOLERANCE) {
          endDrawerDrag(true)
        }
        return
      }

      if (distance < START_DISTANCE) {
        return
      }

      startDrawerDrag(drag)
      return
    }

    project(drag)
  }

  function startDrawerDrag(drag: DrawerDrag) {
    drag.started = true
    drag.before = toTiles(layout.value)
    draggedId.value = drag.noteId
    document.body.classList.add("dashboard-dragging")
    begin()
    drag.frame = requestAnimationFrame(autoScroll)
    project(drag)
  }

  // Shows where the note would go: a place in the drawer, or its cells on the grid
  function project(drag: DrawerDrag) {
    const target = drawerPanel.value?.targetAt(drag.x, drag.y, drag.noteId)
    const tile = drawer.value.find(item => item.noteId === drag.noteId)
    const cell = target === undefined && tile ? cellAt(drag.x, drag.y, tile.width) : undefined
    drag.target = target ?? (cell ? "grid" : undefined)
    ghost.value = cell ? undefined : { noteId: drag.noteId, x: drag.x, y: drag.y }
    const key = cell && `${cell.x},${cell.y}`
    if (key === drag.cell) {
      return
    }

    drag.cell = key
    incomingId.value = cell ? drag.noteId : undefined
    layout.value = toLayout(cell && tile ? placeTile(drag.before, { ...tile, ...cell }, props.dashboard.columns) : drag.before)
  }

  // The grid cell under a point in the visible notes area, where a note of this width would start
  function cellAt(x: number, y: number, width: number) {
    const element = area.value
    const visible = scrollParent(element)?.getBoundingClientRect()
    if (!element || !visible || x < visible.left || x > visible.right || y < visible.top || y > visible.bottom) {
      return undefined
    }

    const { columns } = props.dashboard
    const rect = element.getBoundingClientRect()
    const columnWidth = (rect.width - GAP * (columns + 1)) / columns
    const column = Math.floor((x - rect.left - GAP / 2) / (columnWidth + GAP))
    const row = Math.floor((y - rect.top - GAP / 2) / (rowHeight.value + GAP))
    return { x: Math.min(columns - Math.min(columns, width), Math.max(0, column)), y: Math.min(MAX_ITEM_Y, Math.max(0, row)) }
  }

  // Scrolls the grid or the drawer when the pointer is near its top or bottom edge
  function autoScroll() {
    const drag = drawerDrag
    if (!drag?.started) {
      return
    }

    for (const scroller of [scrollParent(area.value), drawerPanel.value?.list ?? undefined]) {
      const rect = scroller?.getBoundingClientRect()
      if (!scroller || !rect || drag.x < rect.left || drag.x > rect.right) {
        continue
      }

      let speed = 0
      if (drag.y < rect.top + SCROLL_EDGE) {
        speed = -Math.min(1, (rect.top + SCROLL_EDGE - drag.y) / SCROLL_EDGE)
      } else if (drag.y > rect.bottom - SCROLL_EDGE) {
        speed = Math.min(1, (drag.y - rect.bottom + SCROLL_EDGE) / SCROLL_EDGE)
      }

      if (speed !== 0) {
        const before = scroller.scrollTop
        scroller.scrollTop += Math.sign(speed) * Math.max(1, Math.round(Math.abs(speed) * MAX_SCROLL_SPEED))
        if (scroller.scrollTop !== before) {
          project(drag)
        }
      }
    }

    drag.frame = requestAnimationFrame(autoScroll)
  }

  function onDrawerPointerUp(event: PointerEvent) {
    const drag = drawerDrag
    if (!drag || event.pointerId !== drag.pointerId) {
      return
    }

    if (!drag.started || drag.target === undefined) {
      endDrawerDrag(true)
      return
    }

    suppressClick()
    const placed = toTiles(layout.value)
    const tile = drawer.value.find(item => item.noteId === drag.noteId)
    const rest = drawer.value.filter(item => item.noteId !== drag.noteId)
    endDrawerDrag(false)
    if (drag.target === "grid") {
      save({ grid: placed, drawer: rest })
    } else if (tile) {
      rest.splice(drag.target, 0, tile)
      save({ grid: drag.before, drawer: rest })
    }
  }

  function onDrawerPointerCancel(event: PointerEvent) {
    if (drawerDrag && event.pointerId === drawerDrag.pointerId) {
      endDrawerDrag(true)
    }
  }

  function onDrawerKeydown(event: KeyboardEvent) {
    if (event.key === "Escape" && drawerDrag?.started) {
      event.preventDefault()
      event.stopPropagation()
      endDrawerDrag(true)
    }
  }

  // The click that may follow a drag's release would open the note under the pointer
  function suppressClick() {
    function onClick(event: MouseEvent) {
      event.preventDefault()
      event.stopPropagation()
    }

    window.addEventListener("click", onClick, { capture: true, once: true })
    setTimeout(() => window.removeEventListener("click", onClick, true), 100)
  }

  // Ends a drag; a cancelled one puts the grid back
  function endDrawerDrag(cancelled: boolean) {
    const drag = drawerDrag
    if (!drag) {
      return
    }

    drawerDrag = undefined
    clearTimeout(drag.holdTimer)
    if (drag.frame !== undefined) {
      cancelAnimationFrame(drag.frame)
    }

    window.removeEventListener("pointermove", onDrawerPointerMove)
    window.removeEventListener("pointerup", onDrawerPointerUp)
    window.removeEventListener("pointercancel", onDrawerPointerCancel)
    window.removeEventListener("keydown", onDrawerKeydown, true)
    document.body.classList.remove("dashboard-dragging")
    draggedId.value = undefined
    incomingId.value = undefined
    ghost.value = undefined
    drawerPanel.value?.clearTarget()
    if (drag.started) {
      if (cancelled) {
        layout.value = toLayout(drag.before)
      }
      finish()
    }
  }

  onScopeDispose(() => endDrawerDrag(true))
  // #endregion
</script>

<style>
  /* While a card is moved or resized; the library sets the cursor */
  body.dashboard-pressed {
    user-select: none;
  }

  /* While a note is dragged from the drawer */
  body.dashboard-dragging {
    cursor: grabbing;
    user-select: none;
  }
</style>

<style scoped>
  .dashboard-grid__area {
    position: relative;
  }

  .dashboard-grid__hint {
    left: 0;
    pointer-events: none;
    position: absolute;
    right: 0;
    text-align: center;
    top: 40%;
  }

  /* The library ships its styles only as SCSS source; these are the rules it needs, in the app's colours */
  .dashboard-grid {
    position: relative;
    transition: height 200ms ease;
  }

  .dashboard-grid :deep(.vgl-item) {
    box-sizing: border-box;
    position: absolute;
    transition: 200ms ease;
    transition-property: left, top, right;
  }

  .dashboard-grid :deep(.vgl-item--transform) {
    left: 0;
    right: auto;
    transition-property: transform;
  }

  .dashboard-grid :deep(.vgl-item--placeholder) {
    background-color: rgb(var(--v-theme-primary));
    opacity: 0.15;
    transition-duration: 100ms;
    user-select: none;
    z-index: 2;
  }

  /* A card over the drawer goes there, not to the place the grid would show */
  .dashboard-grid__area--to-drawer :deep(.vgl-item--placeholder) {
    display: none;
  }

  .dashboard-grid :deep(.vgl-item--dragging),
  .dashboard-grid :deep(.vgl-item--resizing) {
    transition: none;
    user-select: none;
    z-index: 3;
  }

  .dashboard-grid :deep(.vgl-item--no-touch) {
    touch-action: none;
  }

  /* A note from the drawer, shown where it would land */
  .dashboard-grid :deep(.dashboard-grid__incoming) {
    opacity: 0.6;
    pointer-events: none;
  }

  /* The resize corner, in the card's bottom right corner, beside the move handle */
  .dashboard-grid :deep(.vgl-item__resizer) {
    bottom: 0;
    cursor: se-resize;
    height: 14px;
    position: absolute;
    right: 0;
    touch-action: none;
    width: 14px;
  }

  .dashboard-grid :deep(.vgl-item__resizer)::before {
    border-bottom: 2px solid rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity));
    border-right: 2px solid rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity));
    content: "";
    inset: 0 3px 3px 0;
    position: absolute;
  }

  /* Each card fills its cells, and its content scrolls */
  .dashboard-grid :deep(.note-card) {
    height: 100%;
  }

  .dashboard-grid__ghost {
    --card-height: 160px;
    opacity: 0.9;
    pointer-events: none;
    position: fixed;
    transform: translate(8px, 8px);
    width: 240px;
    z-index: 2500;
  }
</style>

<i18n lang="json" locale="en">
{
  "toDrawer": "Put in the drawer",
  "emptyGrid": "Drag notes here from the drawer."
}
</i18n>

<i18n lang="json" locale="hu">
{
  "toDrawer": "Betevés a fiókba",
  "emptyGrid": "Húzz ide jegyzeteket a fiókból."
}
</i18n>
