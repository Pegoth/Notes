import type PhotoSwipe from "photoswipe"
import type { Router } from "vitepress"

const imageLinks = ".vp-doc p > a:has(> img)"

let popup: PhotoSwipe | null = null

/** Shows the images of the pages in a popup, with the others of their row. They stay links to the full image, for GitHub and for new tabs. */
export function addImagePopup(router: Router) {
  addEventListener("click", onClick)
  // The browser's Back works in the popup, too
  router.onAfterRouteChange = () => popup?.close()
}

async function onClick(event: MouseEvent) {
  // With a key, the browser opens the image in a new tab or window
  if (event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.shiftKey || event.altKey || event.metaKey)
    return

  const link = event.target instanceof Element ? event.target.closest<HTMLAnchorElement>(imageLinks) : null
  if (!link)
    return

  event.preventDefault()
  try {
    await open(link)
  } catch (e) {
    console.error(e)
    location.href = link.href
  }
}

async function open(link: HTMLAnchorElement) {
  const links = [...link.parentElement!.querySelectorAll<HTMLAnchorElement>(imageLinks)]
  const dataSource = await Promise.all(links.map(getImage))
  // Only loaded when it is needed
  const { default: PhotoSwipe } = await import("photoswipe")
  // Another click, or another page, was faster
  if (popup || !link.isConnected)
    return

  popup = new PhotoSwipe({
    dataSource,
    index: links.indexOf(link),
    bgOpacity: 0.85,
    wheelToZoom: true,
    // Room for the buttons and the description
    padding: { top: 48, bottom: 48, left: 0, right: 0 }
  })
  popup.on("uiRegister", () => popup!.ui!.registerElement({
    name: "caption",
    appendTo: "root",
    // As text: PhotoSwipe itself would take it as HTML
    onInit: (element, x) => x.on("change", () => element.textContent = x.currSlide?.data.alt ?? "")
  }))
  // It can't be closed while it is still opening, so a page change in that moment closes it afterwards
  popup.on("initialZoomInEnd", () => {
    if (!link.isConnected)
      popup?.close()
  })
  popup.on("destroy", () => popup = null)
  popup.init()
}

/** PhotoSwipe needs the size of an image in advance. The thumbnail is the full image, only shown smaller, so it knows the size once it is loaded. */
async function getImage(link: HTMLAnchorElement) {
  const thumbnail = link.querySelector("img")!
  thumbnail.loading = "eager"
  await thumbnail.decode()
  return {
    element: link,
    src: link.href,
    msrc: link.href,
    alt: thumbnail.alt,
    width: thumbnail.naturalWidth,
    height: thumbnail.naturalHeight
  }
}
